using System.Diagnostics;
using System.Windows.Forms;
namespace TaskEdit;

static class Program
{
    const string SingleName = "Global\\TaskEdit.Single";

    static string AppDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit");
    static string CleanFlag => Path.Combine(AppDir, "clean.exit");

    [STAThread]
    static void Main(string[] args)
    {
        Engine.Log("TaskEdit " + Engine.Version + " starting" + (args.Length > 0 ? " args=" + string.Join(' ', args) : ""));

        // Restore and watchdog run without the single-instance mutex on purpose: they exist exactly for the
        // cases where another copy is still running, or the previous one died without cleaning up.
        if (args.Contains("--watchdog")) { RunWatchdog(args); return; }

        using var mutex = new Mutex(false, SingleName);
        bool owned = TryOwn(mutex, 0);

        if (args.Contains("--restore")) { RunRestore(mutex, owned); return; }

        if (!owned)
        {
            // already running: ask that instance to open its settings instead of dying silently
            try { Broadcast("TaskEdit.ShowSettings.2"); } catch { }
            return;
        }

        var cfg = AppConfig.Load();
        ApplicationConfiguration.Initialize();
        Engine.SetAutoStart(cfg.AutoStart);

        // The clock is hidden with Windows' own policy, so the tray re-flows by itself. Changing that policy
        // only takes effect after an Explorer restart, so do it once (never on every launch) and only after
        // the window exists, instead of killing the shell before the app has started.
        bool clockChanged = false;
        if (!cfg.Cur.ShowClock && !Engine.ClockHidden())
        {
            Engine.SetClockHidden(true); cfg.ClockPolicySetByUs = true; cfg.Save(); clockChanged = true;
        }
        else if (cfg.Cur.ShowClock && Engine.ClockHidden() && cfg.ClockPolicySetByUs)
        {
            Engine.SetClockHidden(false); cfg.ClockPolicySetByUs = false; cfg.Save(); clockChanged = true;
        }
        bool clockRestart = clockChanged && !cfg.ClockRestartDone;
        if (clockRestart) { cfg.ClockRestartDone = true; cfg.Save(); }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (s, e) =>
        {
            Engine.EmergencyRestore();
            try { Directory.CreateDirectory(AppDir); File.WriteAllText(Path.Combine(AppDir, "error.txt"), e.Exception.ToString()); } catch { }
        };
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Engine.EmergencyRestore();

        // Watchdog: if this process is killed, the real taskbar would stay clipped with nothing left to undo
        // it. It is started on the first real clip (see MainForm) so a run that never clips spawns nothing.
        try { Directory.CreateDirectory(AppDir); File.Delete(CleanFlag); } catch { }   // a stale flag must never mask a crash

        bool bg = args.Contains("--background");
        Application.Run(new MainForm(cfg, !bg, clockRestart));
    }

    static bool TryOwn(Mutex m, int ms)
    {
        try { return m.WaitOne(ms); }
        catch (AbandonedMutexException) { return true; }   // previous owner died without releasing
    }

    static void Broadcast(string name)
    {
        uint msg = Native.RegisterWindowMessage(name);
        Native.SendMessageTimeout((IntPtr)0xFFFF, (int)msg, IntPtr.Zero, IntPtr.Zero, 2, 1500, out _);
    }

    internal static void StartWatchdog()
    {
        try
        {
            string exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;
            Process.Start(new ProcessStartInfo(exe, "--watchdog " + Environment.ProcessId)
            { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (Exception ex) { Engine.Log("watchdog spawn failed: " + ex.Message); }
    }

    // --watchdog <pid>: wait for the main process, then undo its leftovers if it did not exit cleanly.
    static void RunWatchdog(string[] args)
    {
        int at = Array.IndexOf(args, "--watchdog");
        if (at < 0 || at + 1 >= args.Length || !int.TryParse(args[at + 1], out int pid) || pid <= 0) return;
        try { using var p = Process.GetProcessById(pid); p.WaitForExit(); } catch { }

        bool clean = File.Exists(CleanFlag);
        var action = WatchdogPolicy.Decide(clean, Engine.TaskbarFound(), Engine.TaskbarClipped());
        if (action == WatchdogAction.Nothing) return;
        Engine.EmergencyRestore();
        Engine.Log("watchdog: pid " + pid + " ended without a clean restore; taskbar region cleared");
    }

    // --restore: works whether or not Task Edit is running.
    static void RunRestore(Mutex mutex, bool owned)
    {
        if (!owned)
        {
            // A running copy holds the taskbar region; ask it to quit and restore, then give it time.
            Engine.Log("restore: another instance is running, asking it to exit");
            try { Broadcast("TaskEdit.Restore.2"); } catch { }
            for (int i = 0; i < 40 && !owned; i++) { Thread.Sleep(150); owned = TryOwn(mutex, 0); }

            if (!owned)
            {
                Engine.Log("restore: instance did not exit, terminating it");
                foreach (var p in Process.GetProcessesByName("TaskEdit"))
                    if (p.Id != Environment.ProcessId) { try { p.Kill(); } catch { } }
                Thread.Sleep(700);
                owned = TryOwn(mutex, 2000);
            }
        }

        var cfg = AppConfig.Load();
        var state = new RestoreState(Engine.TaskbarFound(), Engine.TaskbarClipped(), cfg.ClockPolicySetByUs && Engine.ClockHidden());
        var plan = RestorePolicy.Decide(state);
        Engine.Log("restore: taskbarFound=" + state.TaskbarFound + " clipped=" + state.TaskbarClipped +
                   " clockHiddenByUs=" + state.ClockHiddenByUs + " -> clearRegion=" + plan.ClearRegion +
                   " clearClock=" + plan.ClearClock + " restartExplorer=" + plan.RestartExplorer);

        if (plan.ClearRegion) Engine.EmergencyRestore();
        if (plan.ClearClock) { Engine.SetClockHidden(false); cfg.ClockPolicySetByUs = false; cfg.Save(); }
        if (plan.RestartExplorer) Engine.HardRestore();

        if (owned) { try { mutex.ReleaseMutex(); } catch { } }
    }
}
