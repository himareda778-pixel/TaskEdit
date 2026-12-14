using System;
using System.Collections.Generic;

namespace TaskEdit.Core
{
    /// <summary>
    /// Every setting the UI is allowed to show, the API that applies it, and how the app proves it changed
    /// something. A setting missing from here is not allowed in the window: that is the rule that stops a
    /// slider existing with nothing behind it. A unit test checks this list against BarSettings itself.
    /// </summary>
    public sealed class SettingInfo
    {
        public string Name { get; set; } = "";
        public string Group { get; set; } = "";
        public string Api { get; set; } = "";
        public string Proof { get; set; } = "";
    }

    public static class SettingRegistry
    {
        public const string GroupLook = "appearance";
        public const string GroupElements = "elements";
        public const string GroupSystem = "system";

        private static readonly List<SettingInfo> Items = new List<SettingInfo>
        {
            new SettingInfo { Name = "Height", Group = GroupLook, Api = "SHAppBarMessage(ABM_SETPOS) + MoveWindow", Proof = "GetWindowRect equals the requested height, logged after every apply" },
            new SettingInfo { Name = "IconSize", Group = GroupLook, Api = "renderer draws each icon at this size", Proof = "layout logs the icon size and button width it used" },
            new SettingInfo { Name = "IconGap", Group = GroupLook, Api = "layout spacing between buttons", Proof = "layout logs item rectangles; unit tests check spacing" },
            new SettingInfo { Name = "CornerRadius", Group = GroupLook, Api = "GDI+ rounded-rect path in the layered surface", Proof = "self-test samples the corner pixel alpha (0 outside the radius)" },
            new SettingInfo { Name = "EdgeMargin", Group = GroupLook, Api = "AppBar rect + MoveWindow", Proof = "bar bottom edge sits EdgeMargin pixels above the screen edge" },
            new SettingInfo { Name = "Width", Group = GroupLook, Api = "layout width (0 = fit content)", Proof = "GetWindowRect width equals the computed bar width" },
            new SettingInfo { Name = "Padding", Group = GroupLook, Api = "layout padding inside each capsule", Proof = "layout logs capsule and item rectangles" },
            new SettingInfo { Name = "Opacity", Group = GroupLook, Api = "UpdateLayeredWindow BLENDFUNCTION SourceConstantAlpha / per-pixel alpha", Proof = "self-test samples a bar pixel and compares its alpha with the setting" },
            new SettingInfo { Name = "Color", Group = GroupLook, Api = "GDI+ fill of the capsule path", Proof = "self-test samples the capsule centre colour" },
            new SettingInfo { Name = "Effect", Group = GroupLook, Api = "SetWindowCompositionAttribute(ACCENT_ENABLE_BLURBEHIND)", Proof = "probe result at startup; self-test compares pixels before/after" },
            new SettingInfo { Name = "ShowStart", Group = GroupElements, Api = "layout includes or drops the Start button", Proof = "layout item list logged; unit tested" },
            new SettingInfo { Name = "ShowSearch", Group = GroupElements, Api = "layout includes or drops the Search button", Proof = "layout item list logged; unit tested" },
            new SettingInfo { Name = "ShowPinned", Group = GroupElements, Api = "layout includes the pinned group", Proof = "layout item list logged; unit tested" },
            new SettingInfo { Name = "ShowRunning", Group = GroupElements, Api = "window enumeration feeding the layout", Proof = "count of running buttons logged; unit tested" },
            new SettingInfo { Name = "ShowCapsule", Group = GroupElements, Api = "layout includes the right capsule", Proof = "layout rectangle logged; unit tested" },
            new SettingInfo { Name = "ShowNetwork", Group = GroupElements, Api = "capsule item + INetworkListManager state", Proof = "indicator state logged with its source" },
            new SettingInfo { Name = "ShowVolume", Group = GroupElements, Api = "capsule item + IAudioEndpointVolume state", Proof = "indicator state logged with its source" },
            new SettingInfo { Name = "ShowNotifications", Group = GroupElements, Api = "capsule item + Action Center shortcut", Proof = "button click logged" },
            new SettingInfo { Name = "ShowTraySettings", Group = GroupElements, Api = "capsule item + ms-settings:taskbar", Proof = "button click logged" },
            new SettingInfo { Name = "Order", Group = GroupElements, Api = "layout order of the centre items", Proof = "layout item list logged; unit tested" },
            new SettingInfo { Name = "Align", Group = GroupElements, Api = "layout x position of the centre capsule", Proof = "layout rectangle logged; unit tested" },
            new SettingInfo { Name = "HideWindowsTaskbar", Group = GroupSystem, Api = "ShowWindow(Shell_TrayWnd, SW_HIDE/SW_SHOW)", Proof = "IsWindowVisible read back and logged; restored by the watchdog" },
            new SettingInfo { Name = "AutoStart", Group = GroupSystem, Api = "schtasks /Create with a logon trigger (HKCU Run as fallback)", Proof = "schtasks /Query reads the task back; Status tab names the mechanism in use" },
            new SettingInfo { Name = "TopMost", Group = GroupSystem, Api = "SetWindowPos(HWND_TOPMOST/HWND_NOTOPMOST)", Proof = "GetWindowLong(GWL_EXSTYLE) & WS_EX_TOPMOST read back" },
            new SettingInfo { Name = "Monitor", Group = GroupSystem, Api = "AppBar rect on the chosen screen", Proof = "bar rectangle logged against that monitor's bounds" },
            new SettingInfo { Name = "LayoutMode", Group = GroupElements, Api = "layout mode: dock (one capsule each side) or split (centre on the screen, clock piece on the right)", Proof = "layout rectangles logged; unit tested" },
            new SettingInfo { Name = "ShowClock", Group = GroupElements, Api = "renderer draws the clock text into the right piece", Proof = "the clock rectangle is as wide as the measured text; unit tested" },
            new SettingInfo { Name = "ClockSize", Group = GroupElements, Api = "font size used to measure and draw the clock", Proof = "the measured clock width changes with the size and is logged" },
            new SettingInfo { Name = "Pinned", Group = GroupSystem, Api = "layout + ShellExecute on click", Proof = "pinned list length logged; icons resolved from the .lnk" }
        };

        public static IReadOnlyList<SettingInfo> All => Items;

        public static SettingInfo Find(string name)
        {
            foreach (var i in Items) if (string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return null;
        }
    }
}
