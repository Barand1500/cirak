using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace Cirak
{
    public static class App
    {
        public static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version is Version v ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";

        /// <summary>Arayüzü uygulama penceresi gibi açar (Edge/Chrome --app; yoksa varsayılan tarayıcı).</summary>
        public static void OpenWindow(int port)
        {
            var url = $"http://127.0.0.1:{port}/";
            var profile = Path.Combine(Store.Dir, "pencere");
            foreach (var exe in Browsers())
            {
                if (!File.Exists(exe)) continue;
                try
                {
                    Process.Start(new ProcessStartInfo(exe, $"--app=\"{url}\" --window-size=1060,780 --user-data-dir=\"{profile}\" --no-first-run --no-default-browser-check --disable-features=Translate")
                    {
                        UseShellExecute = false,
                    });
                    return;
                }
                catch
                {
                    /* sonraki tarayıcı */
                }
            }
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch
            {
                /* tarayıcı yok */
            }
        }

        static string[] Browsers()
        {
            string Env(string n) => Environment.GetEnvironmentVariable(n) ?? "";
            return new[]
            {
                Path.Combine(Env("ProgramFiles(x86)"), @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Env("ProgramFiles"), @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Env("LOCALAPPDATA"), @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Env("ProgramFiles"), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Env("ProgramFiles(x86)"), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Env("LOCALAPPDATA"), @"Google\Chrome\Application\chrome.exe"),
            };
        }
    }
}
