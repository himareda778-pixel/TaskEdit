using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using TaskEdit.Core;
using TaskEdit.Diagnostics;
using TaskEdit.Native;
using TaskEdit.Render;
using TaskEdit.Shell;

namespace TaskEdit.UI
{
    /// <summary>
    /// The bar itself: one layered window on a screen edge, registered as an AppBar so the shell keeps its
    /// space, drawn entirely by BarRenderer, and clickable only where it is painted.
    /// </summary>
    internal sealed class BarForm : Form
    {
        private readonly AppHost _host;
        private readonly AppBarRegistration _appBar = new AppBarRegistration();
        private readonly IconLoader _icons = new IconLoader();
        private readonly Timer _catalogTimer = new Timer();
        private readonly Timer _indicatorTimer = new Timer();
        private readonly Timer _startMenuTimer = new Timer();
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();

        private uint _appBarMessage;
        private uint _activateMessage;
        private uint _taskbarCreatedMessage;
        private BarLayoutResult _layout;
        private BarSettings _applied;
        private List<RunningApp> _running = new List<RunningApp>();
        private List<PinnedApp> _pinned = new List<PinnedApp>();
        private IndicatorState _indicators = new IndicatorState();
        private string _runningSignature = "";
        private int _hoverIndex = -1;
        private Rectangle _barRect;
        private bool _applying;
        private bool _taskbarHidden;
        private int _startMenuTicks;
        private int _catalogTicks;
        private readonly Timer _animTimer = new Timer();
        private DateTime _fadeStart = DateTime.MinValue;
        private double _hoverProgress = 1.0;
        private bool _hoverTarget;
        private readonly Dictionary<long, DateTime> _appearAt = new Dictionary<long, DateTime>();
        private string _clockText = "";
        private bool _startMenuWasOpen;

        public BarForm(AppHost host)
        {
            _host = host;
            Text = "Task Edit";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = host.Settings.Current.TopMost;
            Bounds = new Rectangle(-32000, -32000, 400, 40);
            BackColor = Color.Black;

            _catalogTimer.Interval = 800;
            _catalogTimer.Tick += delegate { OnCatalogTick(); };
            _indicatorTimer.Interval = 2500;
            _indicatorTimer.Tick += delegate { OnIndicatorTick(); };
            _startMenuTimer.Interval = 300;
            _startMenuTimer.Tick += delegate { OnStartMenuTick(); };
            _animTimer.Interval = 16;
            _animTimer.Tick += delegate { OnAnimationTick(); };
            BuildMenu();
        }

        public new BarLayoutResult Layout { get { return _layout; } }
        public BarSettings Applied { get { return _applied; } }
        public IndicatorState Indicators { get { return _indicators; } }
        public List<RunningApp> Running { get { return _running; } }
        public List<PinnedApp> Pinned { get { return _pinned; } }
        public bool TaskbarHidden { get { return _taskbarHidden; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.Native.WS_EX_TOOLWINDOW | Native.Native.WS_EX_NOACTIVATE | Native.Native.WS_EX_LAYERED;
                cp.Caption = "TaskEditBar";
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _appBarMessage = Native.Native.RegisterWindowMessage("TaskEditAppBarMessage");
            _taskbarCreatedMessage = Native.Native.RegisterWindowMessage("TaskbarCreated");
            _activateMessage = Native.Native.RegisterWindowMessage("TaskEditActivate");
            _appBar.Register(Handle, _appBarMessage, Native.Native.ABE_BOTTOM);
            _host.RefreshCapabilities(false);
            bool hotkey = Native.Native.RegisterHotKey(Handle, 1, Native.Native.MOD_CONTROL | Native.Native.MOD_ALT | Native.Native.MOD_SHIFT, Native.Native.VK_R);
            SettingLedger.Record("Hotkey", "RegisterHotKey Ctrl+Alt+Shift+R", hotkey, hotkey ? "registered" : "could not register the restore hotkey");
            RefreshCatalog();
            PlayEntranceAnimation();
            ApplyAll("bar created");
            _catalogTimer.Start();
            _indicatorTimer.Start();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _catalogTimer.Stop();
            _indicatorTimer.Stop();
            _startMenuTimer.Stop();
            Native.Native.UnregisterHotKey(Handle, 1);
            _appBar.Unregister();
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (_appBarMessage != 0 && m.Msg == (int)_appBarMessage)
            {
                int notify = m.WParam.ToInt32();
                if (notify == Native.Native.ABN_POSCHANGED) ApplyAll("the shell says the screen layout changed");
                else if (notify == Native.Native.ABN_FULLSCREENAPP) ApplyAll("a full screen app started or stopped");
                return;
            }
            if (_activateMessage != 0 && m.Msg == (int)_activateMessage)
            {
                Log.Info("a second copy asked for the settings window");
                _host.ShowSettings();
                return;
            }
            if (_taskbarCreatedMessage != 0 && m.Msg == (int)_taskbarCreatedMessage)
            {
                OnTaskbarCreated();
                return;
            }
            switch (m.Msg)
            {
                case 0x0312: // WM_HOTKEY
                    Log.Info("restore hotkey pressed");
                    _host.RestoreWindowsTaskbar();
                    return;
                case 0x0200: // WM_MOUSEMOVE
                    OnMouseMove(m);
                    return;
                case 0x0201: // WM_LBUTTONDOWN
                    return;
                case 0x0202: // WM_LBUTTONUP
                    OnLeftClick(m);
                    return;
                case 0x0205: // WM_RBUTTONUP
                    ShowBarMenu(Cursor.Position);
                    return;
                case 0x0006: // WM_ACTIVATE
                    _appBar.NotifyActivate();
                    break;
                case 0x0047: // WM_WINDOWPOSCHANGED
                    _appBar.NotifyWindowPosChanged();
                    break;
                case 0x02E0: // WM_DPICHANGED
                    Log.Info("display scaling changed, re-measuring");
                    _host.RefreshCapabilities();
                    ApplyAll("display scaling changed");
                    return;
            }
            base.WndProc(ref m);
        }

        private void OnTaskbarCreated()
        {
            Log.Info("TaskbarCreated received: Explorer restarted");
            _host.ReattachTrayIcon();
            _appBar.Register(Handle, _appBarMessage, Native.Native.ABE_BOTTOM);
            ApplyAll("Explorer restarted");
        }
        // ---- the single apply path: every setting goes through here ----

        public void ApplyAll(string reason)
        {
            if (_applying || !IsHandleCreated) return;
            _applying = true;
            try
            {
                Log.Info("apply: " + reason);
                var caps = _host.Capabilities;
                var rules = SettingsRules.Apply(_host.Settings.Current, caps);
                _applied = rules.Applied;
                foreach (var adj in rules.Adjustments)
                    SettingLedger.Record(adj.Setting, "clamped to what this screen allows", false, adj.ToString());

                var screen = _host.TargetScreen();
                var layoutCaps = caps.Clone();
                layoutCaps.ScreenWidth = screen.Bounds.Width;
                layoutCaps.ScreenHeight = screen.Bounds.Height;

                var input = new LayoutInput
                {
                    Caps = layoutCaps,
                    Look = _applied,
                    MonitorLeft = screen.Bounds.X,
                    MonitorTop = screen.Bounds.Y,
                    PinnedCount = _pinned.Count,
                    RunningCount = _running.Count,
                    ClockTextWidth = _applied.ShowClock ? MeasureClockWidth(_applied.ClockSize) : 0
                };
                // hide the real taskbar first: the shell keeps its own taskbar on the extreme edge,
                // so the reserved rectangle is only the bottom edge once it is out of the way
                ApplyTaskbarVisibility();
                var computed = BarLayout.Compute(input);

                Native.Native.RECT final;
                var position = _appBar.SetPosition(computed.Bar.X, computed.Bar.Y, computed.Bar.Right, computed.Bar.Bottom, out final);
                int w = Math.Max(1, final.Width);
                int h = Math.Max(1, final.Height);
                Native.Native.MoveWindow(Handle, final.Left, final.Top, w, h, true);
                _barRect = new Rectangle(final.Left, final.Top, w, h);

                Native.Native.RECT actual;
                if (Native.Native.GetWindowRect(Handle, out actual))
                {
                    bool sizeOk = actual.Width == w && actual.Height == h;
                    SettingLedger.Record("Height", "SHAppBarMessage(ABM_SETPOS) + MoveWindow + GetWindowRect", sizeOk && position.Ok,
                        "window is " + actual.Width + "x" + actual.Height + " at " + actual + " (" + position.Note + ")");
                    SettingLedger.Record("Width", "GetWindowRect after ABM_SETPOS", actual.Width == w, actual.Width + "px wide");
                    int expectedBottom = screen.Bounds.Y + screen.Bounds.Height - _applied.EdgeMargin;
                    SettingLedger.Record("EdgeMargin", "bar bottom against the screen edge", actual.Bottom == expectedBottom,
                        "bar bottom " + actual.Bottom + ", expected " + expectedBottom + " (screen bottom " + (screen.Bounds.Y + screen.Bounds.Height) + " minus " + _applied.EdgeMargin + ")");
                }

                _layout = Translate(computed, final);
                foreach (var warning in _layout.Warnings) Log.Warn("layout: " + warning);

                ApplyTopMost();
                ApplyBlur();
                RenderAndPaint();
                Log.Info("layout :: " + _layout.Describe());
                if (rules.BlurForcedOff) Log.Warn("blur asked for but refused: " + caps.BlurNote);
            }
            catch (Exception ex)
            {
                Log.Error("apply failed", ex);
                SettingLedger.Fail("Apply", "ApplyAll", ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                _applying = false;
            }
        }

        private static BarLayoutResult Translate(BarLayoutResult src, Native.Native.RECT final)
        {
            int dx = final.Left - src.Bar.X;
            int dy = final.Top - src.Bar.Y;
            var result = new BarLayoutResult
            {
                Bar = new Rc(final.Left, final.Top, final.Width, final.Height),
                ButtonWidth = src.ButtonWidth,
                IconSize = src.IconSize,
                Height = src.Height,
                VisiblePinned = src.VisiblePinned,
                VisibleRunning = src.VisibleRunning,
                Warnings = src.Warnings
            };
            result.Centre = new Rc(src.Centre.X + dx, src.Centre.Y + dy, src.Centre.W, src.Centre.H);
            result.Capsule = new Rc(src.Capsule.X + dx, src.Capsule.Y + dy, src.Capsule.W, src.Capsule.H);
            foreach (var item in src.Items)
            {
                result.Items.Add(new PlacedItem
                {
                    Kind = item.Kind,
                    Index = item.Index,
                    InCapsule = item.InCapsule,
                    Rect = new Rc(item.Rect.X + dx, item.Rect.Y + dy, item.Rect.W, item.Rect.H)
                });
            }
            return result;
        }

        private void ApplyTaskbarVisibility()
        {
            // read the real state instead of trusting the flag: Explorer restarts, a display change or a
            // second monitor can put the taskbar back, and every apply must notice that
            bool reallyHidden = !RealTaskbar.IsVisible();
            if (_applied.HideWindowsTaskbar)
            {
                if (!_appBar.IsRegistered)
                {
                    SettingLedger.Fail("HideWindowsTaskbar", "ShowWindow(Shell_TrayWnd)", "not hiding the taskbar: the bar is not registered with the shell yet");
                    return;
                }
                if (_taskbarHidden && reallyHidden) return;
                bool autoHideWasOn = AppBarRegistration.IsAutoHideOn();
                var autoHide = RealTaskbar.SetAutoHide(true);
                if (!autoHideWasOn) SystemStateGuard.NoteAutoHideChanged(true, false);
                var hide = RealTaskbar.SetVisible(false);
                _taskbarHidden = hide.Ok;
                if (hide.Ok) SystemStateGuard.NoteTaskbarHidden(true);
                SettingLedger.Record("HideWindowsTaskbar", "ABM_SETSTATE auto-hide + ShowWindow(Shell_TrayWnd, SW_HIDE), read back with IsWindowVisible",
                    hide.Ok, hide.Note + " | " + autoHide.Note);
            }
            else if (_taskbarHidden || reallyHidden)
            {
                var show = RealTaskbar.SetVisible(true);
                var autoHide = RealTaskbar.SetAutoHide(false);
                _taskbarHidden = !show.Ok;
                if (show.Ok) SystemStateGuard.NoteTaskbarHidden(false);
                SettingLedger.Record("HideWindowsTaskbar", "ShowWindow(Shell_TrayWnd, SW_SHOW) + IsWindowVisible", show.Ok, show.Note + " | " + autoHide.Note);
            }
        }

        private void ApplyTopMost()
        {
            var after = _applied.TopMost ? Native.Native.HWND_TOPMOST : Native.Native.HWND_NOTOPMOST;
            Native.Native.SetWindowPos(Handle, after, 0, 0, 0, 0, Native.Native.SWP_NOMOVE | Native.Native.SWP_NOSIZE | Native.Native.SWP_NOACTIVATE);
            long ex = Native.Native.GetWindowLong(Handle, Native.Native.GWL_EXSTYLE);
            bool isTopMost = (ex & Native.Native.WS_EX_TOPMOST) != 0;
            SettingLedger.Record("TopMost", "SetWindowPos + GetWindowLong(GWL_EXSTYLE) & WS_EX_TOPMOST", isTopMost == _applied.TopMost,
                "WS_EX_TOPMOST is " + (isTopMost ? "set" : "clear"));
        }

        private void ApplyBlur()
        {
            bool wanted = string.Equals(_applied.Effect, "Blur", StringComparison.OrdinalIgnoreCase) && _host.Capabilities.BlurSupported;
            var bg = ColorMath.WithOpacity(ColorMath.Parse(_applied.Color, ColorMath.DefaultBarColor()), _applied.Opacity);
            var result = Blur.ApplyFor(Handle, wanted, Color.FromArgb(Math.Max(1, bg.A), bg.R, bg.G, bg.B));
            SettingLedger.Record("Effect", "SetWindowCompositionAttribute(ACCENT_ENABLE_BLURBEHIND)", result.Ok, result.Note);
        }

        private void RenderAndPaint()
        {
            if (_layout == null) return;
            var bg = ColorMath.WithOpacity(ColorMath.Parse(_applied.Color, ColorMath.DefaultBarColor()), _applied.Opacity);
            var glyph = ColorMath.GlyphColor(bg);
            var state = new BarRenderState
            {
                Layout = _layout,
                Look = _applied,
                Background = Color.FromArgb(bg.A, bg.R, bg.G, bg.B),
                Glyph = Color.FromArgb(glyph.A, glyph.R, glyph.G, glyph.B),
                IconFor = IconFor,
                HoveredIndex = _hoverIndex,
                Indicators = _indicators,
                ClockText = ClockText(_applied),
                ClockSize = _applied.ClockSize,
                ItemProgress = ItemProgress,
                HoverProgress = _hoverProgress
            };
            using (var bmp = BarRenderer.Render(state))
            {
                double fade = CurrentFade();
                if (fade >= 0.999) PaintLayered(bmp);
                else
                {
                    using (var faded = new Bitmap(bmp.Width, bmp.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                    {
                        using (var g = Graphics.FromImage(faded))
                        using (var attributes = new System.Drawing.Imaging.ImageAttributes())
                        {
                            var matrix = new System.Drawing.Imaging.ColorMatrix { Matrix33 = (float)Math.Max(0.0, fade) };
                            attributes.SetColorMatrix(matrix);
                            g.DrawImage(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height), 0, 0, bmp.Width, bmp.Height,
                                GraphicsUnit.Pixel, attributes);
                        }
                        PaintLayered(faded);
                    }
                }
            }
        }

        private Bitmap IconFor(PlacedItem item)
        {
            int size = _layout == null ? 24 : _layout.IconSize;
            if (item.Kind == BarItemKind.Pinned && item.Index < _pinned.Count)
                return _icons.ForPath(_pinned[item.Index].Path, size);
            if (item.Kind == BarItemKind.Running && item.Index < _running.Count)
                return _icons.ForWindow(_running[item.Index].Hwnd, _running[item.Index].Path, size);
            return null;
        }

        private void PaintLayered(Bitmap bitmap)
        {
            IntPtr screenDc = Native.Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.Native.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Native.Native.SelectObject(memDc, hBitmap);
            try
            {
                var size = new Native.Native.SIZE { cx = bitmap.Width, cy = bitmap.Height };
                var src = new Native.Native.POINT { X = 0, Y = 0 };
                var dst = new Native.Native.POINT { X = _barRect.X, Y = _barRect.Y };
                var blend = new Native.Native.BLENDFUNCTION
                {
                    BlendOp = Native.Native.AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = Native.Native.AC_SRC_ALPHA
                };
                bool ok = Native.Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.Native.ULW_ALPHA);
                if (!ok) Log.Warn("UpdateLayeredWindow failed, error " + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
            }
            finally
            {
                Native.Native.SelectObject(memDc, old);
                Native.Native.DeleteObject(hBitmap);
                Native.Native.DeleteDC(memDc);
                Native.Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        // ---- input ----

        private void OnMouseMove(Message m)
        {
            int x = (short)(m.LParam.ToInt64() & 0xFFFF);
            int y = (short)((m.LParam.ToInt64() >> 16) & 0xFFFF);
            SetHover(x + _barRect.X, y + _barRect.Y);
        }

        private void OnLeftClick(Message m)
        {
            int x = (short)(m.LParam.ToInt64() & 0xFFFF);
            int y = (short)((m.LParam.ToInt64() >> 16) & 0xFFFF);
            if (_layout == null) return;
            var hit = _layout.HitTest(x + _barRect.X, y + _barRect.Y);
            if (hit != null) Dispatch(hit);
        }

        private void SetHover(int screenX, int screenY)
        {
            int index = -1;
            if (_layout != null)
            {
                for (int i = 0; i < _layout.Items.Count; i++)
                    if (_layout.Items[i].Rect.Contains(screenX, screenY)) { index = i; break; }
            }
            if (index == _hoverIndex) return;
            _hoverIndex = index;
            _hoverTarget = index >= 0;
            if (!_animTimer.Enabled) _animTimer.Start();
            RenderAndPaint();
        }

        private void Dispatch(PlacedItem item)
        {
            Log.Info("click on " + BarItemKindText.ToText(item.Kind) + " #" + item.Index);
            switch (item.Kind)
            {
                case BarItemKind.Start:
                    OpenStartMenu();
                    break;
                case BarItemKind.Search:
                    OpenSearch();
                    break;
                case BarItemKind.Pinned:
                    if (item.Index < _pinned.Count)
                    {
                        var r = ShellActions.Launch(_pinned[item.Index].Path);
                        SettingLedger.Record("Pinned", "ShellExecute on the shortcut", r.Ok, r.Note);
                    }
                    break;
                case BarItemKind.Running:
                    if (item.Index < _running.Count)
                    {
                        var r = ShellActions.Activate(_running[item.Index].Hwnd);
                        if (!r.Ok) Log.Warn("could not raise " + _running[item.Index] + " :: " + r.Note);
                    }
                    break;
                case BarItemKind.Network:
                    SettingLedger.Record("ShowNetwork", "start ms-settings:network-status", true, "opened the Windows network page");
                    ShellActions.OpenUri("ms-settings:network-status");
                    break;
                case BarItemKind.Volume:
                    SettingLedger.Record("ShowVolume", "start SndVol.exe", true, "opened the volume mixer");
                    ShellActions.OpenVolumeControl();
                    break;
                case BarItemKind.Notifications:
                    var center = ShellActions.PressWinWith(Native.Native.VK_A);
                    SettingLedger.Record("ShowNotifications", "SendInput(Win+A)", center.Ok, center.Note);
                    break;
                case BarItemKind.TraySettings:
                    SettingLedger.Record("ShowTraySettings", "start ms-settings:taskbar", true, "opened the Windows taskbar page");
                    ShellActions.OpenUri("ms-settings:taskbar");
                    break;
            }
        }

        private void OpenStartMenu()
        {
            bool hidden = !RealTaskbar.IsVisible();
            if (hidden)
            {
                var shown = RealTaskbar.SetVisible(true);
                Log.Info("taskbar shown for a moment so the Start menu has its anchor: " + shown.Note);
            }
            var pressed = ShellActions.PressWin();
            SettingLedger.Record("Start", "SendInput(VK_LWIN)", pressed.Ok, pressed.Note);
            if (hidden)
            {
                _startMenuWasOpen = false;
                _startMenuTicks = 0;
                _startMenuTimer.Start();
            }
        }

        private void OpenSearch()
        {
            bool hidden = !RealTaskbar.IsVisible();
            if (hidden)
            {
                RealTaskbar.SetVisible(true);
                _startMenuWasOpen = false;
                _startMenuTicks = 0;
                _startMenuTimer.Start();
            }
            var pressed = ShellActions.PressWinWith(Native.Native.VK_S);
            SettingLedger.Record("Search", "SendInput(Win+S)", pressed.Ok, pressed.Note);
        }

        private void OnStartMenuTick()
        {
            _startMenuTicks++;
            var start = Native.Native.FindWindow("Windows.UI.Core.CoreWindow", "Start");
            bool open = start != IntPtr.Zero && Native.Native.IsWindowVisible(start);
            if (open) _startMenuWasOpen = true;
            bool finished = (_startMenuWasOpen && !open) || _startMenuTicks > 66;
            if (!finished) return;
            _startMenuTimer.Stop();
            if (_applied != null && _applied.HideWindowsTaskbar)
            {
                var hidden = RealTaskbar.SetVisible(false);
                _taskbarHidden = hidden.Ok;
                Log.Info("taskbar hidden again after the Start menu closed: " + hidden.Note);
            }
        }

        // ---- animation ----

        /// <summary>Starts the bar fading in. Called at startup and by the self-test so it can be measured.</summary>
        public void PlayEntranceAnimation()
        {
            _fadeStart = DateTime.UtcNow;
            _animTimer.Start();
        }

        private double CurrentFade()
        {
            if (_fadeStart == DateTime.MinValue) return 1.0;
            double elapsed = (DateTime.UtcNow - _fadeStart).TotalMilliseconds;
            return Math.Max(0.0, Math.Min(1.0, elapsed / 240.0));
        }

        private double ItemProgress(PlacedItem item)
        {
            long key = 0;
            if (item.Kind == BarItemKind.Running && item.Index < _running.Count) key = _running[item.Index].Hwnd.ToInt64();
            else if (item.Kind == BarItemKind.Pinned && item.Index < _pinned.Count) key = _pinned[item.Index].Path.GetHashCode();
            else return 1.0;
            DateTime at;
            if (!_appearAt.TryGetValue(key, out at)) return 1.0;
            double elapsed = (DateTime.UtcNow - at).TotalMilliseconds;
            return Math.Max(0.0, Math.Min(1.0, elapsed / 180.0));
        }

        private bool AnimationActive()
        {
            if (CurrentFade() < 0.999) return true;
            if (Math.Abs(_hoverProgress - (_hoverTarget ? 1.0 : 0.0)) > 0.01) return true;
            var now = DateTime.UtcNow;
            foreach (var at in _appearAt.Values)
                if ((now - at).TotalMilliseconds < 200) return true;
            return false;
        }

        private void OnAnimationTick()
        {
            double target = _hoverTarget ? 1.0 : 0.0;
            double step = 1.0 / (140.0 / 16.0);
            if (_hoverProgress < target) _hoverProgress = Math.Min(target, _hoverProgress + step);
            else if (_hoverProgress > target) _hoverProgress = Math.Max(target, _hoverProgress - step);
            RenderAndPaint();
            if (!AnimationActive())
            {
                _animTimer.Stop();
                _hoverProgress = _hoverTarget ? 1.0 : 0.0;
                RenderAndPaint();
            }
        }

        private static int MeasureClockWidth(int size)
        {
            try
            {
                using (var bitmap = new Bitmap(1, 1))
                using (var g = Graphics.FromImage(bitmap))
                using (var font = new Font("Segoe UI", Math.Max(8, size), FontStyle.Regular, GraphicsUnit.Pixel))
                    return (int)Math.Ceiling(g.MeasureString("23:59", font).Width);
            }
            catch (Exception) { return 60; }
        }

        private static string ClockText(BarSettings look)
        {
            if (look == null || !look.ShowClock) return "";
            return DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        }

        // ---- timers ----

        private void OnCatalogTick()
        {
            RefreshCatalog();
            UpdateHoverFromCursor();
        }

        private void RefreshCatalog()
        {
            try
            {
                var running = RunningApps.Enumerate();
                string signature = RunningApps.Signature(running);
                bool runningChanged = signature != _runningSignature;
                if (runningChanged)
                {
                    var before = new HashSet<long>();
                    foreach (var a in _running) before.Add(a.Hwnd.ToInt64());
                    _runningSignature = signature;
                    _running = running;
                    var now = DateTime.UtcNow;
                    foreach (var a in _running)
                        if (!before.Contains(a.Hwnd.ToInt64())) _appearAt[a.Hwnd.ToInt64()] = now;
                    if (_appearAt.Count > 64) _appearAt.Clear();
                    if (!_animTimer.Enabled) _animTimer.Start();
                }
                bool pinnedChanged = false;
                if (++_catalogTicks % 6 == 0 || _pinned.Count == 0)
                {
                    var pinned = PinnedApps.Load(_host.Settings.Current.Pinned);
                    pinnedChanged = pinned.Count != _pinned.Count;
                    if (pinnedChanged) _pinned = pinned;
                }
                if (runningChanged || pinnedChanged)
                {
                    Log.Info("catalog: " + _running.Count + " open window(s), " + _pinned.Count + " pinned");
                    ApplyAll(runningChanged ? "the list of open windows changed" : "the pinned list changed");
                }
            }
            catch (Exception ex) { Log.Error("catalog refresh failed", ex); }
        }

        private void OnIndicatorTick()
        {
            var state = SystemIndicators.Read();
            bool changed = state.Signature() != _indicators.Signature();
            if (changed) _indicators = state;
            string clock = ClockText(_applied);
            if (clock != _clockText)
            {
                _clockText = clock;
                changed = true;
            }
            if (changed) RenderAndPaint();
        }

        private void UpdateHoverFromCursor()
        {
            Native.Native.POINT p;
            if (!Native.Native.GetCursorPos(out p)) return;
            SetHover(p.X, p.Y);
        }

        // ---- menu ----

        private void BuildMenu()
        {
            _menu.Items.Add("الإعدادات…", null, delegate { _host.ShowSettings(); });
            _menu.Items.Add("تثبيت تطبيق…", null, delegate { PinAnApp(); });
            _menu.Items.Add("تشغيل الاختبار الذاتي", null, delegate { _host.RunSelfTestInteractive(); });
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("إرجاع شريط مهام ويندوز", null, delegate { _host.RestoreWindowsTaskbar(); });
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("إغلاق البرنامج", null, delegate { _host.Exit(); });
        }

        public void ShowBarMenu(Point screenPoint)
        {
            _menu.Show(screenPoint);
        }

        private void PinAnApp()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "تثبيت تطبيق على الشريط";
                dialog.Filter = "البرامج (*.exe)|*.exe|الاختصارات (*.lnk)|*.lnk|كل الملفات (*.*)|*.*";
                if (dialog.ShowDialog() != DialogResult.OK) return;
                var pinned = _host.Settings.Current.Pinned;
                if (!pinned.Contains(dialog.FileName)) pinned.Add(dialog.FileName);
                _host.SaveSettings("pinned an app");
                _pinned = PinnedApps.Load(pinned);
                ApplyAll("an app was pinned");
            }
        }

        public void Repaint()
        {
            RenderAndPaint();
        }

        private bool _closing;

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // a WM_CLOSE (the installer closing us, or "End task") goes through the normal shutdown,
            // which puts the Windows taskbar back before anything else
            if (!_closing)
            {
                _closing = true;
                e.Cancel = true;
                _host.Exit();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _icons.Dispose();
                _menu.Dispose();
                _catalogTimer.Dispose();
                _indicatorTimer.Dispose();
                _startMenuTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
