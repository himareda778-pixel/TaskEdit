using System.Runtime.InteropServices;
namespace WasatBar;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, "Global\\WasatBar.Single", out bool first);
        if (!first) return;
        if (args.Contains("--restore")) { Engine.HardRestore(); return; }
        ApplicationConfiguration.Initialize();
        var cfg = AppConfig.Load();
        Engine.SetAutoStart(cfg.AutoStart);
        bool bg = args.Contains("--background");
        Application.Run(new MainForm(cfg, !bg));
    }
}
