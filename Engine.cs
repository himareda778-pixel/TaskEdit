using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace TaskEdit;

// Design: nothing inside Explorer is moved. The native taskbar is only clipped (SetWindowRgn) so that just its own
// notification icons stay visible as the right bar. Start, Search and apps are drawn by our own window (BarWindow).
// Every decision is written to %APPDATA%\TaskEdit\log.txt so a silent failure is impossible.
public class Engine : IDisposable
{
    readonly AppConfig cfg;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    readonly TaskModel model = new();
    BarWindow bar;
    public string Status = "";
    public bool StatusError;
    bool applied;
    string regionKey = "";
    int tick, barFails, rgnFails;
    bool clipStarted;
    string lastBlock = "";
    bool autoHideLogged, synthLogged, verticalLogged;
    public event Action StatusChanged;
    public event Action<string> RepeatedFailure;   // MainForm shows a balloon the user cannot miss
    public event Action Clipped;                    // fired once, the first time the real taskbar is clipped

    // The last layout, so the settings window can offer ranges the band can actually reach.
    public LayoutResult Last { get; private set; }

    public static string Version => typeof(Engine).Assembly.GetName().Version?.ToString(3) ?? "?";

    public Engine(AppConfig c) { cfg = c; timer.Tick += (s, e) => Tick(); timer.Start(); }

    static string LogDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit");
    public static string LogPath => Path.Combine(LogDir, "log.txt");
    public static void Log(string msg)
    {
        try
        {
            Directory.CreateDirectory(LogDir);
            var fi = new FileInfo(LogPath);
            if (fi.Exists && fi.Length > 60000)
            {
                var all = File.ReadAllText(LogPath);
                File.WriteAllText(LogPath, all.Substring(all.Length / 2));
            }
            File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ") + msg + Environment.NewLine);
        }
        catch { }
    }

    public void Tick()
    {
        try
        {
            if (!cfg.Enabled) { if (applied) SoftRestore(); return; }
            Apply();
        }
        catch (Exception ex)
        {
            SetStatus("خطأ: " + ex.Message, true);
            Log("TICK EXCEPTION: " + ex);
            try { File.WriteAllText(Path.Combine(LogDir, "error.txt"), ex.ToString()); } catch { }
        }
    }

    void SetStatus(string s, bool err = false)
    {
        if (s != Status || err != StatusError)
        {
            Status = s; StatusError = err;
            Log("status: " + s);
            StatusChanged?.Invoke();
        }
    }

    void Blocked(string reason)
    {
        SetStatus(reason, true);
        if (reason != lastBlock)
        {
            lastBlock = reason;
            Log("blocked: " + reason);
        }
    }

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

    // The true taskbar rect, even while auto-hidden: ABM_GETTASKBARPOS first, GetWindowRect as fallback.
    static bool TaskbarRect(IntPtr tray, out RECT r)
    {
        var abd = new Native.APPBARDATA { cbSize = Marshal.SizeOf<Native.APPBARDATA>() };
        if (Native.SHAppBarMessage(Native.ABM_GETTASKBARPOS, ref abd) != IntPtr.Zero && abd.rc.W > 40 && abd.rc.H > 0)
        {
            r = abd.rc;
            return true;
        }
        return Native.GetWindowRect(tray, out r) && r.W > 0;
    }

    static bool AutoHideOn()
    {
        var abd = new Native.APPBARDATA { cbSize = Marshal.SizeOf<Native.APPBARDATA>() };
        return (Native.SHAppBarMessage(Native.ABM_GETSTATE, ref abd).ToInt32() & Native.ABS_AUTOHIDE) != 0;
    }
    static void SetAutoHide(bool on)
    {
        var abd = new Native.APPBARDATA { cbSize = Marshal.SizeOf<Native.APPBARDATA>(), lParam = on ? Native.ABS_AUTOHIDE : Native.ABS_ALWAYSONTOP };
        Native.SHAppBarMessage(Native.ABM_SETSTATE, ref abd);
    }

    // Move the Windows taskbar to the bottom edge (StuckRects3), then restart Explorer so it takes effect.
    public static void MoveTaskbarToBottom()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3", true);
            var v = k?.GetValue("Settings") as byte[];
            if (v != null && v.Length > 12) { v[12] = 3; k.SetValue("Settings", v, RegistryValueKind.Binary); Log("taskbar edge set to bottom in StuckRects3"); }
        }
        catch (Exception ex) { Log("MoveTaskbarToBottom failed: " + ex.Message); }
        HardRestore();
    }

    void Apply()
    {
        var look = cfg.Cur;
        tick++;
        IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) { Blocked("شريط المهام غير موجود (Explorer يعيد التشغيل؟)"); return; }

        // Auto-hide hides the very band we customise: switch it off once so the result is visible.
        if (cfg.FixAutoHide && AutoHideOn())
        {
            SetAutoHide(false);
            Log("auto-hide was ON -> switched OFF");
            if (!autoHideLogged) { autoHideLogged = true; SetStatus("الإخفاء التلقائي كان شغال، قفلته عشان الشريط يبان"); }
        }

        if (!TaskbarRect(tray, out var tr)) { Blocked("تعذر قراءة مكان شريط المهام"); return; }

        if (tr.H > tr.W)
        {
            if (applied) SoftRestore();
            Blocked("شريط ويندوز على جنب الشاشة: الشريط المخصص يحتاجه فوق أو تحت. في الإعدادات زرار ينقله تحت.");
            if (!verticalLogged)
            {
                verticalLogged = true;
                Log("vertical taskbar detected " + tr);
                RepeatedFailure?.Invoke("شريط ويندوز عندك على جنب الشاشة. الشريط المخصص يشتغل لما يكون فوق أو تحت بس.");
            }
            return;
        }
        lastBlock = "";

        if (tr.H < 20)
        {
            // Taskbar still hidden: synthesize the bottom band so the bars still land where the taskbar will be.
            var sb = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            tr = new RECT { Left = sb.Left, Top = sb.Bottom - 40, Right = sb.Right, Bottom = sb.Bottom };
            if (!synthLogged) { synthLogged = true; Log("taskbar rect hidden; synthesized bottom band " + tr); }
        }

        IntPtr notify = Native.FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
        if (notify == IntPtr.Zero)
        {
            var kids = string.Join(", ", Native.Direct(tray).Select(Native.Cls));
            Blocked("لم أجد منطقة الإشعارات (إصدار ويندوز غير متوقع)");
            if (tick % 40 == 1) Log("TrayNotifyWnd missing; Shell_TrayWnd children: " + kids);
            return;
        }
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
        Last = L;

        // ---- right bar: clip the native taskbar to the notification icons only ----
        int rr = Math.Max(0, look.Radius) * 2;
        int cl = look.ClipLeft, cr = look.ClipRight, ct = look.ClipTop, cb = look.ClipBottom;
        Rc box = null;
        if (L.Right != null)
        {
            // Same clamp as the centre bar: a clip value can never cancel the whole background.
            var cbx = LayoutCalc.ClampClip(L.Right.W, L.Right.H, cl, cr, ct, cb);
            box = new Rc(L.Right.X - tr.Left + cbx.L, L.Right.Y - tr.Top + cbx.T, L.Right.W - cbx.L - cbx.R, L.Right.H - cbx.T - cbx.B);
        }
        string rk = $"{tr.Left},{tr.Top},{tr.W}x{tr.H}|{box}|{rr}";
        if (rk != regionKey || !HasRegion(tray))
        {
            IntPtr rgn = box == null ? Native.CreateRectRgn(0, 0, 0, 0) : Native.CreateRoundRectRgn(box.X, box.Y, box.X + box.W + 1, box.Y + box.H + 1, rr, rr);
            int ok = Native.SetWindowRgn(tray, rgn, true);
            if (ok == 0)
            {
                int err = Marshal.GetLastWin32Error();
                Native.DeleteObject(rgn);
                rgnFails++;
                Log($"SetWindowRgn on taskbar FAILED err={err} (n={rgnFails})");
                if (rgnFails == 3) RepeatedFailure?.Invoke("ويندوز رفض يقص الشريط الأصلي (خطأ رقم " + err + ")");
            }
            else { if (rgnFails > 0) Log("SetWindowRgn recovered"); rgnFails = 0; }
            regionKey = rk;
            // Nothing needs a watchdog until the taskbar actually carries our clip.
            if (ok != 0 && !clipStarted) { clipStarted = true; try { Clipped?.Invoke(); } catch { } }
        }
        // Tint the native taskbar behind the tray icons. The centre bar is a layered window and cannot take
        // a DWM backdrop, so it paints one solid tint instead of offering an effect that never shows.
        if (tick % 4 == 1) Native.SetAccent(tray, 2, Abgr(look.Color, look.Opacity));

        // ---- centre bar: our own window ----
        if (bar == null && (barFails == 0 || tick % 4 == 0))
        {
            try { bar = new BarWindow(model); changed = true; if (barFails > 0) Log("bar window recovered"); barFails = 0; }
            catch (Exception ex)
            {
                barFails++;
                Log("BAR WINDOW CREATION FAILED (n=" + barFails + "): " + ex);
                try { File.WriteAllText(Path.Combine(LogDir, "error.txt"), ex.ToString()); } catch { }
                SetStatus("تعذر إنشاء الشريط (المحاولة " + barFails + "): " + ex.Message, true);
                if (barFails == 3) RepeatedFailure?.Invoke("الشريط المخصص مش قادر يترسم: " + ex.Message);
            }
        }
        if (bar != null)
        {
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
            if (!full) bar.UpdateBar(L, look, changed || tick % 40 == 0);
        }

        applied = true;
        SetStatus($"يعمل · شريط المهام الأصلي {tr.H}px · تطبيقات: {model.Items.Count}" + (L.Right == null ? " · الأيقونات اليمين مخفية" : ""));
    }

    public string Diagnose()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("TaskEdit " + Version + " diagnostics " + DateTime.Now);
        sb.AppendLine("OS " + Environment.OSVersion + "; screen " + System.Windows.Forms.Screen.PrimaryScreen.Bounds);
        sb.AppendLine("auto-hide: " + (AutoHideOn() ? "ON" : "off"));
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
        try
        {
            Directory.CreateDirectory(LogDir);
            File.WriteAllText(Path.Combine(LogDir, "diagnostics.txt"), sb.ToString());
            if (File.Exists(LogPath)) sb.AppendLine("--- log tail ---").AppendLine(string.Join(Environment.NewLine, File.ReadAllLines(LogPath).TakeLast(40)));
        }
        catch { }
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
            NotifyTraySettings();
        }
        catch { }
        regionKey = "";
        applied = false;
    }

    public static bool TaskbarFound() => Native.FindWindow("Shell_TrayWnd", null) != IntPtr.Zero;

    // True when the real taskbar still carries our clip: the state that has to be undone after a crash.
    public static bool TaskbarClipped()
    {
        var w = Native.FindWindow("Shell_TrayWnd", null);
        return w != IntPtr.Zero && HasRegion(w);
    }

    public static void NotifyTraySettings()
    {
        try { Native.SendMessage((IntPtr)0xFFFF, Native.WM_SETTINGCHANGE, IntPtr.Zero, "TraySettings"); } catch { }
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

