using System;
using System.Collections.Generic;

namespace TaskEdit.Core
{
    public struct Rc
    {
        public int X, Y, W, H;
        public Rc(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
        public int Right => X + W;
        public int Bottom => Y + H;
        public int CenterX => X + W / 2;
        public bool IsEmpty => W <= 0 || H <= 0;
        public bool Contains(int px, int py) => px >= X && px < Right && py >= Y && py < Bottom;
        public Rc Inflate(int d) => new Rc(X - d, Y - d, W + 2 * d, H + 2 * d);
        public bool IntersectsWith(Rc o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;
        public bool ContainsRect(Rc o) => o.X >= X && o.Y >= Y && o.Right <= Right && o.Bottom <= Bottom;
        public override string ToString() => "[" + X + "," + Y + " " + W + "x" + H + "]";
    }

    public sealed class PlacedItem
    {
        public BarItemKind Kind { get; set; }
        /// <summary>Index within its kind: which pinned entry or which running app.</summary>
        public int Index { get; set; }
        public Rc Rect { get; set; }
        public bool InCapsule { get; set; }
        public override string ToString() => BarItemKindText.ToText(Kind) + "#" + Index + Rect;
    }

    public sealed class LayoutInput
    {
        public Capabilities Caps { get; set; } = new Capabilities();
        public BarSettings Look { get; set; } = new BarSettings();
        public int MonitorLeft { get; set; }
        public int MonitorTop { get; set; }
        public int PinnedCount { get; set; }
        public int RunningCount { get; set; }
    }

    public sealed class BarLayoutResult
    {
        public Rc Bar { get; set; }
        public Rc Centre { get; set; }
        public Rc Capsule { get; set; }
        public List<PlacedItem> Items { get; set; } = new List<PlacedItem>();
        public int ButtonWidth { get; set; }
        public int IconSize { get; set; }
        public int Height { get; set; }
        public int VisiblePinned { get; set; }
        public int VisibleRunning { get; set; }
        public List<string> Warnings { get; set; } = new List<string>();

        public bool CentreVisible => !Centre.IsEmpty;
        public bool CapsuleVisible => !Capsule.IsEmpty;

        public PlacedItem? HitTest(int px, int py)
        {
            for (int i = Items.Count - 1; i >= 0; i--)
                if (Items[i].Rect.Contains(px, py)) return Items[i];
            return null;
        }

        /// <summary>Single-line description of the layout, written to the log on every apply.</summary>
        public string Describe()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("bar=").Append(Bar).Append(" centre=").Append(Centre).Append(" capsule=").Append(Capsule);
            sb.Append(" btn=").Append(ButtonWidth).Append(" icon=").Append(IconSize);
            sb.Append(" pinned=").Append(VisiblePinned).Append(" running=").Append(VisibleRunning);
            if (Warnings.Count > 0) sb.Append(" warnings=").Append(string.Join("|", Warnings.ToArray()));
            return sb.ToString();
        }
    }

    /// <summary>
    /// Pure geometry for the whole bar. No Windows calls, so every rule here is unit tested:
    /// nothing is ever drawn outside its capsule, no capsule leaves the bar, and the two capsules
    /// never overlap. The renderer draws exactly these rectangles, so the preview and the bar agree.
    /// </summary>
    public static class BarLayout
    {
        public static BarLayoutResult Compute(LayoutInput input)
        {
            var caps = input.Caps;
            var look = input.Look;
            var r = new BarLayoutResult();
            int dpi = caps.Dpi <= 0 ? 96 : caps.Dpi;

            int h = Math.Max(CapabilityRanges.MinBarHeight, look.Height);
            int pad = Math.Max(0, look.Padding);
            int gap = Math.Max(0, look.IconGap);
            int icon = Math.Max(8, look.IconSize);
            int buttonPad = Num.Scale(5, dpi);
            int btn = icon + 2 * buttonPad;
            int capsulePad = Num.Scale(4, dpi);
            int edge = Math.Max(0, look.EdgeMargin);

            int barW = look.Width > 0 ? look.Width : caps.ScreenWidth - 2 * edge;
            barW = Math.Min(barW, caps.ScreenWidth);
            int barX = input.MonitorLeft + (caps.ScreenWidth - barW) / 2;
            int barY = input.MonitorTop + caps.ScreenHeight - edge - h;
            r.Bar = new Rc(barX, barY, barW, h);
            r.ButtonWidth = btn;
            r.IconSize = icon;
            r.Height = h;

            // ---- right capsule ----
            var capsuleKinds = new List<BarItemKind>();
            foreach (var k in new[] { BarItemKind.Network, BarItemKind.Volume, BarItemKind.Notifications, BarItemKind.TraySettings })
                if (look.IsShown(k)) capsuleKinds.Add(k);

            Func<int, int> capsuleWidthOf = n => n == 0 ? 0 : n * btn + (n - 1) * gap + 2 * capsulePad;
            int capsuleW = capsuleWidthOf(capsuleKinds.Count);
            while (capsuleKinds.Count > 0 && capsuleW > barW - btn)
            {
                var dropped = capsuleKinds[capsuleKinds.Count - 1];
                capsuleKinds.RemoveAt(capsuleKinds.Count - 1);
                capsuleW = capsuleWidthOf(capsuleKinds.Count);
                r.Warnings.Add("right capsule item '" + BarItemKindText.ToText(dropped) + "' hidden: no room at this width");
            }
            int capsuleX = barX + barW - capsuleW;
            r.Capsule = capsuleKinds.Count == 0 ? new Rc(barX + barW, barY, 0, h) : new Rc(capsuleX, barY, capsuleW, h);

            int x = r.Capsule.X + capsulePad;
            for (int i = 0; i < capsuleKinds.Count; i++)
            {
                r.Items.Add(new PlacedItem
                {
                    Kind = capsuleKinds[i],
                    Index = 0,
                    Rect = new Rc(x, barY + (h - btn) / 2, btn, btn),
                    InCapsule = true
                });
                x += btn + gap;
            }

            // ---- centre capsule ----
            var order = look.CentreOrder();
            bool showStart = look.ShowStart;
            bool showSearch = look.ShowSearch;
            int pinned = look.IsShown(BarItemKind.Pinned) ? Math.Max(0, input.PinnedCount) : 0;
            int running = look.IsShown(BarItemKind.Running) ? Math.Max(0, input.RunningCount) : 0;

            int freeEnd = barX + barW - (capsuleW > 0 ? capsuleW + gap : 0);
            int centreLimit = freeEnd - barX;

            Func<int, int, bool, bool, int> contentOf = (p, run, st, se) =>
            {
                var widths = new List<int>();
                foreach (var k in order)
                {
                    if (k == BarItemKind.Start && st) widths.Add(btn);
                    else if (k == BarItemKind.Search && se) widths.Add(btn);
                    else if (k == BarItemKind.Pinned) for (int i = 0; i < p; i++) widths.Add(btn);
                    else if (k == BarItemKind.Running) for (int i = 0; i < run; i++) widths.Add(btn);
                }
                if (widths.Count == 0) return 0;
                int total = 0;
                foreach (var w in widths) total += w;
                return total + gap * (widths.Count - 1);
            };

            // Fit the centre group by giving up padding first, then the least important groups,
            // so a narrow bar degrades in a way the user can see instead of drawing outside itself.
            int padEff = pad;
            int content = contentOf(pinned, running, showStart, showSearch);
            while (padEff > 0 && content + 2 * padEff > centreLimit) padEff--;
            while (running > 0 && content + 2 * padEff > centreLimit)
            {
                running--;
                content = contentOf(pinned, running, showStart, showSearch);
            }
            if (running < input.RunningCount && look.IsShown(BarItemKind.Running))
                r.Warnings.Add((input.RunningCount - running) + " running app(s) hidden: no room at this width");
            while (pinned > 0 && content + 2 * padEff > centreLimit)
            {
                pinned--;
                content = contentOf(pinned, running, showStart, showSearch);
            }
            if (pinned < input.PinnedCount && look.IsShown(BarItemKind.Pinned))
                r.Warnings.Add((input.PinnedCount - pinned) + " pinned app(s) hidden: no room at this width");
            if (showSearch && content + 2 * padEff > centreLimit)
            {
                showSearch = false;
                content = contentOf(pinned, running, showStart, showSearch);
                r.Warnings.Add("search button hidden: no room at this width");
            }
            if (showStart && content + 2 * padEff > centreLimit)
            {
                showStart = false;
                content = contentOf(pinned, running, showStart, showSearch);
                r.Warnings.Add("start button hidden: no room at this width");
            }

            r.VisiblePinned = pinned;
            r.VisibleRunning = running;

            int centreW = 0;
            if (content > 0 && content + 2 * padEff <= centreLimit)
                centreW = Math.Min(centreLimit, Math.Max(content + 2 * padEff, Math.Min(h, centreLimit)));
            if (centreW < btn) centreW = 0;
            if (content > 0 && centreW == 0)
                r.Warnings.Add("centre bar hidden: the bar is too narrow for even one button");

            int cx;
            if (centreW <= 0) cx = barX;
            else if (string.Equals(look.Align, "Start", StringComparison.OrdinalIgnoreCase)) cx = barX;
            else if (string.Equals(look.Align, "End", StringComparison.OrdinalIgnoreCase)) cx = freeEnd - centreW;
            else cx = barX + (freeEnd - barX - centreW) / 2;
            if (cx < barX) cx = barX;
            r.Centre = centreW <= 0 ? new Rc(barX, barY, 0, h) : new Rc(cx, barY, centreW, h);

            if (centreW > 0)
            {
                int inner = centreW - 2 * padEff;
                int startX = cx + padEff + Math.Max(0, (inner - content) / 2);
                int ix = startX;
                int pinnedIndex = 0, runningIndex = 0;
                foreach (var k in order)
                {
                    if (k == BarItemKind.Start && showStart)
                    {
                        r.Items.Add(new PlacedItem { Kind = BarItemKind.Start, Rect = new Rc(ix, barY + (h - btn) / 2, btn, btn) });
                        ix += btn + gap;
                    }
                    else if (k == BarItemKind.Search && showSearch)
                    {
                        r.Items.Add(new PlacedItem { Kind = BarItemKind.Search, Rect = new Rc(ix, barY + (h - btn) / 2, btn, btn) });
                        ix += btn + gap;
                    }
                    else if (k == BarItemKind.Pinned)
                    {
                        for (int i = 0; i < pinned; i++)
                        {
                            r.Items.Add(new PlacedItem { Kind = BarItemKind.Pinned, Index = pinnedIndex++, Rect = new Rc(ix, barY + (h - btn) / 2, btn, btn) });
                            ix += btn + gap;
                        }
                    }
                    else if (k == BarItemKind.Running)
                    {
                        for (int i = 0; i < running; i++)
                        {
                            r.Items.Add(new PlacedItem { Kind = BarItemKind.Running, Index = runningIndex++, Rect = new Rc(ix, barY + (h - btn) / 2, btn, btn) });
                            ix += btn + gap;
                        }
                    }
                }
            }

            return r;
        }
    }
}
