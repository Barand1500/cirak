using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Cirak
{
    /// <summary>
    /// Çırak'ın kalbi: belirli aralıkla Şefim'i okur; içerik değiştiyse tam görüntüyü, değişmediyse kısa "buradayım" sinyalini gönderir.
    /// Okuma işlevi dışarıdan verilebilir (testlerde SQL Server olmadan çalışmak için).
    /// </summary>
    public sealed class Engine : IDisposable
    {
        public sealed class LogEntry
        {
            public DateTime At;
            public string Kind; // ok | info | warn | err
            public string Text;
        }

        public readonly Store Store;
        readonly Func<string, List<string>, Raw> _read;
        readonly object _gate = new object();
        readonly List<LogEntry> _log = new List<LogEntry>();
        readonly SemaphoreSlim _tick = new SemaphoreSlim(1, 1);
        Timer _timer;
        DateTime _nextAt = DateTime.MinValue;
        bool _forceFull = true;
        int _intervalSec = 60;
        string _lastProblem = "";
        readonly Func<string, QrOrder, int> _write;
        readonly SemaphoreSlim _orderGate = new SemaphoreSlim(1, 1);
        volatile bool _ordersOn;
        DateTime _nextOrdersAt = DateTime.MinValue;
        readonly SemaphoreSlim _callGate = new SemaphoreSlim(1, 1);
        DateTime _nextCallsAt = DateTime.MinValue;
        string _callProblem = "";

        public DateTime? LastPushAt { get; private set; }
        public DateTime? LastChangeAt { get; private set; }
        public string Problem { get; private set; } = "";
        public string LastSummary { get; private set; } = "";
        public int Products { get; private set; }
        public int GroupCount { get; private set; }
        public bool Busy { get; private set; }
        public DateTime NextAt => _nextAt;
        /// <summary>Panelde "Siparişleri Şefim'e gönder" açık mı (sunucu her gönderimde söyler)</summary>
        public bool OrdersOn => _ordersOn;
        public int OrdersWritten { get; private set; }

        /// <summary>Durum değişince (tepsi simgesi için)</summary>
        public event Action Changed;

        public Engine(Store store, Func<string, List<string>, Raw> read = null, Func<string, QrOrder, int> write = null)
        {
            Store = store;
            _write = write ?? SefimWriter.Write;
            _read = read ?? ((conn, groups) =>
            {
                using (var r = new SefimReader(conn)) return r.Read(groups);
            });
            LoadLog();
        }

        public void Start()
        {
            _timer = new Timer(_ =>
            {
                if (DateTime.UtcNow >= _nextAt) _ = TickAsync();
                if (_ordersOn && DateTime.UtcNow >= _nextOrdersAt) _ = OrdersTickAsync();
                if (DateTime.UtcNow >= _nextCallsAt) _ = WaiterCallsTickAsync();
            }, null, 1500, 5000);
        }

        public void Dispose() => _timer?.Dispose();

        async Task WaiterCallsTickAsync()
        {
            if (!await _callGate.WaitAsync(0).ConfigureAwait(false)) return;
            try
            {
                _nextCallsAt = DateTime.UtcNow.AddSeconds(5);
                var token = Store.Token;
                if (token.Length == 0) return;
                var response = await MenuApi.WaiterCalls(Store.ServerUrl, token).ConfigureAwait(false);
                var calls = SefimCallWriter.ParseCalls(response);
                // Ignore a response from an account that was changed while the request was in flight.
                if (Store.Token != token) return;
                if (calls.Count == 0 && Store.WrittenCalls.Count == 0) return;
                var target = SefimCallWriter.ReadTarget(Store.SourcePath, out var table);
                var targetKey = target.DataSource + "|" + table;
                var sameTarget = string.Equals(targetKey, Store.CallServer, StringComparison.OrdinalIgnoreCase);
                var owned = sameTarget ? Store.WrittenCalls : new Dictionary<string, int>();
                var changed = SefimCallWriter.Apply(target, table, calls, owned, out var nextOwned);
                if (!sameTarget || owned.Count != nextOwned.Count || owned.Any(row => !nextOwned.TryGetValue(row.Key, out var status) || status != row.Value))
                {
                    Store.CallServer = targetKey;
                    Store.WrittenCalls = nextOwned;
                    Store.Save();
                }
                if (_callProblem.Length > 0) Log("ok", "Şefim masa çağrı bağlantısı yeniden kuruldu.");
                _callProblem = "";
                if (changed > 0) Log("ok", $"Şefim masa çağrıları güncellendi: {changed} masa.");
            }
            catch (MenuApi.ApiError ex)
            {
                _nextCallsAt = DateTime.UtcNow.AddSeconds(ex.Status == 404 ? 300 : 20);
                ReportCallProblem("QR menü masa çağrılarına ulaşılamadı.");
            }
            catch (InvalidDataException ex)
            {
                _nextCallsAt = DateTime.UtcNow.AddSeconds(20);
                ReportCallProblem(ex.Message);
            }
            catch (System.Data.SqlClient.SqlException ex)
            {
                _nextCallsAt = DateTime.UtcNow.AddSeconds(20);
                ReportCallProblem($"Şefim masa çağrı tablosuna yazılamadı (SQL {ex.Number}). Feature.CallWaiterTableConnection ayarını ve tablo izinlerini kontrol edin.");
            }
            catch (Exception)
            {
                _nextCallsAt = DateTime.UtcNow.AddSeconds(20);
                ReportCallProblem("Şefim masa çağrı bağlantı ayarları kontrol edilmeli.");
            }
            finally { _callGate.Release(); }
        }

        void ReportCallProblem(string problem)
        {
            if (_callProblem != problem) Log("warn", problem);
            _callProblem = problem;
        }

        // ───────────── günlük ─────────────
        static string LogPath => Path.Combine(Store.Dir, "gunluk.txt");

        void LoadLog()
        {
            try
            {
                if (!File.Exists(LogPath)) return;
                foreach (var line in File.ReadAllLines(LogPath, Encoding.UTF8).Reverse().Take(150))
                {
                    var p = line.Split(new[] { '\t' }, 3);
                    if (p.Length == 3 && DateTime.TryParse(p[0], null, System.Globalization.DateTimeStyles.RoundtripKind, out var at))
                        _log.Add(new LogEntry { At = at.ToUniversalTime(), Kind = p[1], Text = p[2] });
                }
            }
            catch
            {
                /* günlük okunamadı */
            }
        }

        public void Log(string kind, string text)
        {
            var e = new LogEntry { At = DateTime.UtcNow, Kind = kind, Text = text };
            lock (_gate)
            {
                _log.Insert(0, e);
                if (_log.Count > 200) _log.RemoveRange(200, _log.Count - 200);
            }
            try
            {
                Directory.CreateDirectory(Store.Dir);
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 512 * 1024)
                {
                    var keep = File.ReadAllLines(LogPath, Encoding.UTF8).Reverse().Take(500).Reverse();
                    File.WriteAllLines(LogPath, keep, Encoding.UTF8);
                }
                File.AppendAllText(LogPath, $"{e.At:o}\t{kind}\t{text.Replace('\n', ' ')}\r\n", Encoding.UTF8);
            }
            catch
            {
                /* disk dolu vb. */
            }
            Changed?.Invoke();
        }

        public List<LogEntry> RecentLog(int n)
        {
            lock (_gate) return _log.Take(n).ToList();
        }

        // ───────────── kaynak (Şefim) ─────────────
        static void TestConnection(string conn, out int products)
        {
            using (var r = new SefimReader(conn)) products = r.ProductCount();
        }

        /// <summary>connectionstring.txt bulundu/bırakıldı: dene, sonra kaydet.</summary>
        public Dictionary<string, object> UseSource(SefimSource.Found f, bool tryConnect = true)
        {
            var products = 0;
            if (tryConnect) TestConnection(f.Conn, out products);
            Store.Conn = f.Conn;
            Store.SourcePath = f.Path ?? "";
            Store.SourceLabel = string.IsNullOrEmpty(f.Path) ? "Sürüklenen dosya" : f.Path;
            Store.LocalHash = "";
            Store.Save();
            _forceFull = true;
            Log("ok", $"Şefim bulundu: {f.Server} · {f.Database}{(tryConnect ? $" · {products:N0} kayıt" : "")}");
            Kick();
            return new Dictionary<string, object> { ["server"] = f.Server, ["database"] = f.Database, ["records"] = products, ["path"] = Store.SourceLabel };
        }

        public void ForgetSource()
        {
            Store.ConnProtected = "";
            Store.SourcePath = "";
            Store.SourceLabel = "";
            Store.Save();
            Log("info", "Şefim bağlantısı kaldırıldı.");
        }

        string CurrentConn()
        {
            // Otomatik bulunan dosya her seferinde yeniden okunur: Şefim şifresi değişse de çalışmaya devam eder
            if (!string.IsNullOrEmpty(Store.SourcePath) && File.Exists(Store.SourcePath))
            {
                try
                {
                    var fresh = SefimSource.FromFile(Store.SourcePath).Conn;
                    if (fresh != Store.Conn)
                    {
                        Store.Conn = fresh;
                        Store.Save();
                    }
                    return fresh;
                }
                catch
                {
                    /* dosya okunamadıysa kayıtlıyla devam */
                }
            }
            return Store.Conn;
        }

        // ───────────── menü sunucusu ─────────────
        public async Task<string> PairAsync(string server, string code)
        {
            var url = MenuApi.NormalizeUrl(server);
            if (url.Length == 0) throw new MenuApi.ApiError(400, "Menü adresini yazın (ör. menu.ornek.com).");
            var clean = new string((code ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
            if (clean.Length != 8) throw new MenuApi.ApiError(400, "Eşleştirme kodu 8 karakter olmalı (ör. K7PQ-4XMB).");
            var (token, restaurant) = await MenuApi.Pair(url, clean, Environment.MachineName).ConfigureAwait(false);
            Store.ServerUrl = url;
            Store.Token = token;
            Store.Restaurant = restaurant;
            Store.ServerHash = "";
            Store.LocalHash = "";
            Store.Groups = null;
            Store.SettingsVer = 0;
            Store.Save();
            _forceFull = true;
            Log("ok", $"{(restaurant.Length > 0 ? restaurant : "Menü")} ile eşleşildi.");
            Kick();
            return restaurant;
        }

        public void Unlink(string why = null)
        {
            Store.TokenProtected = "";
            Store.ServerHash = "";
            Store.Save();
            Log(why == null ? "info" : "warn", why ?? "Menü bağlantısı kesildi.");
        }

        /// <summary>
        /// Kapanırken sunucuya "kapanıyorum" der; panel 3 dakika beklemeden "Çırak kapatıldı" gösterir.
        /// En çok 3 saniye bekler, internet yoksa sessizce geçer.
        /// </summary>
        public void SayBye()
        {
            if (!Store.HasToken) return;
            try
            {
                MenuApi.Push(Store.ServerUrl, Store.Token, new Dictionary<string, object> { ["bye"] = true, ["version"] = App.Version }).Wait(3000);
            }
            catch
            {
                /* çevrimdışı: panel 3 dk sonra kendisi anlar */
            }
        }

        /// <summary>Hemen bir tur çalıştır (bekleme süresini sıfırlar).</summary>
        public void Kick() => _nextAt = DateTime.MinValue;

        public async Task SyncNowAsync()
        {
            _forceFull = true;
            await TickAsync().ConfigureAwait(false);
        }

        public async Task TickAsync()
        {
            if (!await _tick.WaitAsync(0).ConfigureAwait(false)) return;
            try
            {
                if (!Store.HasSource || !Store.HasToken)
                {
                    _nextAt = DateTime.UtcNow.AddSeconds(5);
                    return;
                }
                Busy = true;
                Changed?.Invoke();
                await RunOnce().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                Problem = e.Message;
                Log("err", "Beklenmeyen hata: " + e.Message);
                _nextAt = DateTime.UtcNow.AddSeconds(60);
            }
            finally
            {
                Busy = false;
                _tick.Release();
                Changed?.Invoke();
            }
        }

        async Task RunOnce()
        {
            var server = Store.ServerUrl;
            var token = Store.Token;
            if (token.Length == 0)
            {
                Unlink("Bu bilgisayardaki menü anahtarı okunamadı; yeniden eşleştirin.");
                return;
            }

            Raw raw;
            try
            {
                raw = _read(CurrentConn(), Store.Groups);
            }
            catch (Exception e)
            {
                var msg = SefimSource.Friendly(e);
                Problem = msg;
                if (msg != _lastProblem) Log("err", msg);
                _lastProblem = msg;
                try
                {
                    await MenuApi.Push(server, token, new Dictionary<string, object> { ["problem"] = msg, ["version"] = App.Version }).ConfigureAwait(false);
                    LastPushAt = DateTime.UtcNow;
                }
                catch (MenuApi.ApiError a) when (a.Unlinked)
                {
                    Unlink("Menü panelinden bağlantı kesilmiş. Yeniden bağlamak için yeni kod alın.");
                }
                catch
                {
                    /* sunucuya da ulaşılamıyor */
                }
                _nextAt = DateTime.UtcNow.AddSeconds(Math.Min(_intervalSec, 60));
                return;
            }

            var snap = SnapshotBuilder.Build(raw);
            var localHash = SnapshotBuilder.Hash(J.Ser(snap));
            Products = SnapshotBuilder.CountProducts(snap);
            GroupCount = raw.Groups.Count(g => !SnapshotBuilder.IsSystemGroup(g.Key));
            var full = _forceFull || localHash != Store.LocalHash || Store.ServerHash.Length == 0;

            Dictionary<string, object> res;
            try
            {
                res = await MenuApi.Push(server, token, Body(full, snap, Store.ServerHash)).ConfigureAwait(false);
                if (J.Bool(J.Get(res, "resend")) && !full)
                {
                    full = true;
                    res = await MenuApi.Push(server, token, Body(true, snap, Store.ServerHash)).ConfigureAwait(false);
                }
            }
            catch (MenuApi.ApiError a)
            {
                if (a.Unlinked) Unlink("Menü panelinden bağlantı kesilmiş. Yeniden bağlamak için yeni kod alın.");
                else
                {
                    Problem = a.Message;
                    if (a.Message != _lastProblem) Log("warn", a.Message);
                    _lastProblem = a.Message;
                }
                _nextAt = DateTime.UtcNow.AddSeconds(Math.Min(_intervalSec, 60));
                return;
            }

            if (Problem.Length > 0) Log("ok", "Sorun çözüldü, bağlantı yeniden kuruldu.");
            Problem = "";
            _lastProblem = "";
            _forceFull = false;
            LastPushAt = DateTime.UtcNow;
            Store.LocalHash = localHash;
            Store.ServerHash = J.Str(J.Get(res, "hash"));
            if (full) LastChangeAt = DateTime.UtcNow;

            var cfg = J.D(J.Get(res, "config"));
            var groups = J.Get(cfg, "groups") == null ? null : J.List(J.Get(cfg, "groups")).Select(J.Str).ToList();
            var ver = J.Int(J.Get(cfg, "settingsVer"));
            var ordersOn = J.Bool(J.Get(cfg, "orders"));
            if (ordersOn != _ordersOn) Log("info", ordersOn ? "Sipariş yönü açık: QR siparişleri Şefim'e yazılacak." : "Sipariş yönü kapatıldı.");
            _ordersOn = ordersOn;
            _intervalSec = Math.Max(30, Math.Min(600, J.Int(J.Get(cfg, "intervalSec")) is var iv && iv > 0 ? iv : 60));
            var groupsChanged = !SameList(groups, Store.Groups);
            if (groupsChanged || ver != Store.SettingsVer)
            {
                Store.Groups = groups;
                Store.SettingsVer = ver;
                if (groupsChanged)
                {
                    _forceFull = true; // yeni grupların ürünlerini hemen getir
                    Log("info", "Panelde grup seçimi değişti; ürünler yeniden okunuyor.");
                }
            }
            Store.Save();

            var applied = J.D(J.Get(res, "applied"));
            if (applied.Count > 0)
            {
                LastSummary = Describe(applied);
                Log(LastSummary.StartsWith("Değişiklik yok") ? "info" : "ok", "Menü güncellendi: " + LastSummary);
            }
            else if (full) Log("info", $"Şefim'den {Products} ürün gönderildi.");
            var err = J.Str(J.Get(res, "error"));
            if (err.Length > 0) Log("warn", err);

            _nextAt = DateTime.UtcNow.AddSeconds(_forceFull ? 2 : _intervalSec);
        }

        // ───────────── sipariş yönü (QR menü → Şefim) ─────────────
        /// <summary>
        /// Bekleyen QR siparişlerini alır, Şefim'e yazar, sonucu bildirir. Menü okumasından bağımsız, birkaç saniyede bir çalışır.
        /// Sonuç bildirilemese de sorun olmaz: sipariş tekrar gelirse Şefim'deki ExtOrderNo onu ikinci kez yazdırmaz.
        /// </summary>
        public async Task OrdersTickAsync()
        {
            if (!await _orderGate.WaitAsync(0).ConfigureAwait(false)) return;
            try
            {
                _nextOrdersAt = DateTime.UtcNow.AddSeconds(5);
                if (!Store.HasSource || !Store.HasToken) return;
                var server = Store.ServerUrl;
                var token = Store.Token;
                Dictionary<string, object> res;
                try
                {
                    res = await MenuApi.Orders(server, token).ConfigureAwait(false);
                }
                catch (MenuApi.ApiError a) when (a.Status == 404)
                {
                    _nextOrdersAt = DateTime.UtcNow.AddMinutes(5); // sunucu eski: sipariş yönü yok
                    return;
                }
                catch
                {
                    _nextOrdersAt = DateTime.UtcNow.AddSeconds(20); // internet/sunucu yok; menü döngüsü zaten bildiriyor
                    return;
                }
                var conn = CurrentConn();
                foreach (var x in J.List(J.Get(res, "orders")))
                {
                    var o = QrOrder.From(J.D(x));
                    var body = new Dictionary<string, object> { ["id"] = o.Id };
                    try
                    {
                        var bill = await Task.Run(() => _write(conn, o)).ConfigureAwait(false);
                        body["ok"] = true;
                        body["billId"] = bill;
                        OrdersWritten++;
                        Log("ok", $"Sipariş Şefim'e düştü: {o.Table} · {o.Lines.Sum(l => l.Qty)} ürün");
                    }
                    catch (SefimWriter.WriteError e)
                    {
                        body["ok"] = false;
                        body["retry"] = e.Retry;
                        body["error"] = e.Message;
                        Log(e.Retry ? "warn" : "err", $"Sipariş {o.Table} Şefim'e yazılamadı: {e.Message}");
                    }
                    catch (Exception e)
                    {
                        body["ok"] = false;
                        body["retry"] = true;
                        body["error"] = SefimSource.Friendly(e);
                        Log("warn", $"Sipariş {o.Table} Şefim'e yazılamadı: {SefimSource.Friendly(e)}");
                    }
                    try
                    {
                        await MenuApi.OrderResult(server, token, body).ConfigureAwait(false);
                    }
                    catch
                    {
                        /* bildirilemedi: sipariş tekrar gelirse Şefim'de zaten var, ikinci kez yazılmaz */
                    }
                }
            }
            finally
            {
                _orderGate.Release();
                Changed?.Invoke();
            }
        }

        static Dictionary<string, object> Body(bool full, Dictionary<string, object> snap, string hash) => full
            ? new Dictionary<string, object> { ["snapshot"] = snap, ["version"] = App.Version }
            : new Dictionary<string, object> { ["unchanged"] = true, ["hash"] = hash, ["version"] = App.Version };

        static bool SameList(List<string> a, List<string> b) =>
            (a == null && b == null) || (a != null && b != null && a.Count == b.Count && !a.Except(b).Any());

        public static string Describe(Dictionary<string, object> s)
        {
            var parts = new List<string>();
            void Add(string key, string label) { var n = J.Int(J.Get(s, key)); if (n > 0) parts.Add($"{n} {label}"); }
            Add("create", "yeni ürün");
            Add("price", "fiyat");
            Add("update", "güncelleme");
            Add("link", "eşleşme");
            Add("hide", "gizlendi");
            Add("show", "geri açıldı");
            Add("groups", "yeni grup");
            return parts.Count > 0 ? string.Join(" · ", parts) : "Değişiklik yok, menü Şefim ile aynı";
        }

        public Dictionary<string, object> Diagnose()
        {
            using (var r = new SefimReader(CurrentConn()))
            {
                var d = r.Diagnose();
                d["groups"] = r.Groups().OrderByDescending(g => g.Value).Select(g => (object)new Dictionary<string, object> { ["name"] = g.Key, ["count"] = g.Value, ["system"] = SnapshotBuilder.IsSystemGroup(g.Key) }).ToList();
                d["app"] = App.Version;
                return d;
            }
        }
    }
}
