using System;
using System.Windows.Forms;

namespace TaskEdit.Setup
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool quiet = Has(args, "--quiet");
            // a running exe cannot delete its own folder, so an uninstall started from the install folder
            // hands over to a copy in the temp folder and exits
            if (Has(args, "--uninstall") && !Has(args, "--from-temp") && RunningFromInstallFolder())
            {
                var temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TaskEdit-Uninstall.exe");
                try
                {
                    System.IO.File.Copy(Application.ExecutablePath, temp, true);
                    var psi = new System.Diagnostics.ProcessStartInfo(temp,
                        "--uninstall --from-temp" + (quiet ? " --quiet" : "") + (Has(args, "--purge-data") ? " --purge-data" : ""));
                    psi.UseShellExecute = true;
                    System.Diagnostics.Process.Start(psi);
                    return 0;
                }
                catch (Exception) { }
            }
            if (Has(args, "--uninstall"))
            {
                var result = Installer.Uninstall(Has(args, "--purge-data"));
                if (!quiet) Show(result, true);
                return result.Ok ? 0 : 1;
            }
            if (Has(args, "--install"))
            {
                var result = Installer.Install(Has(args, "--startup"), !quiet && Has(args, "--launch"));
                if (!quiet) Show(result, false);
                return result.Ok ? 0 : 1;
            }

            Application.Run(new SetupForm());
            return 0;
        }

        private static void Show(InstallResult result, bool uninstalling)
        {
            MessageBox.Show(result.Summary + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, result.Steps.ToArray()),
                "Task Edit", MessageBoxButtons.OK, result.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        private static bool RunningFromInstallFolder()
        {
            try
            {
                var exe = System.IO.Path.GetFullPath(Application.ExecutablePath);
                var dir = System.IO.Path.GetFullPath(Installer.InstallDir);
                return exe.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        private static bool Has(string[] args, string flag)
        {
            foreach (var a in args) if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
