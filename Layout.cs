namespace WasatBar;

public record LayoutInput(int ScreenW, int BarH, int StartW, int SearchW, int TasksW, int TrayW, int ClockW, int ShowDeskW, bool TopEdge);
public record Slot(int X, int W);
public class LayoutResult
{
    public Slot Start, Search, Tasks, Tray;      // x relative to taskbar window
    public int PillX, PillW, PillY, PillH;
    public int ClockX, ClockPillX, ClockPillW, ShowDeskX;
    public int ContentY;                         // top of the vertical band content is centred in
}

// Pure geometry, no Windows calls: unit-testable.
public static class LayoutCalc
{
    public static LayoutResult Compute(LayoutInput i, Look l)
    {
        var r = new LayoutResult();
        int margin = Math.Max(0, l.EdgeMargin);
        int pillH = Math.Clamp(l.Height, 24, Math.Max(24, i.BarH - margin));
        r.PillH = pillH;
        r.PillY = i.TopEdge ? margin : i.BarH - margin - pillH;
        r.ContentY = r.PillY;

        var order = l.Order.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        foreach (var k in new[] { "start", "search", "tasks" }) if (!order.Contains(k)) order.Add(k);
        int Wof(string k) => k switch { "start" => l.ShowStart ? i.StartW : 0, "search" => l.ShowSearch ? i.SearchW : 0, _ => i.TasksW };

        int gap = Math.Max(0, l.IconGap);
        var parts = new List<(string k, int w)>();
        foreach (var k in order.Distinct()) if (Wof(k) > 0) parts.Add((k, Wof(k)));
        int trayW = l.ShowTray ? i.TrayW : 0;
        int content = parts.Sum(p => p.w) + gap * Math.Max(0, parts.Count - 1);
        if (trayW > 0) content += (parts.Count > 0 ? gap : 0) + trayW;

        int pad = Math.Max(0, l.Padding);
        int minPill = content + 2 * pad;
        // keep the clock pill from overlapping the centre pill
        int clockPillW = l.ClockPill ? i.ClockW + i.ShowDeskW + 16 : 0;
        int maxPill = Math.Max(minPill, i.ScreenW - 2 * (clockPillW + 8));
        int pillW = l.Width > 0 ? Math.Clamp(l.Width, minPill, maxPill) : minPill;
        pillW = Math.Min(pillW, i.ScreenW);
        r.PillW = pillW;
        r.PillX = (i.ScreenW - pillW) / 2;

        int free = pillW - 2 * pad - content;
        int x = r.PillX + pad + l.Align switch { "Start" => 0, "End" => free, _ => free / 2 };
        foreach (var p in parts)
        {
            var s = new Slot(x, p.w);
            if (p.k == "start") r.Start = s; else if (p.k == "search") r.Search = s; else r.Tasks = s;
            x += p.w + gap;
        }
        r.Tray = new Slot(x, trayW);

        r.ShowDeskX = i.ScreenW - i.ShowDeskW;
        r.ClockX = r.ShowDeskX - i.ClockW;
        r.ClockPillW = clockPillW;
        r.ClockPillX = i.ScreenW - clockPillW;
        return r;
    }
}
