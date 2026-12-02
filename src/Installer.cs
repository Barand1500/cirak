using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

namespace Cirak
{
    /// <summary>
    /// "Kurulum" yönetici izni istemez: exe kendini %LOCALAPPDATA%\Runner altına kopyalar,
    /// Başlat menüsü + masaüstü kısayolu açar ve Windows açılınca arka planda başlar.
    /// </summary>
    public static class Installer
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "Runner";
        const string LegacyRunName = "Cirak";
        public static string InstalledExe => Path.Combine(Store.Dir, "Runner.exe");
        static string LegacyExe => Store.LegacyDir == null ? null : Path.Combine(Store.LegacyDir, "Cirak.exe");
        internal static string ExistingExe => File.Exists(InstalledExe) ? InstalledExe : LegacyExe;
        public static string CurrentExe => Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
        public static bool IsInstalledCopy => string.Equals(CurrentExe, Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);

        public static Version InstalledVersion()
        {
            try
            {
                var exe = ExistingExe;
                return File.Exists(exe) ? new Version(FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "0.0.0.0") : null;
            }
            catch
            {
                return null;
            }
        }

        public static Version MyVersion => Assembly.GetExecutingAssembly().GetName().Version;

        /// <summary>Kendini kurulu yere kopyalar (aynı ya da eski sürümün üzerine yazar).</summary>
        public static void Install()
        {
            Directory.CreateDirectory(Store.Dir);
            if (File.Exists(LegacyExe)) CopyLegacyData(Store.LegacyDir, Store.Dir);
            var pending = InstalledExe + ".new";
            File.Copy(CurrentExe, pending, true);
            try
            {
                for (var attempt = 0; ; attempt++)
                {
                    try
                    {
                        if (File.Exists(InstalledExe)) File.Replace(pending, InstalledExe, null);
                        else File.Move(pending, InstalledExe);
                        break;
                    }
                    catch (IOException) when (attempt < 20)
                    {
                        Thread.Sleep(250);
                    }
                }
            }
            finally
            {
                if (File.Exists(pending)) File.Delete(pending);
            }
            foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory })
            {
                var directory = Environment.GetFolderPath(folder);
                if (Shortcut(Path.Combine(directory, "Runner.lnk")))
                {
                    try { File.Delete(Path.Combine(directory, "Çırak.lnk")); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        internal static void CopyLegacyData(string source, string destination)
        {
            if (source == null || !Directory.Exists(source)) return;
            Directory.CreateDirectory(destination);
            foreach (var name in new[] { "ayarlar.json", "gunluk.txt", "syscall-connectionstring.txt" })
            {
                var from = Path.Combine(source, name);
                var target = Path.Combine(destination, name);
                if (!File.Exists(from) || File.Exists(target)) continue;
                var pending = target + ".migration";
                try
                {
                    File.Copy(from, pending, true);
                    File.Move(pending, target);
                }
                finally
                {
                    if (File.Exists(pending)) File.Delete(pending);
                }
            }
        }

        internal static void RemoveLegacyExe()
        {
            var exe = LegacyExe;
            if (exe == null) return;
            try { File.Delete(exe); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static bool Shortcut(string path)
        {
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return false;
                var shell = Activator.CreateInstance(t);
                var lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                var lt = lnk.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { InstalledExe });
                lt.InvokeMember("Arguments", BindingFlags.SetProperty, null, lnk, new object[] { "--open" });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Store.Dir });
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { InstalledExe + ",0" });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "Runner — Şefim menüsünü QR menüye taşır" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void SetAutostart(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(RunName, $"\"{InstalledExe}\" --background");
                else k.DeleteValue(RunName, false);
                var legacy = LegacyExe;
                if (legacy != null && k.GetValue(LegacyRunName) is string command &&
                    string.Equals(command, $"\"{legacy}\" --background", StringComparison.OrdinalIgnoreCase))
                    k.DeleteValue(LegacyRunName, false);
            }
        }

        public static bool AutostartOn()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k?.GetValue(RunName) is string command &&
                    string.Equals(command, $"\"{InstalledExe}\" --background", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Kaldır: başlangıç kaydı ve kısayollar silinir, klasör çıkıştan sonra temizlenir.</summary>
        public static void Uninstall()
        {
            try { SetAutostart(false); } catch { }
            foreach (var p in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Runner.lnk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Runner.lnk"),
            })
                try { if (File.Exists(p)) File.Delete(p); } catch { }
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"{Store.Dir}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                });
            }
            catch
            {
                /* klasör elle silinebilir */
            }
        }
    }
}
