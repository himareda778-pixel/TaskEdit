using System;
using System.Collections.Generic;
using System.Text;
using TaskEdit.Diagnostics;
using TaskEdit.Native;

namespace TaskEdit.Shell
{
    /// <summary>
    /// Shows and hides the real Windows taskbar. This is the only system state Task Edit changes outside
    /// its own folder, so it is always reversible, it is recorded in the session journal, and every call
    /// reads the result back instead of assuming it worked.
    /// </summary>
    internal static class RealTaskbar
    {
        public const string PrimaryClass = "Shell_TrayWnd";
        public const string SecondaryClass = "Shell_SecondaryTrayWnd";

        public static IntPtr Find()
        {
            return Native.Native.FindWindow(PrimaryClass, null);
        }

        public static List<IntPtr> AllTaskbars()
        {
            var found = new List<IntPtr>();
            var primary = Find();
            if (primary != IntPtr.Zero) found.Add(primary);
            Native.Native.EnumWindows(delegate(IntPtr hWnd, IntPtr l)
            {
                if (Native.Native.ClassNameOf(hWnd) == SecondaryClass) found.Add(hWnd);
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static bool IsVisible()
        {
            var h = Find();
            return h != IntPtr.Zero && Native.Native.IsWindowVisible(h);
        }

        public static int MeasureHeight()
        {
            var h = Find();
            if (h == IntPtr.Zero) return 0;
            Native.Native.RECT rc;
            if (!Native.Native.GetWindowRect(h, out rc)) return 0;
            return rc.Height;
        }

        /// <summary>Turns the taskbar's own auto-hide on or off through ABM_SETSTATE, and reads it back.</summary>
        public static OpResult SetAutoHide(bool on)
        {
            var data = new Native.Native.APPBARDATA
            {
                cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.Native.APPBARDATA)),
                hWnd = IntPtr.Zero,
                lParam = new IntPtr(on ? 1 : 2)
            };
            Native.Native.SHAppBarMessage(Native.Native.ABM_SETSTATE, ref data);
            bool now = AppBarRegistration.IsAutoHideOn();
            Log.Info("taskbar auto-hide -> " + on + " :: read back " + now);
            return now == on ? OpResult.Good("auto-hide is now " + (now ? "on" : "off"))
                             : OpResult.Bad("asked auto-hide " + on + " but it reads back " + now);
        }

        public static OpResult SetVisible(bool visible)
        {
            var all = AllTaskbars();
            if (all.Count == 0)
                return OpResult.Bad("no Windows taskbar window found (Explorer not running?)");
            var sb = new StringBuilder();
            foreach (var h in all)
            {
                bool before = Native.Native.IsWindowVisible(h);
                if (before == visible) continue;
                Native.Native.ShowWindow(h, visible ? Native.Native.SW_SHOW : Native.Native.SW_HIDE);
                bool after = Native.Native.IsWindowVisible(h);
                sb.Append(visible ? "show " : "hide ").Append(h).Append(" -> ").Append(after ? "visible" : "hidden").Append("; ");
            }
            bool finalState = IsVisible();
            bool ok = finalState == visible;
            string note = sb.Length == 0 ? "already " + (visible ? "visible" : "hidden") : sb.ToString();
            if (!ok) note += " state read back as " + (finalState ? "visible" : "hidden");
            Log.Info("taskbar visibility -> " + visible + " :: " + note);
            return ok ? OpResult.Good(note) : OpResult.Bad(note);
        }
    }
}
