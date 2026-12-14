using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using TaskEdit.Core;
using TaskEdit.Diagnostics;
using TaskEdit.Native;
using TaskEdit.Shell;

namespace TaskEdit.UI
{
    /// <summary>Owns the settings, the bar, the tray icon and the settings window, and keeps them in step.</summary>
    internal sealed class AppHost
    {
        private readonly Timer _saveTimer = new Timer();
        private NotifyIcon _tray;
        private SettingsForm _settingsForm;
        private bool _shuttingDown;

        public AppSettings Settings { get; private set; }
        public Capabilities Capabilities { get; private set; }
        public BarForm Bar { get; private set; }
        public ApplicationContext Context { get; set; }
        public string SettingsPath { get; private set; }
        public string LoadNote { get; private set; }

        public void Start()
        {
            SettingsPath = SettingsStore.DefaultPath();
            var loaded = SettingsStore.Load(SettingsPath);
            Settings = loaded.Settings;
            LoadNote = loaded.Note;
            Log.Info("settings: " + loaded.Note);

            SystemStateGuard.BeginSession();
            Capabilities = Measure(true);

            _saveTimer.Interval = 600;
            _saveTimer.Tick += delegate { _saveTimer.Stop(); SaveSettingsNow(); };

            Bar = new BarForm(this);
            Bar.Show();

            _tray = new NotifyIcon();
            _tray.Icon = LoadIcon();
            _tray.Text = "Task Edit — إبراهيم رضا";
            _tray.Visible = true;
            _tray.DoubleClick += delegate { ShowSettings(); };
            _tray.ContextMenuStrip = BuildTrayMenu();
            Log.Info("tray icon shown");

            Watchdog.StartFor(System.Diagnostics.Process.GetCurrentProcess().Id);

            if (Settings.Current.AutoStart)
            {
                var state = Autostart.Status();
                if (!state.Enabled)
                {
                    var result = Autostart.Enable();
                    SettingLedger.Record("AutoStart", "schtasks /Create", result.Ok, result.Note);
                }
                else SettingLedger.Record("AutoStart", "read back from the system", true, state.ToString());
            }
        }

        public Icon LoadIcon()
        {
            try
            {
                var stream = typeof(AppHost).Assembly.GetManifestResourceStream("TaskEdit.app.ico");
                if (stream != null) return new Icon(stream);
            }
            catch (Exception) { }
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { return SystemIcons.Application; }
        }

        private ContextMenuStrip BuildTrayMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("الإعدادات\u2026", null, delegate { ShowSettings(); });
            menu.Items.Add("تشغيل الاختبار الذاتي", null, delegate { RunSelfTestInteractive(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("إرجاع شريط مهام ويندوز", null, delegate { RestoreWindowsTaskbar(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("إغلاق البرنامج", null, delegate { Exit(); });
            return menu;
        }

        public Screen TargetScreen()
        {
            var all = Screen.AllScreens;
            int index = Settings.Current.Monitor;
            if (index < 0 || index >= all.Length) index = 0;
            return all[index];
        }

        public Capabilities Measure(bool probeBlur)
        {
            var caps = new Capabilities();
            var screen = TargetScreen();
            caps.ScreenWidth = screen.Bounds.Width;
            caps.ScreenHeight = screen.Bounds.Height;
            caps.MonitorCount = Screen.AllScreens.Length;
            caps.PrimaryMonitorName = screen.DeviceName;
            caps.TaskbarHeight = RealTaskbar.MeasureHeight();
            caps.OsVersion = Environment.OSVersion.VersionString + " (" + Environment.OSVersion.Version + ")";

            IntPtr handle = Bar != null && Bar.IsHandleCreated ? Bar.Handle : IntPtr.Zero;
            caps.Dpi = handle != IntPtr.Zero ? Native.Native.DpiForWindow(handle) : 96;
            if (caps.Dpi <= 0) caps.Dpi = 96;

            bool composition;
            Native.Native.DwmIsCompositionEnabled(out composition);
            caps.CompositionEnabled = composition;
            if (probeBlur || !_blurProbed)
            {
                string note;
                caps.BlurSupported = Blur.Probe(out note);
                caps.BlurNote = note;
                _blurProbed = true;
                _blurSupported = caps.BlurSupported;
                _blurNote = note;
            }
            else
            {
                caps.BlurSupported = _blurSupported;
                caps.BlurNote = _blurNote;
            }
            Log.Info("capabilities: " + caps + "; composition=" + composition + "; blur=" + caps.BlurNote);
            return caps;
        }

        private bool _blurProbed;
        private bool _blurSupported;
        private string _blurNote = "not probed";

        public void RefreshCapabilities(bool probeBlur = false)
        {
            Capabilities = Measure(probeBlur);
        }

        public void ShowSettings()
        {
            if (_settingsForm == null || _settingsForm.IsDisposed)
            {
                _settingsForm = new SettingsForm(this);
                _settingsForm.FormClosed += delegate { _settingsForm = null; };
                _settingsForm.Show();
            }
            else
            {
                _settingsForm.Activate();
                _settingsForm.BringToFront();
            }
        }

        public void SettingsChanged(string reason)
        {
            _saveTimer.Stop();
            _saveTimer.Start();
            if (Bar != null) Bar.ApplyAll(reason);
        }

        public void SaveSettings(string reason)
        {
            _saveTimer.Stop();
            SaveSettingsNow();
            Log.Info("settings saved (" + reason + ")");
        }

        private void SaveSettingsNow()
        {
            try
            {
                SettingsStore.Save(SettingsPath, Settings);
            }
            catch (Exception ex)
            {
                Log.Error("could not save settings", ex);
                SettingLedger.Fail("Settings", "SettingsStore.Save", ex.Message);
            }
        }

        public void RestoreWindowsTaskbar()
        {
            var result = SystemStateGuard.RestoreNow("asked to bring the Windows taskbar back");
            SettingLedger.Record("HideWindowsTaskbar", "ShowWindow(Shell_TrayWnd, SW_SHOW)", result.Ok, result.Note);
            Settings.Current.HideWindowsTaskbar = false;
            SaveSettings("taskbar restored");
            if (Bar != null) Bar.ApplyAll("the Windows taskbar was brought back");
        }

        public void RunSelfTestInteractive()
        {
            var report = SelfTest.Run(this);
            ShowSettings();
            if (_settingsForm != null) _settingsForm.ShowReport(report);
        }

        public void ReattachTrayIcon()
        {
            try
            {
                if (_tray == null) return;
                _tray.Visible = false;
                _tray.Visible = true;
                SettingLedger.Record("TrayIcon", "Shell_NotifyIcon re-add after TaskbarCreated", true, "icon re-added after the Explorer restart");
            }
            catch (Exception ex)
            {
                Log.Error("could not re-add the tray icon", ex);
            }
        }

        public void Exit()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;
            if (Context != null) Context.ExitThread();
        }

        public void Shutdown(string reason)
        {
            Log.Info("shutting down: " + reason);
            try { SaveSettingsNow(); } catch (Exception) { }
            if (Bar != null)
            {
                try { Bar.Hide(); Bar.Dispose(); } catch (Exception ex) { Log.Error("bar dispose failed", ex); }
            }
            if (_tray != null)
            {
                try { _tray.Visible = false; _tray.Dispose(); } catch (Exception) { }
            }
            if (SystemStateGuard.HasPendingRestore()) SystemStateGuard.RestoreNow("clean exit");
            SystemStateGuard.EndSessionClean();
            Log.Info("exit complete");
        }
    }
}
