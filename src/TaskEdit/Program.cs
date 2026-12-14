using System;
using System.Threading;
using System.Windows.Forms;
using TaskEdit.Core;
using TaskEdit.Diagnostics;
using TaskEdit.Native;
using TaskEdit.Shell;
using TaskEdit.UI;

namespace TaskEdit
{
    internal static class Program
    {
        private const string MutexName = "Local\\TaskEdit.SingleInstance.v1";

        [STAThread]
        private static int Main(string[] args)
        {
            if (HasFlag(args, "--watchdog")) return Watchdog.Run(IntArg(args, "--watchdog"));
            if (HasFlag(args, "--restore"))
            {
                var restore = SystemStateGuard.RestoreNow("--restore was run");
                Log.Info("--restore: " + restore);
                return restore.Ok ? 0 : 1;
            }
            if (HasFlag(args, "--autostart-on"))
            {
                var on = Autostart.Enable();
                Log.Info("--autostart-on: " + on);
                return on.Ok ? 0 : 1;
            }
            if (HasFlag(args, "--autostart-off"))
            {
                var off = Autostart.Disable();
                Log.Info("--autostart-off: " + off);
                return off.Ok ? 0 : 1;
            }
            if (HasFlag(args, "--version"))
            {
                Log.Info("Task Edit " + typeof(Program).Assembly.GetName().Version);
                return 0;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool created;
            using (var mutex = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    // one bar only: ask the running copy to open its settings
                    uint message = Native.Native.RegisterWindowMessage("TaskEditActivate");
                    Native.Native.PostMessage(Native.Native.HWND_BROADCAST, message, IntPtr.Zero, IntPtr.Zero);
                    Log.Info("another copy is already running, asked it to show its settings");
                    return 0;
                }

                var host = new AppHost();
                var context = new ApplicationContext();
                host.Context = context;
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    Log.Error("unhandled UI exception", e.Exception);
                    SettingLedger.Fail("Unhandled", "Application.ThreadException", e.Exception.Message);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    var ex = e.ExceptionObject as Exception;
                    Log.Error("unhandled exception", ex);
                    SystemStateGuard.RestoreNow("the app crashed");
                };

                bool selfTest = HasFlag(args, "--self-test");
                try
                {
                    host.Start();
                    if (selfTest)
                    {
                        var report = SelfTest.Run(host);
                        host.Shutdown("self-test finished");
                        return report.ExitCode;
                    }
                    Application.Run(context);
                }
                catch (Exception ex)
                {
                    Log.Error("startup failed", ex);
                    SystemStateGuard.RestoreNow("startup failed");
                    MessageBox.Show("Task Edit could not start: " + ex.Message + Environment.NewLine +
                        "The log is in " + Log.Directory, "Task Edit", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 2;
                }
                finally
                {
                    host.Shutdown("the message loop ended");
                }
            }
            return 0;
        }

        private static bool HasFlag(string[] args, string flag)
        {
            foreach (var a in args)
                if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static int IntArg(string[] args, string flag)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    int value;
                    if (int.TryParse(args[i + 1], out value)) return value;
                }
            return 0;
        }
    }
}
