using System;
using System.Drawing;
using System.Windows.Forms;

namespace TaskEdit.Setup
{
    /// <summary>The one window the installer shows: what will happen, one button, and the steps it took.</summary>
    internal sealed class SetupForm : Form
    {
        private readonly Label _state = new Label();
        private readonly CheckBox _startWithWindows = new CheckBox();
        private readonly CheckBox _launchNow = new CheckBox();
        private readonly CheckBox _deleteData = new CheckBox();
        private readonly Button _install = new Button();
        private readonly Button _uninstall = new Button();
        private readonly TextBox _log = new TextBox();

        public SetupForm()
        {
            Text = "Task Edit " + Payload.Version;
            Width = 620;
            Height = 520;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            var title = new Label
            {
                Text = "Task Edit",
                Font = new Font("Segoe UI", 16f, FontStyle.Bold),
                Left = 20,
                Top = 16,
                AutoSize = true
            };
            var subtitle = new Label
            {
                Text = "A taskbar of your own: one centred bar for Start, search, pinned and open apps, and a capsule on the right for the live indicators.",
                Left = 22,
                Top = 54,
                Width = 570,
                Height = 40
            };
            _state.Left = 22;
            _state.Top = 100;
            _state.Width = 570;
            _state.Height = 60;
            _state.Text = Installer.Describe();

            _startWithWindows.Text = "Start Task Edit when Windows starts";
            _startWithWindows.Checked = true;
            _startWithWindows.Left = 22;
            _startWithWindows.Top = 166;
            _startWithWindows.Width = 400;

            _launchNow.Text = "Open Task Edit after installing";
            _launchNow.Checked = true;
            _launchNow.Left = 22;
            _launchNow.Top = 190;
            _launchNow.Width = 400;

            _install.Text = Installer.IsInstalled() ? "Install this version over it" : "Install";
            _install.Left = 22;
            _install.Top = 220;
            _install.Width = 200;
            _install.Height = 34;
            _install.Click += delegate { DoInstall(); };

            _deleteData.Text = "When removing: also delete my settings and logs";
            _deleteData.Checked = false;
            _deleteData.Left = 22;
            _deleteData.Top = 268;
            _deleteData.Width = 400;

            _uninstall.Text = "Remove Task Edit";
            _uninstall.Left = 22;
            _uninstall.Top = 292;
            _uninstall.Width = 200;
            _uninstall.Height = 34;
            _uninstall.Click += delegate { DoUninstall(); };

            _log.Left = 22;
            _log.Top = 336;
            _log.Width = 570;
            _log.Height = 130;
            _log.Multiline = true;
            _log.ReadOnly = true;
            _log.ScrollBars = ScrollBars.Vertical;
            _log.Font = new Font("Consolas", 8.5f);
            _log.Text = "Nothing has been changed yet." + Environment.NewLine +
                        "The installer only writes to your own account: no administrator password, and your settings and logs are kept unless you tick the box above.";

            Controls.Add(title);
            Controls.Add(subtitle);
            Controls.Add(_state);
            Controls.Add(_startWithWindows);
            Controls.Add(_launchNow);
            Controls.Add(_install);
            Controls.Add(_deleteData);
            Controls.Add(_uninstall);
            Controls.Add(_log);
        }

        private void DoInstall()
        {
            Cursor = Cursors.WaitCursor;
            _install.Enabled = false;
            try
            {
                var result = Installer.Install(_startWithWindows.Checked, _launchNow.Checked);
                Report(result);
                _state.Text = Installer.Describe();
                _install.Text = Installer.IsInstalled() ? "Install this version over it" : "Install";
            }
            finally
            {
                _install.Enabled = true;
                Cursor = Cursors.Default;
            }
        }

        private void DoUninstall()
        {
            string question = _deleteData.Checked
                ? "Remove Task Edit and delete your settings and logs?"
                : "Remove Task Edit and keep your settings and logs?";
            if (MessageBox.Show(question, "Task Edit", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            _uninstall.Enabled = false;
            try
            {
                var result = Installer.Uninstall(_deleteData.Checked);
                Report(result);
                _state.Text = Installer.Describe();
            }
            finally
            {
                _uninstall.Enabled = true;
                Cursor = Cursors.Default;
            }
        }

        private void Report(InstallResult result)
        {
            var text = result.Summary + Environment.NewLine + Environment.NewLine;
            foreach (var step in result.Steps) text += "  - " + step + Environment.NewLine;
            _log.Text = text;
        }
    }
}
