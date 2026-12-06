using System;
using System.Data;
using System.Security.Cryptography;
using Npgsql;

namespace main
{
    public class Account
    {
        public int Id { get; set; }
        public string Username { get; set; }
        public string Role { get; set; }
        public bool IsAdmin { get { return Role == "admin"; } }
    }



    public static class AuthService
    {
        private const int Iterations = 100000;

        // Returns the account when credentials are correct, otherwise null.
        public static Account Authenticate(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password)) return null;
            string user = username.Trim();

            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand("SELECT account_id, password_hash, role FROM accounts WHERE username = @u", conn))
            {
                cmd.Parameters.AddWithValue("u", user);
                using (var r = cmd.ExecuteReader())
                {
                    if (!r.Read()) return null;
                    string stored = r.GetString(1);
                    if (!Verify(password, stored)) return null;
                    return new Account { Id = r.GetInt32(0), Username = user, Role = r.GetString(2) };
                }
            }
        }

        // Use this when you build "Manage accounts" later: store the result in accounts.password_hash
        public static string HashPassword(string password)
        {
            var salt = new byte[16];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(salt);
            byte[] hash = Derive(password, salt, Iterations);
            return "pbkdf2$" + Iterations + "$" + Convert.ToBase64String(salt) + "$" + Convert.ToBase64String(hash);
        }

        public static bool Verify(string password, string stored)
        {
            try
            {
                var p = stored.Split('$');
                if (p.Length != 4 || p[0] != "pbkdf2") return false;
                int iters = int.Parse(p[1]);
                byte[] salt = Convert.FromBase64String(p[2]);
                byte[] expected = Convert.FromBase64String(p[3]);
                byte[] actual = Derive(password, salt, iters);

                int diff = expected.Length ^ actual.Length;
                for (int i = 0; i < expected.Length && i < actual.Length; i++) diff |= expected[i] ^ actual[i];
                return diff == 0;
            }
            catch { return false; }
        }

        private static byte[] Derive(string password, byte[] salt, int iterations)
        {
            using (var kdf = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256))
                return kdf.GetBytes(32);
        }

        public const int MinPasswordLength = 6;

        private static void ValidateAccountFields(string username, string role)
        {
            if (string.IsNullOrWhiteSpace(username) || !System.Text.RegularExpressions.Regex.IsMatch(username, "^[A-Za-z0-9._-]{3,30}$"))
                throw new InvalidOperationException("Username must be 3 to 30 letters, numbers, . - or _.");
            if (role != "admin" && role != "librarian")
                throw new InvalidOperationException("Choose a role (admin or librarian).");
        }

        private static long OtherAdminCount(NpgsqlConnection conn, NpgsqlTransaction tx, int exceptId)
        {
            using (var cmd = new NpgsqlCommand("SELECT COUNT(*) FROM accounts WHERE role = 'admin' AND account_id <> @id", conn, tx))
            {
                cmd.Parameters.AddWithValue("id", exceptId);
                return Convert.ToInt64(cmd.ExecuteScalar());
            }
        }

        private static string RoleOf(NpgsqlConnection conn, NpgsqlTransaction tx, int id)
        {
            using (var cmd = new NpgsqlCommand("SELECT role FROM accounts WHERE account_id = @id FOR UPDATE", conn, tx))
            {
                cmd.Parameters.AddWithValue("id", id);
                var o = cmd.ExecuteScalar();
                if (o == null) throw new InvalidOperationException("That account no longer exists.");
                return o.ToString();
            }
        }

        // ---- Admin CRUD ----
        public static void CreateAccount(string username, string password, string role)
        {
            username = (username ?? "").Trim();
            ValidateAccountFields(username, role);
            if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
                throw new InvalidOperationException("Password must be at least " + MinPasswordLength + " characters.");

            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand("INSERT INTO accounts (username, password_hash, role) VALUES (@u, @p, @r)", conn))
            {
                cmd.Parameters.AddWithValue("u", username);
                cmd.Parameters.AddWithValue("p", HashPassword(password));
                cmd.Parameters.AddWithValue("r", role);
                try { cmd.ExecuteNonQuery(); }
                catch (PostgresException ex) when (ex.SqlState == "23505")
                {
                    throw new InvalidOperationException("Username \"" + username + "\" is already taken.");
                }
            }
        }

        // newPassword = null or empty keeps the current password.
        public static void UpdateAccount(int id, string username, string role, string newPassword)
        {
            username = (username ?? "").Trim();
            ValidateAccountFields(username, role);
            bool changePassword = !string.IsNullOrEmpty(newPassword);
            if (changePassword && newPassword.Length < MinPasswordLength)
                throw new InvalidOperationException("Password must be at least " + MinPasswordLength + " characters.");

            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                string current = RoleOf(conn, tx, id);
                if (current == "admin" && role != "admin" && OtherAdminCount(conn, tx, id) == 0)
                    throw new InvalidOperationException("There must be at least one admin. Make another account an admin first.");

                string sql = "UPDATE accounts SET username = @u, role = @r" + (changePassword ? ", password_hash = @p" : "") + " WHERE account_id = @id";
                using (var cmd = new NpgsqlCommand(sql, conn, tx))
                {
                    cmd.Parameters.AddWithValue("u", username);
                    cmd.Parameters.AddWithValue("r", role);
                    if (changePassword) cmd.Parameters.AddWithValue("p", HashPassword(newPassword));
                    cmd.Parameters.AddWithValue("id", id);
                    try { cmd.ExecuteNonQuery(); }
                    catch (PostgresException ex) when (ex.SqlState == "23505")
                    {
                        throw new InvalidOperationException("Username \"" + username + "\" is already taken.");
                    }
                }
                tx.Commit();
            }
        }

        public static void DeleteAccount(int id, int currentAccountId)
        {
            if (id == currentAccountId)
                throw new InvalidOperationException("You can't delete the account you are signed in with.");

            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                string role = RoleOf(conn, tx, id);
                if (role == "admin" && OtherAdminCount(conn, tx, id) == 0)
                    throw new InvalidOperationException("You can't delete the last admin account.");

                using (var cmd = new NpgsqlCommand("DELETE FROM accounts WHERE account_id = @id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("id", id);
                    try { cmd.ExecuteNonQuery(); }
                    catch (PostgresException ex) when (ex.SqlState == "23503")
                    {
                        throw new InvalidOperationException("This account has recorded loans or payments, so it can't be deleted without losing circulation history.");
                    }
                }
                tx.Commit();
            }
        }

        // For the admin accounts list — never returns the password hash
        public static DataTable SearchAccounts(string keyword, string role)
        {
            const string sql = @"
SELECT account_id AS ""ID"", username AS ""Username"", role AS ""Role""
FROM accounts
WHERE (@kw::text IS NULL OR username ILIKE @kwp::text)
  AND (@role::text IS NULL OR role = @role::text)
ORDER BY username;";

            var kw = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("kw", (object)kw ?? DBNull.Value);
                cmd.Parameters.AddWithValue("kwp", kw == null ? (object)DBNull.Value : "%" + kw + "%");
                cmd.Parameters.AddWithValue("role", string.IsNullOrEmpty(role) ? (object)DBNull.Value : role);

                var dt = new DataTable();
                using (var da = new NpgsqlDataAdapter(cmd)) da.Fill(dt);
                return dt;
            }
        }
    }
}