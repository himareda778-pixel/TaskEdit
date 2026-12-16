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
        /// <summary>The one place the release page is written down inside the program.</summary>
        public const string ReleasesUrl = "https://github.com/himareda778-pixel/TaskEdit/releases";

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
            Text = "Task Edit — إبراهيم رضا";
            Width = 760;
            Height = 700;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Icon = host.LoadIcon();
            MinimumSize = new Size(620, 520);
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;

            _tabs.Dock = DockStyle.Fill;
            _tabs.TabPages.Add(BuildLookPage());
            _tabs.TabPages.Add(BuildElementsPage());
            _tabs.TabPages.Add(BuildSystemPage());
            _tabs.TabPages.Add(BuildStatusPage());
            _tabs.TabPages.Add(BuildAboutPage());
            Controls.Add(_tabs);

            Resize += delegate { LayoutRows(); };
            LayoutRows();
            _statusTimer.Interval = 1000;
            _statusTimer.Tick += delegate { if (_tabs.SelectedIndex == 3) RefreshStatus(); };
            _statusTimer.Start();
            UpdatePreview();
        }

        // ---------------- appearance ----------------

        private TabPage BuildLookPage()
        {
            var page = new TabPage("المظهر");
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(8) };

            _preview.Width = 640;
            _preview.Height = 96;
            _preview.SizeMode = PictureBoxSizeMode.Zoom;
            _preview.BorderStyle = BorderStyle.FixedSingle;
            _previewNote.AutoSize = true;
            _previewNote.ForeColor = Color.DimGray;
            _previewNote.Text = "معاينة: نفس محرك الرسم ونفس التخطيط المستخدم في الشريط، مصغّرة لتناسب النافذة";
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

            flow.Controls.Add(Slider("ارتفاع الشريط", heightRange, look.Height, v =>
            {
                _host.Settings.Current.Height = v;
                _host.SettingsChanged("height changed");
            }, "بكسل"));
            flow.Controls.Add(Slider("حجم الأيقونات", iconRange, look.IconSize, v =>
            {
                _host.Settings.Current.IconSize = v;
                _host.SettingsChanged("icon size changed");
            }, "بكسل"));
            flow.Controls.Add(Slider("المسافة بين الأيقونات", gapRange, look.IconGap, v =>
            {
                _host.Settings.Current.IconGap = v;
                _host.SettingsChanged("spacing changed");
            }, "بكسل"));
            flow.Controls.Add(Slider("استدارة الحواف", radiusRange, look.CornerRadius, v =>
            {
                _host.Settings.Current.CornerRadius = v;
                _host.SettingsChanged("corner radius changed");
            }, "بكسل"));
            flow.Controls.Add(Slider("الحشو الداخلي", padRange, look.Padding, v =>
            {
                _host.Settings.Current.Padding = v;
                _host.SettingsChanged("padding changed");
            }, "بكسل"));
            flow.Controls.Add(Slider("المسافة من حافة الشاشة", edgeRange, look.EdgeMargin, v =>
            {
                _host.Settings.Current.EdgeMargin = v;
                _host.SettingsChanged("edge margin changed");
            }, "بكسل"));
            flow.Controls.Add(Slider("عرض الشريط (0 = على قد المحتوى)", widthRange, look.Width, v =>
            {
                _host.Settings.Current.Width = v;
                _host.SettingsChanged("width changed");
            }, "بكسل"));
            flow.Controls.Add(Slider("مستوى التعتيم", CapabilityRanges.Opacity(), look.Opacity, v =>
            {
                _host.Settings.Current.Opacity = v;
                _host.SettingsChanged("opacity changed");
            }, "% تعتيم"));

            var colorRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            colorRow.Controls.Add(new Label { Text = "لون الشريط", AutoSize = true, Width = 150, Padding = new Padding(0, 6, 0, 0) });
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
            colorRow.Controls.Add(new Label { Text = "(مثال #15171E)", AutoSize = true, MaximumSize = new Size(150, 0), ForeColor = Color.DimGray, Padding = new Padding(0, 6, 0, 0) });
            flow.Controls.Add(colorRow);

            flow.Controls.Add(Check("تمويه خلف الشريط", string.Equals(look.Effect, "Blur", StringComparison.OrdinalIgnoreCase),
                v =>
                {
                    _host.Settings.Current.Effect = v ? "Blur" : "Solid";
                    _host.SettingsChanged("effect changed");
                }, caps.BlurSupported, caps.BlurSupported ? "مقيس: " + caps.BlurNote : "غير متاح على هذا الجهاز: " + caps.BlurNote));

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
            var page = new TabPage("العناصر");
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(8) };
            var look = _host.Settings.Current;

            var modeRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            modeRow.Controls.Add(new Label { Text = "شكل الشريط", AutoSize = true, Width = 150, Padding = new Padding(0, 6, 0, 0) });
            var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
            mode.Items.Add("شريط واحد: قسم في النص وقسم على اليمين");
            mode.Items.Add("قسمان بفاصل: النص في وسط الشاشة، واليمين على قد الساعة");
            mode.SelectedIndex = string.Equals(look.LayoutMode, "split", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            mode.SelectedIndexChanged += delegate
            {
                if (_building) return;
                _host.Settings.Current.LayoutMode = mode.SelectedIndex == 1 ? "split" : "dock";
                _host.SettingsChanged("layout mode changed");
                Rebuild();
            };
            modeRow.Controls.Add(mode);
            flow.Controls.Add(modeRow);

            flow.Controls.Add(Check("إظهار الساعة في القسم الأيمن", look.ShowClock,
                v => { _host.Settings.Current.ShowClock = v; _host.SettingsChanged("clock toggled"); Rebuild(); }));
            flow.Controls.Add(Slider("حجم الساعة", CapabilityRanges.ClockSize(_host.Capabilities, look.Height), look.ClockSize,
                v => { _host.Settings.Current.ClockSize = v; _host.SettingsChanged("clock size changed"); }, "بكسل"));

            flow.Controls.Add(Section("في القسم الأوسط"));
            flow.Controls.Add(Check("زر ويندوز", look.ShowStart, v => { _host.Settings.Current.ShowStart = v; _host.SettingsChanged("start button toggled"); }));
            flow.Controls.Add(Check("البحث", look.ShowSearch, v => { _host.Settings.Current.ShowSearch = v; _host.SettingsChanged("search button toggled"); }));
            flow.Controls.Add(Check("التطبيقات المثبتة", look.ShowPinned, v => { _host.Settings.Current.ShowPinned = v; _host.SettingsChanged("pinned group toggled"); }));
            flow.Controls.Add(Check("التطبيقات المفتوحة", look.ShowRunning, v => { _host.Settings.Current.ShowRunning = v; _host.SettingsChanged("running group toggled"); }));

            var orderRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            orderRow.Controls.Add(new Label { Text = "الترتيب", AutoSize = true, Width = 150, Padding = new Padding(0, 6, 0, 0) });
            var orderBox = new TextBox { Text = look.Order, Width = 280 };
            orderBox.TextChanged += delegate
            {
                if (_building) return;
                _host.Settings.Current.Order = orderBox.Text;
                _host.SettingsChanged("element order changed");
            };
            orderRow.Controls.Add(orderBox);
            flow.Controls.Add(orderRow);

            var alignRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            alignRow.Controls.Add(new Label { Text = "المحاذاة", AutoSize = true, Width = 150, Padding = new Padding(0, 6, 0, 0) });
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

            flow.Controls.Add(Section("في القسم الأيمن"));
            flow.Controls.Add(Check("إظهار القسم الأيمن", look.ShowCapsule, v => { _host.Settings.Current.ShowCapsule = v; _host.SettingsChanged("capsule toggled"); }));
            flow.Controls.Add(Check("الشبكة", look.ShowNetwork, v => { _host.Settings.Current.ShowNetwork = v; _host.SettingsChanged("network indicator toggled"); }));
            flow.Controls.Add(Check("الصوت", look.ShowVolume, v => { _host.Settings.Current.ShowVolume = v; _host.SettingsChanged("volume indicator toggled"); }));
            flow.Controls.Add(Check("الإشعارات", look.ShowNotifications, v => { _host.Settings.Current.ShowNotifications = v; _host.SettingsChanged("notifications button toggled"); }));
            flow.Controls.Add(Check("اختصار إعدادات أيقونات التراي", look.ShowTraySettings, v => { _host.Settings.Current.ShowTraySettings = v; _host.SettingsChanged("tray shortcut toggled"); }));
            flow.Controls.Add(new Label
            {
                AutoSize = true,
                MaximumSize = new Size(520, 0),
                ForeColor = Color.DimGray,
                Text = "ويندوز لا يسمح لأي برنامج أن ينقل أيقونات التراي الخاصة بالبرامج الأخرى إلى نافذته، فهي ملك مستكشف الملفات. " +
                       "لذلك يعرض القسم الأيمن قراءات مباشرة للشبكة والصوت، وزر إعدادات التراي يفتح صفحة ويندوز التي تُختار منها تلك الأيقونات."
            });

            scroll.Controls.Add(flow);
            page.Controls.Add(scroll);
            return page;
        }

        // ---------------- system ----------------

        private TabPage BuildSystemPage()
        {
            var page = new TabPage("النظام");
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(8) };
            var look = _host.Settings.Current;

            flow.Controls.Add(Check("إخفاء شريط مهام ويندوز أثناء تشغيل البرنامج", look.HideWindowsTaskbar,
                v => { _host.Settings.Current.HideWindowsTaskbar = v; _host.SettingsChanged("taskbar visibility changed"); }));
            flow.Controls.Add(Check("إبقاء الشريط فوق باقي النوافذ", look.TopMost,
                v => { _host.Settings.Current.TopMost = v; _host.SettingsChanged("topmost changed"); }));

            var autoState = Autostart.Status();
            flow.Controls.Add(Check("التشغيل مع بداية ويندوز", autoState.Enabled, v =>
            {
                var result = v ? Autostart.Enable() : Autostart.Disable();
                _host.Settings.Current.AutoStart = Autostart.Status().Enabled;
                SettingLedger.Record("AutoStart", "schtasks /Create or HKCU Run", result.Ok, result.Note);
                _host.SaveSettings("autostart changed");
                RefreshStatus();
            }, true, "مقيس الآن: " + autoState));

            var monitorRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            monitorRow.Controls.Add(new Label { Text = "الشاشة", AutoSize = true, Width = 150, Padding = new Padding(0, 6, 0, 0) });
            var monitor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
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

            flow.Controls.Add(Section("ملفات الإعدادات"));
            var profileRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            var profile = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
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

            var saveAs = new Button { Text = "حفظ باسم\u2026", AutoSize = true };
            saveAs.Click += delegate
            {
                var name = Prompt.Show("اسم الملف", "ملف الإعدادات", _host.Settings.ActiveProfile + " copy");
                if (string.IsNullOrWhiteSpace(name)) return;
                _host.Settings.Profiles[name] = _host.Settings.Current.Clone();
                _host.Settings.ActiveProfile = name;
                _host.SaveSettings("profile saved");
                Rebuild();
            };
            profileRow.Controls.Add(saveAs);

            var delete = new Button { Text = "حذف", AutoSize = true };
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

            var reset = new Button { Text = "إعادة ضبط هذا الملف", AutoSize = true };
            reset.Click += delegate
            {
                if (MessageBox.Show("ترجع كل إعدادات الشكل إلى الافتراضي؟", "Task Edit", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                _host.Settings.Profiles[_host.Settings.ActiveProfile] = new BarSettings();
                _host.SaveSettings("profile reset");
                _host.SettingsChanged("profile reset");
                Rebuild();
            };
            profileRow.Controls.Add(reset);
            flow.Controls.Add(profileRow);

            flow.Controls.Add(Section("أدوات"));
            var toolsRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            var selfTest = new Button { Text = "تشغيل الاختبار الذاتي", AutoSize = true };
            selfTest.Click += delegate { _host.RunSelfTestInteractive(); };
            toolsRow.Controls.Add(selfTest);

            var restore = new Button { Text = "إرجاع شريط مهام ويندوز", AutoSize = true };
            restore.Click += delegate { _host.RestoreWindowsTaskbar(); Rebuild(); };
            toolsRow.Controls.Add(restore);

            var openLog = new Button { Text = "فتح مجلد السجلات", AutoSize = true };
            openLog.Click += delegate { ShellActions.OpenUri(Log.Directory); };
            toolsRow.Controls.Add(openLog);

            var openSettings = new Button { Text = "فتح مجلد الإعدادات", AutoSize = true };
            openSettings.Click += delegate { ShellActions.OpenUri(System.IO.Path.GetDirectoryName(_host.SettingsPath)); };
            toolsRow.Controls.Add(openSettings);
            flow.Controls.Add(toolsRow);

            var exit = new Button { Text = "إغلاق البرنامج", AutoSize = true };
            exit.Click += delegate { _host.Exit(); };
            flow.Controls.Add(exit);

            scroll.Controls.Add(flow);
            page.Controls.Add(scroll);
            return page;
        }

        // ---------------- status ----------------

        private TabPage BuildStatusPage()
        {
            var page = new TabPage("الحالة");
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

        private TabPage BuildAboutPage()
        {
            var page = new TabPage("عن البرنامج");
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(20) };
            flow.Controls.Add(new Label { Text = "Task Edit", Font = new Font("Segoe UI", 20f, FontStyle.Bold), AutoSize = true });
            flow.Controls.Add(new Label { Text = "برنامج: إبراهيم رضا", Font = new Font("Segoe UI", 12f, FontStyle.Bold), AutoSize = true, Padding = new Padding(0, 4, 0, 12) });
            flow.Controls.Add(new Label { Text = "الإصدار " + typeof(SettingsForm).Assembly.GetName().Version, AutoSize = true });
            flow.Controls.Add(new Label
            {
                Text = "شريط مهام بديل لويندوز 10: قسم في وسط الشاشة فيه زر ويندوز والبحث والتطبيقات المثبتة والمفتوحة، " +
                       "وقسم على اليمين فيه الشبكة والصوت والإشعارات والساعة.",
                AutoSize = true,
                MaximumSize = new Size(560, 0),
                Padding = new Padding(0, 12, 0, 12)
            });
            flow.Controls.Add(new Label
            {
                Text = "كل إعداد في البرنامج مربوط بنداء حقيقي من ويندوز، والنتيجة تُقرأ وتُعرض في تبويب الحالة. " +
                       "الاختبار الذاتي يقيس البرنامج وهو شغّال ويكتب تقريرًا.",
                AutoSize = true,
                MaximumSize = new Size(560, 0),
                Padding = new Padding(0, 0, 0, 12)
            });
            var releases = new Button
            {
                Text = "صفحة الإصدارات والتحديثات",
                AutoSize = true,
                Padding = new Padding(12, 6, 12, 6)
            };
            releases.Click += delegate
            {
                var result = ShellActions.OpenUri(ReleasesUrl);
                SettingLedger.Record("Releases", "ShellExecute on the releases page", result.Ok, result.Note);
            };
            flow.Controls.Add(releases);
            var releasesText = new LinkLabel
            {
                Text = ReleasesUrl,
                AutoSize = true,
                ForeColor = Color.SteelBlue,
                Padding = new Padding(0, 4, 0, 12)
            };
            releasesText.LinkClicked += delegate { ShellActions.OpenUri(ReleasesUrl); };
            flow.Controls.Add(releasesText);

            flow.Controls.Add(new Label { Text = "الإعدادات: " + _host.SettingsPath, AutoSize = true, ForeColor = Color.DimGray });
            flow.Controls.Add(new Label { Text = "السجلات: " + Log.Directory, AutoSize = true, ForeColor = Color.DimGray });
            page.Controls.Add(flow);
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
            sb.AppendLine("القيم المطبقة (وما تم رفضه):");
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
            sb.AppendLine("ما تم تطبيقه، وما ردّ به النظام:");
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

        /// <summary>Gives every row and the preview the current window width, without rebuilding anything.</summary>
        private void LayoutRows()
        {
            try
            {
                int width = Math.Max(400, _tabs.ClientSize.Width - 48);
                _preview.Width = Math.Max(300, width - 8);
                foreach (TabPage page in _tabs.TabPages)
                    foreach (Control scroll in page.Controls)
                        foreach (Control container in scroll.Controls)
                            foreach (Control child in container.Controls)
                                if (child is TableLayoutPanel) child.Width = width;
            }
            catch (Exception ex)
            {
                Log.Error("could not resize the settings rows", ex);
            }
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

        /// <summary>
        /// One setting row: the name, the slider and the applied value on one line, and the measured range
        /// with its reason on a second line that spans the row. Widths are absolute for the two labels and
        /// flexible for the slider, so the row fits any window width instead of running off the side.
        /// </summary>
        private Control Slider(string label, Range range, int value, Action<int> setter, string unit)
        {
            var row = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3,
                RowCount = 2,
                Margin = new Padding(0, 2, 0, 4),
                MinimumSize = new Size(400, 0)
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
            row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            row.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var name = new Label { Text = label, AutoSize = false, Dock = DockStyle.Fill, Height = 30, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0) };
            var track = new TrackBar
            {
                Minimum = range.Min,
                Maximum = range.Max,
                Value = Math.Max(range.Min, Math.Min(range.Max, value)),
                TickFrequency = Math.Max(1, (range.Max - range.Min) / 10),
                LargeChange = Math.Max(1, (range.Max - range.Min) / 20),
                SmallChange = 1,
                Dock = DockStyle.Fill,
                MinimumSize = new Size(120, 30),
                Height = 34,
                Margin = new Padding(4, 0, 4, 0)
            };
            var valueLabel = new Label { Text = value + " " + unit, AutoSize = false, Dock = DockStyle.Fill, Height = 30, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0) };
            var why = new Label
            {
                Text = range.Min + "-" + range.Max + ": " + range.Why,
                AutoSize = true,
                ForeColor = Color.DimGray,
                Margin = new Padding(0, 0, 0, 4)
            };

            track.ValueChanged += delegate
            {
                if (_building) return;
                valueLabel.Text = track.Value + " " + unit;
                setter(track.Value);
                UpdatePreview();
                RefreshStatus();
            };

            row.Controls.Add(name, 0, 0);
            row.Controls.Add(track, 1, 0);
            row.Controls.Add(valueLabel, 2, 0);
            row.Controls.Add(why, 0, 1);
            row.SetColumnSpan(why, 3);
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
            _tabs.TabPages.Add(BuildAboutPage());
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
                var ok = new Button { Text = "موافق", DialogResult = DialogResult.OK, Left = 200, Top = 70, Width = 70 };
                var cancel = new Button { Text = "إلغاء", DialogResult = DialogResult.Cancel, Left = 282, Top = 70, Width = 70 };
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
