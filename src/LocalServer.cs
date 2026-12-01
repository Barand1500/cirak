using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Cirak
{
    /// <summary>
    /// Runner'ın penceresi: yalnızca 127.0.0.1'de çalışan küçük bir web sunucusu (arayüz exe'nin içinde gömülü).
    /// Güvenlik: Host başlığı 127.0.0.1/localhost olmalı (DNS rebinding'e karşı), başka sitelerden gelen
    /// istekler Origin ile reddedilir, işlem yapan uçlar özel "X-Cirak" başlığı ister (tarayıcı başka siteye bunu göndertemez).
    /// </summary>
    public sealed class LocalServer : IDisposable
    {
        public const int FirstPort = 47810;
        readonly Engine _engine;
        TcpListener _listener;
        public int Port { get; private set; }
        public Action OnQuit;
        public Action OnUninstall;

        public LocalServer(Engine engine) { _engine = engine; }

        public void Start(int preferred)
        {
            var ports = new List<int>();
            if (preferred >= FirstPort && preferred < FirstPort + 40) ports.Add(preferred);
            for (var p = FirstPort; p < FirstPort + 40; p++) if (!ports.Contains(p)) ports.Add(p);
            foreach (var p in ports)
            {
                try
                {
                    var l = new TcpListener(IPAddress.Loopback, p);
                    l.Start();
                    _listener = l;
                    Port = p;
                    break;
                }
                catch (SocketException)
                {
                    /* port dolu */
                }
            }
            if (_listener == null) throw new InvalidOperationException("Runner penceresi için boş port bulunamadı.");
            new Thread(Accept) { IsBackground = true, Name = "cirak-http" }.Start();
        }

        public void Dispose()
        {
            try { _listener?.Stop(); } catch { }
        }

        void Accept()
        {
            while (true)
            {
                TcpClient c;
                try
                {
                    c = _listener.AcceptTcpClient();
                }
                catch
                {
                    return; // kapatıldı
                }
                ThreadPool.QueueUserWorkItem(_ => Handle(c));
            }
        }

        sealed class Req
        {
            public string Method = "";
            public string Path = "";
            public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public string Body = "";
        }

        static Req Read(NetworkStream s)
        {
            var buf = new List<byte>(4096);
            var one = new byte[1];
            while (buf.Count < 16384)
            {
                if (s.Read(one, 0, 1) <= 0) return null;
                buf.Add(one[0]);
                var n = buf.Count;
                if (n >= 4 && buf[n - 4] == 13 && buf[n - 3] == 10 && buf[n - 2] == 13 && buf[n - 1] == 10) break;
            }
            var head = Encoding.ASCII.GetString(buf.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
            var first = head[0].Split(' ');
            if (first.Length < 2) return null;
            var req = new Req { Method = first[0].ToUpperInvariant(), Path = first[1].Split('?')[0] };
            foreach (var line in head.Skip(1))
            {
                var i = line.IndexOf(':');
                if (i > 0) req.Headers[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
            }
            if (req.Headers.TryGetValue("Content-Length", out var cl) && int.TryParse(cl, out var len) && len > 0)
            {
                if (len > 2 * 1024 * 1024) return null;
                var body = new byte[len];
                var got = 0;
                while (got < len)
                {
                    var r = s.Read(body, got, len - got);
                    if (r <= 0) break;
                    got += r;
                }
                req.Body = Encoding.UTF8.GetString(body, 0, got);
            }
            return req;
        }

        static void Write(NetworkStream s, int status, string type, byte[] body, bool noStore = true)
        {
            var reason = status == 200 ? "OK" : status == 404 ? "Not Found" : status == 403 ? "Forbidden" : status == 400 ? "Bad Request" : "Error";
            var head = $"HTTP/1.1 {status} {reason}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n" +
                       "X-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\n" +
                       "Content-Security-Policy: default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'\r\n" +
                       (noStore ? "Cache-Control: no-store\r\n" : "") + "\r\n";
            var h = Encoding.ASCII.GetBytes(head);
            s.Write(h, 0, h.Length);
            s.Write(body, 0, body.Length);
        }

        static void Json(NetworkStream s, object value, int status = 200) => Write(s, status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(J.Ser(value)));
        static void Fail(NetworkStream s, string message, int status = 400) => Json(s, new Dictionary<string, object> { ["message"] = message }, status);

        bool Trusted(Req r, bool mutating)
        {
            var hostOk = r.Headers.TryGetValue("Host", out var host) && (host == $"127.0.0.1:{Port}" || host == $"localhost:{Port}");
            if (!hostOk) return false;
            if (r.Headers.TryGetValue("Origin", out var origin) && origin != $"http://127.0.0.1:{Port}" && origin != $"http://localhost:{Port}") return false;
            if (mutating && (!r.Headers.TryGetValue("X-Cirak", out var x) || x != "1")) return false;
            return true;
        }

        void Handle(TcpClient client)
        {
            using (client)
            using (var s = client.GetStream())
            {
                try
                {
                    s.ReadTimeout = 10000;
                    var r = Read(s);
                    if (r == null) return;
                    var api = r.Path.StartsWith("/api/", StringComparison.Ordinal);
                    if (!Trusted(r, api && r.Method != "GET"))
                    {
                        Write(s, 403, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Bu sayfa yalnızca Runner penceresinden açılabilir."));
                        return;
                    }
                    if (api) Api(r, s).GetAwaiter().GetResult();
                    else Static(r, s);
                }
                catch (Exception e)
                {
                    try { Fail(s, e.Message, 500); } catch { }
                }
            }
        }

        static readonly Dictionary<string, string> Types = new Dictionary<string, string>
        {
            [".html"] = "text/html; charset=utf-8",
            [".css"] = "text/css; charset=utf-8",
            [".js"] = "text/javascript; charset=utf-8",
            [".svg"] = "image/svg+xml",
            [".png"] = "image/png",
            [".ico"] = "image/x-icon",
        };

        static void Static(Req r, NetworkStream s)
        {
            var name = r.Path == "/" ? "index.html" : r.Path.TrimStart('/');
            if (name.Contains("..") || name.Contains("/")) { Write(s, 404, "text/plain", new byte[0]); return; }
            using (var res = Assembly.GetExecutingAssembly().GetManifestResourceStream("ui/" + name))
            {
                if (res == null) { Write(s, 404, "text/plain", new byte[0]); return; }
                var ms = new MemoryStream();
                res.CopyTo(ms);
                Types.TryGetValue(Path.GetExtension(name), out var type);
                Write(s, 200, type ?? "application/octet-stream", ms.ToArray());
            }
        }

        static string Iso(DateTime? t) => t?.ToUniversalTime().ToString("o");

        public Dictionary<string, object> State()
        {
            var st = _engine.Store;
            return new Dictionary<string, object>
            {
                ["version"] = App.Version,
                ["step"] = !st.HasSource ? "source" : !st.HasToken ? "pair" : "ready",
                ["source"] = st.HasSource ? new Dictionary<string, object> { ["label"] = st.SourceLabel, ["db"] = SefimSource.Describe(st.Conn), ["auto"] = st.SourcePath.Length > 0 } : null,
                ["server"] = st.ServerUrl,
                ["restaurant"] = st.Restaurant,
                ["device"] = Environment.MachineName,
                ["busy"] = _engine.Busy,
                ["lastPushAt"] = Iso(_engine.LastPushAt),
                ["lastChangeAt"] = Iso(_engine.LastChangeAt),
                ["nextAt"] = _engine.NextAt == DateTime.MinValue ? null : Iso(_engine.NextAt),
                ["problem"] = _engine.Problem,
                ["summary"] = _engine.LastSummary,
                ["products"] = _engine.Products,
                ["groups"] = _engine.GroupCount,
                ["filtered"] = st.Groups != null,
                ["autostart"] = Installer.AutostartOn(),
                ["installed"] = Installer.IsInstalledCopy,
                ["now"] = Iso(DateTime.UtcNow),
                ["log"] = _engine.RecentLog(40).Select(e => (object)new Dictionary<string, object> { ["at"] = Iso(e.At), ["kind"] = e.Kind, ["text"] = e.Text }).ToList(),
            };
        }

        async Task Api(Req r, NetworkStream s)
        {
            var body = J.Obj(r.Body);
            try
            {
                switch (r.Method + " " + r.Path)
                {
                    case "GET /api/state":
                        Json(s, State());
                        return;
                    case "POST /api/source/auto":
                    {
                        System.Data.SqlClient.SqlException connectionError = null;
                        foreach (var source in SefimSource.DetectSources())
                        {
                            Dictionary<string, object> used;
                            try { used = _engine.UseSource(source); }
                            catch (System.Data.SqlClient.SqlException ex)
                            {
                                if (connectionError == null) connectionError = ex;
                                continue;
                            }
                            used["found"] = true;
                            Json(s, used);
                            return;
                        }
                        if (connectionError != null) throw connectionError;
                        Json(s, new Dictionary<string, object> { ["found"] = false, ["message"] = "Şefim bu bilgisayarda bulunamadı. connectionstring.txt dosyasını pencereye sürükleyin." });
                        return;
                    }
                    case "POST /api/source/text":
                    {
                        var f = SefimSource.Parse(J.Str(J.Get(body, "text")));
                        Json(s, _engine.UseSource(f));
                        return;
                    }
                    case "POST /api/source/forget":
                        _engine.ForgetSource();
                        Json(s, State());
                        return;
                    case "POST /api/pair":
                    {
                        var name = await _engine.PairAsync(J.Str(J.Get(body, "server")), J.Str(J.Get(body, "code"))).ConfigureAwait(false);
                        Json(s, new Dictionary<string, object> { ["restaurant"] = name });
                        return;
                    }
                    case "POST /api/sync":
                        await _engine.SyncNowAsync().ConfigureAwait(false);
                        Json(s, State());
                        return;
                    case "POST /api/unlink":
                        _engine.Unlink();
                        Json(s, State());
                        return;
                    case "POST /api/autostart":
                        Installer.SetAutostart(J.Bool(J.Get(body, "on")));
                        _engine.Store.Autostart = J.Bool(J.Get(body, "on"));
                        _engine.Store.Save();
                        Json(s, State());
                        return;
                    case "GET /api/diagnose":
                        Json(s, _engine.Diagnose());
                        return;
                    case "POST /api/quit":
                        Json(s, new Dictionary<string, object> { ["ok"] = true });
                        OnQuit?.Invoke();
                        return;
                    case "POST /api/uninstall":
                        Json(s, new Dictionary<string, object> { ["ok"] = true });
                        OnUninstall?.Invoke();
                        return;
                }
                Fail(s, "Bilinmeyen istek", 404);
            }
            catch (MenuApi.ApiError e)
            {
                Fail(s, e.Message);
            }
            catch (Exception e)
            {
                Fail(s, SefimSource.Friendly(e));
            }
        }
    }
}
