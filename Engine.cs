using Microsoft.Win32;
using System.Diagnostics;
using System.Windows.Forms;
namespace TaskEdit;

// Design: nothing inside Explorer is moved. The native taskbar is only clipped (SetWindowRgn) so that just its own
// notification icons stay visible as the right bar. Start, Search and apps are drawn by our own window (BarWindow).
public class Engine : IDisposable
{
    readonly AppConfig cfg;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    readonly TaskModel model = new();
    BarWindow bar;
    public string Status = "";
    bool applied;
    string regionKey = "";
    int tick;
    public event Action StatusChanged;

    public Engine(AppConfig c) { cfg = c; timer.Tick += (s, e) => Tick(); timer.Start(); }

    public void Tick()
    {
        try
        {
            if (!cfg.Enabled) { if (applied) SoftRestore(); return; }
            Apply();
        }
        catch (Exception ex) { SetStatus("خطأ: " + ex.Message); try { File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit", "error.txt"), ex.ToString()); } catch { } }
    }

    void SetStatus(string s) { if (s != Status) { Status = s; StatusChanged?.Invoke(); } }

    static uint Abgr(string hex, int opacity)
    {
        var c = System.Drawing.ColorTranslator.FromHtml(hex);
        int a = Math.Clamp(opacity * 255 / 100, 1, 255);
        return (uint)((a << 24) | (c.B << 16) | (c.G << 8) | c.R);
    }

    static bool HasRegion(IntPtr h)
    {
        IntPtr t = Native.CreateRectRgn(0, 0, 1, 1);
        int res = Native.GetWindowRgn(h, t);
        Native.DeleteObject(t);
        return res != 0;
    }

    void Apply()
    {
        var look = cfg.Cur;
        tick++;
        IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) { SetStatus("شريط المهام غير موجود (Explorer يعيد التشغيل؟)"); return; }
        Native.GetWindowRect(tray, out var tr);
        if (tr.H > tr.W) { SetStatus("الشريط على جانب الشاشة: غير مدعوم، انقله للأسفل أو للأعلى"); return; }
        if (tr.H < 20) { return; } // taskbar auto-hidden / sliding

        IntPtr notify = Native.FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
        if (notify == IntPtr.Zero) { SetStatus("لم أجد منطقة الإشعارات (إصدار ويندوز غير متوقع)"); return; }
        IntPtr clock = Native.FindWindowEx(notify, IntPtr.Zero, "TrayClockWClass", null);
        IntPtr desk = Native.FindWindowEx(notify, IntPtr.Zero, "TrayShowDesktopButtonWClass", null);

        // bounding box of the notification icons (language, tray icons, sound, network, notifications), clock and show-desktop excluded
        int tl = int.MaxValue, trr = int.MinValue;
        foreach (var h in Native.Direct(notify))
        {
            if (h == desk || (h == clock && !look.ShowClock) || !Native.IsWindowVisible(h)) continue;
            Native.GetWindowRect(h, out var r);
            if (r.W <= 0) continue;
            tl = Math.Min(tl, r.Left); trr = Math.Max(trr, r.Right);
        }
        if (tl == int.MaxValue) { Native.GetWindowRect(notify, out var nr); tl = nr.Left; trr = nr.Right; }

        bool changed = model.Refresh(look.ShowPinned);
        var L = LayoutCalc.Compute(new LayoutInput(tr.Left, tr.Top, tr.W, tr.H, model.Items.Count, look.ShowTray ? tl : 0, look.ShowTray ? trr : 0), look);

        // ---- right bar: clip the native taskbar to the notification icons only ----
        int rr = Math.Max(0, look.Radius) * 2;
        int cl = look.ClipLeft, cr = look.ClipRight, ct = look.ClipTop, cb = look.ClipBottom;
        Rc box = null;
        if (L.Right != null)
        {
            int x1 = L.Right.X - tr.Left + cl, x2 = L.Right.X - tr.Left + L.Right.W - cr, y1 = L.Right.Y - tr.Top + ct, y2 = L.Right.Y - tr.Top + L.Right.H - cb;
            box = (x2 - x1 < 20 || y2 - y1 < 12) ? new Rc(L.Right.X - tr.Left, L.Right.Y - tr.Top, L.Right.W, L.Right.H) : new Rc(x1, y1, x2 - x1, y2 - y1);
        }
        string rk = $"{tr.Left},{tr.Top},{tr.W}x{tr.H}|{box}|{rr}";
        if (rk != regionKey || !HasRegion(tray))
        {
            IntPtr rgn = box == null ? Native.CreateRectRgn(0, 0, 0, 0) : Native.CreateRoundRectRgn(box.X, box.Y, box.X + box.W + 1, box.Y + box.H + 1, rr, rr);
            if (Native.SetWindowRgn(tray, rgn, true) == 0) Native.DeleteObject(rgn);
            regionKey = rk;
        }
        int state = look.Effect == "Blur" ? 3 : look.Effect == "Acrylic" ? 4 : 2;
        if (tick % 4 == 1) Native.SetAccent(tray, state, Abgr(look.Color, look.Opacity));

        // ---- centre bar: our own window ----
        bool layered = look.Effect == "Solid";
        if (bar != null && bar.Layered != layered) { try { bar.Close(); } catch { } bar = null; }
        if (bar == null)
        {
            try { bar = new BarWindow(layered, model); changed = true; }
            catch (Exception ex)
            {
                cfg.Enabled = false; EmergencyRestore();
                try { File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit", "error.txt"), ex.ToString()); } catch { }
                SetStatus("تعذر إنشاء الشريط، تم إرجاع شريط ويندوز الأصلي: " + ex.Message); return;
            }
        }
        var fg = Native.GetForegroundWindow();
        bool full = false;
        if (fg != IntPtr.Zero && fg != tray && fg != bar.Handle)
        {
            string fc = Native.Cls(fg);
            if (fc != "Progman" && fc != "WorkerW" && Native.GetWindowRect(fg, out var fr))
            {
                var sb = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                full = fr.Left <= sb.Left && fr.Top <= sb.Top && fr.Right >= sb.Right && fr.Bottom >= sb.Bottom && !Native.IsIconic(fg);
            }
        }
        bar.SetShown(!full);
        if (!full) bar.Update(L, look, changed || tick % 40 == 0);

        applied = true;
        SetStatus($"يعمل · شريط المهام الأصلي {tr.H}px · تطبيقات: {model.Items.Count}" + (L.Right == null ? " · الأيقونات اليمين مخفية" : ""));
    }

    public string Diagnose()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("TaskEdit 2.0.0 diagnostics " + DateTime.Now);
        sb.AppendLine("OS " + Environment.OSVersion + "; screen " + System.Windows.Forms.Screen.PrimaryScreen.Bounds);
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
        sb.AppendLine("Apps: " + string.Join(", ", model.Items.Select(i => i.Name + (i.Pinned ? "(pin)" : "") + "x" + i.Wins.Count)));
        sb.AppendLine("Status: " + Status);
        try { var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit"); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "diagnostics.txt"), sb.ToString()); } catch { }
        return sb.ToString();
    }

    // Undo clipping and colour. The native taskbar goes back to normal at once.
    public void SoftRestore()
    {
        try
        {
            try { bar?.Close(); } catch { }
            bar = null;
            foreach (var w in new[] { Native.FindWindow("Shell_TrayWnd", null) })
            {
                if (w == IntPtr.Zero) continue;
                Native.SetWindowRgn(w, IntPtr.Zero, true);
                Native.SetAccent(w, 0, 0);
                Native.SetWindowPos(w, IntPtr.Zero, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_FRAMECHANGED | Native.SWP_NOACTIVATE);
            }
            Native.SendMessage((IntPtr)0xFFFF, Native.WM_SETTINGCHANGE, IntPtr.Zero, "TraySettings");
        }
        catch { }
        regionKey = "";
        applied = false;
    }

    public static void EmergencyRestore()
    {
        try
        {
            var w = Native.FindWindow("Shell_TrayWnd", null);
            if (w != IntPtr.Zero) { Native.SetWindowRgn(w, IntPtr.Zero, true); Native.SetAccent(w, 0, 0); }
        }
        catch { }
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

    // Hiding the clock uses Windows' own policy so the other icons move over by themselves (needs an Explorer restart).
    const string PolKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    public static bool ClockHidden()
    {
        using var k = Registry.CurrentUser.OpenSubKey(PolKey);
        return (k?.GetValue("HideClock") as int? ?? 0) == 1;
    }
    public static void SetClockHidden(bool hide)
    {
        using var k = Registry.CurrentUser.CreateSubKey(PolKey);
        if (hide) k.SetValue("HideClock", 1, RegistryValueKind.DWord); else k.DeleteValue("HideClock", false);
    }

    public static void SetAutoStart(bool on)
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
        if (k == null) return;
        if (on) k.SetValue("TaskEdit", "\"" + Environment.ProcessPath + "\" --background"); else k.DeleteValue("TaskEdit", false);
    }

    public void Dispose() { timer.Stop(); SoftRestore(); }
}
