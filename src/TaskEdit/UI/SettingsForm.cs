using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using TaskEdit.Core;
using TaskEdit.Diagnostics;
using TaskEdit.Render;
using TaskEdit.Shell;

namespace TaskEdit.UI
{
    /// <summary>
    /// The settings window. Every control takes its range from a capability measured at startup, shows the
    /// value that was actually applied, and the preview is drawn by the same renderer as the bar from the
    /// same layout, so it cannot disagree with what is on screen.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private readonly AppHost _host;
        private readonly TabControl _tabs = new TabControl();
        private readonly PictureBox _preview = new PictureBox();
        private readonly TextBox _statusBox = new TextBox();
        private readonly Timer _statusTimer = new Timer();
        private readonly Label _previewNote = new Label();
        private bool _building;

        public SettingsForm(AppHost host)
        {
            _host = host;
            Text = "Task Edit";
            Width = 760;
            Height = 700;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Icon = host.LoadIcon();
            MinimumSize = new Size(620, 520);

            _tabs.Dock = DockStyle.Fill;
            _tabs.TabPages.Add(BuildLookPage());
            _tabs.TabPages.Add(BuildElementsPage());
            _tabs.TabPages.Add(BuildSystemPage());
            _tabs.TabPages.Add(BuildStatusPage());
            Controls.Add(_tabs);

            _statusTimer.Interval = 1000;
            _statusTimer.Tick += delegate { if (_tabs.SelectedIndex == 3) RefreshStatus(); };
            _statusTimer.Start();
            UpdatePreview();
        }

        // ---------------- appearance ----------------

        private TabPage BuildLookPage()
        {
            var page = new TabPage("Appearance");
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(8) };

            _preview.Width = 700;
            _preview.Height = 96;
            _preview.SizeMode = PictureBoxSizeMode.Zoom;
            _preview.BorderStyle = BorderStyle.FixedSingle;
            _previewNote.AutoSize = true;
            _previewNote.ForeColor = Color.DimGray;
            _previewNote.Text = "preview: the same renderer and the same layout as the bar, scaled to fit";
            flow.Controls.Add(_preview);
            flow.Controls.Add(_previewNote);

            var caps = _host.Capabilities;
            var look = _host.Settings.Current;
            var heightRange = CapabilityRanges.Height(caps);
            var iconRange = CapabilityRanges.IconSize(caps, look.Height);
            var gapRange = CapabilityRanges.IconGap(caps, look.Height);
            var radiusRange = CapabilityRanges.CornerRadius(caps, look.Height);
            var padRange = CapabilityRanges.Padding(caps, look.Height);
            var edgeRange = CapabilityRanges.EdgeMargin(caps);
            var widthRange = CapabilityRanges.Width(caps, look.EdgeMargin);

            flow.Controls.Add(Slider("Bar height", heightRange, look.Height, v =>
            {
                _host.Settings.Current.Height = v;
                _host.SettingsChanged("height changed");
            }, "px"));
            flow.Controls.Add(Slider("Icon size", iconRange, look.IconSize, v =>
            {
                _host.Settings.Current.IconSize = v;
                _host.SettingsChanged("icon size changed");
            }, "px"));
            flow.Controls.Add(Slider("Icon spacing", gapRange, look.IconGap, v =>
            {
                _host.Settings.Current.IconGap = v;
                _host.SettingsChanged("spacing changed");
            }, "px"));
            flow.Controls.Add(Slider("Corner roundness", radiusRange, look.CornerRadius, v =>
            {
                _host.Settings.Current.CornerRadius = v;
                _host.SettingsChanged("corner radius changed");
            }, "px"));
            flow.Controls.Add(Slider("Inner padding", padRange, look.Padding, v =>
            {
                _host.Settings.Current.Padding = v;
                _host.SettingsChanged("padding changed");
            }, "px"));
            flow.Controls.Add(Slider("Distance from the screen edge", edgeRange, look.EdgeMargin, v =>
            {
                _host.Settings.Current.EdgeMargin = v;
                _host.SettingsChanged("edge margin changed");
            }, "px"));
            flow.Controls.Add(Slider("Bar width (0 = fit the content)", widthRange, look.Width, v =>
            {
                _host.Settings.Current.Width = v;
                _host.SettingsChanged("width changed");
            }, "px"));
            flow.Controls.Add(Slider("Transparency", CapabilityRanges.Opacity(), look.Opacity, v =>
            {
                _host.Settings.Current.Opacity = v;
                _host.SettingsChanged("opacity changed");
            }, "% opaque"));

            var colorRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            colorRow.Controls.Add(new Label { Text = "Bar colour", AutoSize = true, Width = 150, Padding = new Padding(0, 6, 0, 0) });
            var colorBox = new TextBox { Text = look.Color, Width = 90 };
            var swatch = new Panel { Width = 32, Height = 22, BackColor = ParseColor(look.Color), BorderStyle = BorderStyle.FixedSingle };
            colorBox.TextChanged += delegate
            {
                if (_building) return;
                _host.Settings.Current.Color = colorBox.Text;
                swatch.BackColor = ParseColor(colorBox.Text);
                _host.SettingsChanged("colour changed");
            };
            colorRow.Controls.Add(colorBox);
            colorRow.Controls.Add(swatch);
            colorRow.Controls.Add(new Label { Text = "  (type a hex colour, e.g. #15171E)", AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 6, 0, 0) });
            flow.Controls.Add(colorRow);

            flow.Controls.Add(Check("Blur behind the bar", string.Equals(look.Effect, "Blur", StringComparison.OrdinalIgnoreCase),
                v =>
                {
                    _host.Settings.Current.Effect = v ? "Blur" : "Solid";
                    _host.SettingsChanged("effect changed");
                }, caps.BlurSupported, caps.BlurSupported ? "measured: " + caps.BlurNote : "not available on this machine: " + caps.BlurNote));

            scroll.Controls.Add(flow);
            page.Controls.Add(scroll);
            return page;
        }

        private static Color ParseColor(string text)
        {
            var c = ColorMath.Parse(text, ColorMath.DefaultBarColor());
            return Color.FromArgb(c.R, c.G, c.B);
        }

        // ---------------- elements ----------------

        private TabPage BuildElementsPage()
        {
            var page = new TabPage("Elements");
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(8) };
            var look = _host.Settings.Current;

            flow.Controls.Add(Section("In the centre bar"));
            flow.Controls.Add(Check("Windows button", look.ShowStart, v => { _host.Settings.Current.ShowStart = v; _host.SettingsChanged("start button toggled"); }));
            flow.Controls.Add(Check("Search", look.ShowSearch, v => { _host.Settings.Current.ShowSearch = v; _host.SettingsChanged("search button toggled"); }));
            flow.Controls.Add(Check("Pinned apps", look.ShowPinned, v => { _host.Settings.Current.ShowPinned = v; _host.SettingsChanged("pinned group toggled"); }));
            flow.Controls.Add(Check("Open apps", look.ShowRunning, v => { _host.Settings.Current.ShowRunning = v; _host.SettingsChanged("running group toggled"); }));

            var orderRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            orderRow.Controls.Add(new Label { Text = "Order", AutoSize = true, Width = 150, Padding = new Padding(0, 6, 0, 0) });
            var orderBox = new TextBox { Text = look.Order, Width = 320 };
            orderBox.TextChanged += delegate
            {
                if (_building) return;
                _host.Settings.Current.Order = orderBox.Text;
                _host.SettingsChanged("element order changed");
            };
            orderRow.Controls.Add(orderBox);
            orderRow.Controls.Add(new Label { Text = "  e.g. start,search,pinned,running", AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 6, 0, 0) });
            flow.Controls.Add(orderRow);

            var alignRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            alignRow.Controls.Add(new Label { Text = "Alignment", AutoSize = true, Width = 150, Padding = new Padding(0, 6, 0, 0) });
            var align = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
            align.Items.AddRange(new object[] { "Center", "Start", "End" });
            align.SelectedItem = look.Align;
            align.SelectedIndexChanged += delegate
            {
                if (_building) return;
                _host.Settings.Current.Align = align.SelectedItem.ToString();
                _host.SettingsChanged("alignment changed");
            };
            alignRow.Controls.Add(align);
            flow.Controls.Add(alignRow);

            flow.Controls.Add(Section("In the right capsule"));
            flow.Controls.Add(Check("Show the capsule", look.ShowCapsule, v => { _host.Settings.Current.ShowCapsule = v; _host.SettingsChanged("capsule toggled"); }));
            flow.Controls.Add(Check("Network", look.ShowNetwork, v => { _host.Settings.Current.ShowNetwork = v; _host.SettingsChanged("network indicator toggled"); }));
            flow.Controls.Add(Check("Volume", look.ShowVolume, v => { _host.Settings.Current.ShowVolume = v; _host.SettingsChanged("volume indicator toggled"); }));
            flow.Controls.Add(Check("Notifications", look.ShowNotifications, v => { _host.Settings.Current.ShowNotifications = v; _host.SettingsChanged("notifications button toggled"); }));
            flow.Controls.Add(Check("Tray settings shortcut", look.ShowTraySettings, v => { _host.Settings.Current.ShowTraySettings = v; _host.SettingsChanged("tray shortcut toggled"); }));
            flow.Controls.Add(new Label
            {
                AutoSize = true,
                MaximumSize = new Size(660, 0),
                ForeColor = Color.DimGray,
                Text = "Windows does not let a program put other programs' tray icons in its own window; the icons belong to Explorer. " +
                       "The capsule therefore shows its own live network and volume readings, and the tray shortcut opens the Windows page where those icons are chosen."
            });

            scroll.Controls.Add(flow);
            page.Controls.Add(scroll);
            return page;
        }

        // ---------------- system ----------------

        private TabPage BuildSystemPage()
        {
            var page = new TabPage("System");
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(8) };
            var look = _host.Settings.Current;

            flow.Controls.Add(Check("Hide the Windows taskbar while Task Edit runs", look.HideWindowsTaskbar,
                v => { _host.Settings.Current.HideWindowsTaskbar = v; _host.SettingsChanged("taskbar visibility changed"); }));
            flow.Controls.Add(Check("Keep the bar above other windows", look.TopMost,
                v => { _host.Settings.Current.TopMost = v; _host.SettingsChanged("topmost changed"); }));

            var autoState = Autostart.Status();
            flow.Controls.Add(Check("Start with Windows", autoState.Enabled, v =>
            {
                var result = v ? Autostart.Enable() : Autostart.Disable();
                _host.Settings.Current.AutoStart = Autostart.Status().Enabled;
                SettingLedger.Record("AutoStart", "schtasks /Create or HKCU Run", result.Ok, result.Note);
                _host.SaveSettings("autostart changed");
                RefreshStatus();
            }, true, "measured now: " + autoState));

            var monitorRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            monitorRow.Controls.Add(new Label { Text = "Screen", AutoSize = true, Width = 150, Padding = new Padding(0, 6, 0, 0) });
            var monitor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 320 };
            for (int i = 0; i < Screen.AllScreens.Length; i++)
            {
                var s = Screen.AllScreens[i];
                monitor.Items.Add("Screen " + (i + 1) + ": " + s.Bounds.Width + "x" + s.Bounds.Height + (s.Primary ? " (main)" : ""));
            }
            if (look.Monitor >= 0 && look.Monitor < monitor.Items.Count) monitor.SelectedIndex = look.Monitor;
            monitor.SelectedIndexChanged += delegate
            {
                if (_building) return;
                _host.Settings.Current.Monitor = monitor.SelectedIndex;
                _host.RefreshCapabilities();
                _host.SettingsChanged("screen changed");
            };
            monitorRow.Controls.Add(monitor);
            flow.Controls.Add(monitorRow);

            flow.Controls.Add(Section("Profiles"));
            var profileRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            var profile = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
            foreach (var key in _host.Settings.Profiles.Keys) profile.Items.Add(key);
            profile.SelectedItem = _host.Settings.ActiveProfile;
            profile.SelectedIndexChanged += delegate
            {
                if (_building) return;
                _host.Settings.ActiveProfile = profile.SelectedItem.ToString();
                _host.SettingsChanged("profile switched");
                _host.SaveSettings("profile switched");
                Rebuild();
            };
            profileRow.Controls.Add(profile);

            var saveAs = new Button { Text = "Save as\u2026", AutoSize = true };
            saveAs.Click += delegate
            {
                var name = Prompt.Show("Name for this profile", "Profile", _host.Settings.ActiveProfile + " copy");
                if (string.IsNullOrWhiteSpace(name)) return;
                _host.Settings.Profiles[name] = _host.Settings.Current.Clone();
                _host.Settings.ActiveProfile = name;
                _host.SaveSettings("profile saved");
                Rebuild();
            };
            profileRow.Controls.Add(saveAs);

            var delete = new Button { Text = "Delete", AutoSize = true };
            delete.Click += delegate
            {
                if (_host.Settings.Profiles.Count <= 1) return;
                _host.Settings.Profiles.Remove(_host.Settings.ActiveProfile);
                foreach (var key in _host.Settings.Profiles.Keys) { _host.Settings.ActiveProfile = key; break; }
                _host.SaveSettings("profile deleted");
                _host.SettingsChanged("profile deleted");
                Rebuild();
            };
            profileRow.Controls.Add(delete);

            var reset = new Button { Text = "Reset this profile", AutoSize = true };
            reset.Click += delegate
            {
                if (MessageBox.Show("Put every look setting back to its default?", "Task Edit", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                _host.Settings.Profiles[_host.Settings.ActiveProfile] = new BarSettings();
                _host.SaveSettings("profile reset");
                _host.SettingsChanged("profile reset");
                Rebuild();
            };
            profileRow.Controls.Add(reset);
            flow.Controls.Add(profileRow);

            flow.Controls.Add(Section("Tools"));
            var toolsRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            var selfTest = new Button { Text = "Run the self-test", AutoSize = true };
            selfTest.Click += delegate { _host.RunSelfTestInteractive(); };
            toolsRow.Controls.Add(selfTest);

            var restore = new Button { Text = "Bring the Windows taskbar back", AutoSize = true };
            restore.Click += delegate { _host.RestoreWindowsTaskbar(); Rebuild(); };
            toolsRow.Controls.Add(restore);

            var openLog = new Button { Text = "Open the log folder", AutoSize = true };
            openLog.Click += delegate { ShellActions.OpenUri(Log.Directory); };
            toolsRow.Controls.Add(openLog);

            var openSettings = new Button { Text = "Open the settings folder", AutoSize = true };
            openSettings.Click += delegate { ShellActions.OpenUri(System.IO.Path.GetDirectoryName(_host.SettingsPath)); };
            toolsRow.Controls.Add(openSettings);
            flow.Controls.Add(toolsRow);

            var exit = new Button { Text = "Exit Task Edit", AutoSize = true };
            exit.Click += delegate { _host.Exit(); };
            flow.Controls.Add(exit);

            scroll.Controls.Add(flow);
            page.Controls.Add(scroll);
            return page;
        }

        // ---------------- status ----------------

        private TabPage BuildStatusPage()
        {
            var page = new TabPage("Status");
            _statusBox.Multiline = true;
            _statusBox.ReadOnly = true;
            _statusBox.ScrollBars = ScrollBars.Both;
            _statusBox.WordWrap = false;
            _statusBox.Dock = DockStyle.Fill;
            _statusBox.Font = new Font("Consolas", 9f);
            page.Controls.Add(_statusBox);
            RefreshStatus();
            return page;
        }

        private void RefreshStatus()
        {
            var caps = _host.Capabilities;
            var look = _host.Settings.Current;
            var applied = SettingsRules.Apply(look, caps);
            var sb = new System.Text.StringBuilder();

            sb.AppendLine("TASK EDIT " + typeof(SettingsForm).Assembly.GetName().Version);
            sb.AppendLine("os            : " + caps.OsVersion);
            sb.AppendLine("screen        : " + caps.ScreenWidth + "x" + caps.ScreenHeight + " at " + caps.Dpi + " dpi, " + caps.MonitorCount + " screen(s)");
            sb.AppendLine("windows taskbar: " + (RealTaskbar.IsVisible() ? "visible" : "hidden") +
                          " (height " + caps.TaskbarHeight + "px, auto-hide " + (AppBarRegistration.IsAutoHideOn() ? "on" : "off") + ")");
            sb.AppendLine("bar window    : " + (_host.Bar != null && _host.Bar.Layout != null ? _host.Bar.Layout.Bar.ToString() : "not created"));
            sb.AppendLine("settings file : " + _host.SettingsPath);
            sb.AppendLine("settings note : " + (_host.LoadNote ?? ""));
            sb.AppendLine("log           : " + Log.FilePath);
            sb.AppendLine("blur          : " + (caps.BlurSupported ? "available" : "unavailable") + " (" + caps.BlurNote + ")");
            sb.AppendLine("autostart     : " + Autostart.Status());
            sb.AppendLine("indicators    : " + SystemIndicators.Read().Describe());
            sb.AppendLine();
            sb.AppendLine("applied values (and what was refused):");
            sb.AppendLine("  height " + applied.Applied.Height + "  icon " + applied.Applied.IconSize + "  gap " + applied.Applied.IconGap +
                          "  radius " + applied.Applied.CornerRadius + "  padding " + applied.Applied.Padding +
                          "  edge " + applied.Applied.EdgeMargin + "  width " + (applied.Applied.Width == 0 ? "auto" : applied.Applied.Width.ToString()) +
                          "  opacity " + applied.Applied.Opacity + "%  effect " + applied.Applied.Effect);
            if (applied.AnyAdjustment) sb.AppendLine("  adjusted: " + applied.Summary());
            sb.AppendLine();
            if (_host.Bar != null && _host.Bar.Layout != null)
            {
                sb.AppendLine("layout        : " + _host.Bar.Layout.Describe());
                foreach (var w in _host.Bar.Layout.Warnings) sb.AppendLine("  warning: " + w);
                sb.AppendLine("open windows  : " + _host.Bar.Running.Count + "   pinned: " + _host.Bar.Pinned.Count);
                sb.AppendLine();
            }
            sb.AppendLine("what was applied, and what the system said back:");
            sb.AppendLine(SettingLedger.Report(40));

            string text = sb.ToString();
            if (_statusBox.Text != text) _statusBox.Text = text;
        }

        public void ShowReport(SelfTestReport report)
        {
            if (report == null) return;
            _statusTimer.Stop();
            _tabs.SelectedIndex = 3;
            _statusBox.Text = report.Text + Environment.NewLine + "---------------- recent API results ----------------" + Environment.NewLine + SettingLedger.Report(60);
        }

        private void UpdatePreview()
        {
            try
            {
                if (_host.Bar == null || _host.Bar.Layout == null || _host.Bar.Applied == null) return;
                var state = new BarRenderState
                {
                    Layout = _host.Bar.Layout,
                    Look = _host.Bar.Applied,
                    Background = ParseColor(_host.Bar.Applied.Color),
                    Glyph = Color.White,
                    Indicators = _host.Bar.Indicators,
                    IconFor = null
                };
                var bg = ColorMath.WithOpacity(ColorMath.Parse(_host.Bar.Applied.Color, ColorMath.DefaultBarColor()), _host.Bar.Applied.Opacity);
                var glyph = ColorMath.GlyphColor(bg);
                state.Background = Color.FromArgb(bg.A, bg.R, bg.G, bg.B);
                state.Glyph = Color.FromArgb(glyph.A, glyph.R, glyph.G, glyph.B);
                using (var bmp = BarRenderer.Render(state))
                {
                    var old = _preview.Image;
                    _preview.Image = new Bitmap(bmp);
                    if (old != null) old.Dispose();
                }
            }
            catch (Exception ex)
            {
                Log.Error("preview render failed", ex);
            }
        }

        // ---------------- small builders ----------------

        private Control Slider(string label, Range range, int value, Action<int> setter, string unit)
        {
            var row = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            var name = new Label { Text = label, AutoSize = false, Width = 210, Padding = new Padding(0, 8, 0, 0) };
            var valueLabel = new Label { Text = value + " " + unit, AutoSize = false, Width = 90, Padding = new Padding(0, 8, 0, 0) };
            var track = new TrackBar
            {
                Minimum = range.Min,
                Maximum = range.Max,
                Value = Math.Max(range.Min, Math.Min(range.Max, value)),
                TickFrequency = Math.Max(1, (range.Max - range.Min) / 10),
                LargeChange = Math.Max(1, (range.Max - range.Min) / 20),
                SmallChange = 1,
                Width = 300,
                Height = 40
            };
            var why = new Label { Text = range.Min + "-" + range.Max + ": " + range.Why, AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 12, 0, 0) };
            track.ValueChanged += delegate
            {
                if (_building) return;
                valueLabel.Text = track.Value + " " + unit;
                setter(track.Value);
                UpdatePreview();
                RefreshStatus();
            };
            row.Controls.Add(name);
            row.Controls.Add(track);
            row.Controls.Add(valueLabel);
            row.Controls.Add(why);
            return row;
        }

        private Control Check(string label, bool value, Action<bool> setter, bool enabled = true, string note = null)
        {
            var row = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            var box = new CheckBox { Text = label, Checked = value, AutoSize = true, Enabled = enabled, Padding = new Padding(0, 4, 0, 0) };
            box.CheckedChanged += delegate
            {
                if (_building) return;
                setter(box.Checked);
                UpdatePreview();
                RefreshStatus();
            };
            row.Controls.Add(box);
            if (!string.IsNullOrEmpty(note))
                row.Controls.Add(new Label { Text = "  " + note, AutoSize = true, ForeColor = enabled ? Color.DimGray : Color.Firebrick, Padding = new Padding(0, 7, 0, 0) });
            return row;
        }

        private static Control Section(string text)
        {
            return new Label { Text = text, AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Padding = new Padding(0, 12, 0, 4) };
        }

        private void Rebuild()
        {
            _building = true;
            try
            {
                int index = _tabs.SelectedIndex;
                if (_preview.Parent != null) _preview.Parent.Controls.Remove(_preview);
                if (_statusBox.Parent != null) _statusBox.Parent.Controls.Remove(_statusBox);
                _tabs.TabPages.Clear();
                _tabs.TabPages.Add(BuildLookPage());
                _tabs.TabPages.Add(BuildElementsPage());
                _tabs.TabPages.Add(BuildSystemPage());
                _tabs.TabPages.Add(BuildStatusPage());
                _tabs.SelectedIndex = Math.Max(0, Math.Min(3, index));
                UpdatePreview();
            }
            finally
            {
                _building = false;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _statusTimer.Stop();
            if (_preview.Image != null) _preview.Image.Dispose();
            base.OnFormClosed(e);
        }
    }

    /// <summary>One-line text prompt for naming a profile.</summary>
    internal static class Prompt
    {
        public static string Show(string text, string caption, string initial)
        {
            using (var form = new Form())
            {
                form.Text = caption;
                form.Width = 380;
                form.Height = 150;
                form.StartPosition = FormStartPosition.CenterParent;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                var label = new Label { Text = text, Left = 12, Top = 12, Width = 340, AutoSize = false };
                var box = new TextBox { Left = 12, Top = 38, Width = 340, Text = initial ?? "" };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 200, Top = 70, Width = 70 };
                var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 282, Top = 70, Width = 70 };
                form.Controls.Add(label);
                form.Controls.Add(box);
                form.Controls.Add(ok);
                form.Controls.Add(cancel);
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                return form.ShowDialog() == DialogResult.OK ? box.Text.Trim() : null;
            }
        }
    }
}
