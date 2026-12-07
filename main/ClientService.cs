using System;
using System.Data;
using Npgsql;

namespace main
{
    public class ClientService
    {
        public const int SubscriptionMonths = 12;

        // Senior citizens are worked out from the birthdate; student and PWD can't be, so they are stored as the client type.
        public static readonly string[] Types = { "regular", "student", "pwd" };
        public static readonly string[] TypeLabels = { "Regular", "Student", "PWD" };

        private static string NormalizeType(string t)
        {
            if (string.IsNullOrEmpty(t)) return "regular";
            if (Array.IndexOf(Types, t) < 0) throw new InvalidOperationException("Choose a client type.");
            return t;
        }

        private static void CheckBirthdate(DateTime? b)
        {
            if (b.HasValue && (b.Value.Date > DateTime.Today || b.Value.Year < 1900))
                throw new InvalidOperationException("That birthdate doesn't look right.");
        }

        // Blank = no birthdate. Returns an error message, or null when the text is fine.
        public static string ParseBirthdate(string text, out DateTime? value)
        {
            value = null;
            text = (text ?? "").Trim();
            if (text.Length == 0) return null;
            DateTime d;
            if (!DateTime.TryParseExact(text, new[] { "yyyy-MM-dd", "M/d/yyyy", "MM/dd/yyyy" },
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d))
                return "Enter the birthdate as YYYY-MM-DD (for example 1958-03-14).";
            if (d.Date > DateTime.Today || d.Year < 1900) return "That birthdate doesn't look right.";
            value = d.Date;
            return null;
        }

        public Client FindByCode(string clientCode)
        {
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(
                @"SELECT client_code, first_name, last_name, status, gender, contact_number, email, date_subscribed, expiration_date, birthdate, client_type
                  FROM clients WHERE client_code = @code", conn))
            {
                cmd.Parameters.AddWithValue("code", clientCode);
                using (var r = cmd.ExecuteReader())
                {
                    if (!r.Read()) return null;
                    return new Client
                    {
                        ClientCode = r.GetString(0),
                        FirstName = r.GetString(1),
                        LastName = r.GetString(2),
                        Status = r.GetString(3),
                        Gender = r.IsDBNull(4) ? null : r.GetString(4),
                        ContactNumber = r.IsDBNull(5) ? null : r.GetString(5),
                        Email = r.IsDBNull(6) ? null : r.GetString(6),
                        DateSubscribed = r.GetDateTime(7),
                        ExpirationDate = r.GetDateTime(8),
                        Birthdate = r.IsDBNull(9) ? (DateTime?)null : r.GetDateTime(9),
                        ClientType = r.IsDBNull(10) ? "regular" : r.GetString(10)
                    };
                }
            }
        }

        // Registers a subscriber. If c.ClientCode is filled in (scanned or typed by hand) it is used as the
        // client code; if it is blank, a code like C0007 is generated automatically.
        public string Register(Client c)
        {
            string wanted = string.IsNullOrWhiteSpace(c.ClientCode) ? null : c.ClientCode.Trim().ToUpperInvariant();
            string type = NormalizeType(c.ClientType);
            CheckBirthdate(c.Birthdate);

            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                if (wanted != null && CodeExists(conn, tx, wanted))
                    throw new InvalidOperationException("Client code " + wanted + " is already registered.");

                long id;
                using (var cmd = new NpgsqlCommand(
                    @"INSERT INTO clients (client_code, first_name, last_name, status, date_subscribed, gender, contact_number, email, expiration_date, birthdate, client_type)
                      VALUES (@code, @fn, @ln, 'active', CURRENT_DATE, @g, @cn, @em, (CURRENT_DATE + (@m * INTERVAL '1 month'))::date, @bd, @ct)
                      RETURNING client_id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("code", wanted ?? ("T" + Guid.NewGuid().ToString("N").Substring(0, 12)));
                    cmd.Parameters.AddWithValue("fn", c.FirstName);
                    cmd.Parameters.AddWithValue("ln", c.LastName);
                    cmd.Parameters.AddWithValue("g", (object)c.Gender ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("cn", (object)c.ContactNumber ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("em", (object)c.Email ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("m", SubscriptionMonths);
                    cmd.Parameters.AddWithValue("bd", c.Birthdate.HasValue ? (object)c.Birthdate.Value.Date : DBNull.Value);
                    cmd.Parameters.AddWithValue("ct", type);
                    id = Convert.ToInt64(cmd.ExecuteScalar());
                }

                string code = wanted;
                if (code == null)
                {
                    long n = id;
                    code = "C" + n.ToString("D4");
                    while (CodeExists(conn, tx, code)) { n++; code = "C" + n.ToString("D4"); }

                    using (var cmd = new NpgsqlCommand("UPDATE clients SET client_code = @code WHERE client_id = @id", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("code", code);
                        cmd.Parameters.AddWithValue("id", id);
                        cmd.ExecuteNonQuery();
                    }
                }
                tx.Commit();
                return code;
            }
        }

        public static readonly string[] Statuses = { "active", "expired", "suspended" };

        // Edits an existing client (the client code itself never changes because loans point to it).
        public void Update(Client c)
        {
            if (string.IsNullOrWhiteSpace(c.FirstName) || string.IsNullOrWhiteSpace(c.LastName))
                throw new InvalidOperationException("First name and last name are required.");
            if (Array.IndexOf(Statuses, c.Status) < 0)
                throw new InvalidOperationException("Choose a status.");
            string type = NormalizeType(c.ClientType);
            CheckBirthdate(c.Birthdate);

            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(
                @"UPDATE clients SET first_name = @fn, last_name = @ln, gender = @g, contact_number = @cn, email = @em,
                         status = @st, expiration_date = @exp, birthdate = @bd, client_type = @ct
                  WHERE client_code = @code", conn))
            {
                cmd.Parameters.AddWithValue("fn", c.FirstName.Trim());
                cmd.Parameters.AddWithValue("ln", c.LastName.Trim());
                cmd.Parameters.AddWithValue("g", (object)c.Gender ?? DBNull.Value);
                cmd.Parameters.AddWithValue("cn", (object)c.ContactNumber ?? DBNull.Value);
                cmd.Parameters.AddWithValue("em", (object)c.Email ?? DBNull.Value);
                cmd.Parameters.AddWithValue("st", c.Status);
                cmd.Parameters.AddWithValue("exp", c.ExpirationDate.Date);
                cmd.Parameters.AddWithValue("bd", c.Birthdate.HasValue ? (object)c.Birthdate.Value.Date : DBNull.Value);
                cmd.Parameters.AddWithValue("ct", type);
                cmd.Parameters.AddWithValue("code", c.ClientCode);
                if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("That client no longer exists.");
            }
        }

        // Extends the subscription by SubscriptionMonths from today (or from the current expiry if it is still in the future).
        // An expired client becomes active again; a suspended client stays suspended.
        public DateTime Renew(string clientCode)
        {
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(
                @"UPDATE clients
                  SET expiration_date = (GREATEST(expiration_date, CURRENT_DATE) + (@m * INTERVAL '1 month'))::date,
                      status = CASE WHEN status = 'expired' THEN 'active' ELSE status END
                  WHERE client_code = @code
                  RETURNING expiration_date", conn))
            {
                cmd.Parameters.AddWithValue("m", SubscriptionMonths);
                cmd.Parameters.AddWithValue("code", clientCode);
                var o = cmd.ExecuteScalar();
                if (o == null) throw new InvalidOperationException("That client no longer exists.");
                return Convert.ToDateTime(o);
            }
        }

        public void Delete(string clientCode)
        {
            using (var conn = Db.Open())
            {
                using (var cmd = new NpgsqlCommand("SELECT 1 FROM loans WHERE client_code = @c AND date_returned IS NULL LIMIT 1", conn))
                {
                    cmd.Parameters.AddWithValue("c", clientCode);
                    if (cmd.ExecuteScalar() != null)
                        throw new InvalidOperationException("This client still has books on loan. Return them first.");
                }
                using (var cmd = new NpgsqlCommand("DELETE FROM clients WHERE client_code = @c", conn))
                {
                    cmd.Parameters.AddWithValue("c", clientCode);
                    try
                    {
                        if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("That client no longer exists.");
                    }
                    catch (PostgresException ex) when (ex.SqlState == "23503")
                    {
                        throw new InvalidOperationException("This client has loan history, so it can't be deleted. Set the status to \"suspended\" instead.");
                    }
                    ClientPhotos.Delete(clientCode);
                }
            }
        }

        private static bool CodeExists(NpgsqlConnection conn, NpgsqlTransaction tx, string code)
        {
            using (var cmd = new NpgsqlCommand("SELECT 1 FROM clients WHERE client_code = @c", conn, tx))
            {
                cmd.Parameters.AddWithValue("c", code);
                return cmd.ExecuteScalar() != null;
            }
        }

        // For the admin clients list
        public DataTable SearchClients(string keyword, string status)
        {
            const string sql = @"
SELECT client_code AS ""Code"", first_name AS ""First name"", last_name AS ""Last name"",
       status AS ""Status"", gender AS ""Gender"", contact_number AS ""Contact"", email AS ""Email"",
       date_subscribed AS ""Subscribed"", expiration_date AS ""Expires"", birthdate AS ""Birthdate"", client_type AS ""Type""
FROM clients
WHERE (@kw::text IS NULL OR first_name ILIKE @kwp::text OR last_name ILIKE @kwp::text
       OR client_code ILIKE @kwp::text OR email ILIKE @kwp::text)
  AND (@status::text IS NULL OR status = @status::text)
ORDER BY last_name, first_name;";

            var kw = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("kw", (object)kw ?? DBNull.Value);
                cmd.Parameters.AddWithValue("kwp", kw == null ? (object)DBNull.Value : "%" + kw + "%");
                cmd.Parameters.AddWithValue("status", string.IsNullOrEmpty(status) ? (object)DBNull.Value : status);

                var dt = new DataTable();
                using (var da = new NpgsqlDataAdapter(cmd)) da.Fill(dt);
                return dt;
            }
        }
    }
}