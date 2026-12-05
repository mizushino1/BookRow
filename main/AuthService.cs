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
