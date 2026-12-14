using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TaskEdit.Core
{
    /// <summary>
    /// Reads the old Task Edit 2.x config.json (a different shape: Ver/Enabled/Profiles with Look fields)
    /// and turns it into the new settings object, so an upgrade does not throw away the look he already set.
    /// Anything the old file did not have keeps the new default.
    /// </summary>
    public static class LegacyMigration
    {
        public static AppSettings MigrateV2(string json)
        {
            JObject root;
            try { root = JObject.Parse(json); }
            catch (JsonException) { return null; }

            var result = new AppSettings { SchemaVersion = SettingsStore.CurrentSchema };
            var profiles = root["Profiles"] as JObject;
            if (profiles == null || profiles.Count == 0) return null;

            foreach (var p in profiles.Properties())
            {
                var look = p.Value as JObject;
                if (look == null) continue;
                result.Profiles[p.Name] = FromLook(look);
            }
            if (result.Profiles.Count == 0) return null;

            var active = (string)root["Active"];
            result.ActiveProfile = !string.IsNullOrEmpty(active) && result.Profiles.ContainsKey(active)
                ? active
                : First(result.Profiles.Keys);

            BarSettings cur;
            if (result.Profiles.TryGetValue(result.ActiveProfile, out cur))
                cur.AutoStart = Bool(root, "AutoStart", cur.AutoStart);
            return result;
        }

        private static BarSettings FromLook(JObject o)
        {
            var s = new BarSettings();
            s.Height = Int(o, "Height", s.Height);
            s.IconSize = Int(o, "IconSize", s.IconSize);
            s.IconGap = Int(o, "IconGap", s.IconGap);
            s.CornerRadius = Int(o, "Radius", s.CornerRadius);
            s.Padding = Int(o, "Padding", s.Padding);
            s.Opacity = Int(o, "Opacity", s.Opacity);
            s.Width = Int(o, "Width", s.Width);
            var color = (string)o["Color"];
            if (!string.IsNullOrEmpty(color)) s.Color = color;
            var effect = (string)o["Effect"];
            s.Effect = string.Equals(effect, "Blur", StringComparison.OrdinalIgnoreCase) || string.Equals(effect, "Acrylic", StringComparison.OrdinalIgnoreCase)
                ? "Blur" : "Solid";
            s.ShowStart = Bool(o, "ShowStart", s.ShowStart);
            s.ShowSearch = Bool(o, "ShowSearch", s.ShowSearch);
            s.ShowPinned = Bool(o, "ShowPinned", s.ShowPinned);
            s.ShowRunning = Bool(o, "ShowIndicators", s.ShowRunning);
            s.ShowCapsule = Bool(o, "ShowTray", s.ShowCapsule);
            s.ShowNetwork = s.ShowCapsule;
            s.ShowVolume = s.ShowCapsule;
            s.ShowNotifications = s.ShowCapsule;
            s.ShowTraySettings = s.ShowCapsule;
            var align = (string)o["Align"];
            if (!string.IsNullOrEmpty(align)) s.Align = align;

            var order = (string)o["Order"];
            if (!string.IsNullOrEmpty(order))
            {
                var mapped = new List<string>();
                foreach (var raw in order.Split(','))
                {
                    var k = raw.Trim().ToLowerInvariant();
                    if (k == "tasks") k = "running";
                    if (k == "start" || k == "search" || k == "pinned" || k == "running")
                        if (!mapped.Contains(k)) mapped.Add(k);
                }
                if (mapped.Count > 0) s.Order = string.Join(",", mapped.ToArray());
            }
            return s;
        }

        private static int Int(JObject o, string name, int fallback)
        {
            var t = o[name];
            if (t == null || t.Type == JTokenType.Null) return fallback;
            try { return t.Value<int>(); } catch (Exception) { return fallback; }
        }

        private static bool Bool(JObject o, string name, bool fallback)
        {
            var t = o[name];
            if (t == null || t.Type == JTokenType.Null) return fallback;
            try { return t.Value<bool>(); } catch (Exception) { return fallback; }
        }

        private static string First(IEnumerable<string> keys)
        {
            foreach (var k in keys) return k;
            return "Default";
        }
    }
}
