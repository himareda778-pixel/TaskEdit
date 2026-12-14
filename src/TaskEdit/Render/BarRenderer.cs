using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using TaskEdit.Core;
using TaskEdit.Shell;

namespace TaskEdit.Render
{
    internal sealed class BarRenderState
    {
        public BarLayoutResult Layout;
        public BarSettings Look;
        public Color Background;
        public Color Glyph;
        public Func<PlacedItem, Bitmap> IconFor;
        public int HoveredIndex = -1;
        public IndicatorState Indicators;
        public string ClockText = "";
        public int ClockSize = 14;
        /// <summary>0..1 per item, used for the appear animation. Null means fully shown.</summary>
        public Func<PlacedItem, double> ItemProgress;
        /// <summary>0..1 for the hover highlight, so it fades instead of jumping.</summary>
        public double HoverProgress = 1.0;
    }

    /// <summary>
    /// The only code that draws the bar. The settings window's preview calls this same method with the same
    /// settings and the same layout engine, so the preview cannot show something the bar will not do.
    /// </summary>
    internal static class BarRenderer
    {
        public static Bitmap Render(BarRenderState state)
        {
            var layout = state.Layout;
            var look = state.Look;
            int w = Math.Max(1, layout.Bar.W);
            int h = Math.Max(1, layout.Bar.H);
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);

                int radius = Math.Max(0, look.CornerRadius);
                DrawCapsule(g, ToLocal(layout.Centre, layout), radius, state.Background);
                DrawCapsule(g, ToLocal(layout.Capsule, layout), radius, state.Background);

                for (int i = 0; i < layout.Items.Count; i++)
                {
                    var item = layout.Items[i];
                    var rect = ToLocal(item.Rect, layout);
                    if (i == state.HoveredIndex) DrawHover(g, rect, radius, state.HoverProgress);
                    double progress = state.ItemProgress == null ? 1.0 : state.ItemProgress(item);
                    if (progress >= 0.999)
                    {
                        DrawItem(g, state, item, rect);
                    }
                    else if (progress > 0.01)
                    {
                        int grownW = Math.Max(1, (int)(rect.Width * (0.82 + 0.18 * progress)));
                        int grownH = Math.Max(1, (int)(rect.Height * (0.82 + 0.18 * progress)));
                        var grown = new Rectangle(rect.X + (rect.Width - grownW) / 2, rect.Y + (rect.Height - grownH) / 2, grownW, grownH);
                        DrawItem(g, state, item, grown, (float)progress);
                    }
                }
            }
            return bmp;
        }

        private static Rectangle ToLocal(Rc rc, BarLayoutResult layout)
        {
            return new Rectangle(rc.X - layout.Bar.X, rc.Y - layout.Bar.Y, rc.W, rc.H);
        }

        private static void DrawCapsule(Graphics g, Rectangle rect, int radius, Color background)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (var path = IconLoader.Round(rect, radius))
            using (var brush = new SolidBrush(background))
                g.FillPath(brush, path);
            using (var path = IconLoader.Round(rect, radius))
            using (var pen = new Pen(Color.FromArgb(28, 255, 255, 255), 1f))
                g.DrawPath(pen, path);
        }

        private static void DrawHover(Graphics g, Rectangle rect, int radius, double progress)
        {
            var inner = rect;
            inner.Inflate(2, 2);
            int alpha = (int)(38 * Math.Max(0.0, Math.Min(1.0, progress)));
            if (alpha <= 0) return;
            using (var path = IconLoader.Round(inner, Math.Max(2, radius - 2)))
            using (var brush = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
                g.FillPath(brush, path);
        }

        private static void DrawItem(Graphics g, BarRenderState state, PlacedItem item, Rectangle rect, float alpha = 1f)
        {
            int icon = state.Layout.IconSize;
            var iconRect = new Rectangle(rect.X + (rect.Width - icon) / 2, rect.Y + (rect.Height - icon) / 2, icon, icon);
            var glyph = alpha >= 0.999f ? state.Glyph : Color.FromArgb((int)(state.Glyph.A * alpha), state.Glyph.R, state.Glyph.G, state.Glyph.B);

            switch (item.Kind)
            {
                case BarItemKind.Clock:
                    DrawClock(g, rect, glyph, state.ClockText, state.ClockSize);
                    break;
                case BarItemKind.Start:
                    DrawStart(g, iconRect, glyph);
                    break;
                case BarItemKind.Search:
                    DrawSearch(g, iconRect, glyph);
                    break;
                case BarItemKind.Network:
                    DrawNetwork(g, iconRect, glyph, state.Indicators);
                    break;
                case BarItemKind.Volume:
                    DrawVolume(g, iconRect, glyph, state.Indicators);
                    break;
                case BarItemKind.Notifications:
                    DrawBell(g, iconRect, glyph);
                    break;
                case BarItemKind.TraySettings:
                    DrawSliders(g, iconRect, glyph);
                    break;
                default:
                    Bitmap iconBitmap = state.IconFor == null ? null : state.IconFor(item);
                    if (iconBitmap != null)
                        g.DrawImage(iconBitmap, iconRect);
                    else
                        g.DrawImage(IconLoader.LetterTile("?", icon), iconRect);
                    break;
            }

            if (item.Kind == BarItemKind.Pinned || item.Kind == BarItemKind.Running)
            {
                int dot = Math.Max(2, icon / 10);
                using (var brush = new SolidBrush(Color.FromArgb(220, glyph)))
                    g.FillEllipse(brush, rect.X + rect.Width / 2 - dot / 2, rect.Bottom - dot - 2, dot, dot);
            }
        }

        private static void DrawClock(Graphics g, Rectangle rect, Color color, string text, int size)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (var font = new Font("Segoe UI", Math.Max(8, size), FontStyle.Regular, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(text, font, brush, new RectangleF(rect.X, rect.Y, rect.Width, rect.Height), format);
        }

        private static void DrawStart(Graphics g, Rectangle r, Color color)
        {
            int gap = Math.Max(2, r.Width / 8);
            int cell = (r.Width - gap) / 2;
            using (var brush = new SolidBrush(color))
            {
                g.FillRectangle(brush, r.X, r.Y, cell, cell);
                g.FillRectangle(brush, r.X + cell + gap, r.Y, cell, cell);
                g.FillRectangle(brush, r.X, r.Y + cell + gap, cell, cell);
                g.FillRectangle(brush, r.X + cell + gap, r.Y + cell + gap, cell, cell);
            }
        }

        private static void DrawSearch(Graphics g, Rectangle r, Color color)
        {
            int d = (int)(r.Width * 0.62);
            using (var pen = new Pen(color, Math.Max(1.6f, r.Width / 10f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawEllipse(pen, r.X + 1, r.Y + 1, d, d);
                g.DrawLine(pen, r.X + d - 1, r.Y + d - 1, r.Right - 1, r.Bottom - 1);
            }
        }

        private static void DrawNetwork(Graphics g, Rectangle r, Color color, IndicatorState indicators)
        {
            using (var pen = new Pen(color, Math.Max(1.6f, r.Width / 11f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                int cx = r.X + r.Width / 2;
                int baseY = r.Bottom - 2;
                for (int i = 1; i <= 3; i++)
                {
                    int size = i * r.Width / 3;
                    g.DrawArc(pen, cx - size / 2, baseY - size / 2, size, size, 225, 90);
                }
                using (var dotBrush = new SolidBrush(color))
                    g.FillEllipse(dotBrush, cx - 2, baseY - 3, 4, 4);
            }
            if (indicators != null && indicators.NetworkKnown && !indicators.NetworkAvailable)
            {
                using (var pen = new Pen(Color.FromArgb(220, 235, 110, 110), Math.Max(1.4f, r.Width / 12f)))
                    g.DrawLine(pen, r.X + 2, r.Bottom - 2, r.Right - 2, r.Y + 2);
            }
        }

        private static void DrawVolume(Graphics g, Rectangle r, Color color, IndicatorState indicators)
        {
            bool muted = indicators != null && indicators.VolumeKnown && (indicators.Muted || indicators.VolumePercent == 0);
            using (var brush = new SolidBrush(color))
            {
                int boxW = (int)(r.Width * 0.34);
                int boxH = (int)(r.Height * 0.44);
                g.FillRectangle(brush, r.X + 1, r.Y + (r.Height - boxH) / 2, boxW, boxH);
                var cone = new[]
                {
                    new PointF(r.X + boxW, r.Y + (r.Height - boxH) / 2f),
                    new PointF(r.X + boxW + r.Width * 0.28f, r.Y + 2),
                    new PointF(r.X + boxW + r.Width * 0.28f, r.Bottom - 2),
                    new PointF(r.X + boxW, r.Y + (r.Height + boxH) / 2f)
                };
                g.FillPolygon(brush, cone);
            }
            using (var pen = new Pen(color, Math.Max(1.4f, r.Width / 12f)))
            {
                if (muted)
                {
                    g.DrawLine(pen, r.X + r.Width * 0.62f, r.Y + r.Height * 0.3f, r.Right - 1, r.Bottom - r.Height * 0.3f);
                    g.DrawLine(pen, r.Right - 1, r.Y + r.Height * 0.3f, r.X + r.Width * 0.62f, r.Bottom - r.Height * 0.3f);
                }
                else
                {
                    g.DrawArc(pen, r.X + r.Width * 0.5f, r.Y + r.Height * 0.28f, r.Width * 0.4f, r.Height * 0.44f, -55, 110);
                }
            }
        }

        private static void DrawBell(Graphics g, Rectangle r, Color color)
        {
            using (var path = new GraphicsPath())
            {
                float cx = r.X + r.Width / 2f;
                float top = r.Y + 1f;
                float bottom = r.Bottom - r.Height * 0.24f;
                path.AddArc(cx - r.Width * 0.32f, top, r.Width * 0.64f, r.Height * 0.6f, 180, 180);
                path.AddLine(cx + r.Width * 0.32f, (top + bottom) / 2f, cx + r.Width * 0.40f, bottom);
                path.AddLine(cx + r.Width * 0.40f, bottom, cx - r.Width * 0.40f, bottom);
                path.AddLine(cx - r.Width * 0.40f, bottom, cx - r.Width * 0.32f, (top + bottom) / 2f);
                path.CloseFigure();
                using (var pen = new Pen(color, Math.Max(1.5f, r.Width / 11f)))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, path);
                }
                using (var brush = new SolidBrush(color))
                    g.FillEllipse(brush, cx - r.Width * 0.09f, r.Bottom - r.Height * 0.2f, r.Width * 0.18f, r.Height * 0.18f);
            }
        }

        private static void DrawSliders(Graphics g, Rectangle r, Color color)
        {
            using (var pen = new Pen(color, Math.Max(1.4f, r.Width / 12f)))
            using (var brush = new SolidBrush(color))
            {
                for (int i = 0; i < 3; i++)
                {
                    int y = r.Y + r.Height / 4 + i * (r.Height / 4);
                    g.DrawLine(pen, r.X + 1, y, r.Right - 1, y);
                    int knobX = r.X + (int)(r.Width * (i == 1 ? 0.68f : 0.34f));
                    g.FillEllipse(brush, knobX - 2, y - 2, 4, 4);
                }
            }
        }
    }
}
