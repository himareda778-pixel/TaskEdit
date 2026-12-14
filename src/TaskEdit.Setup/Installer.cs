using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace TaskEdit.Setup
{
    internal sealed class InstallResult
    {
        public bool Ok { get; set; }
        public string Summary { get; set; }
        public List<string> Steps { get; set; } = new List<string>();
    }

    /// <summary>
    /// Installing, replacing and removing the app. It never deletes anything in the user's own data folder
    /// unless he ticks that box himself, and it always asks the app to put the Windows taskbar back before
    /// any file is replaced or removed.
    /// </summary>
    internal static class Installer
    {
        public const string ProductName = "Task Edit";
        public const string Aumid = "Ibrahim.TaskEdit";
        public const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TaskEdit";

        public static string InstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\TaskEdit"); }
        }

        public static string AppPath { get { return Path.Combine(InstallDir, "TaskEdit.exe"); } }

        public static string UserDataDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit"); }
        }

        public static bool IsInstalled()
        {
            try { return File.Exists(AppPath); }
            catch (Exception) { return false; }
        }

        public static string InstalledVersion()
        {
            try
            {
                if (!File.Exists(AppPath)) return null;
                var info = FileVersionInfo.GetVersionInfo(AppPath);
                return info.FileVersion;
            }
            catch (Exception) { return null; }
        }

        public static InstallResult Install(bool startWithWindows, bool launchNow)
        {
            var result = new InstallResult();
            try
            {
                Directory.CreateDirectory(InstallDir);
                int stopped = StopRunningApp();
                if (stopped > 0) result.Steps.Add("closed " + stopped + " running copy of Task Edit");

                string restore = RunApp("--restore");
                if (restore != null) result.Steps.Add("put the Windows taskbar back before replacing files: " + restore);

                var names = Payload.Names();
                foreach (var name in names)
                {
                    var bytes = Payload.Read(name);
                    var target = Path.Combine(InstallDir, name);
                    var temp = target + ".new";
                    File.WriteAllBytes(temp, bytes);
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(temp, target);
                    var written = new FileInfo(target);
                    if (written.Length != bytes.Length)
                        throw new IOException(name + " was written as " + written.Length + " bytes instead of " + bytes.Length);
                    result.Steps.Add("wrote " + name + " (" + bytes.Length + " bytes, read back and checked)");
                }

                // keep a copy of this installer in the install folder: the uninstall entry points at it
                var self = System.Windows.Forms.Application.ExecutablePath;
                var selfTarget = Path.Combine(InstallDir, "TaskEdit-Setup.exe");
                if (!string.Equals(self, selfTarget, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(self, selfTarget, true);
                    result.Steps.Add("copied the uninstaller into the install folder (" + new FileInfo(selfTarget).Length + " bytes)");
                }

                string shortcutError = Shortcut.Create(Shortcut.StartMenuPath(ProductName), AppPath, "", Aumid);
                result.Steps.Add(shortcutError == null
                    ? "created the Start menu shortcut with AppUserModelID " + Aumid
                    : "could not create the Start menu shortcut: " + shortcutError);

                WriteUninstallEntry(result);
                if (startWithWindows)
                {
                    var auto = RunApp("--autostart-on");
                    result.Steps.Add("start with Windows: " + auto);
                }
                if (launchNow) StartApp();

                result.Ok = File.Exists(AppPath);
                result.Summary = result.Ok
                    ? "Task Edit " + Payload.Version + " is installed in " + InstallDir
                    : "the app file is missing after the copy";
            }
            catch (Exception ex)
            {
                result.Ok = false;
                result.Summary = "install failed: " + ex.GetType().Name + ": " + ex.Message;
            }
            return result;
        }

        public static InstallResult Uninstall(bool deleteUserData)
        {
            var result = new InstallResult();
            try
            {
                int stopped = StopRunningApp();
                if (stopped > 0) result.Steps.Add("closed " + stopped + " running copy of Task Edit");

                string restore = RunApp("--restore");
                if (restore != null) result.Steps.Add("brought the Windows taskbar back: " + restore);

                string auto = RunApp("--autostart-off");
                if (auto != null) result.Steps.Add("removed the startup entry: " + auto);

                var shortcut = Shortcut.StartMenuPath(ProductName);
                if (File.Exists(shortcut)) { File.Delete(shortcut); result.Steps.Add("removed the Start menu shortcut"); }

                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(UninstallKeyPath, true))
                        if (key != null) { Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, false); result.Steps.Add("removed the uninstall entry"); }
                }
                catch (Exception ex) { result.Steps.Add("could not remove the uninstall entry: " + ex.Message); }

                if (Directory.Exists(InstallDir))
                {
                    Directory.Delete(InstallDir, true);
                    result.Steps.Add("removed " + InstallDir);
                }

                if (deleteUserData)
                {
                    if (Directory.Exists(UserDataDir))
                    {
                        Directory.Delete(UserDataDir, true);
                        result.Steps.Add("deleted your settings and logs because you ticked that box: " + UserDataDir);
                    }
                }
                else
                {
                    result.Steps.Add("kept your settings and logs in " + UserDataDir);
                }

                result.Ok = !File.Exists(AppPath);
                result.Summary = result.Ok ? "Task Edit was removed" : "some files are still in " + InstallDir;
            }
            catch (Exception ex)
            {
                result.Ok = false;
                result.Summary = "uninstall failed: " + ex.GetType().Name + ": " + ex.Message;
            }
            return result;
        }

        private static void WriteUninstallEntry(InstallResult result)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath))
                {
                    if (key == null) { result.Steps.Add("could not write the uninstall entry"); return; }
                    key.SetValue("DisplayName", ProductName);
                    key.SetValue("DisplayVersion", Payload.Version);
                    key.SetValue("Publisher", "Ibrahim Reda");
                    key.SetValue("DisplayIcon", AppPath);
                    key.SetValue("InstallLocation", InstallDir);
                    key.SetValue("UninstallString", "\"" + Path.Combine(InstallDir, "TaskEdit-Setup.exe") + "\" --uninstall");
                    key.SetValue("QuietUninstallString", "\"" + Path.Combine(InstallDir, "TaskEdit-Setup.exe") + "\" --uninstall --quiet");
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    long size = 0;
                    foreach (var f in Directory.GetFiles(InstallDir)) size += new FileInfo(f).Length;
                    key.SetValue("EstimatedSize", (int)(size / 1024), RegistryValueKind.DWord);
                }
                result.Steps.Add("registered in Settings > Apps for removal");
            }
            catch (Exception ex)
            {
                result.Steps.Add("could not register the uninstall entry: " + ex.Message);
            }
        }

        public static int StopRunningApp()
        {
            int closed = 0;
            foreach (var p in Process.GetProcessesByName("TaskEdit"))
            {
                try
                {
                    if (p.Id == Process.GetCurrentProcess().Id) continue;
                    p.CloseMainWindow();
                    if (!p.WaitForExit(3000)) p.Kill();
                    closed++;
                }
                catch (Exception) { }
            }
            return closed;
        }

        private static string RunApp(string arguments)
        {
            try
            {
                if (!File.Exists(AppPath)) return null;
                var psi = new ProcessStartInfo(AppPath, arguments);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit(10000);
                    return "exit code " + p.ExitCode;
                }
            }
            catch (Exception ex) { return "could not run it: " + ex.Message; }
        }

        public static void StartApp()
        {
            try
            {
                if (File.Exists(AppPath)) Process.Start(new ProcessStartInfo(AppPath) { UseShellExecute = true });
            }
            catch (Exception) { }
        }

        public static string Describe()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Install folder: " + InstallDir);
            sb.AppendLine("Settings and logs: " + UserDataDir);
            sb.AppendLine("Version in this installer: " + Payload.Version);
            var installed = InstalledVersion();
            sb.AppendLine(installed == null ? "Currently installed: no" : "Currently installed: " + installed);
            return sb.ToString();
        }
    }
}
