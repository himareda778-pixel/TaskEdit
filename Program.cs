using System.Windows.Forms;
namespace TaskEdit;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Engine.Log("TaskEdit 2.1.0 starting" + (args.Length > 0 ? " args=" + string.Join(' ', args) : ""));
        using var mutex = new Mutex(true, "Global\\TaskEdit.Single", out bool first);
        if (!first)
        {
            // already running: ask that instance to open its settings instead of dying silently
            try
            {
                uint msg = Native.RegisterWindowMessage("TaskEdit.ShowSettings.2");
                Native.SendMessageTimeout((IntPtr)0xFFFF, (int)msg, IntPtr.Zero, IntPtr.Zero, 2, 1500, out _);
            }
            catch { }
            return;
        }
        var cfg = AppConfig.Load();
        if (args.Contains("--restore"))
        {
            if (Engine.ClockHidden() && cfg.ClockPolicySetByUs) Engine.SetClockHidden(false);
            Engine.HardRestore(); return;
        }
        ApplicationConfiguration.Initialize();
        Engine.SetAutoStart(cfg.AutoStart);
        // clock off (default): set Windows' own "hide clock" once and restart Explorer so the icons re-flow
        if (!cfg.Cur.ShowClock && !Engine.ClockHidden())
        {
            Engine.SetClockHidden(true); cfg.ClockPolicySetByUs = true; cfg.Save();
            Engine.HardRestore(); Thread.Sleep(2500);
        }
        else if (cfg.Cur.ShowClock && Engine.ClockHidden() && cfg.ClockPolicySetByUs)
        {
            Engine.SetClockHidden(false); cfg.ClockPolicySetByUs = false; cfg.Save();
            Engine.HardRestore(); Thread.Sleep(2500);
        }
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (s, e) => { Engine.EmergencyRestore(); try { File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit", "error.txt"), e.Exception.ToString()); } catch { } };
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Engine.EmergencyRestore();
        bool bg = args.Contains("--background");
        Application.Run(new MainForm(cfg, !bg));
    }
}
