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