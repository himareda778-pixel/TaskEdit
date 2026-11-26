using System.Diagnostics;
using System.Drawing;
namespace TaskEdit;

public class TaskItem
{
    public string Key = "", Name = "", Exe = "", Lnk = "", Title = "";
    public bool Pinned, Active;
    public List<IntPtr> Wins = new();
    public Bitmap Icon;
}

// Builds the list of app buttons: pinned apps of the real taskbar + every open window, grouped by program.
public class TaskModel
{
    readonly List<TaskItem> items = new();
    readonly Dictionary<string, Bitmap> icons = new();
    List<(string lnk, string exe, string name)> pinned = new();
    DateTime pinnedRead = DateTime.MinValue;
    string lastSig = "";
    public IReadOnlyList<TaskItem> Items => items;
    public string Sig => lastSig;

    static string PinnedDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

    void ReadPinned()
    {
        pinnedRead = DateTime.Now;
        var list = new List<(string, string, string)>();
        try
        {
            if (Directory.Exists(PinnedDir))
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                foreach (var f in new DirectoryInfo(PinnedDir).GetFiles("*.lnk").OrderBy(f => f.CreationTimeUtc))
                {
                    string target = "";
                    try { target = (string)sh.CreateShortcut(f.FullName).TargetPath; } catch { }
                    list.Add((f.FullName, target ?? "", Path.GetFileNameWithoutExtension(f.Name)));
                }
            }
        }
        catch { }
        pinned = list;
    }

    static List<(IntPtr h, string exe, string title)> Windows()
    {
        var res = new List<(IntPtr, string, string)>();
        uint self = (uint)Environment.ProcessId;
        Native.EnumWindows((h, l) =>
        {
            try
            {
                if (!Native.IsWindowVisible(h)) return true;
                long ex = Native.GetExStyle(h);
                bool app = (ex & Native.WS_EX_APPWINDOW) != 0;
                if ((ex & Native.WS_EX_TOOLWINDOW) != 0 && !app) return true;
                if (!app && Native.GetWindow(h, 4) != IntPtr.Zero) return true; // has an owner
                string title = Native.Title(h);
                if (title.Length == 0) return true;
                if (Native.Cloaked(h)) return true;
                string cls = Native.Cls(h);
                if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow" or "NotifyIconOverflowWindow") return true;
                Native.GetWindowThreadProcessId(h, out uint pid);
                if (pid == self) return true;
                res.Add((h, Native.ProcessPath(h), title));
            }
            catch { }
            return true;
        }, IntPtr.Zero);
        return res;
    }

    static string KeyOf(string exe, string title) =>
        exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) || exe.Length == 0 ? "uwp:" + title : exe.ToLowerInvariant();

    public bool Refresh(bool showPinned)
    {
        if ((DateTime.Now - pinnedRead).TotalSeconds > 5) ReadPinned();
        var wins = Windows();
        var groups = new Dictionary<string, List<(IntPtr h, string exe, string title)>>();
        foreach (var w in wins)
        {
            var k = KeyOf(w.exe, w.title);
            if (!groups.TryGetValue(k, out var g)) groups[k] = g = new();
            g.Add(w);
        }

        // pinned first, in pin order
        if (showPinned)
            foreach (var p in pinned)
            {
                string k = p.exe.Length > 0 ? p.exe.ToLowerInvariant() : "lnk:" + p.lnk.ToLowerInvariant();
                var it = items.FirstOrDefault(x => x.Key == k);
                if (it == null) { it = new TaskItem { Key = k }; items.Insert(items.Count(x => x.Pinned), it); }
                it.Pinned = true; it.Lnk = p.lnk; it.Exe = p.exe; it.Name = p.name;
            }
        foreach (var it in items) if (!showPinned || !pinned.Any(p => (p.exe.Length > 0 ? p.exe.ToLowerInvariant() : "lnk:" + p.lnk.ToLowerInvariant()) == it.Key)) it.Pinned = false;

        foreach (var kv in groups)
        {
            var it = items.FirstOrDefault(x => x.Key == kv.Key);
            if (it == null) { it = new TaskItem { Key = kv.Key, Exe = kv.Value[0].exe, Name = Path.GetFileNameWithoutExtension(kv.Value[0].exe) }; items.Add(it); }
        }
        var fg = Native.GetForegroundWindow();
        foreach (var it in items)
        {
            it.Wins = groups.TryGetValue(it.Key, out var g) ? g.Select(x => x.h).ToList() : new List<IntPtr>();
            it.Title = g != null && g.Count > 0 ? (g.Count == 1 ? g[0].title : g[0].title + "  (" + g.Count + ")") : it.Name;
            it.Active = it.Wins.Contains(fg);
        }
        items.RemoveAll(x => !x.Pinned && x.Wins.Count == 0);
        foreach (var it in items) if (it.Icon == null) it.Icon = LoadIcon(it);

        string sig = string.Join("|", items.Select(x => x.Key + ":" + x.Wins.Count + ":" + (x.Active ? 1 : 0) + ":" + x.Title));
        bool changed = sig != lastSig; lastSig = sig; return changed;
    }

    Bitmap LoadIcon(TaskItem it)
    {
        string ck = it.Lnk.Length > 0 ? it.Lnk : it.Exe.Length > 0 ? it.Exe : it.Key;
        if (icons.TryGetValue(ck, out var c)) return c;
        Bitmap src = null;
        try
        {
            if (it.Key.StartsWith("uwp:") && it.Wins.Count > 0) src = WindowIcon(it.Wins[0]);
            if (src == null && it.Lnk.Length > 0 && File.Exists(it.Lnk)) { using var ic = Icon.ExtractAssociatedIcon(it.Lnk); src = ToBmp(ic); }
            if (src == null && it.Exe.Length > 0 && File.Exists(it.Exe)) { using var ic = Icon.ExtractAssociatedIcon(it.Exe); src = ToBmp(ic); }
            if (src == null && it.Wins.Count > 0) src = WindowIcon(it.Wins[0]);
        }
        catch { }
        if (src != null) icons[ck] = src;   // not cached when null, so it is retried
        return src;
    }

    static Bitmap ToBmp(IntPtr hicon)
    {
        if (hicon == IntPtr.Zero) return null;
        using var t = Icon.FromHandle(hicon);
        return ToBmp(t);
    }
    static Bitmap ToBmp(Icon ic)
    {
        // 32bpp ARGB copy so transparency survives and the source handle can be freed
        var b = new Bitmap(ic.Width, ic.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b)) g.DrawIcon(ic, 0, 0);
        return b;
    }
    static Bitmap WindowIcon(IntPtr h)
    {
        foreach (int kind in new[] { 1, 2, 0 })
        {
            Native.SendMessageTimeout(h, Native.WM_GETICON, (IntPtr)kind, IntPtr.Zero, 2, 100, out var r);
            if (r != IntPtr.Zero) return ToBmp(r);
        }
        var c = Native.GetClassLongPtr(h, -14);
        return c != IntPtr.Zero ? ToBmp(c) : null;
    }

    public void Click(TaskItem it)
    {
        if (it.Wins.Count == 0) { Launch(it); return; }
        var fg = Native.GetForegroundWindow();
        int idx = it.Wins.IndexOf(fg);
        if (idx >= 0) { if (it.Wins.Count == 1) Native.ShowWindow(fg, Native.SW_MINIMIZE); else Native.Activate(it.Wins[(idx + 1) % it.Wins.Count]); }
        else Native.Activate(it.Wins[0]);
    }
    public void Launch(TaskItem it)
    {
        try { Process.Start(new ProcessStartInfo(it.Lnk.Length > 0 ? it.Lnk : it.Exe) { UseShellExecute = true }); } catch { }
    }
    public void Close(TaskItem it) { foreach (var w in it.Wins) Native.PostMessage(w, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero); }
}
