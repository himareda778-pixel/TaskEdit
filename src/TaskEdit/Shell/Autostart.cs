using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using Microsoft.Win32;
using TaskEdit.Diagnostics;

namespace TaskEdit.Shell
{
    internal sealed class AutostartState
    {
        public bool Enabled { get; set; }
        public string Mechanism { get; set; }
        public string Detail { get; set; }
        public string Command { get; set; }
        public override string ToString()
            => (Enabled ? "on" : "off") + " via " + Mechanism + (string.IsNullOrEmpty(Detail) ? "" : " (" + Detail + ")");
    }

    /// <summary>
    /// Starting with Windows, through a Task Scheduler logon task with a 30 second delay (no admin needed),
    /// falling back to the per-user Run key if the task cannot be created. Whatever is used is read back
    /// from the system and named in the Status tab, so "autostart is on" is never a guess.
    /// </summary>
    internal static class Autostart
    {
        private const string TaskName = "Task Edit";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValue = "Task Edit";

        public static string ExecutablePath()
        {
            return Process.GetCurrentProcess().MainModule.FileName;
        }

        public static string CommandLine()
        {
            return "\"" + ExecutablePath() + "\" --startup";
        }

        private static AutostartState _cached;
        private static DateTime _cachedAt = DateTime.MinValue;

        /// <summary>Cached for ten seconds: the status is read on a timer, and each read starts a process.</summary>
        public static AutostartState Status()
        {
            if (_cached != null && (DateTime.Now - _cachedAt).TotalSeconds < 10) return _cached;
            var fresh = ReadStatus();
            _cached = fresh;
            _cachedAt = DateTime.Now;
            return fresh;
        }

        private static AutostartState ReadStatus()
        {
            var state = new AutostartState { Mechanism = "none", Command = CommandLine() };
            try
            {
                var query = Run("schtasks", "/Query /TN \"" + TaskName + "\" /XML");
                if (query.exit == 0 && query.output.IndexOf("<Task", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    state.Enabled = true;
                    state.Mechanism = "Task Scheduler";
                    state.Detail = "logon trigger, 30s delay, no admin";
                    return state;
                }
            }
            catch (Exception ex) { Log.Warn("schtasks query failed: " + ex.Message); }

            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    var value = key == null ? null : key.GetValue(RunValue) as string;
                    if (!string.IsNullOrEmpty(value))
                    {
                        state.Enabled = true;
                        state.Mechanism = "Run key (HKCU)";
                        state.Detail = value;
                        return state;
                    }
                }
            }
            catch (Exception ex) { Log.Warn("run key read failed: " + ex.Message); }

            return state;
        }

        public static OpResult Enable()
        {
            var xml = TaskXml();
            var tmp = Path.Combine(Path.GetTempPath(), "taskedit-autostart.xml");
            try
            {
                File.WriteAllText(tmp, xml, Encoding.Unicode);
                var create = Run("schtasks", "/Create /TN \"" + TaskName + "\" /XML \"" + tmp + "\" /F");
                if (create.exit == 0)
                {
                    var check = Status();
                    if (check.Enabled && check.Mechanism == "Task Scheduler")
                    {
                        Log.Info("autostart enabled via Task Scheduler");
                        return OpResult.Good("task created and read back: " + check);
                    }
                    Log.Warn("task created but not read back: " + check);
                }
                else Log.Warn("schtasks create failed (" + create.exit + "): " + create.output);
            }
            catch (Exception ex) { Log.Warn("schtasks create threw: " + ex.Message); }
            finally { try { File.Delete(tmp); } catch (Exception) { } }

            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null) return OpResult.Bad("could not open the Run key");
                    key.SetValue(RunValue, CommandLine(), RegistryValueKind.String);
                }
                var check = Status();
                if (check.Enabled && check.Mechanism == "Run key (HKCU)")
                {
                    Log.Info("autostart enabled via the Run key (task scheduler unavailable)");
                    return OpResult.Good("Run key written and read back: " + check);
                }
                return OpResult.Bad("wrote the Run key but could not read it back");
            }
            catch (Exception ex)
            {
                Log.Error("autostart could not be enabled", ex);
                return OpResult.Bad("could not write the Run key: " + ex.Message);
            }
        }

        public static OpResult Disable()
        {
            var notes = new StringBuilder();
            try
            {
                var del = Run("schtasks", "/Delete /TN \"" + TaskName + "\" /F");
                notes.Append("schtasks delete exit ").Append(del.exit).Append("; ");
            }
            catch (Exception ex) { notes.Append("schtasks delete threw ").Append(ex.Message).Append("; "); }

            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key != null && key.GetValue(RunValue) != null)
                    {
                        key.DeleteValue(RunValue, false);
                        notes.Append("run value removed; ");
                    }
                }
            }
            catch (Exception ex) { notes.Append("run key delete threw ").Append(ex.Message).Append("; "); }

            _cached = null;
            var state = Status();
            Log.Info("autostart disabled: " + state + " :: " + notes);
            return state.Enabled ? OpResult.Bad("still enabled: " + state + " :: " + notes) : OpResult.Good("now off; " + notes);
        }

        private static string TaskXml()
        {
            var user = Environment.UserDomainName + "\\" + Environment.UserName;
            var exe = SecurityElement.Escape(ExecutablePath());
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                "<RegistrationInfo><Description>Task Edit starts with Windows.</Description></RegistrationInfo>" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><Delay>PT30S</Delay></LogonTrigger></Triggers>" +
                "<Principals><Principal id=\"Author\"><UserId>" + SecurityElement.Escape(user) + "</UserId>" +
                "<LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>" +
                "<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
                "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable>" +
                "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Enabled>true</Enabled></Settings>" +
                "<Actions Context=\"Author\"><Exec><Command>" + exe + "</Command><Arguments>--startup</Arguments></Exec></Actions>" +
                "</Task>";
        }

        private sealed class RunResult
        {
            public int exit;
            public string output;
        }

        private static RunResult Run(string file, string args)
        {
            var psi = new ProcessStartInfo(file, args);
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;
            using (var p = Process.Start(psi))
            {
                string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit(15000);
                return new RunResult { exit = p.HasExited ? p.ExitCode : -1, output = output };
            }
        }
    }
}
