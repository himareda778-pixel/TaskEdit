using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using TaskEdit.Diagnostics;
using TaskEdit.Native;

namespace TaskEdit.Shell
{
    internal sealed class RunningApp
    {
        public IntPtr Hwnd { get; set; }
        public string Title { get; set; }
        public string Path { get; set; }
        public string ClassName { get; set; }
        public override string ToString() { return Title + " (" + Hwnd + ")"; }
    }

    /// <summary>
    /// The apps on the bar are the windows Windows itself would show: visible, unowned, titled, not a tool
    /// window, not our own bar, and not one of the shell's internal windows. Nothing is invented, and the
    /// list is re-read from the system rather than cached across a change.
    /// </summary>
    internal static class RunningApps
    {
        private static readonly HashSet<string> SkipClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "Button",
            "Windows.UI.Core.CoreWindow", "ApplicationManager_DesktopShellWindow",
            "TaskListThumbnailWnd", "MultitaskingViewFrame", "ForegroundStaging",
            "XamlExplorerHostIslandWindow", "Shell_InputSwitchTopLevelWindow",
            "TaskEditBar", "tooltips_class32", "SysShadow", "NotifyIconOverflowWindow",
            "TopLevelWindowForOverflowXamlIsland", "Shell_Dim", "Windows.Internal.Shell.TabProxyWindow"
        };

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

        private const int DWMWA_CLOAKED = 14;

        public static List<RunningApp> Enumerate()
        {
            var list = new List<RunningApp>();
            int myPid = Process.GetCurrentProcess().Id;
            try
            {
                Native.Native.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    try
                    {
                        if (!Native.Native.IsWindowVisible(hWnd)) return true;
                        if (Native.Native.GetWindow(hWnd, Native.Native.GW_OWNER) != IntPtr.Zero) return true;
                        if (Native.Native.GetWindowTextLengthW(hWnd) <= 0) return true;

                        string cls = Native.Native.ClassNameOf(hWnd);
                        if (SkipClasses.Contains(cls)) return true;

                        long ex = Native.Native.GetWindowLong(hWnd, Native.Native.GWL_EXSTYLE);
                        if ((ex & Native.Native.WS_EX_TOOLWINDOW) != 0) return true;

                        int cloaked;
                        if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0) return true;

                        uint pid;
                        Native.Native.GetWindowThreadProcessId(hWnd, out pid);
                        if ((int)pid == myPid) return true;

                        string path = null;
                        try { path = Process.GetProcessById((int)pid).MainModule.FileName; }
                        catch (Exception) { }

                        list.Add(new RunningApp
                        {
                            Hwnd = hWnd,
                            Title = Native.Native.TitleOf(hWnd),
                            Path = path,
                            ClassName = cls
                        });
                    }
                    catch (Exception ex) { Log.Warn("window enumeration skipped one window: " + ex.Message); }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Log.Error("window enumeration failed", ex);
            }
            return list;
        }

        public static string Signature(List<RunningApp> apps)
        {
            var sb = new StringBuilder();
            foreach (var a in apps) sb.Append(a.Hwnd).Append(':').Append(a.Title).Append('|');
            return sb.ToString();
        }
    }
}
