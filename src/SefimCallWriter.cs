using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Text.RegularExpressions;

namespace Cirak
{
    public static class SefimCallWriter
    {
        public const string Database = "QR_SYSCALL";
        public static string ConnectionPath => Path.Combine(Store.Dir, "syscall-connectionstring.txt");
        static readonly Regex TableCode = new Regex(@"\A[a-z0-9-]{1,20}\z", RegexOptions.CultureInvariant);

        public static string ValidateConnection(string connection)
        {
            var builder = new SqlConnectionStringBuilder(connection);
            if (!string.Equals(builder.InitialCatalog, Database, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The call connection must use QR_SYSCALL.");
            builder.ConnectTimeout = Math.Min(8, builder.ConnectTimeout > 0 ? builder.ConnectTimeout : 8);
            return builder.ConnectionString;
        }

        public static Dictionary<string, int> ParseCalls(Dictionary<string, object> payload)
        {
            if (!(J.Get(payload, "enabled") is bool enabled) || !(J.Get(payload, "calls") is IList rows))
                throw new InvalidDataException("Invalid call snapshot.");
            var calls = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in rows)
            {
                var row = J.D(raw);
                var table = J.Str(J.Get(row, "table"));
                var status = J.Int(J.Get(row, "status"));
                if (!enabled || !TableCode.IsMatch(table) || (status != 1 && status != 2) || calls.ContainsKey(table))
                    throw new InvalidDataException("Invalid call snapshot row.");
                calls.Add(table, status);
            }
            return calls;
        }

        public static Dictionary<string, int> Changes(
            IReadOnlyDictionary<string, int> current, IReadOnlyDictionary<string, int> active)
        {
            var changes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in current)
            {
                active.TryGetValue(row.Key, out var status);
                if (row.Value != status) changes.Add(row.Key, status);
            }
            foreach (var call in active)
                if (!current.ContainsKey(call.Key)) changes.Add(call.Key, call.Value);
            return changes;
        }

        public static int Apply(string connection, IReadOnlyDictionary<string, int> active)
        {
            using (var sql = new SqlConnection(ValidateConnection(connection)))
            {
                sql.Open();
                using (var transaction = sql.BeginTransaction(IsolationLevel.Serializable))
                {
                    var current = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    using (var select = new SqlCommand("SELECT MASANO, STATUS FROM dbo.TBLSYSCALONLINE WITH (UPDLOCK, HOLDLOCK)", sql, transaction))
                    using (var reader = select.ExecuteReader())
                        while (reader.Read())
                        {
                            if (reader.IsDBNull(0)) continue;
                            var code = reader.GetString(0);
                            current.Add(code, reader.IsDBNull(1) ? -1 : reader.GetInt32(1));
                        }

                    var changes = Changes(current, active);
                    using (var write = new SqlCommand(@"UPDATE dbo.TBLSYSCALONLINE SET STATUS = @status WHERE MASANO = @table;
IF @@ROWCOUNT = 0 INSERT INTO dbo.TBLSYSCALONLINE (MASANO, STATUS) VALUES (@table, @status);", sql, transaction))
                    {
                        var tableParam = write.Parameters.Add("@table", SqlDbType.NVarChar, 20);
                        var statusParam = write.Parameters.Add("@status", SqlDbType.Int);
                        foreach (var change in changes)
                        {
                            tableParam.Value = change.Key;
                            statusParam.Value = change.Value;
                            write.ExecuteNonQuery();
                        }
                    }

                    transaction.Commit();
                    return changes.Count;
                }
            }
        }
    }
}
