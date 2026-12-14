using System;
using System.Collections.Generic;

namespace TaskEdit.Core
{
    /// <summary>
    /// Everything the bar looks like and does. One value per setting, no second copy anywhere:
    /// the renderer, the layout engine, the settings window and the preview all read this object.
    /// </summary>
    public sealed class BarSettings
    {
        public int Height { get; set; } = 48;
        public int IconSize { get; set; } = 28;
        public int IconGap { get; set; } = 8;
        public int CornerRadius { get; set; } = 14;
        public int EdgeMargin { get; set; } = 0;
        public int Width { get; set; } = 0;          // 0 = fit the content
        public int Padding { get; set; } = 10;
        public int Opacity { get; set; } = 88;       // 0..100
        public string Color { get; set; } = "#15171E";
        public string Effect { get; set; } = "Solid"; // Solid | Blur

        public bool ShowStart { get; set; } = true;
        public bool ShowSearch { get; set; } = true;
        public bool ShowPinned { get; set; } = true;
        public bool ShowRunning { get; set; } = true;

        public bool ShowCapsule { get; set; } = true;
        public bool ShowNetwork { get; set; } = true;
        public bool ShowVolume { get; set; } = true;
        public bool ShowNotifications { get; set; } = true;
        public bool ShowTraySettings { get; set; } = true;

        public string Order { get; set; } = "start,search,pinned,running";
        public string Align { get; set; } = "Center";

        /// <summary>"dock": one centre capsule and one right capsule. "split": a centre capsule centred on the
        /// screen, an empty gap, and a right piece sized to the clock.</summary>
        public string LayoutMode { get; set; } = "dock";
        public bool ShowClock { get; set; } = true;
        public int ClockSize { get; set; } = 14;

        public bool HideWindowsTaskbar { get; set; } = true;
        public bool AutoStart { get; set; } = false;
        public bool TopMost { get; set; } = true;
        public int Monitor { get; set; } = 0;

        public List<string> Pinned { get; set; } = new List<string>();

        public BarSettings Clone()
        {
            var c = (BarSettings)MemberwiseClone();
            c.Pinned = new List<string>(Pinned);
            return c;
        }

        /// <summary>Elements in the centre group, in the order the user set, filtered by show/hide.</summary>
        public List<BarItemKind> CentreOrder()
        {
            var wanted = Strings.SplitList(Order, ',');
            var result = new List<BarItemKind>();
            foreach (var w in wanted)
            {
                var k = BarItemKindText.Parse(w);
                if (k == BarItemKind.None) continue;
                if (k == BarItemKind.Start || k == BarItemKind.Search || k == BarItemKind.Pinned || k == BarItemKind.Running)
                    if (!result.Contains(k)) result.Add(k);
            }
            foreach (var k in new[] { BarItemKind.Start, BarItemKind.Search, BarItemKind.Pinned, BarItemKind.Running })
                if (!result.Contains(k)) result.Add(k);
            return result;
        }

        public bool IsShown(BarItemKind k)
        {
            switch (k)
            {
                case BarItemKind.Start: return ShowStart;
                case BarItemKind.Search: return ShowSearch;
                case BarItemKind.Pinned: return ShowPinned;
                case BarItemKind.Running: return ShowRunning;
                case BarItemKind.Network: return ShowCapsule && ShowNetwork;
                case BarItemKind.Volume: return ShowCapsule && ShowVolume;
                case BarItemKind.Notifications: return ShowCapsule && ShowNotifications;
                case BarItemKind.TraySettings: return ShowCapsule && ShowTraySettings;
                case BarItemKind.Clock: return ShowClock;
                default: return false;
            }
        }
    }

    public enum BarItemKind
    {
        None = 0,
        Start,
        Search,
        Pinned,
        Running,
        Network,
        Volume,
        Notifications,
        TraySettings,
        Clock
    }

    public static class BarItemKindText
    {
        public static BarItemKind Parse(string? s)
        {
            if (s == null) return BarItemKind.None;
            switch (s.Trim().ToLowerInvariant())
            {
                case "start": return BarItemKind.Start;
                case "search": return BarItemKind.Search;
                case "pinned": return BarItemKind.Pinned;
                case "running": return BarItemKind.Running;
                case "network": return BarItemKind.Network;
                case "volume": return BarItemKind.Volume;
                case "notifications": return BarItemKind.Notifications;
                case "traysettings": return BarItemKind.TraySettings;
                case "clock": return BarItemKind.Clock;
                default: return BarItemKind.None;
            }
        }

        public static string ToText(BarItemKind k)
        {
            switch (k)
            {
                case BarItemKind.Start: return "start";
                case BarItemKind.Search: return "search";
                case BarItemKind.Pinned: return "pinned";
                case BarItemKind.Running: return "running";
                case BarItemKind.Network: return "network";
                case BarItemKind.Volume: return "volume";
                case BarItemKind.Notifications: return "notifications";
                case BarItemKind.TraySettings: return "traysettings";
                case BarItemKind.Clock: return "clock";
                default: return "";
            }
        }
    }

    public sealed class AppSettings
    {
        public int SchemaVersion { get; set; } = 1;
        public string ActiveProfile { get; set; } = "Default";
        public Dictionary<string, BarSettings> Profiles { get; set; } = new Dictionary<string, BarSettings>(StringComparer.OrdinalIgnoreCase);

        public static AppSettings CreateDefault()
        {
            var s = new AppSettings();
            s.Profiles["Default"] = new BarSettings();
            return s;
        }

        public BarSettings Current
        {
            get
            {
                if (Profiles == null) Profiles = new Dictionary<string, BarSettings>(StringComparer.OrdinalIgnoreCase);
                if (string.IsNullOrEmpty(ActiveProfile)) ActiveProfile = "Default";
                BarSettings? look;
                if (!Profiles.TryGetValue(ActiveProfile, out look) || look == null)
                {
                    look = new BarSettings();
                    Profiles[ActiveProfile] = look;
                }
                return look;
            }
        }

        public AppSettings Clone()
        {
            var c = new AppSettings { SchemaVersion = SchemaVersion, ActiveProfile = ActiveProfile };
            foreach (var kv in Profiles) c.Profiles[kv.Key] = kv.Value == null ? new BarSettings() : kv.Value.Clone();
            return c;
        }
    }
}
