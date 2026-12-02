using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace Cirak
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            var background = args.Contains("--background");

            using (var single = new Mutex(true, @"Local\Cirak.TekKopya", out var first))
            {
                var owned = first;
                var installed = Installer.InstalledVersion();
                if (!owned)
                {
                    // Daha yeni sürüm indirildiyse eskisini kapatıp yerine geç; değilse çalışanın penceresini aç
                    if (!Installer.IsInstalledCopy && installed != null && Installer.MyVersion > installed)
                    {
                        AskQuit(Store.Load().Port);
                        try { owned = single.WaitOne(TimeSpan.FromSeconds(15)); } catch (AbandonedMutexException) { owned = true; }
                    }
                    if (!owned)
                    {
                        if (!background)
                        {
                            if (!Installer.IsInstalledCopy && installed != null && Installer.MyVersion > installed)
                                MessageBox.Show("Runner kapanamadı. Saatin yanındaki Runner simgesinden Çıkış yapıp indirilen dosyayı tekrar açın.", "Runner güncellemesi");
                            else App.OpenWindow(Store.Load().Port);
                        }
                        return;
                    }
                }

                if (!Installer.IsInstalledCopy)
                {
                    try
                    {
                        if (installed == null || Installer.MyVersion >= installed) Installer.Install();
                        var exe = Installer.ExistingExe;
                        var start = new ProcessStartInfo(exe, "--open") { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(exe) };
                        single.ReleaseMutex();
                        Process.Start(start);
                        return;
                    }
                    catch
                    {
                        MessageBox.Show("Runner kurulumu tamamlanamadı. İndirilen dosyayı tekrar açın.", "Runner");
                        return;
                    }
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var store = Store.Load();
                var engine = new Engine(store);
                var server = new LocalServer(engine);
                server.Start(store.Port);
                if (store.Port != server.Port)
                {
                    store.Port = server.Port;
                    store.Save();
                }
                try
                {
                    Installer.SetAutostart(store.Autostart);
                    Installer.RemoveLegacyExe();
                }
                catch
                {
                    /* kayıt defteri izni yoksa elle açılır */
                }
                engine.Start();
                if (!background || !store.HasSource || !store.HasToken) App.OpenWindow(server.Port);
                Application.Run(new Tray(engine, server));
                engine.Dispose();
                server.Dispose();
            }
        }

        static void AskQuit(int port)
        {
            if (port <= 0) return;
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) })
                {
                    var req = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/quit");
                    req.Headers.Add("X-Cirak", "1");
                    http.SendAsync(req).Wait();
                }
            }
            catch
            {
                /* zaten kapalı */
            }
        }
    }

    /// <summary>Saatin yanındaki simge: tıklayınca pencere açılır; sorun olunca gri olur ve bir kez uyarır.</summary>
    sealed class Tray : ApplicationContext
    {
        readonly NotifyIcon _icon;
        readonly Engine _engine;
        readonly LocalServer _server;
        readonly SynchronizationContext _ui;
        readonly Icon _on;
        readonly Icon _off;
        string _warned = "";

        public Tray(Engine engine, LocalServer server)
        {
            _engine = engine;
            _server = server;
            _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _on = Load("assets/tray-32.png");
            _off = Load("assets/tray-32-off.png");
            var menu = new ContextMenuStrip();
            menu.Items.Add("Runner'ı aç", null, (_, __) => App.OpenWindow(_server.Port)).Font = new Font(menu.Font, FontStyle.Bold);
            menu.Items.Add("Şimdi gönder", null, (_, __) => _ = _engine.SyncNowAsync());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Çıkış", null, (_, __) => Quit());
            _icon = new NotifyIcon { Icon = _on, Text = "Runner", ContextMenuStrip = menu, Visible = true };
            _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) App.OpenWindow(_server.Port); };
            _engine.Changed += () => _ui.Post(_ => Refresh(), null);
            server.OnQuit = () => _ui.Post(_ => Quit(), null);
            server.OnUninstall = () => _ui.Post(_ =>
            {
                Installer.Uninstall();
                Quit();
            }, null);
            // Windows kapanırken/oturum kapanırken de panele haber ver
            Microsoft.Win32.SystemEvents.SessionEnding += (_, __) => _engine.SayBye();
            Refresh();
        }

        static Icon Load(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var bmp = new Bitmap(s))
                return Icon.FromHandle(bmp.GetHicon());
        }

        void Refresh()
        {
            var st = _engine.Store;
            var problem = !st.HasSource ? "Şefim seçilmedi" : !st.HasToken ? "Menüye bağlı değil" : _engine.Problem;
            _icon.Icon = problem.Length == 0 ? _on : _off;
            var text = problem.Length == 0 ? $"Runner · {(st.Restaurant.Length > 0 ? st.Restaurant : "çalışıyor")}" : "Runner · " + problem;
            _icon.Text = text.Length > 63 ? text.Substring(0, 60) + "…" : text;
            if (problem.Length > 0 && st.HasSource && st.HasToken && problem != _warned)
            {
                _warned = problem;
                _icon.ShowBalloonTip(8000, "Runner", problem, ToolTipIcon.Warning);
            }
            if (problem.Length == 0) _warned = "";
        }

        void Quit()
        {
            _engine.SayBye();
            _icon.Visible = false;
            _icon.Dispose();
            ExitThread();
        }
    }
}
