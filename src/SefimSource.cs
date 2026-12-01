using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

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

        static readonly string[] ApplicationNames = { "Sefim", "?efim", "VegaSefim", "Vega?efim", "Vega Sefim", "Vega ?efim" };
        const string ConnectionFile = "connectionstring.txt";

        static bool IsSefimName(string name)
        {
            var normalized = (name ?? "").Trim().Replace(" ", "").Replace('?', 'S').Replace('?', 's');
            return normalized.Equals("Sefim", StringComparison.OrdinalIgnoreCase) ||
                normalized.Equals("VegaSefim", StringComparison.OrdinalIgnoreCase);
        }

        static string RunningDirectory(Process process)
        {
            try { return Path.GetDirectoryName(process.MainModule.FileName); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException || ex is NotSupportedException)
            {
                return null;
            }
        }

        static List<string> RegisteredDirectories(RegistryHive hive, RegistryView view)
        {
            var directories = new List<string>();
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                {
                    using (var paths = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths"))
                    if (paths != null)
                        foreach (var name in ApplicationNames)
                            using (var app = paths.OpenSubKey(name + ".exe"))
                                if (app?.GetValue("") is string exe)
                                    directories.Add(Path.GetDirectoryName(exe.Trim().Trim('"')));
                    using (var installed = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                    if (installed != null)
                        foreach (var name in installed.GetSubKeyNames())
                            using (var app = installed.OpenSubKey(name))
                                if (app?.GetValue("DisplayName") is string label && IsSefimName(label) &&
                                    app.GetValue("InstallLocation") is string directory)
                                    directories.Add(directory);
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException || ex is UnauthorizedAccessException ||
                                       ex is IOException || ex is ArgumentException)
            {
                // Windows records can be absent, inaccessible or malformed.
            }
            return directories;
        }

        static List<string> ShortcutDirectories()
        {
            var directories = new List<string>();
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return directories;

            object shell = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                foreach (var site in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
                {
                    var directory = Environment.GetFolderPath(site);
                    if (!Directory.Exists(directory)) continue;
                    string[] shortcuts;
                    try { shortcuts = Directory.GetFiles(directory, "*.lnk", SearchOption.AllDirectories); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { continue; }
                    foreach (var path in shortcuts.Where(p => IsSefimName(Path.GetFileNameWithoutExtension(p))))
                    {
                        object shortcut = null;
                        try
                        {
                            shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                            var target = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null) as string;
                            if (!string.IsNullOrWhiteSpace(target)) directories.Add(Path.GetDirectoryName(target));
                        }
                        catch (Exception ex) when (ex is COMException || ex is TargetInvocationException || ex is ArgumentException) { }
                        finally { if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.ReleaseComObject(shortcut); }
                    }
                }
            }
            catch (COMException) { }
            finally { if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell); }
            return directories;
        }

        static IEnumerable<string> WindowsDirectories()
        {
            foreach (var name in ApplicationNames)
                foreach (var process in Process.GetProcessesByName(name))
                    using (process)
                        yield return RunningDirectory(process);

            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                    foreach (var directory in RegisteredDirectories(hive, view))
                        yield return directory;

            foreach (var directory in ShortcutDirectories())
                yield return directory;

            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
                yield return Path.Combine(drive.Name, "VEGA", "Sefim");
        }

        public static IEnumerable<Found> DetectSources(IEnumerable<string> directories)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var directory in directories)
            {
                if (string.IsNullOrWhiteSpace(directory)) continue;
                Found source = null;
                try
                {
                    var folder = Environment.ExpandEnvironmentVariables(directory.Trim().Trim('"'));
                    if (!Path.IsPathRooted(folder) || folder.StartsWith(@"\\")) continue;
                    var path = Path.Combine(Path.GetFullPath(folder), ConnectionFile);
                    if (seen.Add(path) && File.Exists(path)) source = FromFile(path);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                           ex is ArgumentException || ex is SourceError)
                {
                    // Continue with the next installation.
                }
                if (source != null) yield return source;
            }
        }

        public static IEnumerable<Found> DetectSources() => DetectSources(WindowsDirectories());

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
