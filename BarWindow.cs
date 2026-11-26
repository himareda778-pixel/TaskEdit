using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace TaskEdit;

// The centre bar: our own window, painted by us pixel by pixel.
// WinForms + GDI+ only (no WPF, no compositor tricks): this renders on every Windows 10 machine,
// including old GPUs and driver setups where WPF layered windows fail silently.
public class BarWindow : Form
{
    public readonly bool Layered;
    readonly TaskModel model;
    string key = "";
    readonly List<(Rectangle rc, string kind, TaskItem item)> hits = new();
    int hover = -1;
    LayoutResult cur;
    Look lastLook = new Look();

    public BarWindow(bool layered, TaskModel m)
    {
        Layered = layered; model = m;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-4000, -4000, 10, 10);
        BackColor = Color.Black; // never visible: every shown pixel comes from UpdateLayeredWindow
        var force = Handle; // create the HWND now
        Native.SetExStyle(Handle, Native.GetExStyle(Handle) | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            return cp;
        }
    }
    protected override bool ShowWithoutActivation => true;

    public void SetShown(bool show) => Native.ShowWindow(Handle, show ? Native.SW_SHOWNA : Native.SW_HIDE);

    static GraphicsPath Round(RectangleF b, float r)
    {
        var p = new GraphicsPath(); float d = Math.Min(r * 2, Math.Min(b.Width, b.Height));
        if (d < 1) { p.AddRectangle(b); return p; }
        p.AddArc(b.X, b.Y, d, d, 180, 90); p.AddArc(b.Right - d, b.Y, d, d, 270, 90);
        p.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90); p.AddArc(b.X, b.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }

    public void UpdateBar(LayoutResult L, Look look, bool force)
    {
        cur = L;
        lastLook = look;
        string k = $"{L.Pill}|{L.Icon}|{L.BtnW}|{L.StartX}|{L.SearchX}|{L.TasksX}|{L.VisibleTasks}|{look.Radius}|{look.Color}|{look.Opacity}|{look.Effect}|{look.ClipLeft},{look.ClipRight},{look.ClipTop},{look.ClipBottom}|{look.ShowIndicators}|{model.Sig}|hov{hover}";
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, L.Pill.X, L.Pill.Y, Math.Max(1, L.Pill.W), Math.Max(1, L.Pill.H),
            Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW | Native.SWP_NOREDRAW);
        if (k == key && !force) return;
        key = k;
        Render(L, look);
    }

    void Render(LayoutResult L, Look look)
    {
        int W = Math.Max(1, L.Pill.W), H = Math.Max(1, L.Pill.H);
        using var bmp = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            int cl = look.ClipLeft, cr = look.ClipRight, ct = look.ClipTop, cb = look.ClipBottom;
            if (W - cl - cr < 20 || H - ct - cb < 12) { cl = cr = ct = cb = 0; }
            float rr = Math.Max(0, look.Radius);
            using (var path = Round(new RectangleF(cl, ct, W - cl - cr, H - ct - cb), rr))
            {
                var c = ColorTranslator.FromHtml(look.Color);
                int a = Math.Clamp(look.Opacity * 255 / 100, 0, 255);
                using var bg = new SolidBrush(Color.FromArgb(a, c));
                g.FillPath(bg, path);
            }

            hits.Clear();
            int bh = Math.Min(H - 4, L.Icon + 12);
            int by = (H - bh) / 2;
            int idx = 0;

            void DrawBtn(int x, string kind, TaskItem item, bool active, int running, Action<Graphics, Rectangle> draw)
            {
                var rc = new Rectangle(x, by, L.BtnW, bh);
                bool hov = hover == idx;
                using (var hb = new SolidBrush(Color.FromArgb(active ? (hov ? 70 : 44) : (hov ? 40 : 0), 255, 255, 255)))
                using (var hp = Round(new RectangleF(rc.X, rc.Y, rc.Width, rc.Height), Math.Min(8, rr)))
                    if (hov || active) g.FillPath(hb, hp);
                draw(g, rc);
                if (look.ShowIndicators && running > 0)
                {
                    int iw = active ? 16 : 6;
                    using var ib = new SolidBrush(active ? Color.FromArgb(45, 212, 191) : Color.FromArgb(200, 170, 178, 190));
                    using var ip = Round(new RectangleF(rc.X + (rc.Width - iw) / 2f, rc.Bottom - 4, iw, 3), 1.5f);
                    g.FillPath(ib, ip);
                }
                hits.Add((rc, kind, item));
                idx++;
            }

            if (L.StartX >= 0)
                DrawBtn(L.StartX, "start", null, false, 0, (g2, rc) =>
                {
                    float s = L.Icon * 0.62f, gap = Math.Max(1, s * 0.08f), half = (s - gap) / 2f;
                    float ox = rc.X + (rc.Width - s) / 2f, oy = rc.Y + (rc.Height - s) / 2f;
                    using var b = new SolidBrush(Color.FromArgb(0, 164, 239));
                    g2.FillRectangle(b, ox, oy, half, half); g2.FillRectangle(b, ox + half + gap, oy, half, half);
                    g2.FillRectangle(b, ox, oy + half + gap, half, half); g2.FillRectangle(b, ox + half + gap, oy + half + gap, half, half);
                });

            if (L.SearchX >= 0)
                DrawBtn(L.SearchX, "search", null, false, 0, (g2, rc) =>
                {
                    float s = L.Icon * 0.58f;
                    float ox = rc.X + (rc.Width - s) / 2f, oy = rc.Y + (rc.Height - s) / 2f;
                    using var pen = new Pen(Color.White, Math.Max(1.6f, s * 0.12f));
                    float ring = s * 0.62f;
                    g2.DrawEllipse(pen, ox, oy, ring, ring);
                    float hx = ox + ring * 0.72f, hy = oy + ring * 0.72f;
                    g2.DrawLine(pen, hx + ring * 0.18f, hy + ring * 0.18f, hx + ring * 0.52f, hy + ring * 0.52f);
                });

            if (L.TasksX >= 0)
            {
                int x = L.TasksX;
                foreach (var it in model.Items.Take(L.VisibleTasks).ToList())
                {
                    var item = it;
                    DrawBtn(x, "app", item, it.Active, it.Wins.Count, (g2, rc) =>
                    {
                        if (item.Icon != null)
                        {
                            g2.DrawImage(item.Icon, rc.X + (rc.Width - L.Icon) / 2, rc.Y + (rc.Height - L.Icon) / 2, L.Icon, L.Icon);
                        }
                        else
                        {
                            using var f = new Font("Segoe UI", Math.Max(8, L.Icon * 0.5f), FontStyle.Bold);
                            using var b = new SolidBrush(Color.White);
                            var s2 = (item.Name.Length > 0 ? item.Name.Substring(0, 1).ToUpper() : "?");
                            var sz = g2.MeasureString(s2, f);
                            g2.DrawString(s2, f, b, rc.X + (rc.Width - sz.Width) / 2, rc.Y + (rc.Height - sz.Height) / 2);
                        }
                    });
                    x += L.BtnW + LayoutCalc.TaskGap;
                }
            }
        }
        Push(bmp, cur.Pill.X, cur.Pill.Y);

        // Blur / Acrylic: best effort. Ask DWM for the effect on our own window; the painted
        // colour above stays the fallback if the effect is not available on this machine.
        if (look.Effect != "Solid")
        {
            int state = look.Effect == "Blur" ? 3 : 4;
            var c = ColorTranslator.FromHtml(look.Color);
            int a = Math.Clamp(look.Opacity * 255 / 100, 1, 255);
            Native.SetAccent(Handle, state, (uint)((a << 24) | (c.B << 16) | (c.G << 8) | c.R));
        }
    }

    void Push(Bitmap bmp, int px, int py)
    {
        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        IntPtr memDc = Native.CreateCompatibleDC(screenDc);
        IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hBmp = bmp.GetHbitmap(Color.FromArgb(0));
            old = Native.SelectObject(memDc, hBmp);
            var size = new Native.SIZE { cx = bmp.Width, cy = bmp.Height };
            var src = new Native.POINT { x = 0, y = 0 };
            var dst = new Native.POINT { x = px, y = py };
            var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
        }
        finally
        {
            if (old != IntPtr.Zero) Native.SelectObject(memDc, old);
            if (hBmp != IntPtr.Zero) Native.DeleteObject(hBmp);
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    int HitAt(Point p)
    {
        for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].rc.Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int h = HitAt(e.Location);
        if (h != hover) { hover = h; key = ""; if (cur != null) UpdateBar(cur, lastLook, true); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hover != -1) { hover = -1; key = ""; if (cur != null) UpdateBar(cur, lastLook, true); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        int h = HitAt(e.Location);
        if (h < 0) return;
        var hit = hits[h];
        try
        {
            if (e.Button == MouseButtons.Left)
            {
                if (hit.kind == "start") Native.KeyCombo(0x5B);
                else if (hit.kind == "search") Native.KeyCombo(0x5B, 0x53);
                else if (hit.item != null) model.Click(hit.item);
            }
            else if (e.Button == MouseButtons.Right)
            {
                if (hit.kind == "start") { Native.KeyCombo(0x5B, 0x58); return; }
                if (hit.kind == "app" && hit.item != null)
                {
                    var m = new ContextMenuStrip();
                    var open = m.Items.Add(hit.item.Wins.Count > 0 ? "فتح نافذة جديدة" : "تشغيل");
                    open.Click += (s, a) => { try { model.Launch(hit.item); } catch { } };
                    if (hit.item.Wins.Count > 0)
                    {
                        var close = m.Items.Add("إغلاق");
                        close.Click += (s, a) => { try { model.Close(hit.item); } catch { } };
                    }
                    m.Show(Cursor.Position);
                }
            }
        }
        catch { }
    }
}
