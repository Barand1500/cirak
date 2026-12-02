using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Cirak
{
    /// <summary>
    /// Ayarlar: %LOCALAPPDATA%\Runner\ayarlar.json.
    /// Şefim bağlantı metni (içinde SQL şifresi var) ve menü anahtarı Windows DPAPI ile yalnızca bu Windows kullanıcısının
    /// açabileceği şekilde şifrelenir; dosyayı başka bilgisayara kopyalamak işe yaramaz.
    /// </summary>
    public sealed class Store
    {
        /// <summary>Testler CIRAK_DIR ile ayrı klasör kullanır; gerçek kurulum her zaman %LOCALAPPDATA%\Runner.</summary>
        static readonly string OverrideDir = Environment.GetEnvironmentVariable("CIRAK_DIR");
        static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static readonly string Dir = string.IsNullOrEmpty(OverrideDir) ? Path.Combine(LocalAppData, "Runner") : OverrideDir;
        internal static readonly string LegacyDir = string.IsNullOrEmpty(OverrideDir) ? Path.Combine(LocalAppData, "Cirak") : null;
        static string FilePath => Path.Combine(Dir, "ayarlar.json");
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Cirak.v1.Sefim");
        static readonly object Gate = new object();

        public const string DefaultServer = "https://menu.guzelteknoloji.com";

        public string ServerUrl = DefaultServer;
        public string Restaurant = "";
        /// <summary>Şefim bağlantısının nereden geldiği: dosya yolu ya da "sürüklenen dosya"</summary>
        public string SourceLabel = "";
        /// <summary>Otomatik bulunduysa her seferinde bu dosya yeniden okunur (Şefim şifresi değişirse kendiliğinden uyar)</summary>
        public string SourcePath = "";
        public string ConnProtected = "";
        public string TokenProtected = "";
        public bool Autostart = true;
        public int Port = 0;
        /// <summary>Sunucunun istediği gruplar (null = varsayılan kural: sistem grupları hariç)</summary>
        public List<string> Groups;
        public int SettingsVer;
        public string ServerHash = "";
        public string LocalHash = "";
        public string CallServer = "";
        public Dictionary<string, int> WrittenCalls = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public string Conn
        {
            get => Unprotect(ConnProtected);
            set => ConnProtected = Protect(value);
        }

        public string Token
        {
            get => Unprotect(TokenProtected);
            set => TokenProtected = Protect(value);
        }

        public bool HasSource => !string.IsNullOrEmpty(ConnProtected);
        public bool HasToken => !string.IsNullOrEmpty(TokenProtected);

        static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(data);
        }

        static string Unprotect(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return "";
            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(b64), Entropy, DataProtectionScope.CurrentUser));
            }
            catch
            {
                return ""; // başka kullanıcı/bilgisayar: yeniden kurulum gerekir
            }
        }

        public static Store Load()
        {
            lock (Gate)
            {
                var s = new Store();
                try
                {
                    var path = FilePath;
                    if (!File.Exists(path) && LegacyDir != null && File.Exists(Path.Combine(LegacyDir, "Cirak.exe"))) path = Path.Combine(LegacyDir, "ayarlar.json");
                    if (!File.Exists(path)) return s;
                    var d = J.Obj(File.ReadAllText(path, Encoding.UTF8));
                    s.ServerUrl = J.Str(J.Get(d, "server")) is var srv && srv.Length > 0 ? srv : DefaultServer;
                    s.Restaurant = J.Str(J.Get(d, "restaurant"));
                    s.SourceLabel = J.Str(J.Get(d, "sourceLabel"));
                    s.SourcePath = J.Str(J.Get(d, "sourcePath"));
                    s.ConnProtected = J.Str(J.Get(d, "conn"));
                    s.TokenProtected = J.Str(J.Get(d, "token"));
                    s.Autostart = !d.ContainsKey("autostart") || J.Bool(J.Get(d, "autostart"));
                    s.Port = J.Int(J.Get(d, "port"));
                    var g = J.Get(d, "groups");
                    s.Groups = g == null ? null : J.List(g).Select(J.Str).Where(x => x.Length > 0).ToList();
                    s.SettingsVer = J.Int(J.Get(d, "settingsVer"));
                    s.ServerHash = J.Str(J.Get(d, "serverHash"));
                    s.LocalHash = J.Str(J.Get(d, "localHash"));
                    s.CallServer = J.Str(J.Get(d, "callServer"));
                    foreach (var call in J.D(J.Get(d, "writtenCalls")))
                    {
                        var status = J.Int(call.Value);
                        if (status == 1 || status == 2) s.WrittenCalls[call.Key] = status;
                    }
                }
                catch
                {
                    /* bozuk dosya: varsayılanlarla devam */
                }
                return s;
            }
        }

        public void Save()
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var json = J.Ser(new Dictionary<string, object>
                {
                    ["server"] = ServerUrl,
                    ["restaurant"] = Restaurant,
                    ["sourceLabel"] = SourceLabel,
                    ["sourcePath"] = SourcePath,
                    ["conn"] = ConnProtected,
                    ["token"] = TokenProtected,
                    ["autostart"] = Autostart,
                    ["port"] = Port,
                    ["groups"] = Groups,
                    ["settingsVer"] = SettingsVer,
                    ["serverHash"] = ServerHash,
                    ["localHash"] = LocalHash,
                    ["callServer"] = CallServer,
                    ["writtenCalls"] = WrittenCalls,
                });
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
        }
    }
}
