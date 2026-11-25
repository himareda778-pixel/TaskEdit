using System.Windows.Automation;
using Microsoft.Win32;
using System.Diagnostics;
namespace TaskEdit;

public class Engine : IDisposable
{
    readonly AppConfig cfg;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    int uiaTick;
    int cachedTasksW, cachedTrayW;
    public string Status = "";
    bool applied;
    public event Action StatusChanged;

    public Engine(AppConfig c) { cfg = c; timer.Tick += (s, e) => Tick(); timer.Start(); }

    public void Tick()
    {
        try
        {
            if (!cfg.Enabled) { if (applied) SoftRestore(); return; }
            Apply();
        }
        catch (Exception ex) { SetStatus("خطأ: " + ex.Message); }
    }

    void SetStatus(string s) { if (s != Status) { Status = s; StatusChanged?.Invoke(); } }

    static uint Abgr(string hex, int opacity)
    {
        var c = System.Drawing.ColorTranslator.FromHtml(hex);
        int a = Math.Clamp(opacity * 255 / 100, 1, 255);
        return (uint)((a << 24) | (c.B << 16) | (c.G << 8) | c.R);
    }

    int MeasureTasks(IntPtr tasklist)
    {
        if (tasklist == IntPtr.Zero) return 0;
        var el = AutomationElement.FromHandle(tasklist);
        var kids = el.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
        double min = double.MaxValue, max = double.MinValue;
        foreach (AutomationElement k in kids)
        {
            var b = k.Current.BoundingRectangle;
            if (b.IsEmpty || b.Width <= 0) continue;
            min = Math.Min(min, b.Left); max = Math.Max(max, b.Right);
        }
        return max > min ? (int)Math.Ceiling(max - min) : 0;
    }

    void Apply()
    {
        var look = cfg.Cur;
        IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) { SetStatus("شريط المهام غير موجود (Explorer يعيد التشغيل؟)"); return; }
        Native.GetWindowRect(tray, out var tr);
        int W = tr.W, H = tr.H;
        if (H > W) { SetStatus("الشريط على جانب الشاشة: غير مدعوم، انقله للأسفل أو للأعلى"); return; }
        bool top = tr.Top < 50 && Screen.FromHandle(tray).Bounds.Top == tr.Top;

        IntPtr start = Native.FindWindowEx(tray, IntPtr.Zero, "Start", null);
        IntPtr search = Native.FindWindowEx(tray, IntPtr.Zero, "TrayDummySearchControl", null);
        IntPtr rebar = Native.FindWindowEx(tray, IntPtr.Zero, "ReBarWindow32", null);
        IntPtr notify = Native.FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
        IntPtr pager = notify != IntPtr.Zero ? Native.FindWindowEx(notify, IntPtr.Zero, "SysPager", null) : IntPtr.Zero;
        IntPtr clock = notify != IntPtr.Zero ? Native.FindWindowEx(notify, IntPtr.Zero, "TrayClockWClass", null) : IntPtr.Zero;
        IntPtr desk = notify != IntPtr.Zero ? Native.FindWindowEx(notify, IntPtr.Zero, "TrayShowDesktopButtonWClass", null) : IntPtr.Zero;
        IntPtr tasklist = rebar != IntPtr.Zero ? Native.FindWindowEx(Native.FindWindowEx(rebar, IntPtr.Zero, "MSTaskSwWClass", null), IntPtr.Zero, "MSTaskListWClass", null) : IntPtr.Zero;
        if (rebar == IntPtr.Zero || notify == IntPtr.Zero) { SetStatus("لم أجد عناصر شريط المهام (إصدار ويندوز غير متوقع)"); return; }

        int Wd(IntPtr h) { if (h == IntPtr.Zero) return 0; Native.GetWindowRect(h, out var r); return r.W; }
        int Hd(IntPtr h) { if (h == IntPtr.Zero) return 0; Native.GetWindowRect(h, out var r); return r.H; }

        if (uiaTick++ % 4 == 0)
        {
            try { cachedTasksW = MeasureTasks(tasklist); } catch { }
            int tw = 0; if (pager != IntPtr.Zero) foreach (var t in Native.Children(pager, "ToolbarWindow32")) tw += Wd(t);
            if (tw > 0) cachedTrayW = tw;
        }
        int tasksW = Math.Max(cachedTasksW, 0) + 4;
        int trayW = cachedTrayW > 0 ? cachedTrayW : Wd(pager);

        var inp = new LayoutInput(W, H, Wd(start), Wd(search), tasksW, trayW, Wd(clock), Wd(desk), top);
        var L = LayoutCalc.Compute(inp, look);
        int bandH = L.PillH;
        int Y(IntPtr h) => L.ContentY + Math.Max(0, (bandH - Math.Min(Hd(h), bandH)) / 2);
        int HH(IntPtr h) => Math.Min(Hd(h), bandH);

        // hidden elements are moved out of the visible band
        void Place(IntPtr h, Slot s, bool show, int widthOverride = -1)
        {
            if (h == IntPtr.Zero) return;
            if (!show || s == null) { Native.ShowWindow(h, Native.SW_HIDE); return; }
            Native.ShowWindow(h, Native.SW_SHOWNA);
            Native.MoveWindow(h, s.X, Y(h), widthOverride > 0 ? widthOverride : s.W, HH(h), true);
        }
        Place(start, L.Start, look.ShowStart);
        Place(search, L.Search, look.ShowSearch);
        Place(rebar, L.Tasks, true, tasksW);

        // tray container reaches from the tray slot to the right edge; the clock sits at the far right inside it
        int notifyX = look.ShowTray ? L.Tray.X : Math.Max(L.ClockPillX, L.PillX + L.PillW);
        int notifyW = Math.Max(10, W - notifyX);
        Native.MoveWindow(notify, notifyX, L.PillY, notifyW, bandH, true);
        if (pager != IntPtr.Zero)
        {
            if (look.ShowTray) { Native.ShowWindow(pager, Native.SW_SHOWNA); Native.MoveWindow(pager, 0, Math.Max(0, (bandH - Math.Min(Hd(pager), bandH)) / 2), trayW, Math.Min(Hd(pager), bandH), true); }
            else Native.ShowWindow(pager, Native.SW_HIDE);
        }
        if (clock != IntPtr.Zero) Native.MoveWindow(clock, L.ClockX - notifyX, 0, inp.ClockW, bandH, true);
        if (desk != IntPtr.Zero) Native.MoveWindow(desk, L.ShowDeskX - notifyX, 0, inp.ShowDeskW, bandH, true);

        // shape: rounded centre pill + rounded clock pill, with the user's clip insets
        int rr = Math.Max(0, look.Radius) * 2;
        int cl = look.ClipLeft, cr = look.ClipRight, ct = look.ClipTop, cb = look.ClipBottom;
        int x1 = L.PillX + cl, x2 = L.PillX + L.PillW - cr, y1 = L.PillY + ct, y2 = L.PillY + L.PillH - cb;
        if (x2 - x1 < 20 || y2 - y1 < 12) { x1 = L.PillX; x2 = L.PillX + L.PillW; y1 = L.PillY; y2 = L.PillY + L.PillH; }
        IntPtr rgn = Native.CreateRoundRectRgn(x1, y1, x2 + 1, y2 + 1, rr, rr);
        if (look.ClockPill && L.ClockPillW > 0)
        {
            IntPtr r2 = Native.CreateRoundRectRgn(L.ClockPillX, L.PillY, W + 1, L.PillY + L.PillH + 1, rr, rr);
            Native.CombineRgn(rgn, rgn, r2, 2); // RGN_OR
            Native.DeleteObject(r2);
        }
        if (Native.SetWindowRgn(tray, rgn, true) == 0) Native.DeleteObject(rgn); // system owns rgn on success

        int state = look.Effect == "Blur" ? 3 : look.Effect == "Solid" ? 2 : 4;
        Native.SetAccent(tray, state, Abgr(look.Color, look.Opacity));

        // secondary monitors: same look (shape + colour), native layout kept
        foreach (var sec in Native.Children(IntPtr.Zero, "Shell_SecondaryTrayWnd"))
        {
            Native.GetWindowRect(sec, out var sr);
            if (sr.H > sr.W) continue;
            int h2 = Math.Clamp(look.Height, 24, Math.Max(24, sr.H - look.EdgeMargin));
            int y = Screen.FromHandle(sec).Bounds.Top == sr.Top ? look.EdgeMargin : sr.H - look.EdgeMargin - h2;
            int pw = Math.Min(sr.W, Math.Max(200, look.Width > 0 ? look.Width : sr.W - 200));
            int px = (sr.W - pw) / 2;
            // keep native clock/tray usable: only round the outer shape, full width
            IntPtr r3 = Native.CreateRoundRectRgn(0, y, sr.W + 1, y + h2 + 1, rr, rr);
            if (Native.SetWindowRgn(sec, r3, true) == 0) Native.DeleteObject(r3);
            Native.SetAccent(sec, state, Abgr(look.Color, look.Opacity));
        }

        applied = true;
        SetStatus(look.ShowTray ? "يعمل" : "يعمل (أيقونات النظام مخفية)");
    }

    // Undo shape, colour, and child positions. Windows re-lays out the native taskbar on a settings broadcast.
    public void SoftRestore()
    {
        try
        {
            foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
                foreach (var w in cls == "Shell_TrayWnd" ? new[] { Native.FindWindow(cls, null) } : Native.Children(IntPtr.Zero, cls).ToArray())
                {
                    if (w == IntPtr.Zero) continue;
                    Native.SetWindowRgn(w, IntPtr.Zero, true);
                    Native.SetAccent(w, 0, 0);
                    foreach (var c in new[] { "Start", "TrayDummySearchControl", "SysPager" })
                    { var h = Native.FindWindowEx(w, IntPtr.Zero, c, null); if (h != IntPtr.Zero) Native.ShowWindow(h, Native.SW_SHOWNA); }
                    Native.SetWindowPos(w, IntPtr.Zero, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_FRAMECHANGED | Native.SWP_NOACTIVATE);
                }
            Native.SendMessage((IntPtr)0xFFFF, Native.WM_SETTINGCHANGE, IntPtr.Zero, "TraySettings");
            Native.SendMessage((IntPtr)0xFFFF, Native.WM_SETTINGCHANGE, (IntPtr)0x2F /*SPI_SETWORKAREA*/, IntPtr.Zero);
        }
        catch { }
        applied = false;
    }

    // Certain restore: restarts Explorer so every child window is rebuilt at its native place.
    public static void HardRestore()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("explorer")) { try { p.Kill(); } catch { } }
            System.Threading.Thread.Sleep(1200);
            if (Process.GetProcessesByName("explorer").Length == 0)
                Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
        }
        catch { }
    }

    public static void SetSmallIcons(bool small)
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", true);
        k?.SetValue("TaskbarSmallIcons", small ? 1 : 0, RegistryValueKind.DWord);
    }
    public static bool GetSmallIcons()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
        return (k?.GetValue("TaskbarSmallIcons") as int? ?? 0) == 1;
    }

    public static void SetAutoStart(bool on)
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
        if (k == null) return;
        if (on) k.SetValue("TaskEdit", "\"" + Environment.ProcessPath + "\" --background"); else k.DeleteValue("TaskEdit", false);
    }

    public void Dispose() { timer.Stop(); SoftRestore(); }
}
