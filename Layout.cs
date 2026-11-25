namespace TaskEdit;

// Absolute screen coordinates. Band = the native Windows taskbar rectangle. TrayL/TrayR = native notification icons (0 when none).
public record LayoutInput(int BandX, int BandY, int BandW, int BandH, int TaskCount, int TrayL, int TrayR);
public record Rc(int X, int Y, int W, int H);
public class LayoutResult
{
    public Rc Pill;                  // centre bar (our own window), absolute
    public int Icon;                 // icon size actually used
    public int BtnW;                 // width of one button
    public int StartX = -1, SearchX = -1, TasksX = -1; // x relative to the pill (-1 = hidden)
    public int VisibleTasks;         // how many app buttons fit
    public Rc Right;                 // right bar around the native tray icons, absolute (null when hidden)
}

// Pure geometry, no Windows calls: unit-testable. Both bars share one vertical band (centred in the native taskbar),
// so nothing is moved inside Explorer and nothing can drift.
public static class LayoutCalc
{
    public const int TaskGap = 2, BtnPad = 6, RightPad = 8;

    public static LayoutResult Compute(LayoutInput i, Look l)
    {
        var r = new LayoutResult();
        int h = Math.Clamp(l.Height, 24, Math.Max(24, i.BandH));
        int y = i.BandY + (i.BandH - h) / 2;
        int icon = Math.Clamp(Math.Min(l.IconSize, h - 8), 12, 64);
        r.Icon = icon;
        int btn = icon + 2 * BtnPad;
        r.BtnW = btn;

        if (l.ShowTray && i.TrayR > i.TrayL)
        {
            int x1 = Math.Max(i.BandX, i.TrayL - RightPad), x2 = Math.Min(i.BandX + i.BandW, i.TrayR + 4);
            r.Right = new Rc(x1, y, x2 - x1, h);
        }
        int rightW = r.Right == null ? 0 : r.Right.W + 8;

        var order = l.Order.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        foreach (var k in new[] { "start", "search", "tasks" }) if (!order.Contains(k)) order.Add(k);
        order = order.Distinct().ToList();

        int pad = Math.Max(0, l.Padding), gap = Math.Max(0, l.IconGap);
        int maxPill = Math.Max(btn + 2 * pad, i.BandW - 2 * Math.Max(rightW, 0) - 16);
        int fixedParts = 0, nFixed = 0;
        if (l.ShowStart) { fixedParts += btn; nFixed++; }
        if (l.ShowSearch) { fixedParts += btn; nFixed++; }
        int avail = maxPill - 2 * pad - fixedParts - gap * nFixed; // room for apps
        int fit = Math.Max(0, (avail + TaskGap) / (btn + TaskGap));
        int tasks = Math.Min(i.TaskCount, fit);
        r.VisibleTasks = tasks;
        int tasksW = tasks == 0 ? 0 : tasks * btn + (tasks - 1) * TaskGap;

        var parts = new List<(string k, int w)>();
        foreach (var k in order)
        {
            int w = k == "start" ? (l.ShowStart ? btn : 0) : k == "search" ? (l.ShowSearch ? btn : 0) : tasksW;
            if (w > 0) parts.Add((k, w));
        }
        int content = parts.Sum(p => p.w) + gap * Math.Max(0, parts.Count - 1);
        int minPill = Math.Max(content + 2 * pad, h);
        int pillW = l.Width > 0 ? Math.Clamp(l.Width, minPill, Math.Max(minPill, maxPill)) : minPill;
        int px = i.BandX + (i.BandW - pillW) / 2;
        if (px < i.BandX) px = i.BandX;
        r.Pill = new Rc(px, y, pillW, h);

        int free = pillW - 2 * pad - content;
        int x = pad + (l.Align == "Start" ? 0 : l.Align == "End" ? free : free / 2);
        foreach (var p in parts)
        {
            if (p.k == "start") r.StartX = x; else if (p.k == "search") r.SearchX = x; else r.TasksX = x;
            x += p.w + gap;
        }
        return r;
    }
}
