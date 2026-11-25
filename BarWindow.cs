using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
namespace TaskEdit;

// The centre bar: our own window, drawn by us. Start, Search and the open/pinned apps live here.
public class BarWindow : Window
{
    public readonly bool Layered;
    readonly Canvas canvas = new();
    readonly TaskModel model;
    IntPtr hwnd;
    string key = "";
    public BarWindow(bool layered, TaskModel m)
    {
        Layered = layered; model = m;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; ShowActivated = false;
        AllowsTransparency = layered; Background = Brushes.Transparent; Content = canvas;
        Left = -4000; Top = -4000; Width = 10; Height = 10; Title = "TaskEditBar";
        SourceInitialized += (s, e) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetExStyle(hwnd, Native.GetExStyle(hwnd) | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
            if (!layered)
            {
                var src = HwndSource.FromHwnd(hwnd);
                if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                var mg = new Native.MARGINS { L = -1, R = -1, T = -1, B = -1 };
                Native.DwmExtendFrameIntoClientArea(hwnd, ref mg);
            }
        };
        Show();
    }
    public IntPtr Handle => hwnd;

    public void SetShown(bool show) { if (hwnd != IntPtr.Zero) Native.ShowWindow(hwnd, show ? Native.SW_SHOWNA : Native.SW_HIDE); }

    static System.Windows.Media.Color Parse(string hex, int opacity)
    {
        var c = System.Drawing.ColorTranslator.FromHtml(hex);
        return System.Windows.Media.Color.FromArgb((byte)Math.Clamp(opacity * 255 / 100, 0, 255), c.R, c.G, c.B);
    }

    public void Update(LayoutResult L, Look look, bool force)
    {
        if (hwnd == IntPtr.Zero) return;
        string k = $"{L.Pill}|{L.Icon}|{L.BtnW}|{L.StartX}|{L.SearchX}|{L.TasksX}|{L.VisibleTasks}|{look.Radius}|{look.Color}|{look.Opacity}|{look.Effect}|{look.ClipLeft},{look.ClipRight},{look.ClipTop},{look.ClipBottom}|{look.ShowIndicators}|{model.Sig}";
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, L.Pill.X, L.Pill.Y, L.Pill.W, L.Pill.H, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        if (k == key && !force) return;
        key = k;
        double sc = 1; try { sc = VisualTreeHelper.GetDpi(this).DpiScaleX; } catch { }
        if (sc <= 0) sc = 1;
        double D(double px) => px / sc;

        int W = L.Pill.W, H = L.Pill.H;
        int cl = look.ClipLeft, cr = look.ClipRight, ct = look.ClipTop, cb = look.ClipBottom;
        if (W - cl - cr < 20 || H - ct - cb < 12) { cl = cr = ct = cb = 0; }
        int rr = Math.Max(0, look.Radius);

        canvas.Children.Clear();
        canvas.Width = D(W); canvas.Height = D(H);
        if (Layered)
        {
            var bg = new Border { Width = D(W - cl - cr), Height = D(H - ct - cb), CornerRadius = new CornerRadius(D(rr)), Background = new SolidColorBrush(Parse(look.Color, look.Opacity)) };
            Canvas.SetLeft(bg, D(cl)); Canvas.SetTop(bg, D(ct)); canvas.Children.Add(bg);
        }
        else
        {
            IntPtr rgn = Native.CreateRoundRectRgn(cl, ct, W - cr + 1, H - cb + 1, rr * 2, rr * 2);
            if (Native.SetWindowRgn(hwnd, rgn, true) == 0) Native.DeleteObject(rgn);
            int state = look.Effect == "Blur" ? 3 : 4;
            var c = Parse(look.Color, look.Opacity);
            Native.SetAccent(hwnd, state, (uint)((c.A << 24) | (c.B << 16) | (c.G << 8) | c.R));
        }

        int bh = Math.Min(H - 4, L.Icon + 12);
        int by = (H - bh) / 2;
        FrameworkElement Btn(int x, FrameworkElement content, string tip, Action click, Action right, bool active, int running)
        {
            var b = new Border { Width = D(L.BtnW), Height = D(bh), CornerRadius = new CornerRadius(D(Math.Min(8, rr))), Background = active ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 255, 255, 255)) : Brushes.Transparent, ToolTip = tip };
            var g = new Grid(); g.Children.Add(content); b.Child = g;
            if (look.ShowIndicators && running > 0)
            {
                var ind = new Rectangle { Height = D(3), Width = D(active ? 16 : 6), RadiusX = D(1.5), RadiusY = D(1.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, D(1)), Fill = new SolidColorBrush(active ? System.Windows.Media.Color.FromRgb(45, 212, 191) : System.Windows.Media.Color.FromRgb(170, 178, 190)) };
                g.Children.Add(ind);
            }
            b.MouseEnter += (s, e) => b.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(active ? 60 : 36), 255, 255, 255));
            b.MouseLeave += (s, e) => b.Background = active ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 255, 255, 255)) : Brushes.Transparent;
            b.MouseLeftButtonUp += (s, e) => { try { click(); } catch { } };
            b.MouseRightButtonUp += (s, e) => { try { right?.Invoke(); } catch { } };
            Canvas.SetLeft(b, D(x)); Canvas.SetTop(b, D(by)); canvas.Children.Add(b);
            return b;
        }

        double g1 = L.Icon * 0.62;
        if (L.StartX >= 0)
        {
            var logo = new Grid { Width = D(g1), Height = D(g1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            logo.ColumnDefinitions.Add(new ColumnDefinition()); logo.ColumnDefinitions.Add(new ColumnDefinition());
            logo.RowDefinitions.Add(new RowDefinition()); logo.RowDefinitions.Add(new RowDefinition());
            for (int q = 0; q < 4; q++) { var r = new Rectangle { Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 164, 239)), Margin = new Thickness(D(0.7)) }; Grid.SetColumn(r, q % 2); Grid.SetRow(r, q / 2); logo.Children.Add(r); }
            Btn(L.StartX, logo, "ابدأ", () => Native.KeyCombo(0x5B), () => Native.KeyCombo(0x5B, 0x58), false, 0);
        }
        if (L.SearchX >= 0)
        {
            var t = new TextBlock { Text = "\uE721", FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"), FontSize = D(g1), Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Btn(L.SearchX, t, "بحث", () => Native.KeyCombo(0x5B, 0x53), null, false, 0);
        }
        if (L.TasksX >= 0)
        {
            int x = L.TasksX;
            foreach (var it in model.Items.Take(L.VisibleTasks).ToList())
            {
                FrameworkElement ic;
                if (it.Icon != null) ic = new System.Windows.Controls.Image { Source = it.Icon, Width = D(L.Icon), Height = D(L.Icon), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true };
                else ic = new TextBlock { Text = it.Name.Length > 0 ? it.Name.Substring(0, 1).ToUpper() : "?", Foreground = Brushes.White, FontSize = D(L.Icon * 0.6), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                if (ic is System.Windows.Controls.Image im) RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                var item = it; FrameworkElement self = null;
                self = Btn(x, ic, it.Title, () => model.Click(item), () =>
                {
                    var m = new ContextMenu();
                    var open = new MenuItem { Header = item.Wins.Count > 0 ? "فتح نافذة جديدة" : "تشغيل" }; open.Click += (s, e) => model.Launch(item); m.Items.Add(open);
                    if (item.Wins.Count > 0) { var cl2 = new MenuItem { Header = "إغلاق" }; cl2.Click += (s, e) => model.Close(item); m.Items.Add(cl2); }
                    m.PlacementTarget = self; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Top; m.IsOpen = true;
                }, it.Active, it.Wins.Count);
                x += L.BtnW + LayoutCalc.TaskGap;
            }
        }
    }
}
