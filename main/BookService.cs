using Npgsql;
using System;
using System.Collections.Generic;
using System.Data;

namespace main
{
    public class BookService
    {
        // Same search is used by borrower, librarian and admin.
        public DataTable Search(BookSearchFilter f)
        {
            const string sql = @"
SELECT b.book_code AS ""Code"", b.title AS ""Title"", b.subtitle AS ""Subtitle"",
       COALESCE((SELECT string_agg(a.first_name || ' ' || a.last_name, ', ')
                 FROM book_authors ba JOIN authors a ON a.author_code = ba.author_code
                 WHERE ba.book_code = b.book_code), '') AS ""Authors"",
       COALESCE((SELECT string_agg(g.genre_name, ', ')
                 FROM book_genres bg JOIN genres g ON g.genre_code = bg.genre_code
                 WHERE bg.book_code = b.book_code), '') AS ""Genres"",
       b.publisher AS ""Publisher"", b.published_year AS ""Year"", b.edition AS ""Edition"", b.language AS ""Language"",
       (SELECT COUNT(*) FROM copies c WHERE c.book_code = b.book_code AND c.status = 'available') AS ""Available"",
       (SELECT COUNT(*) FROM copies c WHERE c.book_code = b.book_code) AS ""Total copies""
FROM books b
WHERE (@kw::text IS NULL OR b.title ILIKE @kwp::text OR b.subtitle ILIKE @kwp::text OR b.publisher ILIKE @kwp::text OR b.book_code ILIKE @kwp::text
       OR EXISTS (SELECT 1 FROM book_authors ba JOIN authors a ON a.author_code = ba.author_code
                  WHERE ba.book_code = b.book_code AND (a.first_name || ' ' || a.last_name) ILIKE @kwp::text))
  AND (@genre::text IS NULL OR EXISTS (SELECT 1 FROM book_genres bg WHERE bg.book_code = b.book_code AND bg.genre_code = @genre::text))
  AND (@lang::text IS NULL OR b.language = @lang::text)
  AND (@year::int IS NULL OR b.published_year = @year::int)
  AND (@avail::boolean = FALSE OR EXISTS (SELECT 1 FROM copies c WHERE c.book_code = b.book_code AND c.status = 'available'))
ORDER BY b.title;";

            var kw = string.IsNullOrWhiteSpace(f.Keyword) ? null : f.Keyword.Trim();
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("kw", (object)kw ?? System.DBNull.Value);
                cmd.Parameters.AddWithValue("kwp", kw == null ? (object)System.DBNull.Value : "%" + kw + "%");
                cmd.Parameters.AddWithValue("genre", string.IsNullOrEmpty(f.GenreCode) ? (object)System.DBNull.Value : f.GenreCode);
                cmd.Parameters.AddWithValue("lang", string.IsNullOrEmpty(f.Language) ? (object)System.DBNull.Value : f.Language);
                cmd.Parameters.AddWithValue("year", f.PublishedYear.HasValue ? (object)f.PublishedYear.Value : System.DBNull.Value);
                cmd.Parameters.AddWithValue("avail", f.AvailableOnly);

                var dt = new DataTable();
                using (var da = new NpgsqlDataAdapter(cmd)) da.Fill(dt);
                return dt;
            }
        }

        // For filling the filter dropdowns
        public List<KeyValuePair<string, string>> GetGenres()
        {
            var list = new List<KeyValuePair<string, string>>();
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand("SELECT genre_code, genre_name FROM genres ORDER BY genre_name", conn))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) list.Add(new KeyValuePair<string, string>(r.GetString(0), r.GetString(1)));
            return list;
        }

        public List<string> GetLanguages()
        {
            var list = new List<string>();
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand("SELECT DISTINCT language FROM books WHERE language IS NOT NULL ORDER BY language", conn))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) list.Add(r.GetString(0));
            return list;
        }

        // Registers a new book, its authors (created if new), its genres, and optional copies.
        // Returns the book_code actually saved (auto-generated like B0007 if b.Code is blank).
        public string RegisterBook(Book b, List<string> authorNames, List<string> genreCodes, List<string> barcodes, string shelfLocation)
        {
            string wanted = string.IsNullOrWhiteSpace(b.Code) ? null : b.Code.Trim().ToUpperInvariant();

            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                if (wanted != null && BookCodeExists(conn, tx, wanted))
                    throw new InvalidOperationException("Book code " + wanted + " already exists.");

                long bookId;
                using (var cmd = new NpgsqlCommand(
                    @"INSERT INTO books (book_code, title, subtitle, publisher, published_year, edition, language)
                      VALUES (@code, @t, @sub, @pub, @yr, @ed, @lang) RETURNING book_id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("code", wanted ?? ("T" + Guid.NewGuid().ToString("N").Substring(0, 12)));
                    cmd.Parameters.AddWithValue("t", b.Title);
                    cmd.Parameters.AddWithValue("sub", (object)b.Subtitle ?? System.DBNull.Value);
                    cmd.Parameters.AddWithValue("pub", (object)b.Publisher ?? System.DBNull.Value);
                    cmd.Parameters.AddWithValue("yr", b.PublishedYear.HasValue ? (object)b.PublishedYear.Value : System.DBNull.Value);
                    cmd.Parameters.AddWithValue("ed", (object)b.Edition ?? System.DBNull.Value);
                    cmd.Parameters.AddWithValue("lang", (object)b.Language ?? System.DBNull.Value);
                    bookId = Convert.ToInt64(cmd.ExecuteScalar());
                }

                string code = wanted;
                if (code == null)
                {
                    long n = bookId;
                    code = "B" + n.ToString("D4");
                    while (BookCodeExists(conn, tx, code)) { n++; code = "B" + n.ToString("D4"); }
                    using (var cmd = new NpgsqlCommand("UPDATE books SET book_code = @code WHERE book_id = @id", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("code", code);
                        cmd.Parameters.AddWithValue("id", bookId);
                        cmd.ExecuteNonQuery();
                    }
                }

                if (authorNames != null)
                    foreach (var raw in authorNames)
                    {
                        var name = raw == null ? "" : raw.Trim();
                        if (name.Length == 0) continue;
                        string authorCode = FindOrCreateAuthor(conn, tx, name);
                        using (var cmd = new NpgsqlCommand(
                            "INSERT INTO book_authors (book_code, author_code) VALUES (@b, @a) ON CONFLICT (book_code, author_code) DO NOTHING", conn, tx))
                        {
                            cmd.Parameters.AddWithValue("b", code);
                            cmd.Parameters.AddWithValue("a", authorCode);
                            cmd.ExecuteNonQuery();
                        }
                    }

                if (genreCodes != null)
                    foreach (var g in genreCodes)
                    {
                        if (string.IsNullOrWhiteSpace(g)) continue;
                        using (var cmd = new NpgsqlCommand(
                            "INSERT INTO book_genres (book_code, genre_code) VALUES (@b, @g) ON CONFLICT (book_code, genre_code) DO NOTHING", conn, tx))
                        {
                            cmd.Parameters.AddWithValue("b", code);
                            cmd.Parameters.AddWithValue("g", g);
                            cmd.ExecuteNonQuery();
                        }
                    }

                if (barcodes != null)
                    foreach (var raw in barcodes)
                    {
                        var bar = raw == null ? "" : raw.Trim();
                        if (bar.Length == 0) continue;
                        using (var cmd = new NpgsqlCommand(
                            "INSERT INTO copies (barcode, book_code, shelf_location, status) VALUES (@bc, @book, @shelf, 'available')", conn, tx))
                        {
                            cmd.Parameters.AddWithValue("bc", bar);
                            cmd.Parameters.AddWithValue("book", code);
                            cmd.Parameters.AddWithValue("shelf", (object)shelfLocation ?? System.DBNull.Value);
                            try { cmd.ExecuteNonQuery(); }
                            catch (PostgresException ex) when (ex.SqlState == "23505")
                            {
                                throw new InvalidOperationException("Barcode " + bar + " is already in use.");
                            }
                        }
                    }

                tx.Commit();
                return code;
            }
        }

        // For the "existing book" dropdown: code + title of every book.
        public List<KeyValuePair<string, string>> GetBookList()
        {
            var list = new List<KeyValuePair<string, string>>();
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand("SELECT book_code, title FROM books ORDER BY title", conn))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) list.Add(new KeyValuePair<string, string>(r.GetString(0), r.GetString(1)));
            return list;
        }

        // Adds copies to a book that already exists. All or nothing. Returns how many were added.
        public int AddCopies(string bookCode, List<string> barcodes, string shelfLocation)
        {
            int added = 0;
            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                if (!BookCodeExists(conn, tx, bookCode))
                    throw new InvalidOperationException("That book no longer exists.");

                if (barcodes != null)
                    foreach (var raw in barcodes)
                    {
                        if (string.IsNullOrWhiteSpace(raw)) continue;
                        string bar = CleanBarcode(raw);
                        using (var cmd = new NpgsqlCommand(
                            "INSERT INTO copies (barcode, book_code, shelf_location, status) VALUES (@bc, @book, @shelf, 'available')", conn, tx))
                        {
                            cmd.Parameters.AddWithValue("bc", bar);
                            cmd.Parameters.AddWithValue("book", bookCode);
                            cmd.Parameters.AddWithValue("shelf", string.IsNullOrWhiteSpace(shelfLocation) ? (object)System.DBNull.Value : shelfLocation.Trim());
                            try { cmd.ExecuteNonQuery(); added++; }
                            catch (PostgresException ex) when (ex.SqlState == "23505")
                            {
                                throw new InvalidOperationException("Barcode " + bar + " is already in use.");
                            }
                        }
                    }

                tx.Commit();
            }
            return added;
        }

        public List<string> NextBarcodes(int count, ICollection<string> exclude)
        {
            long max;
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(
                "SELECT COALESCE(MAX(barcode::bigint), 1000000) FROM copies WHERE barcode ~ '^[0-9]{1,15}$'", conn))
                max = Convert.ToInt64(cmd.ExecuteScalar());

            var list = new List<string>();
            long next = max;
            while (list.Count < count)
            {
                next++;
                string s = next.ToString();
                if (exclude != null && exclude.Contains(s)) continue;
                list.Add(s);
            }
            return list;
        }

        public string AddGenre(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) throw new InvalidOperationException("Genre name is required.");

            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                using (var cmd = new NpgsqlCommand("SELECT 1 FROM genres WHERE lower(genre_name) = lower(@n)", conn, tx))
                {
                    cmd.Parameters.AddWithValue("n", name);
                    if (cmd.ExecuteScalar() != null)
                        throw new InvalidOperationException("Genre \"" + name + "\" already exists.");
                }

                long id;
                using (var cmd = new NpgsqlCommand(
                    "INSERT INTO genres (genre_code, genre_name) VALUES (@c, @n) RETURNING genre_id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("c", "T" + Guid.NewGuid().ToString("N").Substring(0, 12));
                    cmd.Parameters.AddWithValue("n", name);
                    id = Convert.ToInt64(cmd.ExecuteScalar());
                }

                long n = id;
                string code = "G" + n.ToString("D3");
                while (true)
                {
                    using (var cmd = new NpgsqlCommand("SELECT 1 FROM genres WHERE genre_code = @c", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("c", code);
                        if (cmd.ExecuteScalar() == null) break;
                    }
                    n++; code = "G" + n.ToString("D3");
                }

                using (var cmd = new NpgsqlCommand("UPDATE genres SET genre_code = @c WHERE genre_id = @id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("c", code);
                    cmd.Parameters.AddWithValue("id", id);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();
                return code;
            }
        }

        // ---------------- Admin: update / delete a title and its copies ----------------
        public List<string> GetBookGenreCodes(string bookCode)
        {
            var list = new List<string>();
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand("SELECT genre_code FROM book_genres WHERE book_code = @c", conn))
            {
                cmd.Parameters.AddWithValue("c", bookCode);
                using (var r = cmd.ExecuteReader())
                    while (r.Read()) list.Add(r.GetString(0));
            }
            return list;
        }

        // Updates the title's details and replaces its authors and genres. The book code never changes.
        public string UpdateBook(string oldCode, Book b, List<string> authorNames, List<string> genreCodes)
        {
            if (b == null || string.IsNullOrWhiteSpace(b.Title)) throw new InvalidOperationException("Title is required.");
            string newCode = string.IsNullOrWhiteSpace(b.Code) ? null : b.Code.Trim().ToUpperInvariant();
            if (newCode == null) throw new InvalidOperationException("Book code is required.");
            b.Code = newCode;

            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                if (newCode != oldCode && BookCodeExists(conn, tx, newCode))
                    throw new InvalidOperationException("Book code " + newCode + " already exists.");

                using (var cmd = new NpgsqlCommand(
                    @"UPDATE books SET book_code = @newcode, title = @t, subtitle = @sub, publisher = @pub, published_year = @yr, edition = @ed, language = @lang
                      WHERE book_code = @code", conn, tx))
                {
                    cmd.Parameters.AddWithValue("t", b.Title.Trim());
                    cmd.Parameters.AddWithValue("sub", (object)b.Subtitle ?? System.DBNull.Value);
                    cmd.Parameters.AddWithValue("pub", (object)b.Publisher ?? System.DBNull.Value);
                    cmd.Parameters.AddWithValue("yr", b.PublishedYear.HasValue ? (object)b.PublishedYear.Value : System.DBNull.Value);
                    cmd.Parameters.AddWithValue("ed", (object)b.Edition ?? System.DBNull.Value);
                    cmd.Parameters.AddWithValue("lang", (object)b.Language ?? System.DBNull.Value);
                    cmd.Parameters.AddWithValue("newcode", newCode);
                    cmd.Parameters.AddWithValue("code", oldCode);
                    try
                    {
                        if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("That book no longer exists.");
                    }
                    catch (PostgresException ex) when (ex.SqlState == "23503")
                    {
                        throw new InvalidOperationException("Can't change the book code: the foreign keys on book_code need ON UPDATE CASCADE (copies, book_authors, book_genres).");
                    }
                }

                using (var cmd = new NpgsqlCommand("DELETE FROM book_authors WHERE book_code = @b", conn, tx))
                { cmd.Parameters.AddWithValue("b", b.Code); cmd.ExecuteNonQuery(); }
                using (var cmd = new NpgsqlCommand("DELETE FROM book_genres WHERE book_code = @b", conn, tx))
                { cmd.Parameters.AddWithValue("b", b.Code); cmd.ExecuteNonQuery(); }

                if (authorNames != null)
                    foreach (var raw in authorNames)
                    {
                        var name = raw == null ? "" : raw.Trim();
                        if (name.Length == 0) continue;
                        string authorCode = FindOrCreateAuthor(conn, tx, name);
                        using (var cmd = new NpgsqlCommand(
                            "INSERT INTO book_authors (book_code, author_code) VALUES (@b, @a) ON CONFLICT (book_code, author_code) DO NOTHING", conn, tx))
                        {
                            cmd.Parameters.AddWithValue("b", b.Code);
                            cmd.Parameters.AddWithValue("a", authorCode);
                            cmd.ExecuteNonQuery();
                        }
                    }

                if (genreCodes != null)
                    foreach (var g in genreCodes)
                    {
                        if (string.IsNullOrWhiteSpace(g)) continue;
                        using (var cmd = new NpgsqlCommand(
                            "INSERT INTO book_genres (book_code, genre_code) VALUES (@b, @g) ON CONFLICT (book_code, genre_code) DO NOTHING", conn, tx))
                        {
                            cmd.Parameters.AddWithValue("b", b.Code);
                            cmd.Parameters.AddWithValue("g", g);
                            cmd.ExecuteNonQuery();
                        }
                    }
                tx.Commit();
                return newCode;
            }
        }

        // Deletes a title with its copies. Refused while a copy is on loan or if any copy has loan history.
        public void DeleteBook(string bookCode)
        {
            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                using (var cmd = new NpgsqlCommand("SELECT 1 FROM copies WHERE book_code = @c AND status = 'borrowed' LIMIT 1", conn, tx))
                {
                    cmd.Parameters.AddWithValue("c", bookCode);
                    if (cmd.ExecuteScalar() != null)
                        throw new InvalidOperationException("A copy of this book is still on loan. Return it first.");
                }
                try
                {
                    foreach (var sql in new[]
                    {
                        "DELETE FROM book_authors WHERE book_code = @c",
                        "DELETE FROM book_genres WHERE book_code = @c",
                        "DELETE FROM copies WHERE book_code = @c",
                        "DELETE FROM books WHERE book_code = @c"
                    })
                        using (var cmd = new NpgsqlCommand(sql, conn, tx))
                        {
                            cmd.Parameters.AddWithValue("c", bookCode);
                            cmd.ExecuteNonQuery();
                        }
                }
                catch (PostgresException ex) when (ex.SqlState == "23503")
                {
                    throw new InvalidOperationException("This book has loan history, so it can't be deleted without losing circulation records.");
                }
                tx.Commit();
            }
        }

        public static string CleanBarcode(string barcode)
        {
            string s = (barcode ?? "").Trim();
            if (s.Length == 0) throw new InvalidOperationException("Barcode is required.");
            if (s.Length > 30) throw new InvalidOperationException("Barcode is too long (30 characters max).");
            foreach (char ch in s)
                if (ch < 32 || ch > 126) throw new InvalidOperationException("Barcode can only contain printable letters, numbers and symbols.");
            return s;
        }

        public void AddCopy(string bookCode, string barcode, string shelf)
        {
            barcode = CleanBarcode(barcode);
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(
                "INSERT INTO copies (barcode, book_code, shelf_location, status) VALUES (@bc, @book, @shelf, 'available')", conn))
            {
                cmd.Parameters.AddWithValue("bc", barcode);
                cmd.Parameters.AddWithValue("book", bookCode);
                cmd.Parameters.AddWithValue("shelf", string.IsNullOrWhiteSpace(shelf) ? (object)System.DBNull.Value : shelf.Trim());
                try { cmd.ExecuteNonQuery(); }
                catch (PostgresException ex) when (ex.SqlState == "23505")
                {
                    throw new InvalidOperationException("Barcode " + barcode + " is already in use.");
                }
            }
        }

        // status = null keeps the current status (used for copies that are on loan).
        public void UpdateCopy(string oldBarcode, string newBarcode, string shelf, string status)
        {
            newBarcode = CleanBarcode(newBarcode);
            string sql = "UPDATE copies SET barcode = @n, shelf_location = @s" + (status != null ? ", status = @st" : "") + " WHERE barcode = @o";
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("n", newBarcode);
                cmd.Parameters.AddWithValue("s", string.IsNullOrWhiteSpace(shelf) ? (object)System.DBNull.Value : shelf.Trim());
                if (status != null) cmd.Parameters.AddWithValue("st", status);
                cmd.Parameters.AddWithValue("o", oldBarcode);
                try
                {
                    if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("That copy no longer exists.");
                }
                catch (PostgresException ex) when (ex.SqlState == "23505")
                {
                    throw new InvalidOperationException("Barcode " + newBarcode + " is already in use.");
                }
                catch (PostgresException ex) when (ex.SqlState == "23514")
                {
                    throw new InvalidOperationException("The database doesn't allow the status \"" + status + "\".");
                }
            }
        }

        public void DeleteCopy(string barcode)
        {
            using (var conn = Db.Open())
            {
                using (var cmd = new NpgsqlCommand("SELECT status FROM copies WHERE barcode = @b", conn))
                {
                    cmd.Parameters.AddWithValue("b", barcode);
                    var st = cmd.ExecuteScalar();
                    if (st == null) throw new InvalidOperationException("That copy no longer exists.");
                    if (st.ToString() == "borrowed") throw new InvalidOperationException("This copy is on loan. Return it first.");
                }
                using (var cmd = new NpgsqlCommand("DELETE FROM copies WHERE barcode = @b", conn))
                {
                    cmd.Parameters.AddWithValue("b", barcode);
                    try { cmd.ExecuteNonQuery(); }
                    catch (PostgresException ex) when (ex.SqlState == "23503")
                    {
                        throw new InvalidOperationException("This copy has loan history, so it can't be deleted. Set its status to lost or damaged instead.");
                    }
                }
            }
        }

        // Full details for the "book details" modal: the title's data, authors, genres and every physical copy.
        public BookDetails GetDetails(string bookCode)
        {
            const string sqlBook = @"
SELECT b.book_code, b.title, b.subtitle, b.publisher, b.published_year, b.edition, b.language,
       COALESCE((SELECT string_agg(btrim(a.first_name || ' ' || a.last_name), ', ' ORDER BY a.last_name, a.first_name)
                 FROM book_authors ba JOIN authors a ON a.author_code = ba.author_code
                 WHERE ba.book_code = b.book_code), '') AS authors,
       COALESCE((SELECT string_agg(g.genre_name, ', ' ORDER BY g.genre_name)
                 FROM book_genres bg JOIN genres g ON g.genre_code = bg.genre_code
                 WHERE bg.book_code = b.book_code), '') AS genres
FROM books b
WHERE b.book_code = @c;";

            // Due date only shows for copies that are out on loan (borrower names stay private on this public screen).
            const string sqlCopies = @"
SELECT c.barcode AS ""Barcode"", c.shelf_location AS ""Shelf"", c.status AS ""Status"", l.due_date AS ""Due back""
FROM copies c
LEFT JOIN loans l ON l.copy_id = c.copy_id AND l.date_returned IS NULL
WHERE c.book_code = @c
ORDER BY c.barcode;";

            using (var conn = Db.Open())
            {
                var d = new BookDetails { Book = new Book() };
                using (var cmd = new NpgsqlCommand(sqlBook, conn))
                {
                    cmd.Parameters.AddWithValue("c", bookCode);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (!r.Read()) return null;
                        d.Book.Code = r.GetString(0);
                        d.Book.Title = r.GetString(1);
                        d.Book.Subtitle = r.IsDBNull(2) ? null : r.GetString(2);
                        d.Book.Publisher = r.IsDBNull(3) ? null : r.GetString(3);
                        d.Book.PublishedYear = r.IsDBNull(4) ? (int?)null : Convert.ToInt32(r.GetValue(4));
                        d.Book.Edition = r.IsDBNull(5) ? null : r.GetString(5);
                        d.Book.Language = r.IsDBNull(6) ? null : r.GetString(6);
                        d.Authors = r.GetString(7);
                        d.Genres = r.GetString(8);
                    }
                }

                d.Copies = new DataTable();
                using (var cmd = new NpgsqlCommand(sqlCopies, conn))
                {
                    cmd.Parameters.AddWithValue("c", bookCode);
                    using (var da = new NpgsqlDataAdapter(cmd)) da.Fill(d.Copies);
                }

                d.Total = d.Copies.Rows.Count;
                foreach (DataRow row in d.Copies.Rows)
                    if (Convert.ToString(row["Status"]) == "available") d.Available++;
                return d;
            }
        }

        private static bool BookCodeExists(NpgsqlConnection conn, NpgsqlTransaction tx, string code)
        {

            using (var cmd = new NpgsqlCommand("SELECT 1 FROM books WHERE book_code = @c", conn, tx))
            {
                cmd.Parameters.AddWithValue("c", code);
                return cmd.ExecuteScalar() != null;
            }
        }

        private static string FindOrCreateAuthor(NpgsqlConnection conn, NpgsqlTransaction tx, string fullName)
        {
            string first = fullName, last = "";
            int sp = fullName.LastIndexOf(' ');
            if (sp > 0) { first = fullName.Substring(0, sp).Trim(); last = fullName.Substring(sp + 1).Trim(); }

            using (var cmd = new NpgsqlCommand(
                "SELECT author_code FROM authors WHERE lower(first_name) = lower(@f) AND lower(last_name) = lower(@l)", conn, tx))
            {
                cmd.Parameters.AddWithValue("f", first);
                cmd.Parameters.AddWithValue("l", last);
                var existing = cmd.ExecuteScalar();
                if (existing != null) return existing.ToString();
            }

            long authorId;
            using (var cmd = new NpgsqlCommand(
                "INSERT INTO authors (author_code, first_name, last_name) VALUES (@code, @f, @l) RETURNING author_id", conn, tx))
            {
                cmd.Parameters.AddWithValue("code", "T" + Guid.NewGuid().ToString("N").Substring(0, 12));
                cmd.Parameters.AddWithValue("f", first);
                cmd.Parameters.AddWithValue("l", last);
                authorId = Convert.ToInt64(cmd.ExecuteScalar());
            }
            string authorCode = "A" + authorId.ToString("D4");
            using (var cmd = new NpgsqlCommand("UPDATE authors SET author_code = @code WHERE author_id = @id", conn, tx))
            {
                cmd.Parameters.AddWithValue("code", authorCode);
                cmd.Parameters.AddWithValue("id", authorId);
                cmd.ExecuteNonQuery();
            }
            return authorCode;
        }
    }
}