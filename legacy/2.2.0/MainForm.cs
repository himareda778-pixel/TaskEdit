using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using System.Diagnostics;
namespace TaskEdit;

public class MainForm : Form
{
    readonly AppConfig cfg;
    readonly Engine engine;
    readonly NotifyIcon ni = new();
    readonly Panel preview = new() { Height = 120, Dock = DockStyle.Top };
    readonly Label status = new() { Dock = DockStyle.Bottom, Height = 26, ForeColor = Color.FromArgb(45, 212, 191), TextAlign = ContentAlignment.MiddleCenter };
    readonly ComboBox profileBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    readonly FlowLayoutPanel body = new() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12) };
    bool allowShow, loading;
    const int HOTKEY = 1;
    readonly List<Action> refreshers = new();
    readonly System.Windows.Forms.Timer saveTimer = new() { Interval = 400 };
    uint showMsg, restoreMsg;

    Look L => cfg.Cur;

    public MainForm(AppConfig c, bool showAtStart, bool clockRestart = false)
    {
        cfg = c;
        Text = "Task Edit " + Engine.Version + " — تاسك إيديت";
        Icon = new Icon(typeof(MainForm).Assembly.GetManifestResourceStream("TaskEdit.taskedit.ico") ?? Stream.Null, 32, 32);
        Width = 560; Height = 760; StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(24, 27, 34); ForeColor = Color.FromArgb(230, 234, 240);
        Font = new Font("Segoe UI", 10f);
        RightToLeft = RightToLeft.Yes; RightToLeftLayout = true;
        allowShow = showAtStart;

        engine = new Engine(cfg);
        engine.StatusChanged += () => { status.Text = "الحالة: " + engine.Status; status.ForeColor = engine.StatusError ? Color.FromArgb(240, 90, 90) : Color.FromArgb(45, 212, 191); };
        engine.RepeatedFailure += msg => { try { ni.ShowBalloonTip(9000, "Task Edit — محتاج انتباهك", msg, ToolTipIcon.Warning); } catch { } ShowSettings(); };
        // The watchdog only exists while a clip does: no clip, no second process.
        engine.Clipped += () => Program.StartWatchdog();

        preview.Paint += PaintPreview;
        Controls.Add(body); Controls.Add(preview); Controls.Add(status);
        BuildUi();
        if (clockRestart)
        {
            // One-time only: the tray re-flows when Explorer restarts, so do it after the window is up
            // instead of killing the shell before the app has even started.
            var once = new System.Windows.Forms.Timer { Interval = 1200 };
            once.Tick += (s, e) => { once.Stop(); once.Dispose(); Engine.HardRestore(); };
            once.Start();
        }
        saveTimer.Tick += (s, e) => { saveTimer.Stop(); cfg.Save(); };

        ni.Icon = Icon; ni.Text = "Task Edit"; ni.Visible = true;
        var menu = new ContextMenuStrip();
        menu.Items.Add("الإعدادات", null, (s, e) => ShowSettings());
        var en = new ToolStripMenuItem("تفعيل الشريط المخصص") { Checked = cfg.Enabled, CheckOnClick = true };
        en.CheckedChanged += (s, e) => { cfg.Enabled = en.Checked; cfg.Save(); engine.Tick(); };
        menu.Items.Add(en);
        menu.Items.Add("استعادة شريط المهام الأصلي (آمن)", null, (s, e) => { cfg.Enabled = false; en.Checked = false; if (cfg.ClockPolicySetByUs) { Engine.SetClockHidden(false); cfg.ClockPolicySetByUs = false; } cfg.Save(); engine.SoftRestore(); Engine.HardRestore(); });
        menu.Items.Add("خروج واستعادة الشريط", null, (s, e) => Quit());
        ni.ContextMenuStrip = menu;
        ni.DoubleClick += (s, e) => ShowSettings();
        FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
    }

    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(allowShow && value);
    void ShowSettings() { allowShow = true; Show(); WindowState = FormWindowState.Normal; Activate(); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Ctrl+Alt+Shift+R: panic restore
        Native.RegisterHotKey(Handle, HOTKEY, 0x1 | 0x2 | 0x4, (uint)Keys.R);
        showMsg = Native.RegisterWindowMessage("TaskEdit.ShowSettings.2");
        restoreMsg = Native.RegisterWindowMessage("TaskEdit.Restore.2");
    }
    protected override void WndProc(ref Message m)
    {
        if (restoreMsg != 0 && m.Msg == restoreMsg) { Quit(); return; }
        if (showMsg != 0 && m.Msg == showMsg) { ShowSettings(); return; }
        if (m.Msg == 0x312 && m.WParam.ToInt32() == HOTKEY) { cfg.Enabled = false; if (cfg.ClockPolicySetByUs) { Engine.SetClockHidden(false); cfg.ClockPolicySetByUs = false; } cfg.Save(); engine.SoftRestore(); Engine.HardRestore(); }
        base.WndProc(ref m);
    }

    void Quit()
    {
        ni.Visible = false;
        cfg.Save();
        engine.Dispose();                       // stops the timer and clears the taskbar region
        if (cfg.ClockPolicySetByUs && Engine.ClockHidden()) { Engine.SetClockHidden(false); cfg.ClockPolicySetByUs = false; cfg.Save(); }
        if (cfg.RestartExplorerOnExit) Engine.HardRestore();
        Native.UnregisterHotKey(Handle, HOTKEY);
        // Tell the watchdog this exit was clean, but only if the taskbar really is back to normal;
        // otherwise let the watchdog finish the job once this process is gone.
        try
        {
            if (!Engine.TaskbarClipped())
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "clean.exit"), DateTime.Now.ToString("s"));
            }
        }
        catch { }
        Application.Exit();
    }

    void Changed() { if (loading) return; preview.Invalidate(); engine.Tick(); saveTimer.Stop(); saveTimer.Start(); }

    void Row(string label, Control c)
    {
        var p = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
        p.Controls.Add(new Label { Text = label, Width = 170, AutoSize = false, Height = 30, TextAlign = ContentAlignment.MiddleRight });
        p.Controls.Add(c); body.Controls.Add(p);
    }
    void Section(string t) => body.Controls.Add(new Label { Text = t, AutoSize = true, Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = Color.FromArgb(45, 212, 191), Margin = new Padding(0, 12, 0, 4) });

    TrackBar Slider(string label, int min, int max, Func<int> get, Action<int> set, string suffix = "", Func<int> maxFn = null)
    {
        var tb = new TrackBar { Minimum = min, Maximum = Math.Max(min, max), Width = 240, TickStyle = TickStyle.None, RightToLeft = RightToLeft.No };
        var val = new Label { Width = 60, TextAlign = ContentAlignment.MiddleCenter, Height = 30 };
        // The ceiling comes from the live layout, so the slider can never reach a value the band cannot give.
        void Sync()
        {
            int m = Math.Max(min, maxFn != null ? maxFn() : max);
            if (tb.Maximum != m) tb.Maximum = m;
            if (get() > tb.Maximum) set(tb.Maximum);   // an old config value above the ceiling is brought down to it
        }
        sliderSync[tb] = Sync;
        tb.ValueChanged += (s, e) => { val.Text = tb.Value + suffix; set(tb.Value); Changed(); };
        refreshers.Add(() => { Sync(); tb.Value = Math.Clamp(get(), tb.Minimum, tb.Maximum); val.Text = tb.Value + suffix; });
        var p = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        p.Controls.Add(tb); p.Controls.Add(val);
        Row(label, p);
        return tb;
    }
    readonly Dictionary<TrackBar, Action> sliderSync = new();
    void SyncSlider(TrackBar tb) { if (tb != null && sliderSync.TryGetValue(tb, out var a)) a(); }
    void Check(string label, Func<bool> get, Action<bool> set)
    {
        var cb = new CheckBox { AutoSize = true, Text = label, Margin = new Padding(0, 2, 0, 2) };
        cb.CheckedChanged += (s, e) => { set(cb.Checked); Changed(); };
        refreshers.Add(() => cb.Checked = get());
        body.Controls.Add(cb);
    }
    ComboBox Combo(string label, string[] items, string[] values, Func<string> get, Action<string> set)
    {
        var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        cb.Items.AddRange(items);
        cb.SelectedIndexChanged += (s, e) => { if (cb.SelectedIndex >= 0) { set(values[cb.SelectedIndex]); Changed(); } };
        refreshers.Add(() => cb.SelectedIndex = Math.Max(0, Array.IndexOf(values, get())));
        Row(label, cb);
        return cb;
    }

    void BuildUi()
    {
        // profiles
        Section("التصميمات (Profiles)");
        var pr = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        pr.Controls.Add(profileBox);
        Button B(string t, EventHandler h) { var b = new Button { Text = t, AutoSize = true, FlatStyle = FlatStyle.Flat }; b.Click += h; return b; }
        pr.Controls.Add(B("حفظ باسم", (s, e) => SaveAs()));
        pr.Controls.Add(B("حذف", (s, e) => DeleteProfile()));
        pr.Controls.Add(B("الإعدادات الافتراضية", (s, e) => { cfg.Profiles[cfg.Active] = new Look(); Reload(); Changed(); }));
        body.Controls.Add(pr);
        profileBox.SelectedIndexChanged += (s, e) => { if (loading || profileBox.SelectedItem == null) return; cfg.Active = (string)profileBox.SelectedItem; Reload(); Changed(); };

        TrackBar iconTb = null; ComboBox alignCb = null;
        Section("الشكل والأبعاد");
        Slider("عرض الشريط (0 = تلقائي، وأقصى عرض على شاشتك)", 0, 900, () => L.Width, v => { L.Width = v; if (alignCb != null) alignCb.Enabled = v > 0; }, " px", () => Math.Max(200, engine.Last?.MaxPillW ?? 900));
        Slider("ارتفاع الشريط (حد أقصى = ارتفاع شريط ويندوز)", 24, 40, () => L.Height, v => { L.Height = v; SyncSlider(iconTb); }, " px", () => engine.Last?.MaxH ?? 40);
        Slider("المسافة بين المجموعات", 0, 40, () => L.IconGap, v => L.IconGap = v, " px");
        Slider("هامش داخلي", 0, 40, () => L.Padding, v => L.Padding = v, " px");
        Slider("استدارة الحواف", 0, 40, () => L.Radius, v => L.Radius = v, " px");
        iconTb = Slider("حجم الأيقونات", 12, 26, () => L.IconSize, v => L.IconSize = v, " px", () => Math.Max(12, Math.Min(L.Height, engine.Last?.MaxH ?? 40) - 8));

        Section("اللون والشفافية");
        Slider("مستوى الشفافية (100 = معتم)", 0, 100, () => L.Opacity, v => L.Opacity = v, "%");
        var colorBtn = new Button { Text = "اختيار اللون", Width = 140, FlatStyle = FlatStyle.Flat };
        colorBtn.Click += (s, e) => { using var d = new ColorDialog { Color = ColorTranslator.FromHtml(L.Color) }; if (d.ShowDialog() == DialogResult.OK) { L.Color = ColorTranslator.ToHtml(d.Color); colorBtn.BackColor = d.Color; Changed(); } };
        refreshers.Add(() => colorBtn.BackColor = ColorTranslator.FromHtml(L.Color));
        Row("لون الخلفية", colorBtn);

        Section("القص (Clipping) من الحواف");
        Slider("قص من اليسار", 0, 200, () => L.ClipLeft, v => L.ClipLeft = v, " px");
        Slider("قص من اليمين", 0, 200, () => L.ClipRight, v => L.ClipRight = v, " px");
        Slider("قص من الأعلى", 0, 20, () => L.ClipTop, v => L.ClipTop = v, " px");
        Slider("قص من الأسفل", 0, 20, () => L.ClipBottom, v => L.ClipBottom = v, " px");

        Section("العناصر");
        Check("إظهار زر Windows", () => L.ShowStart, v => L.ShowStart = v);
        Check("إظهار زر البحث", () => L.ShowSearch, v => L.ShowSearch = v);
        Check("إظهار أيقونات النظام على اليمين (لو قفلتها، شريط ويندوز الأصلي كله هيختفي)", () => L.ShowTray, v => L.ShowTray = v);
        Check("إظهار التطبيقات المثبتة", () => L.ShowPinned, v => L.ShowPinned = v);
        Check("خط صغير تحت التطبيقات المفتوحة", () => L.ShowIndicators, v => L.ShowIndicators = v);
        var clk = new CheckBox { AutoSize = true, Text = "إظهار الساعة والتاريخ" };
        clk.Checked = L.ShowClock;
        var clockNote = new Label { AutoSize = true, Visible = false, ForeColor = Color.FromArgb(230, 180, 90), MaximumSize = new Size(480, 0), Text = "تغيير الساعة بيبان لما ويندوز يعيد تشغيل شريطه. مفيش إعادة تشغيل تلقائية." };
        var applyClock = new Button { Text = "طبّق تغيير الساعة الآن (بيعيد تشغيل Explorer)", AutoSize = true, FlatStyle = FlatStyle.Flat, Visible = false };
        applyClock.Click += (s, e) => { applyClock.Visible = false; clockNote.Visible = false; Engine.HardRestore(); };
        clk.CheckedChanged += (s, e) =>
        {
            if (loading) return;
            L.ShowClock = clk.Checked;
            Engine.SetClockHidden(!clk.Checked);
            cfg.ClockPolicySetByUs = !clk.Checked;
            cfg.Save();
            Engine.NotifyTraySettings();
            clockNote.Visible = true;
            applyClock.Visible = true;
        };
        refreshers.Add(() => { clk.Checked = L.ShowClock; });
        body.Controls.Add(clk);
        body.Controls.Add(clockNote);
        body.Controls.Add(applyClock);
        alignCb = Combo("المحاذاة داخل الشريط (تشتغل لما تحدد عرض ثابت)", new[] { "وسط", "بداية", "نهاية" }, new[] { "Center", "Start", "End" }, () => L.Align, v => L.Align = v);
        refreshers.Add(() => { if (alignCb != null) alignCb.Enabled = L.Width > 0; });
        Combo("ترتيب العناصر", new[] { "Start ، بحث ، برامج", "بحث ، Start ، برامج", "برامج ، Start ، بحث", "برامج ، بحث ، Start", "Start ، برامج ، بحث", "بحث ، برامج ، Start" },
            new[] { "start,search,tasks", "search,start,tasks", "tasks,start,search", "tasks,search,start", "start,tasks,search", "search,tasks,start" }, () => L.Order, v => L.Order = v);
        Section("النظام");
        var diag = new Button { Text = "نسخ تقرير تشخيصي (للمساعدة في الإصلاح)", AutoSize = true, FlatStyle = FlatStyle.Flat };
        diag.Click += (s, e) => { var t = engine.Diagnose(); try { Clipboard.SetText(t); } catch { } MessageBox.Show("تم نسخ التقرير وحفظه في AppData\\TaskEdit\\diagnostics.txt", "Task Edit"); };
        body.Controls.Add(diag);
        var logBtn = new Button { Text = "فتح ملف السجل (log.txt)", AutoSize = true, FlatStyle = FlatStyle.Flat };
        logBtn.Click += (s, e) =>
        {
            try { Process.Start(new ProcessStartInfo("notepad.exe", "\"" + Engine.LogPath + "\"") { UseShellExecute = true }); }
            catch { try { Process.Start(new ProcessStartInfo(Engine.LogPath) { UseShellExecute = true }); } catch { } }
        };
        body.Controls.Add(logBtn);
        var bottom = new Button { Text = "شريط ويندوز على جنب الشاشة؟ انقله تحت", AutoSize = true, FlatStyle = FlatStyle.Flat };
        bottom.Click += (s, e) => Engine.MoveTaskbarToBottom();
        body.Controls.Add(bottom);
        var en = new CheckBox { AutoSize = true, Text = "تفعيل الشريط المخصص", Checked = cfg.Enabled };
        en.CheckedChanged += (s, e) => { cfg.Enabled = en.Checked; cfg.Save(); engine.Tick(); };
        body.Controls.Add(en);
        var au = new CheckBox { AutoSize = true, Text = "التشغيل مع بدء ويندوز", Checked = cfg.AutoStart };
        au.CheckedChanged += (s, e) => { cfg.AutoStart = au.Checked; Engine.SetAutoStart(au.Checked); cfg.Save(); };
        body.Controls.Add(au);
        var rx = new CheckBox { AutoSize = true, Text = "عند الإغلاق: أعد تشغيل Explorer لضمان رجوع الشريط الأصلي", Checked = cfg.RestartExplorerOnExit };
        rx.CheckedChanged += (s, e) => { cfg.RestartExplorerOnExit = rx.Checked; cfg.Save(); };
        body.Controls.Add(rx);
        var rest = new Button { Text = "استعادة شريط المهام الأصلي الآن", AutoSize = true, FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 8, 0, 0) };
        rest.Click += (s, e) => { cfg.Enabled = false; en.Checked = false; if (cfg.ClockPolicySetByUs) { Engine.SetClockHidden(false); cfg.ClockPolicySetByUs = false; } cfg.Save(); engine.SoftRestore(); Engine.HardRestore(); };
        body.Controls.Add(rest);
        body.Controls.Add(new Label { AutoSize = true, ForeColor = Color.Gray, Text = "اختصار الطوارئ: Ctrl+Alt+Shift+R يستعيد الشريط الأصلي في أي لحظة.", MaximumSize = new Size(480, 0) });

        Reload();
    }

    void Reload()
    {
        loading = true;
        profileBox.Items.Clear();
        foreach (var k in cfg.Profiles.Keys) profileBox.Items.Add(k);
        profileBox.SelectedItem = cfg.Active;
        foreach (var r in refreshers) r();
        loading = false;
        preview.Invalidate();
    }

    void SaveAs()
    {
        string name = Prompt("اسم التصميم الجديد:");
        if (string.IsNullOrWhiteSpace(name)) return;
        var json = System.Text.Json.JsonSerializer.Serialize(L, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        cfg.Profiles[name] = System.Text.Json.JsonSerializer.Deserialize<Look>(json, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        cfg.Active = name; cfg.Save(); Reload();
    }
    void DeleteProfile()
    {
        if (cfg.Profiles.Count <= 1) { MessageBox.Show("لازم يفضل تصميم واحد على الأقل."); return; }
        cfg.Profiles.Remove(cfg.Active); cfg.Active = cfg.Profiles.Keys.First(); cfg.Save(); Reload(); Changed();
    }
    static string Prompt(string text)
    {
        using var f = new Form { Width = 340, Height = 150, Text = "Task Edit", StartPosition = FormStartPosition.CenterParent, RightToLeft = RightToLeft.Yes };
        var tb = new TextBox { Left = 12, Top = 38, Width = 300 };
        var ok = new Button { Text = "حفظ", Left = 12, Top = 72, DialogResult = DialogResult.OK };
        f.Controls.Add(new Label { Text = text, Left = 12, Top = 12, AutoSize = true }); f.Controls.Add(tb); f.Controls.Add(ok); f.AcceptButton = ok;
        return f.ShowDialog() == DialogResult.OK ? tb.Text.Trim() : null;
    }

    // Live preview: scaled drawing of both bars
    void PaintPreview(object s, PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = preview.ClientRectangle;
        using (var bg = new LinearGradientBrush(r, Color.FromArgb(60, 90, 140), Color.FromArgb(150, 80, 120), 20f)) g.FillRectangle(bg, r);
        double sc = r.Width / 1280.0;
        var l = L;
        int n = 1 + (l.ShowStart ? 1 : 0) + (l.ShowSearch ? 1 : 0) + 4;
        int ic = Math.Max(8, (int)(l.IconSize * sc * 1.6)); int gap = Math.Max(2, (int)(l.IconGap * sc * 1.6));
        int Hp = Math.Max((int)(l.Height * sc * 1.6), ic + 8);
        int Wp = l.Width > 0 ? (int)(l.Width * sc) : n * ic + (n + 1) * gap + (int)(2 * l.Padding * sc);
        int x = (r.Width - Wp) / 2, y = r.Height - Hp - 14;
        var c = ColorTranslator.FromHtml(l.Color);
        using var br = new SolidBrush(Color.FromArgb(Math.Clamp(l.Opacity * 255 / 100, 20, 255), c));
        float rad = Math.Max(1, l.Radius * (float)sc * 1.6f);
        using var path = Round(new RectangleF(x, y, Wp, Hp), rad);
        g.FillPath(br, path);
        int ix = x + (Wp - (n * ic + (n - 1) * gap)) / 2;
        for (int i = 0; i < n; i++)
        {
            bool isStart = i == 0 && l.ShowStart;
            if (i == 0 && !l.ShowStart) { }
            using var ib = new SolidBrush(i == 0 ? Color.FromArgb(0, 164, 239) : Color.FromArgb(240, 200 - i * 12, 60 + i * 25));
            g.FillEllipse(ib, ix, y + (Hp - ic) / 2, ic, ic); ix += ic + gap;
        }
        if (l.ShowTray)
        {
            int rw = (int)(110 * sc * 1.6) + 24; using var p2 = Round(new RectangleF(r.Width - rw - 8, y, rw, Hp), rad); g.FillPath(br, p2);
            using var wb = new SolidBrush(Color.FromArgb(220, 230, 240)); int d = Math.Max(6, Hp - 14);
            for (int i = 0; i < 3; i++) g.FillEllipse(wb, r.Width - rw - 8 + 12 + i * (d + 5), y + (Hp - d) / 2, d, d);
        }
    }
    static GraphicsPath Round(RectangleF b, float r)
    {
        var p = new GraphicsPath(); float d = Math.Min(r * 2, Math.Min(b.Width, b.Height));
        if (d < 1) { p.AddRectangle(b); return p; }
        p.AddArc(b.X, b.Y, d, d, 180, 90); p.AddArc(b.Right - d, b.Y, d, d, 270, 90);
        p.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90); p.AddArc(b.X, b.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
}

