using Npgsql;

namespace main
{
    public static class Db
    {
        // TODO: move to App.config later
        public static string ConnectionString =
            "Host=localhost;Port=5432;Database=bookrow;Username=postgres;Password=byoku1405";

        public static NpgsqlConnection Open()
        {
            var conn = new NpgsqlConnection(ConnectionString);
            conn.Open();
            return conn;
        }
    }
}