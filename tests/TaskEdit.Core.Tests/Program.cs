using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TaskEdit.Core;

namespace TaskEdit.Core.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static readonly List<string> Failures = new List<string>();

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void CheckEq(int expected, int actual, string message)
        {
            if (expected != actual) throw new Exception(message + " (expected " + expected + ", got " + actual + ")");
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS  " + name);
            }
            catch (Exception ex)
            {
                Failures.Add(name + ": " + ex.Message);
                Console.WriteLine("FAIL  " + name + " -- " + ex.Message);
            }
        }

        private static Capabilities Caps(int w = 1280, int h = 1024, int dpi = 96, bool blur = true)
            => new Capabilities { ScreenWidth = w, ScreenHeight = h, Dpi = dpi, BlurSupported = blur, BlurNote = blur ? "probe ok" : "probe failed", TaskbarHeight = 40, MonitorCount = 1 };

        private static BarSettings Look()
        {
            var l = new BarSettings();
            return l;
        }

        private static LayoutInput Input(BarSettings look, Capabilities caps, int pinned = 3, int running = 5)
            => new LayoutInput { Caps = caps, Look = look, PinnedCount = pinned, RunningCount = running };

        /// <summary>Every invariant the bar must satisfy, checked on whatever layout comes out.</summary>
        private static void AssertInvariants(BarLayoutResult r, Capabilities caps, BarSettings look)
        {
            Check(r.Bar.W > 0 && r.Bar.H > 0, "bar has no size");
            CheckEq(look.Height, r.Bar.H, "bar height is not the applied height");
            CheckEq(caps.ScreenHeight - look.EdgeMargin, r.Bar.Bottom, "bar is not sitting on the screen edge");
            if (r.CentreVisible)
            {
                Check(r.Bar.ContainsRect(r.Centre), "centre capsule leaves the bar: " + r.Centre + " vs " + r.Bar);
                Check(r.Centre.H <= r.Bar.H, "centre capsule taller than the bar");
            }
            if (r.CapsuleVisible)
            {
                Check(r.Bar.ContainsRect(r.Capsule), "right capsule leaves the bar: " + r.Capsule + " vs " + r.Bar);
                CheckEq(r.Bar.Right, r.Capsule.Right, "right capsule is not flush with the bar's right edge");
            }
            if (r.CentreVisible && r.CapsuleVisible)
                Check(!r.Centre.IntersectsWith(r.Capsule), "the two capsules overlap: " + r.Centre + " / " + r.Capsule);
            foreach (var item in r.Items)
            {
                var host = item.InCapsule ? r.Capsule : r.Centre;
                Check(host.ContainsRect(item.Rect), "item " + item + " is outside its capsule " + host);
                Check(item.Rect.H <= r.Bar.H, "item taller than the bar: " + item);
                if (item.Kind == BarItemKind.Clock) continue; // the clock is text, not a square button
                CheckEq(r.ButtonWidth, item.Rect.W, "button width drifted from the layout width");
                CheckEq(r.ButtonWidth, item.Rect.H, "buttons are not square");
            }
            // no two items share a pixel
            for (int i = 0; i < r.Items.Count; i++)
                for (int j = i + 1; j < r.Items.Count; j++)
                    Check(!r.Items[i].Rect.IntersectsWith(r.Items[j].Rect), "items overlap: " + r.Items[i] + " / " + r.Items[j]);
            // icons are never clipped: the icon box plus padding fits the button
            int buttonPad = Num.Scale(5, caps.Dpi);
            Check(r.IconSize + 2 * buttonPad <= r.ButtonWidth, "icon does not fit its button");
        }

        private static int Main()
        {
            Console.WriteLine("Task Edit core tests");
            Console.WriteLine("--------------------");

            Run("height range comes from the screen, not a constant", () =>
            {
                var big = CapabilityRanges.Height(Caps(1280, 1024));
                CheckEq(32, big.Min, "min height");
                CheckEq(120, big.Max, "max height on 1024px tall screen");
                var small = CapabilityRanges.Height(Caps(800, 600));
                CheckEq(100, small.Max, "max height on a 600px tall screen");
                var hidpi = CapabilityRanges.Height(Caps(3840, 2160, 192));
                CheckEq(240, hidpi.Max, "max height at 200% scaling");
            });

            Run("icon range follows the bar height", () =>
            {
                var r = CapabilityRanges.IconSize(Caps(), 48);
                CheckEq(38, r.Max, "icon max for a 48px bar");
                Check(r.Clamp(60) == 38, "clamp icon to the bar");
            });

            Run("out of range settings are clamped and reported", () =>
            {
                var look = Look();
                look.Height = 400; look.IconSize = 200; look.IconGap = 90; look.CornerRadius = 200; look.Padding = 80;
                var res = SettingsRules.Apply(look, Caps());
                Check(res.Applied.Height <= 120, "height clamped");
                Check(res.Applied.IconSize <= res.Applied.Height, "icon clamped under the bar height");
                Check(res.Adjustments.Count >= 4, "adjustments recorded, got " + res.Adjustments.Count);
                foreach (var a in res.Adjustments) Check(a.Reason.Length > 5, "adjustment without a reason: " + a.Setting);
            });

            Run("blur is refused when the probe failed, with the reason", () =>
            {
                var look = Look();
                look.Effect = "Blur";
                var res = SettingsRules.Apply(look, Caps(blur: false));
                Check(res.BlurForcedOff, "blur should be forced off");
                Check(res.Applied.Effect == "Solid", "effect should be Solid");
                Check(res.Summary().Contains("blur unavailable"), "reason should name blur: " + res.Summary());

                var ok = SettingsRules.Apply(look, Caps(blur: true));
                Check(ok.Applied.Effect == "Blur", "blur stays on when the probe passed");
            });

            Run("applying twice changes nothing the second time", () =>
            {
                var look = Look();
                look.Height = 999; look.Opacity = 300; look.Effect = "Blur"; look.Width = -50;
                var once = SettingsRules.Apply(look, Caps(blur: false));
                var twice = SettingsRules.Apply(once.Applied, Caps(blur: false));
                CheckEq(0, twice.Adjustments.Count, "second pass should report no changes: " + twice.Summary());
            });

            Run("layout invariants hold across sizes and DPIs", () =>
            {
                var caps = new[] { Caps(), Caps(1024, 768), Caps(1920, 1080), Caps(1280, 1024, 144), Caps(800, 600) };
                var heights = new[] { 32, 48, 72, 120 };
                var widths = new[] { 0, 600, 1200 };
                foreach (var c in caps)
                    foreach (var hh in heights)
                        foreach (var w in widths)
                        {
                            var look = Look();
                            look.Height = hh; look.Width = w; look.IconSize = Math.Max(12, hh - 20);
                            var applied = SettingsRules.Apply(look, c).Applied;
                            var r = BarLayout.Compute(Input(applied, c));
                            AssertInvariants(r, c, applied);
                        }
            });

            Run("too many apps trim from the right and say so", () =>
            {
                var caps = Caps(800, 600);
                var look = SettingsRules.Apply(Look(), caps).Applied;
                var r = BarLayout.Compute(Input(look, caps, pinned: 10, running: 20));
                AssertInvariants(r, caps, look);
                Check(r.VisibleRunning + r.VisiblePinned < 30, "something should have been trimmed");
                Check(r.Warnings.Count > 0, "trimming must be reported to the user");
            });

            Run("hiding the capsule gives the centre more room", () =>
            {
                var caps = Caps(800, 600);
                var withCapsule = SettingsRules.Apply(Look(), caps).Applied;
                var without = SettingsRules.Apply(Look(), caps).Applied;
                without.ShowCapsule = false;
                var a = BarLayout.Compute(Input(withCapsule, caps, 4, 8));
                var b = BarLayout.Compute(Input(without, caps, 4, 8));
                AssertInvariants(a, caps, withCapsule);
                AssertInvariants(b, caps, without);
                Check(!b.CapsuleVisible, "capsule should be hidden");
                Check(b.VisibleRunning + b.VisiblePinned >= a.VisibleRunning + a.VisiblePinned, "centre should not get less room");
            });

            Run("element order is honoured", () =>
            {
                var caps = Caps();
                var look = SettingsRules.Apply(Look(), caps).Applied;
                look.Order = "search,start,running,pinned";
                var r = BarLayout.Compute(Input(look, caps, 1, 1));
                AssertInvariants(r, caps, look);
                var centre = r.Items.FindAll(i => !i.InCapsule);
                Check(centre[0].Kind == BarItemKind.Search, "first centre item should be Search, got " + centre[0].Kind);
                Check(centre[1].Kind == BarItemKind.Start, "second centre item should be Start, got " + centre[1].Kind);
            });

            Run("hidden elements are not laid out", () =>
            {
                var caps = Caps();
                var look = SettingsRules.Apply(Look(), caps).Applied;
                look.ShowStart = false; look.ShowSearch = false; look.ShowNetwork = false; look.ShowVolume = false;
                look.ShowNotifications = false; look.ShowTraySettings = false;
                var r = BarLayout.Compute(Input(look, caps, 2, 2));
                AssertInvariants(r, caps, look);
                Check(!r.CapsuleVisible, "capsule must disappear when every item is hidden");
                foreach (var i in r.Items)
                    Check(i.Kind != BarItemKind.Start && i.Kind != BarItemKind.Search && i.Kind != BarItemKind.Network,
                        "hidden item was laid out: " + i.Kind);
            });

            Run("alignment moves the centre capsule", () =>
            {
                var caps = Caps();
                var look = SettingsRules.Apply(Look(), caps).Applied;
                look.Align = "Start";
                var s = BarLayout.Compute(Input(look, caps, 1, 1));
                look.Align = "End";
                var e = BarLayout.Compute(Input(look, caps, 1, 1));
                look.Align = "Center";
                var c = BarLayout.Compute(Input(look, caps, 1, 1));
                Check(s.Centre.X <= c.Centre.X && c.Centre.X <= e.Centre.X, "start <= centre <= end: " + s.Centre + " " + c.Centre + " " + e.Centre);
                CheckEq(s.Bar.X, s.Centre.X, "start alignment sits at the bar's left edge");
            });

            Run("hit testing finds the item under the pointer", () =>
            {
                var caps = Caps();
                var look = SettingsRules.Apply(Look(), caps).Applied;
                var r = BarLayout.Compute(Input(look, caps, 2, 3));
                foreach (var item in r.Items)
                {
                    var hit = r.HitTest(item.Rect.X + item.Rect.W / 2, item.Rect.Y + item.Rect.H / 2);
                    Check(hit != null && hit.Kind == item.Kind && hit.Index == item.Index, "hit test missed " + item);
                }
                Check(r.HitTest(r.Bar.X + 1, r.Bar.Y + 1) == null, "empty bar area should hit nothing");
            });

            Run("edge margin lifts the bar off the screen edge", () =>
            {
                var caps = Caps();
                var look = Look();
                look.EdgeMargin = 24;
                var applied = SettingsRules.Apply(look, caps).Applied;
                var r = BarLayout.Compute(Input(applied, caps));
                CheckEq(1024 - 24, r.Bar.Bottom, "bar bottom with a 24px margin");
            });

            Run("a second monitor keeps the bar on that monitor", () =>
            {
                var caps = Caps();
                var look = SettingsRules.Apply(Look(), caps).Applied;
                var input = Input(look, caps);
                input.MonitorLeft = 1280;
                var r = BarLayout.Compute(input);
                Check(r.Bar.X >= 1280, "bar left edge must be on the second monitor: " + r.Bar);
                AssertInvariants(r, caps, look);
            });

            Run("split mode centres the middle on the screen", () =>
            {
                var caps = Caps(1280, 1024);
                var look = SettingsRules.Apply(Look(), caps).Applied;
                look.LayoutMode = "split";
                var input = Input(look, caps, 3, 6);
                input.ClockTextWidth = 96;
                var r = BarLayout.Compute(input);
                AssertInvariants(r, caps, look);
                Check(r.CentreVisible, "the centre section should be visible");
                int screenCentre = 1280 / 2;
                Check(Math.Abs(r.Centre.CenterX - screenCentre) <= 1, "centre must sit on the screen centre, not the free space: " + r.Centre);
            });

            Run("split mode sizes the right piece from the clock and leaves a real gap", () =>
            {
                var caps = Caps(1280, 1024);
                var look = SettingsRules.Apply(Look(), caps).Applied;
                look.LayoutMode = "split";
                var input = Input(look, caps, 3, 6);
                input.ClockTextWidth = 120;
                var r = BarLayout.Compute(input);
                AssertInvariants(r, caps, look);
                var clock = r.Items.Find(i => i.Kind == BarItemKind.Clock);
                Check(clock != null, "a clock should be placed in the right piece");
                Check(clock.Rect.W >= 120, "clock area must be at least the measured text width: " + clock.Rect.W);
                Check(r.Capsule.ContainsRect(clock.Rect), "clock must sit inside the right piece");
                Check(r.Capsule.Right == r.Bar.Right, "right piece must be flush with the bar's right edge");
                // a wider clock makes a wider piece
                var narrow = Input(look, caps, 3, 6);
                narrow.ClockTextWidth = 60;
                var r2 = BarLayout.Compute(narrow);
                Check(r.Capsule.W > r2.Capsule.W, "a wider clock must widen the right piece: " + r.Capsule.W + " vs " + r2.Capsule.W);
                // the gap between the two sections holds nothing at all
                int gapLeft = r.Centre.Right;
                int gapRight = r.Capsule.X;
                Check(gapRight > gapLeft, "there must be empty space between the sections");
                foreach (var item in r.Items)
                    Check(item.Rect.Right <= gapLeft || item.Rect.X >= gapRight, "something was drawn in the gap: " + item);
            });

            Run("split mode on a narrow screen drops items instead of overlapping", () =>
            {
                var caps = Caps(640, 480);
                var look = SettingsRules.Apply(Look(), caps).Applied;
                look.LayoutMode = "split";
                var input = Input(look, caps, 8, 14);
                input.ClockTextWidth = 150;
                var r = BarLayout.Compute(input);
                AssertInvariants(r, caps, look);
                if (r.CentreVisible && r.CapsuleVisible)
                    Check(!r.Centre.IntersectsWith(r.Capsule), "sections must not overlap");
                Check(r.Warnings.Count > 0, "dropping something must be reported");
            });

            Run("colour parsing and opacity", () =>
            {
                var def = ColorMath.DefaultBarColor();
                var c = ColorMath.Parse("#FF0000", def);
                CheckEq(255, c.R, "red channel"); CheckEq(0, c.G, "green channel");
                var short3 = ColorMath.Parse("#0f0", def);
                CheckEq(255, short3.G, "#0f0 should expand to #00ff00");
                var withAlpha = ColorMath.Parse("#80FF0000", def);
                CheckEq(128, withAlpha.A, "alpha from #AARRGGBB");
                var bad = ColorMath.Parse("not a colour", def);
                CheckEq(def.R, bad.R, "invalid input falls back");
                CheckEq(0, ColorMath.WithOpacity(c, 0).A, "0% opacity");
                CheckEq(255, ColorMath.WithOpacity(c, 100).A, "100% opacity");
                CheckEq(128, ColorMath.WithOpacity(c, 50).A, "50% opacity");
            });

            Run("glyphs stay readable on light and dark bars", () =>
            {
                var light = new ColorMath.Rgba { A = 255, R = 245, G = 245, B = 245 };
                var dark = new ColorMath.Rgba { A = 255, R = 20, G = 20, B = 24 };
                Check(ColorMath.Luminance(ColorMath.GlyphColor(light)) < ColorMath.Luminance(light), "glyph on a light bar should be dark");
                Check(ColorMath.Luminance(ColorMath.GlyphColor(dark)) > ColorMath.Luminance(dark), "glyph on a dark bar should be light");
            });

            Run("every setting in the model has a registered API and proof", () =>
            {
                foreach (var p in typeof(BarSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (!p.CanWrite) continue;
                    var info = SettingRegistry.Find(p.Name);
                    Check(info != null, "setting '" + p.Name + "' is in the model but not in the registry (dead setting risk)");
                    Check(info.Api.Length > 5, "setting '" + p.Name + "' has no API named");
                    Check(info.Proof.Length > 5, "setting '" + p.Name + "' has no proof named");
                }
                foreach (var info in SettingRegistry.All)
                    Check(typeof(BarSettings).GetProperty(info.Name) != null, "registry lists '" + info.Name + "' but the model has no such setting");
            });

            var dir = Path.Combine(Path.GetTempPath(), "taskedit-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);

            Run("settings survive a save and load", () =>
            {
                var path = Path.Combine(dir, "settings.json");
                var s = AppSettings.CreateDefault();
                s.Current.Height = 56;
                s.Current.Color = "#123456";
                s.Current.Pinned.Add(@"C:\Windows\notepad.exe");
                SettingsStore.Save(path, s);
                var loaded = SettingsStore.Load(path);
                CheckEq(56, loaded.Settings.Current.Height, "height round trip");
                Check(loaded.Settings.Current.Color == "#123456", "colour round trip");
                CheckEq(1, loaded.Settings.Current.Pinned.Count, "pinned list round trip");
                Check(!loaded.UsedDefaults, "should not have fallen back to defaults");
            });

            Run("a corrupt file falls back to the backup instead of resetting", () =>
            {
                var path = Path.Combine(dir, "corrupt.json");
                var s = AppSettings.CreateDefault();
                s.Current.Height = 64;
                SettingsStore.Save(path, s);
                SettingsStore.Save(path, s);              // second save creates the .bak
                File.WriteAllText(path, "{ this is not json");
                var loaded = SettingsStore.Load(path);
                Check(loaded.CameFromBackup, "should have used the backup");
                CheckEq(64, loaded.Settings.Current.Height, "backup kept the value");
            });

            Run("an interrupted write leaves the previous file readable", () =>
            {
                var path = Path.Combine(dir, "interrupted.json");
                var s = AppSettings.CreateDefault();
                s.Current.Height = 44;
                SettingsStore.Save(path, s);
                File.WriteAllText(path + ".tmp", "{ half a fi");
                var loaded = SettingsStore.Load(path);
                CheckEq(44, loaded.Settings.Current.Height, "the real file must be untouched by a stray temp file");
                Check(!loaded.UsedDefaults, "no fallback needed");
            });

            Run("old 2.x config.json is imported", () =>
            {
                var legacy = "{'Ver':3,'Enabled':true,'AutoStart':true,'Active':'Wasat','Profiles':{'Wasat':{" +
                    "'Width':0,'Height':34,'IconSize':24,'IconGap':8,'Radius':14,'Padding':10,'Opacity':65," +
                    "'Color':'#14181F','Effect':'Acrylic','ShowStart':true,'ShowSearch':true,'ShowTray':true," +
                    "'ShowPinned':true,'ShowIndicators':true,'Order':'start,search,tasks','Align':'Center','ShowClock':false}}}"
                    .Replace('\'', '"');
                var migrated = LegacyMigration.MigrateV2(legacy);
                Check(migrated != null, "migration returned nothing");
                var look = migrated.Current;
                CheckEq(34, look.Height, "height imported");
                CheckEq(14, look.CornerRadius, "radius imported as corner radius");
                Check(look.Effect == "Blur", "Acrylic should map to Blur");
                Check(look.Order.Contains("running"), "old 'tasks' should map to 'running': " + look.Order);
                Check(look.ShowCapsule, "tray flag should keep the capsule");
                Check(migrated.ActiveProfile == "Wasat", "active profile kept");
                Check(look.AutoStart, "autostart flag kept");
            });

            Run("profiles are independent", () =>
            {
                var s = AppSettings.CreateDefault();
                s.Profiles["Night"] = new BarSettings { Height = 64, Color = "#000000" };
                s.ActiveProfile = "Night";
                var path = Path.Combine(dir, "profiles.json");
                SettingsStore.Save(path, s);
                var loaded = SettingsStore.Load(path);
                CheckEq(64, loaded.Settings.Current.Height, "active profile loaded");
                loaded.Settings.ActiveProfile = "Default";
                CheckEq(48, loaded.Settings.Current.Height, "the other profile keeps its own values");
            });

            try { Directory.Delete(dir, true); } catch (Exception) { }

            Console.WriteLine("--------------------");
            Console.WriteLine(_passed + " passed, " + Failures.Count + " failed");
            foreach (var f in Failures) Console.WriteLine("  FAILED " + f);
            return Failures.Count == 0 ? 0 : 1;
        }
    }
}
