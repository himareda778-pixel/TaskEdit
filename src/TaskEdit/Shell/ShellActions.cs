using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using TaskEdit.Diagnostics;
using TaskEdit.Native;

namespace TaskEdit.Shell
{
    /// <summary>
    /// The buttons that are not windows: Start, Search, the notification area and app launching.
    /// Windows exposes no supported "open the Start menu" call, so Start, Search and the Action Center are
    /// opened with the same key combinations the keyboard uses (SendInput). That is named in the Status tab
    /// rather than presented as a dedicated API.
    /// </summary>
    internal static class ShellActions
    {
        public static OpResult PressWin()
        {
            return PressKeys(new[] { Native.Native.VK_LWIN });
        }

        public static OpResult PressWinWith(ushort key)
        {
            return PressKeys(new[] { Native.Native.VK_LWIN, key });
        }

        /// <summary>Sends Win and the given key together, then releases both.</summary>
        private static OpResult PressKeys(ushort[] keys)
        {
            try
            {
                var down = new Native.Native.INPUT[keys.Length];
                var up = new Native.Native.INPUT[keys.Length];
                for (int i = 0; i < keys.Length; i++)
                {
                    down[i] = KeyInput(keys[i], false);
                    up[i] = KeyInput(keys[i], true);
                }
                // release in reverse so the modifier is held for the whole chord
                Array.Reverse(up);
                int size = Marshal.SizeOf(typeof(Native.Native.INPUT));
                uint sentDown = Native.Native.SendInput((uint)down.Length, down, size);
                uint sentUp = Native.Native.SendInput((uint)up.Length, up, size);
                bool ok = sentDown == down.Length && sentUp == up.Length;
                string note = "SendInput " + sentDown + "/" + down.Length + " down, " + sentUp + "/" + up.Length + " up";
                Log.Info("key chord " + Describe(keys) + " -> " + note);
                return ok ? OpResult.Good(note) : OpResult.Bad(note);
            }
            catch (Exception ex)
            {
                Log.Error("SendInput failed", ex);
                return OpResult.Bad(ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static Native.Native.INPUT KeyInput(ushort vk, bool keyUp)
        {
            var input = new Native.Native.INPUT();
            input.type = Native.Native.INPUT_KEYBOARD;
            input.u.ki.wVk = vk;
            input.u.ki.wScan = 0;
            input.u.ki.dwFlags = keyUp ? Native.Native.KEYEVENTF_KEYUP : 0u;
            input.u.ki.time = 0;
            input.u.ki.dwExtraInfo = IntPtr.Zero;
            return input;
        }

        private static string Describe(ushort[] keys)
        {
            var parts = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++) parts[i] = "0x" + keys[i].ToString("X2");
            return string.Join("+", parts);
        }

        public static OpResult OpenUri(string uri)
        {
            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
                Log.Info("opened " + uri);
                return OpResult.Good("started " + uri);
            }
            catch (Exception ex)
            {
                Log.Error("could not open " + uri, ex);
                return OpResult.Bad(ex.Message);
            }
        }

        public static OpResult Launch(string path)
        {
            if (string.IsNullOrEmpty(path)) return OpResult.Bad("no path");
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                Log.Info("launched " + path);
                return OpResult.Good("started " + path);
            }
            catch (Exception ex)
            {
                Log.Error("could not launch " + path, ex);
                return OpResult.Bad(ex.Message);
            }
        }

        public static OpResult Activate(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !Native.Native.IsWindow(hwnd)) return OpResult.Bad("window is gone");
            try
            {
                if (Native.Native.IsIconic(hwnd)) Native.Native.ShowWindow(hwnd, Native.Native.SW_RESTORE);
                bool ok = Native.Native.SetForegroundWindow(hwnd);
                if (!ok)
                {
                    // Windows refuses the switch when the caller is not the foreground thread; borrow it.
                    uint targetPid;
                    uint targetThread = Native.Native.GetWindowThreadProcessId(hwnd, out targetPid);
                    uint foregroundThread = Native.Native.GetWindowThreadProcessId(Native.Native.GetForegroundWindow(), out targetPid);
                    uint mine = Native.Native.GetCurrentThreadId();
                    if (foregroundThread != 0) Native.Native.AttachThreadInput(mine, foregroundThread, true);
                    if (targetThread != 0) Native.Native.AttachThreadInput(mine, targetThread, true);
                    ok = Native.Native.SetForegroundWindow(hwnd);
                    if (foregroundThread != 0) Native.Native.AttachThreadInput(mine, foregroundThread, false);
                    if (targetThread != 0) Native.Native.AttachThreadInput(mine, targetThread, false);
                }
                var foreground = Native.Native.GetForegroundWindow();
                bool arrived = foreground == hwnd;
                string note = "SetForegroundWindow " + (ok ? "accepted" : "refused") + ", foreground is now " + foreground;
                Log.Info("activate " + hwnd + " :: " + note);
                return arrived ? OpResult.Good(note) : OpResult.Bad(note);
            }
            catch (Exception ex)
            {
                Log.Error("activate failed", ex);
                return OpResult.Bad(ex.Message);
            }
        }

        public static OpResult OpenVolumeControl()
        {
            try
            {
                var sndVol = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "SndVol.exe");
                if (System.IO.File.Exists(sndVol))
                {
                    Process.Start(new ProcessStartInfo(sndVol) { UseShellExecute = true });
                    Log.Info("opened the volume mixer");
                    return OpResult.Good("started SndVol.exe");
                }
            }
            catch (Exception ex) { Log.Warn("SndVol.exe failed: " + ex.Message); }
            return OpenUri("ms-settings:sound");
        }
    }
}
