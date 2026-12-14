using System;
using TaskEdit.Diagnostics;
using TaskEdit.Native;

namespace TaskEdit.Shell
{
    /// <summary>
    /// The supported way to put a bar on a screen edge: the shell reserves the space so maximised windows
    /// stop above it, and it tells us when something else moved. Nothing inside Explorer is touched.
    /// </summary>
    internal sealed class AppBarRegistration
    {
        private Native.Native.APPBARDATA _data;
        private bool _registered;
        private IntPtr _hwnd;

        public uint CallbackMessage { get; private set; }
        public uint Edge { get; private set; }
        public bool IsRegistered { get { return _registered; } }

        public OpResult Register(IntPtr hwnd, uint callbackMessage, uint edge)
        {
            if (_registered) Unregister();
            _hwnd = hwnd;
            CallbackMessage = callbackMessage;
            Edge = edge;
            _data = new Native.Native.APPBARDATA
            {
                cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.Native.APPBARDATA)),
                hWnd = hwnd,
                uCallbackMessage = callbackMessage,
                uEdge = edge
            };
            var ret = Native.Native.SHAppBarMessage(Native.Native.ABM_NEW, ref _data);
            _registered = ret != UIntPtr.Zero;
            string note = "ABM_NEW returned " + ret + " for hwnd " + hwnd + " edge " + edge;
            if (_registered) Log.Info("appbar registered :: " + note);
            else Log.Warn("appbar registration failed :: " + note);
            return _registered ? OpResult.Good(note) : OpResult.Bad(note);
        }

        /// <summary>Asks the shell for the final rectangle and applies it. Returns the rectangle the shell gave.</summary>
        public OpResult SetPosition(int left, int top, int right, int bottom, out Native.Native.RECT final)
        {
            final = new Native.Native.RECT { Left = left, Top = top, Right = right, Bottom = bottom };
            if (!_registered) return OpResult.Bad("not registered");
            int height = bottom - top;
            _data.rc = final;
            Native.Native.SHAppBarMessage(Native.Native.ABM_QUERYPOS, ref _data);
            // the shell may move us if another bar owns part of the edge; keep the height we asked for
            if (Edge == Native.Native.ABE_BOTTOM) _data.rc.Top = _data.rc.Bottom - height;
            else if (Edge == Native.Native.ABE_TOP) _data.rc.Bottom = _data.rc.Top + height;
            var ret = Native.Native.SHAppBarMessage(Native.Native.ABM_SETPOS, ref _data);
            final = _data.rc;
            string note = "ABM_SETPOS returned " + ret + " rect " + final;
            return ret != UIntPtr.Zero ? OpResult.Good(note) : OpResult.Bad(note);
        }

        public void NotifyActivate()
        {
            if (_registered) Native.Native.SHAppBarMessage(Native.Native.ABM_ACTIVATE, ref _data);
        }

        public void NotifyWindowPosChanged()
        {
            if (_registered) Native.Native.SHAppBarMessage(Native.Native.ABM_WINDOWPOSCHANGED, ref _data);
        }

        public void Unregister()
        {
            if (!_registered) return;
            var ret = Native.Native.SHAppBarMessage(Native.Native.ABM_REMOVE, ref _data);
            _registered = false;
            Log.Info("appbar removed (ABM_REMOVE returned " + ret + ")");
        }

        public static bool IsAutoHideOn()
        {
            var d = new Native.Native.APPBARDATA { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.Native.APPBARDATA)) };
            long state = (long)Native.Native.SHAppBarMessage(Native.Native.ABM_GETSTATE, ref d).ToUInt64();
            return (state & 1) != 0;
        }

        public static Native.Native.RECT TaskbarRect()
        {
            var d = new Native.Native.APPBARDATA { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.Native.APPBARDATA)) };
            Native.Native.SHAppBarMessage(Native.Native.ABM_GETTASKBARPOS, ref d);
            return d.rc;
        }
    }
}
