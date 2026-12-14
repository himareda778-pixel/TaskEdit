using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using TaskEdit.Diagnostics;
using TaskEdit.Native;

namespace TaskEdit.Shell
{
    /// <summary>
    /// Background blur behind the bar, through the same undocumented composition call that other Windows 10
    /// docks use. Because it is undocumented the app probes it on a throwaway window at startup and only
    /// offers the switch when the probe actually succeeded; when it fails the switch is disabled and the
    /// Status tab says why.
    /// </summary>
    internal static class Blur
    {
        public static bool Probe(out string note)
        {
            note = "";
            try
            {
                bool composition;
                int hr = Native.Native.DwmIsCompositionEnabled(out composition);
                if (hr != 0 || !composition)
                {
                    note = "desktop composition is off (DwmIsCompositionEnabled hr=" + hr + ")";
                    return false;
                }

                using (var probe = new Form())
                {
                    probe.FormBorderStyle = FormBorderStyle.None;
                    probe.ShowInTaskbar = false;
                    probe.StartPosition = FormStartPosition.Manual;
                    probe.Bounds = new Rectangle(-4000, -4000, 8, 8);
                    IntPtr handle = probe.Handle;
                    int result = Apply(handle, true, Color.FromArgb(0x40, 0x10, 0x10, 0x14));
                    Apply(handle, false, Color.Empty);
                    if (result == 0)
                    {
                        note = "SetWindowCompositionAttribute returned 0 on a probe window (build " + Environment.OSVersion.Version + ")";
                        return false;
                    }
                    note = "probe window accepted the blur accent (build " + Environment.OSVersion.Version + ")";
                    return true;
                }
            }
            catch (Exception ex)
            {
                note = "blur probe threw " + ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        /// <summary>Returns the raw SetWindowCompositionAttribute result so the caller can log it.</summary>
        public static int Apply(IntPtr hwnd, bool enabled, Color tint)
        {
            var policy = new Native.Native.ACCENTPOLICY
            {
                AccentState = enabled ? Native.Native.ACCENT_ENABLE_BLURBEHIND : Native.Native.ACCENT_DISABLED,
                AccentFlags = enabled ? 2 : 0,
                GradientColor = enabled ? ToAbgr(tint) : 0,
                AnimationId = 0
            };
            int size = Marshal.SizeOf(typeof(Native.Native.ACCENTPOLICY));
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(policy, buffer, false);
                var data = new Native.Native.WINDOWCOMPOSITIONATTRIBDATA
                {
                    Attribute = Native.Native.WCA_ACCENT_POLICY,
                    Data = buffer,
                    SizeOfData = size
                };
                return Native.Native.SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static int ToAbgr(Color c)
        {
            return (c.A << 24) | (c.B << 16) | (c.G << 8) | c.R;
        }

        public static OpResult ApplyFor(IntPtr hwnd, bool wanted, Color tint)
        {
            if (!wanted) return OpResult.Good("blur off (accent disabled)");
            int result = Apply(hwnd, true, tint);
            bool ok = result != 0;
            Log.Info("blur applied to " + hwnd + " -> " + result);
            return ok ? OpResult.Good("SetWindowCompositionAttribute returned " + result) : OpResult.Bad("SetWindowCompositionAttribute returned 0");
        }
    }
}
