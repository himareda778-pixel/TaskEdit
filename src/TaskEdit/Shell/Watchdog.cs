using System;
using System.Diagnostics;
using System.Threading;
using TaskEdit.Diagnostics;

namespace TaskEdit.Shell
{
    /// <summary>
    /// A second process of the same exe that waits for the bar process to die and puts the Windows taskbar
    /// back if it died without cleaning up. Started by the bar; exits on its own once the parent is gone.
    /// </summary>
    internal static class Watchdog
    {
        public static int Run(int parentPid)
        {
            try
            {
                Process parent = null;
                try { parent = Process.GetProcessById(parentPid); }
                catch (ArgumentException) { }

                if (parent != null)
                {
                    Log.Info("watchdog watching pid " + parentPid);
                    for (int i = 0; i < 60 * 60 * 24; i++)
                    {
                        if (parent.HasExited) break;
                        Thread.Sleep(1000);
                    }
                }

                if (SystemStateGuard.HasPendingRestore())
                {
                    Log.Warn("watchdog: the bar exited without cleanup, restoring the Windows taskbar");
                    SystemStateGuard.RestoreNow("watchdog after an unclean exit");
                }
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("watchdog failed", ex);
                return 1;
            }
        }

        public static void StartFor(int parentPid)
        {
            try
            {
                var exe = Process.GetCurrentProcess().MainModule.FileName;
                var psi = new ProcessStartInfo(exe, "--watchdog " + parentPid);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
                Log.Info("watchdog started for pid " + parentPid);
            }
            catch (Exception ex)
            {
                Log.Error("could not start the watchdog", ex);
            }
        }
    }
}
