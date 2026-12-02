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
        public const string Database = "SYSCALL";
        static readonly Regex TableCode = new Regex(@"\A[a-z0-9-]{1,20}\z", RegexOptions.CultureInvariant);

        public static SqlConnectionStringBuilder BuildConnection(string connection)
        {
            var builder = new SqlConnectionStringBuilder(connection);
            builder.InitialCatalog = Database;
            builder.ConnectTimeout = Math.Min(8, builder.ConnectTimeout > 0 ? builder.ConnectTimeout : 8);
            return builder;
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
            IReadOnlyDictionary<string, int> current, IReadOnlyDictionary<string, int> active,
            IReadOnlyDictionary<string, int> owned, out Dictionary<string, int> nextOwned)
        {
            var changes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            nextOwned = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in current)
            {
                active.TryGetValue(row.Key, out var status);
                var runnerWroteStatus = owned.TryGetValue(row.Key, out var written) && written == row.Value;
                if (!runnerWroteStatus && (row.Value > 0 || status == 0)) continue;
                if (row.Value != status) changes.Add(row.Key, status);
                if (status != 0) nextOwned.Add(row.Key, status);
            }
            foreach (var call in active)
            {
                if (current.ContainsKey(call.Key)) continue;
                changes.Add(call.Key, call.Value);
                nextOwned.Add(call.Key, call.Value);
            }
            return changes;
        }

        public static int Apply(SqlConnectionStringBuilder connection, IReadOnlyDictionary<string, int> active,
            IReadOnlyDictionary<string, int> owned, out Dictionary<string, int> nextOwned)
        {
            using (var sql = new SqlConnection(connection.ConnectionString))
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

                    var changes = Changes(current, active, owned, out nextOwned);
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
