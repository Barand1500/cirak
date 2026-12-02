using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Win32;

namespace Cirak
{
    public static class SefimCallWriter
    {
        const string TableSetting = "Feature.CallWaiterTable";
        const string ConnectionSetting = "Feature.CallWaiterTableConnection";
        static readonly Regex Identifier = new Regex(@"\A[\p{L}0-9_-]{1,128}\z", RegexOptions.CultureInvariant);
        static readonly Regex TableCode = new Regex(@"\A[^\x00-\x1f\x7f]{1,20}\z", RegexOptions.CultureInvariant);

        public static SqlConnectionStringBuilder ReadTarget(string sourcePath, out string table)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Vega\VR\Setting"))
            {
                var name = key?.GetValue(TableSetting) as string;
                var connection = key?.GetValue(ConnectionSetting) as string;
                if (!string.IsNullOrEmpty(sourcePath))
                {
                    var config = Path.Combine(Path.GetDirectoryName(sourcePath), "Sef.exe.config");
                    if (File.Exists(config))
                    {
                        var xml = new XmlDocument { XmlResolver = null };
                        using (var reader = XmlReader.Create(config, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
                            xml.Load(reader);
                        name = xml.SelectSingleNode($"/configuration/appSettings/add[@key='{TableSetting}']/@value")?.Value ?? name;
                        connection = xml.SelectSingleNode($"/configuration/appSettings/add[@key='{ConnectionSetting}']/@value")?.Value ?? connection;
                    }
                }
                return BuildConnection(connection, name, out table);
            }
        }

        public static SqlConnectionStringBuilder BuildConnection(string connection, string name, out string table)
        {
            if (string.IsNullOrWhiteSpace(connection) || string.IsNullOrWhiteSpace(name))
                throw new InvalidDataException("Şefim masa çağrı ayarları eksik. Feature.CallWaiterTable ve Feature.CallWaiterTableConnection değerlerini kontrol edin.");
            var parts = name.Trim().Split('.');
            if (parts.Length != 3 || Array.Exists(parts, part => !Identifier.IsMatch(part)))
                throw new InvalidDataException("Şefim masa çağrı tablosu veritabanı.şema.tablo biçiminde olmalı.");
            var builder = new SqlConnectionStringBuilder(connection.Trim());
            if (string.IsNullOrWhiteSpace(builder.DataSource))
                throw new InvalidDataException("Şefim masa çağrı bağlantısında SQL sunucusu eksik.");
            table = string.Join(".", Array.ConvertAll(parts, part => "[" + part + "]"));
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
                var targetName = status == 0 ? row.Key : ActiveName(active, row.Key);
                if (row.Value != status || !string.Equals(row.Key, targetName, StringComparison.Ordinal))
                    changes.Add(row.Key, status);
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

        static string ActiveName(IReadOnlyDictionary<string, int> active, string name) =>
            active.Keys.FirstOrDefault(key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) ?? name;

        public static int Apply(SqlConnectionStringBuilder connection, string table, IReadOnlyDictionary<string, int> active,
            IReadOnlyDictionary<string, int> owned, out Dictionary<string, int> nextOwned)
        {
            using (var sql = new SqlConnection(connection.ConnectionString))
            {
                sql.Open();
                using (var transaction = sql.BeginTransaction(IsolationLevel.Serializable))
                {
                    var current = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    using (var select = new SqlCommand($"SELECT MASANO, STATUS FROM {table} WITH (UPDLOCK, HOLDLOCK)", sql, transaction))
                    using (var reader = select.ExecuteReader())
                        while (reader.Read())
                        {
                            if (reader.IsDBNull(0)) continue;
                            var code = reader.GetString(0);
                            current.Add(code, reader.IsDBNull(1) ? -1 : reader.GetInt32(1));
                        }

                    var changes = Changes(current, active, owned, out nextOwned);
                    using (var write = new SqlCommand($@"UPDATE {table} SET MASANO = @target, STATUS = @status WHERE MASANO = @table;
IF @@ROWCOUNT = 0 INSERT INTO {table} (MASANO, STATUS) VALUES (@target, @status);", sql, transaction))
                    {
                        var tableParam = write.Parameters.Add("@table", SqlDbType.NVarChar, 20);
                        var targetParam = write.Parameters.Add("@target", SqlDbType.NVarChar, 20);
                        var statusParam = write.Parameters.Add("@status", SqlDbType.Int);
                        foreach (var change in changes)
                        {
                            tableParam.Value = change.Key;
                            targetParam.Value = change.Value == 0 ? change.Key : ActiveName(active, change.Key);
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
