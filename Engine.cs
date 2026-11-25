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

    // ---- change-detecting helpers: never touch a window that is already where we want it (stops drifting/flicker) ----
    static bool Rel(IntPtr h, IntPtr parent, out int x, out int y, out int w, out int hh)
    {
        x = y = w = hh = 0;
        if (!Native.GetWindowRect(h, out var r) || !Native.GetWindowRect(parent, out var p)) return false;
        x = r.Left - p.Left; y = r.Top - p.Top; w = r.W; hh = r.H; return true;
    }
    static void Move(IntPtr h, IntPtr parent, int x, int y, int w, int hh)
    {
        if (h == IntPtr.Zero) return;
        if (Rel(h, parent, out var cx, out var cy, out var cw, out var ch) && Math.Abs(cx - x) <= 1 && Math.Abs(cy - y) <= 1 && Math.Abs(cw - w) <= 1 && Math.Abs(ch - hh) <= 1) return;
        Native.MoveWindow(h, x, y, w, hh, true);
    }
    static void Vis(IntPtr h, bool show)
    {
        if (h == IntPtr.Zero) return;
        bool v = Native.IsWindowVisible(h);
        if (show && !v) Native.ShowWindow(h, Native.SW_SHOWNA);
        else if (!show && v) Native.ShowWindow(h, Native.SW_HIDE);
    }
    static bool HasRegion(IntPtr h)
    {
        IntPtr t = Native.CreateRectRgn(0, 0, 1, 1);
        int res = Native.GetWindowRgn(h, t);
        Native.DeleteObject(t);
        return res != 0;
    }
    string regionKey = "", accentKey = "", secKey = "";
    int tick;
    int stableTasksW;

    void Apply()
    {
        var look = cfg.Cur;
        tick++;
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
        if (rebar == IntPtr.Zero || notify == IntPtr.Zero) { SetStatus("لم أجد عناصر شريط المهام (إصدار ويندوز غير متوقع)"); return; }
        IntPtr pager = Native.FindWindowEx(notify, IntPtr.Zero, "SysPager", null);
        IntPtr clock = Native.FindWindowEx(notify, IntPtr.Zero, "TrayClockWClass", null);
        IntPtr desk = Native.FindWindowEx(notify, IntPtr.Zero, "TrayShowDesktopButtonWClass", null);
        IntPtr tasklist = Native.FindWindowEx(Native.FindWindowEx(rebar, IntPtr.Zero, "MSTaskSwWClass", null), IntPtr.Zero, "MSTaskListWClass", null);

        int Wd(IntPtr h) { if (h == IntPtr.Zero) return 0; Native.GetWindowRect(h, out var r); return r.W; }
        int Hd(IntPtr h) { if (h == IntPtr.Zero) return 0; Native.GetWindowRect(h, out var r); return r.H; }

        // every other child of the notification area (language indicator, action centre, ...) belongs to the tray group
        var kids = Native.Direct(notify).Where(h => h != clock && h != desk && h != pager && Wd(h) > 0 && Native.IsWindowVisible(h)).ToList();

        if (uiaTick++ % 4 == 0)
        {
            try { int m = MeasureTasks(tasklist); if (m > 0 && Math.Abs(m - cachedTasksW) >= 2) cachedTasksW = m; } catch { }
            int tw = 0; if (pager != IntPtr.Zero) foreach (var t in Native.Children(pager, "ToolbarWindow32")) tw += Wd(t);
            if (tw > 0) cachedTrayW = tw;
        }
        int tasksW = Math.Max(cachedTasksW, 0) + 4;
        int pagerW = pager == IntPtr.Zero ? 0 : (cachedTrayW > 0 ? cachedTrayW : Wd(pager));
        var trayItems = new List<(IntPtr h, int w)>();
        if (pager != IntPtr.Zero && pagerW > 0) trayItems.Add((pager, pagerW));
        foreach (var k in kids) trayItems.Add((k, Wd(k)));
        // keep the native left-to-right order
        trayItems = trayItems.OrderBy(t => { Native.GetWindowRect(t.h, out var r); return r.Left; }).ToList();
        int itemGap = 2;
        int trayW = trayItems.Count == 0 ? 0 : trayItems.Sum(t => t.w) + itemGap * (trayItems.Count - 1);

        var inp = new LayoutInput(W, H, Wd(start), Wd(search), tasksW, trayW, Wd(clock), Wd(desk), top);
        var L = LayoutCalc.Compute(inp, look);
        int bandH = L.PillH;
        int Y(IntPtr h) => Math.Max(0, (bandH - Math.Min(Hd(h), bandH)) / 2);
        int HH(IntPtr h) => Math.Min(Hd(h), bandH);

        void Place(IntPtr h, Slot s, bool show, int widthOverride = -1)
        {
            if (h == IntPtr.Zero) return;
            if (!show || s == null) { Vis(h, false); return; }
            Vis(h, true);
            Move(h, tray, s.X, L.ContentY + Y(h), widthOverride > 0 ? widthOverride : s.W, HH(h));
        }
        Place(start, L.Start, look.ShowStart);
        Place(search, L.Search, look.ShowSearch);
        Place(rebar, L.Tasks, true, tasksW);

        // tray group: the notification area window is moved as a whole, its children are laid out left to right inside it
        bool showGroup = (look.ShowTray && trayItems.Count > 0) || (look.ShowClock && clock != IntPtr.Zero);
        if (showGroup)
        {
            int gw = Math.Max(10, L.GroupW);
            Move(notify, tray, L.GroupX, L.PillY, gw, bandH);
            int cx = 0;
            foreach (var (h, w) in trayItems)
            {
                if (look.ShowTray) { Vis(h, true); Move(h, notify, cx, Math.Max(0, (bandH - Math.Min(Hd(h), bandH)) / 2), w, Math.Min(Hd(h), bandH)); cx += w + itemGap; }
                else Vis(h, false);
            }
            if (look.ShowTray && trayItems.Count > 0) cx += 0;
            if (look.ShowClock && clock != IntPtr.Zero)
            {
                Vis(clock, true);
                int clx = look.ShowTray && trayItems.Count > 0 ? Math.Max(0, cx - itemGap + Math.Max(0, look.IconGap)) : 0;
                Move(clock, notify, clx, 0, inp.ClockW, bandH);
            }
            else Vis(clock, false);
        }
        else
        {
            // nothing to show on the right: park the notification area at the far edge, clipped out of the visible shape
            Move(notify, tray, W - 10, L.PillY, 10, bandH);
            Vis(clock, false);
        }
        Vis(desk, false);

        // shape: rounded centre pill + rounded right pill, with the user's clip insets applied to the bar itself
        int rr = Math.Max(0, look.Radius) * 2;
        int cl = look.ClipLeft, cr = look.ClipRight, ct = look.ClipTop, cb = look.ClipBottom;
        (int, int, int, int) Box(int px, int pw)
        {
            int x1 = px + cl, x2 = px + pw - cr, y1 = L.PillY + ct, y2 = L.PillY + L.PillH - cb;
            if (x2 - x1 < 20 || y2 - y1 < 12) return (px, px + pw, L.PillY, L.PillY + L.PillH);
            return (x1, x2, y1, y2);
        }
        var cb1 = Box(L.PillX, L.PillW);
        var rb1 = L.RightW > 0 && showGroup ? Box(L.RightX, L.RightW) : (0, 0, 0, 0);
        string rk = $"{W}x{H}|{cb1}|{rb1}|{rr}";
        if (rk != regionKey || !HasRegion(tray))
        {
            IntPtr rgn = Native.CreateRoundRectRgn(cb1.Item1, cb1.Item3, cb1.Item2 + 1, cb1.Item4 + 1, rr, rr);
            if (rb1.Item2 > rb1.Item1)
            {
                IntPtr r2 = Native.CreateRoundRectRgn(rb1.Item1, rb1.Item3, rb1.Item2 + 1, rb1.Item4 + 1, rr, rr);
                Native.CombineRgn(rgn, rgn, r2, 2); // RGN_OR
                Native.DeleteObject(r2);
            }
            if (Native.SetWindowRgn(tray, rgn, true) == 0) Native.DeleteObject(rgn); // system owns rgn on success
            regionKey = rk;
        }

        int state = look.Effect == "Blur" ? 3 : look.Effect == "Solid" ? 2 : 4;
        string ak = $"{state}|{look.Color}|{look.Opacity}";
        if (ak != accentKey || tick % 40 == 0) { Native.SetAccent(tray, state, Abgr(look.Color, look.Opacity)); accentKey = ak; }

        // secondary monitors: same look (shape + colour), native layout kept
        foreach (var sec in Native.Children(IntPtr.Zero, "Shell_SecondaryTrayWnd"))
        {
            Native.GetWindowRect(sec, out var sr);
            if (sr.H > sr.W) continue;
            int h2 = Math.Clamp(look.Height, 24, Math.Max(24, sr.H - look.EdgeMargin));
            int y = Screen.FromHandle(sec).Bounds.Top == sr.Top ? look.EdgeMargin : sr.H - look.EdgeMargin - h2;
            string sk = $"{sec}|{sr.W}x{sr.H}|{y}|{h2}|{rr}|{ak}";
            if (sk == secKey && HasRegion(sec)) continue;
            secKey = sk;
            IntPtr r3 = Native.CreateRoundRectRgn(0, y, sr.W + 1, y + h2 + 1, rr, rr);
            if (Native.SetWindowRgn(sec, r3, true) == 0) Native.DeleteObject(r3);
            Native.SetAccent(sec, state, Abgr(look.Color, look.Opacity));
        }

        applied = true;
        SetStatus($"يعمل · ارتفاع الشريط الأصلي {H}px" + (look.ShowTray ? "" : " · أيقونات النظام مخفية"));
    }

    public string Diagnose()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("TaskEdit diagnostics " + DateTime.Now);
        sb.AppendLine("OS " + Environment.OSVersion + " build; screen " + Screen.PrimaryScreen.Bounds);
        void Walk(IntPtr h, int d)
        {
            foreach (var c in Native.Direct(h))
            {
                Native.GetWindowRect(c, out var r);
                sb.AppendLine(new string(' ', d * 2) + Native.Cls(c) + $" [{r.Left},{r.Top} {r.W}x{r.H}] vis={Native.IsWindowVisible(c)}");
                if (d < 3) Walk(c, d + 1);
            }
        }
        IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
        if (tray != IntPtr.Zero) { Native.GetWindowRect(tray, out var r); sb.AppendLine($"Shell_TrayWnd [{r.Left},{r.Top} {r.W}x{r.H}] region={HasRegion(tray)}"); Walk(tray, 1); }
        sb.AppendLine("Status: " + Status);
        try { var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit"); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "diagnostics.txt"), sb.ToString()); } catch { }
        return sb.ToString();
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
        foreach (var cc in Native.Direct(Native.FindWindowEx(Native.FindWindow("Shell_TrayWnd", null), IntPtr.Zero, "TrayNotifyWnd", null))) Native.ShowWindow(cc, Native.SW_SHOWNA);
        regionKey = accentKey = secKey = "";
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
