using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Text;

namespace Cirak
{
    /// <summary>Şefim'in bağlantı bilgisini bulur, okur ve dener. Şifre hiçbir zaman ekrana/günlüğe yazılmaz.</summary>
    public static class SefimSource
    {
        public sealed class Found
        {
            public string Path = "";
            public string Conn = "";
            public string Server = "";
            public string Database = "";
            public string User = "";
        }

        public sealed class SourceError : Exception
        {
            public SourceError(string message) : base(message) { }
        }

        /// <summary>Şefim her bilgisayarda aynı yere kurulur: X:\VEGA\Sefim\connectionstring.txt</summary>
        public static IEnumerable<string> Candidates()
        {
            foreach (var drive in new[] { "C", "D", "E", "F" })
                yield return $@"{drive}:\VEGA\Sefim\connectionstring.txt";
        }

        public static Found AutoDetect()
        {
            foreach (var path in Candidates())
            {
                try
                {
                    if (File.Exists(path)) return FromFile(path);
                }
                catch
                {
                    /* sonraki aday */
                }
            }
            return null;
        }

        public static Found FromFile(string path)
        {
            var f = Parse(ReadText(File.ReadAllBytes(path)));
            f.Path = path;
            return f;
        }

        /// <summary>Not Defteri dosyayı UTF-8, UTF-16 ya da ANSI kaydedebilir.</summary>
        public static string ReadText(byte[] bytes)
        {
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch
            {
                return Encoding.GetEncoding(1254).GetString(bytes);
            }
        }

        /// <summary>connectionstring.txt içeriğini çözer (tek satır; fazlası ve yorumlar yok sayılır).</summary>
        public static Found Parse(string text)
        {
            var line = (text ?? "")
                .Replace("\0", "")
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim().Trim('"'))
                .FirstOrDefault(l => l.IndexOf("Data Source", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("Server=", StringComparison.OrdinalIgnoreCase) >= 0);
            if (string.IsNullOrEmpty(line)) throw new SourceError("Bu dosyada Şefim bağlantı bilgisi yok. C:\\VEGA\\Sefim\\connectionstring.txt dosyasını bırakın.");
            SqlConnectionStringBuilder b;
            try
            {
                b = new SqlConnectionStringBuilder(line);
            }
            catch
            {
                throw new SourceError("Bağlantı bilgisi okunamadı. Dosyanın içeriği bozulmuş olabilir.");
            }
            if (string.IsNullOrWhiteSpace(b.DataSource) || string.IsNullOrWhiteSpace(b.InitialCatalog))
                throw new SourceError("Bağlantı bilgisinde sunucu ya da veritabanı adı eksik.");
            b.ApplicationName = "Cirak";
            b.ConnectTimeout = 8;
            b.Pooling = true;
            return new Found { Conn = b.ConnectionString, Server = b.DataSource, Database = b.InitialCatalog, User = b.IntegratedSecurity ? "Windows hesabı" : b.UserID };
        }

        /// <summary>Kısa açıklama (şifresiz): "(local) · sefim"</summary>
        public static string Describe(string conn)
        {
            try
            {
                var b = new SqlConnectionStringBuilder(conn);
                return $"{b.DataSource} · {b.InitialCatalog}";
            }
            catch
            {
                return "";
            }
        }

        /// <summary>SQL hatalarını restoran sahibinin anlayacağı dile çevirir.</summary>
        public static string Friendly(Exception e)
        {
            if (e is SourceError) return e.Message;
            if (e is SqlException s)
            {
                switch (s.Number)
                {
                    case 18456: return "Şefim veritabanı şifreyi kabul etmedi. Şefim'in şifresi değiştiyse connectionstring.txt dosyasını yeniden bırakın.";
                    case 4060: return "Şefim veritabanı bulunamadı. Doğru bilgisayarda mısınız?";
                    case 208: return "Bu bir Şefim veritabanına benzemiyor (ürün tablosu yok).";
                    case -2: return "Şefim veritabanı zamanında yanıt vermedi. Bilgisayar çok yoğun olabilir; tekrar denenecek.";
                    case 2:
                    case 40:
                    case 53:
                    case -1:
                    case 26:
                    case 258:
                    case 10060:
                    case 10061:
                    case 11001:
                        return "Şefim'in veritabanı hizmetine (SQL Server) ulaşılamadı. Şefim açılıyor mu? Bilgisayar yeni açıldıysa bir dakika bekleyin.";
                }
                return "Şefim veritabanı hatası: " + s.Message;
            }
            return e.Message;
        }
    }
}
