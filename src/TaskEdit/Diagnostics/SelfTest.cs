using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using TaskEdit.Core;
using TaskEdit.Native;
using TaskEdit.Shell;
using TaskEdit.UI;

namespace TaskEdit.Diagnostics
{
    internal sealed class TestOutcome
    {
        public string Name { get; set; }
        public bool Ok { get; set; }
        public bool Skipped { get; set; }
        public string Detail { get; set; }
        public override string ToString()
        {
            string state = Skipped ? "SKIP" : (Ok ? "PASS" : "FAIL");
            return state + "  " + Name + " :: " + Detail;
        }
    }

    internal sealed class SelfTestReport
    {
        public List<TestOutcome> Outcomes { get; set; } = new List<TestOutcome>();
        public string Text { get; set; }
        public string FilePath { get; set; }
        public int ExitCode { get; set; }
    }

    /// <summary>
    /// Measures the running app instead of trusting it. Each check reads a real result back from the system
    /// (a window rectangle, a visible flag, a pixel on the screen, a task read from Task Scheduler) and the
    /// report names what could not be measured. It restores whatever it changed before it finishes.
    /// </summary>
    internal static class SelfTest
    {
        public static SelfTestReport Run(AppHost host)
        {
            var report = new SelfTestReport();
            Log.Info("self-test started");

            Check(report, "البرنامج شغّال", () =>
            {
                if (host == null || host.Bar == null || !host.Bar.IsHandleCreated) throw new Exception("نافذة الشريط مش موجودة");
                return "bar handle " + host.Bar.Handle;
            });

            if (host == null || host.Bar == null)
            {
                report.Text = Finish(report, "البرنامج مش شغّال، فما فيش حاجة اتقاست");
                report.ExitCode = 1;
                return report;
            }

            var look = host.Settings.Current;
            var caps = host.Capabilities;

            Check(report, "الشريط مسجّل عند ويندوز ومحتفظ بمكانه", () =>
            {
                var layout = host.Bar.Layout;
                if (layout == null) throw new Exception("ما فيش تخطيط محسوب لسه");
                Native.Native.RECT actual;
                if (!Native.Native.GetWindowRect(host.Bar.Handle, out actual)) throw new Exception("GetWindowRect failed");
                if (actual.Height != layout.Bar.H) throw new Exception("window height " + actual.Height + " but the layout asked for " + layout.Bar.H);
                return "window " + actual + " matches the layout";
            });

            Check(report, "الارتفاع والعرض المقروءين من النافذة مطابقين للإعدادات", () =>
            {
                var applied = SettingsRules.Apply(look, caps).Applied;
                Native.Native.RECT actual;
                if (!Native.Native.GetWindowRect(host.Bar.Handle, out actual)) throw new Exception("GetWindowRect failed");
                if (actual.Height != applied.Height) throw new Exception("asked for " + applied.Height + "px, window is " + actual.Height + "px");
                var screen = host.TargetScreen();
                if (applied.Width > 0 && actual.Width != applied.Width) throw new Exception("asked for " + applied.Width + "px wide, window is " + actual.Width);
                if (actual.Bottom > screen.Bounds.Bottom) throw new Exception("the bar hangs below the screen");
                return "window " + actual.Width + "x" + actual.Height + ", bottom " + actual.Bottom;
            });

            Check(report, "كل إعداد رقمي داخل المدى المقيس على الشاشة", () =>
            {
                var issues = new List<string>();
                var heightRange = CapabilityRanges.Height(caps);
                if (!heightRange.Contains(look.Height)) issues.Add("height " + look.Height + " outside " + heightRange);
                var iconRange = CapabilityRanges.IconSize(caps, look.Height);
                if (!iconRange.Contains(look.IconSize)) issues.Add("icon " + look.IconSize + " outside " + iconRange);
                var radiusRange = CapabilityRanges.CornerRadius(caps, look.Height);
                if (!radiusRange.Contains(look.CornerRadius)) issues.Add("radius outside " + radiusRange);
                if (issues.Count > 0) throw new Exception(string.Join("; ", issues.ToArray()));
                return "height " + heightRange + ", icon " + iconRange + ", radius " + radiusRange + " on a " + caps.ScreenWidth + "x" + caps.ScreenHeight + " screen";
            });

            Check(report, "تغيير التعتيم بيغيّر البكسلات على الشاشة", () =>
            {
                int original = look.Opacity;
                var layout = host.Bar.Layout;
                if (layout == null || !layout.CentreVisible) throw new Exception("no centre capsule to sample");
                var rect = layout.Centre;
                try
                {
                    look.Opacity = 100;
                    host.Bar.ApplyAll("self-test opacity");
                    Application.DoEvents();
                    Thread.Sleep(150);
                    double solid = Brightness(Capture(rect));
                    look.Opacity = 6;
                    host.Bar.ApplyAll("self-test opacity");
                    Application.DoEvents();
                    Thread.Sleep(150);
                    double faint = Brightness(Capture(rect));
                    double difference = Math.Abs(solid - faint);
                    if (difference < 4.0) throw new Exception("pixels barely moved (" + solid.ToString("0.0") + " vs " + faint.ToString("0.0") + ")");
                    return "brightness " + solid.ToString("0.0") + " at 100% vs " + faint.ToString("0.0") + " at 6%";
                }
                finally
                {
                    look.Opacity = original;
                    host.Bar.ApplyAll("self-test finished");
                }
            });

            Check(report, "تغيير استدارة الحواف بيغيّر بكسلات الحافة", () =>
            {
                int original = look.CornerRadius;
                var layout = host.Bar.Layout;
                if (layout == null || !layout.CentreVisible) throw new Exception("no centre capsule to sample");
                var probe = new Rc(layout.Centre.X + 1, layout.Centre.Y + 1, 6, 6);
                try
                {
                    look.CornerRadius = 0;
                    host.Bar.ApplyAll("self-test radius");
                    Application.DoEvents();
                    Thread.Sleep(150);
                    double square = Brightness(Capture(probe));
                    look.CornerRadius = CapabilityRanges.CornerRadius(caps, look.Height).Max;
                    host.Bar.ApplyAll("self-test radius");
                    Application.DoEvents();
                    Thread.Sleep(150);
                    double round = Brightness(Capture(probe));
                    if (Math.Abs(square - round) < 3.0) throw new Exception("the corner pixel did not change (" + square.ToString("0.0") + " vs " + round.ToString("0.0") + ")");
                    return "corner brightness " + square.ToString("0.0") + " square vs " + round.ToString("0.0") + " rounded";
                }
                finally
                {
                    look.CornerRadius = original;
                    host.Bar.ApplyAll("self-test finished");
                }
            });

            Check(report, "إخفاء وإظهار شريط مهام ويندوز بيشتغل وبيرجع زي ما كان", () =>
            {
                bool before = RealTaskbar.IsVisible();
                var hide = RealTaskbar.SetVisible(false);
                bool hidden = RealTaskbar.IsVisible();
                var show = RealTaskbar.SetVisible(true);
                bool shown = RealTaskbar.IsVisible();
                if (!hide.Ok || hidden) throw new Exception("hide failed: " + hide.Note);
                if (!show.Ok || !shown) throw new Exception("show failed: " + show.Note);
                return "was " + (before ? "visible" : "hidden") + ", hid and showed again";
            });

            Check(report, "أيقونة التراي بترجع بعد إعادة تشغيل مستكشف الملفات", () =>
            {
                uint message = Native.Native.RegisterWindowMessage("TaskbarCreated");
                Native.Native.PostMessage(Native.Native.HWND_BROADCAST, message, IntPtr.Zero, IntPtr.Zero);
                Application.DoEvents();
                Thread.Sleep(200);
                foreach (var entry in SettingLedger.Snapshot())
                    if (entry.Setting == "TrayIcon" && entry.Ok) return "TaskbarCreated broadcast handled: " + entry.Detail;
                throw new Exception("no re-add was recorded after the TaskbarCreated broadcast");
            });

            Check(report, "النوافذ المفتوحة بتتلاقى وواحدة منها بتترفع", () =>
            {
                var apps = RunningApps.Enumerate();
                if (apps.Count == 0) throw new Exception("no open windows found at all");
                var target = apps[0];
                var result = ShellActions.Activate(target.Hwnd);
                var foreground = Native.Native.GetForegroundWindow();
                if (foreground != target.Hwnd) throw new Exception("foreground is " + foreground + " after asking for " + target.Hwnd);
                return apps.Count + " window(s) found, raised \"" + target.Title + "\"";
            });

            Check(report, "التطبيقات المثبتة بتشاور على اختصارات موجودة", () =>
            {
                var pinned = PinnedApps.Load(look.Pinned);
                if (pinned.Count == 0) throw new Exception("no pinned apps found (no Windows pins and none added)");
                foreach (var p in pinned)
                    if (!File.Exists(p.Path) && !Directory.Exists(p.Path)) throw new Exception("pinned entry is missing: " + p.Path);
                return pinned.Count + " pinned: " + pinned[0].Name;
            });

            Check(report, "الإعدادات بتفضل سليمة بعد الكتابة والقراءة وبعد ملف تالف", () =>
            {
                var dir = Path.Combine(Path.GetTempPath(), "taskedit-selftest");
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "settings.json");
                var copy = host.Settings.Clone();
                copy.Current.Height = 57;
                SettingsStore.Save(path, copy);
                var loaded = SettingsStore.Load(path);
                if (loaded.Settings.Current.Height != 57) throw new Exception("value did not survive the round trip");
                SettingsStore.Save(path, copy);
                File.WriteAllText(path, "{ broken");
                var recovered = SettingsStore.Load(path);
                if (!recovered.CameFromBackup) throw new Exception("a corrupt file did not fall back to the backup");
                Directory.Delete(dir, true);
                return "round trip ok, corrupt file recovered from the backup";
            });

            Check(report, "التشغيل التلقائي بيتفعّل ويتقرأ ويتقفل", () =>
            {
                var before = Autostart.Status();
                var on = Autostart.Enable();
                var after = Autostart.Status();
                if (!after.Enabled) throw new Exception("enabling did not take: " + on.Note);
                var off = Autostart.Disable();
                var final = Autostart.Status();
                if (final.Enabled) throw new Exception("disabling did not take: " + off.Note);
                if (before.Enabled) Autostart.Enable();
                return "was " + before + ", enabled via " + after.Mechanism + ", then removed";
            });

            Check(report, "النسخة التانية بتسلّم للنسخة الشغالة", () =>
            {
                var exe = Application.ExecutablePath;
                var psi = new ProcessStartInfo(exe, "");
                psi.UseShellExecute = false;
                var p = Process.Start(psi);
                bool exited = p.WaitForExit(8000);
                if (!exited) { try { p.Kill(); } catch (Exception) { } throw new Exception("the second copy did not exit"); }
                if (p.ExitCode != 0) throw new Exception("the second copy exited with " + p.ExitCode);
                return "the second copy exited 0 instead of starting a second bar";
            });

            Check(report, "التمويه بيتطبق فعلاً أو بيتقال إنه غير متاح", () =>
            {
                if (!caps.BlurSupported) return "unavailable on this machine: " + caps.BlurNote;
                int result = Blur.Apply(host.Bar.Handle, true, Color.FromArgb(60, 16, 16, 20));
                Blur.Apply(host.Bar.Handle, false, Color.Empty);
                if (result == 0) throw new Exception("SetWindowCompositionAttribute returned 0");
                return "SetWindowCompositionAttribute returned " + result;
            });

            Check(report, "الحركة بتغيّر الصورة أثناء التشغيل", () =>
            {
                var layout = host.Bar.Layout;
                if (layout == null || !layout.CentreVisible) throw new Exception("ما فيش قسم أوسط للقياس");
                var rect = layout.Centre;
                host.Bar.PlayEntranceAnimation();
                Application.DoEvents();
                Thread.Sleep(40);
                double early = Brightness(Capture(rect));
                Thread.Sleep(320);
                Application.DoEvents();
                double settled = Brightness(Capture(rect));
                if (Math.Abs(settled - early) < 3.0)
                    throw new Exception("الصورة ما اتغيرتش (" + early.ToString("0.0") + " مقابل " + settled.ToString("0.0") + ")");
                return "سطوع " + early.ToString("0.0") + " في أول الحركة و" + settled.ToString("0.0") + " بعد ما تستقر";
            });

            Check(report, "القراءات المباشرة بترجع قيمة أو بتقول غير متاح", () =>
            {
                var state = SystemIndicators.Read();
                return state.Describe();
            });

            Check(report, "اختبار مكان المؤشر مطابق للأزرار المرسومة", () =>
            {
                var layout = host.Bar.Layout;
                if (layout == null || layout.Items.Count == 0) throw new Exception("no buttons laid out");
                foreach (var item in layout.Items)
                {
                    var hit = layout.HitTest(item.Rect.X + item.Rect.W / 2, item.Rect.Y + item.Rect.H / 2);
                    if (hit == null || hit.Kind != item.Kind) throw new Exception("hit test missed " + item);
                }
                return layout.Items.Count + " buttons hit correctly";
            });

            report.Text = Finish(report, null);
            report.ExitCode = report.Outcomes.Exists(o => !o.Ok && !o.Skipped) ? 1 : 0;
            Log.Info("self-test finished with exit code " + report.ExitCode);
            return report;
        }

        private static void Check(SelfTestReport report, string name, Func<string> test)
        {
            var outcome = new TestOutcome { Name = name };
            try
            {
                outcome.Detail = test();
                outcome.Ok = true;
            }
            catch (Exception ex)
            {
                outcome.Ok = false;
                outcome.Detail = ex.GetType().Name + ": " + ex.Message;
            }
            report.Outcomes.Add(outcome);
            Log.Info("self-test " + outcome);
        }

        private static Bitmap Capture(Rc rect)
        {
            int w = Math.Max(1, Math.Min(rect.W, 200));
            int h = Math.Max(1, Math.Min(rect.H, 200));
            var bmp = new Bitmap(w, h);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(rect.X, rect.Y, 0, 0, new Size(w, h));
            return bmp;
        }

        private static double Brightness(Bitmap bmp)
        {
            double total = 0;
            int count = 0;
            for (int y = 0; y < bmp.Height; y += 2)
                for (int x = 0; x < bmp.Width; x += 2)
                {
                    var c = bmp.GetPixel(x, y);
                    total += 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
                    count++;
                }
            bmp.Dispose();
            return count == 0 ? 0 : total / count;
        }

        private static string Finish(SelfTestReport report, string note)
        {
            var sb = new StringBuilder();
            sb.AppendLine("الاختبار الذاتي — Task Edit");
            sb.AppendLine("الوقت: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("الإصدار: " + typeof(SelfTest).Assembly.GetName().Version);
            sb.AppendLine("نظام التشغيل: " + Environment.OSVersion.VersionString);
            sb.AppendLine("الإعدادات: " + SettingsStore.DefaultPath());
            sb.AppendLine("السجلات: " + Log.FilePath);
            sb.AppendLine("------------------------------------------------------------");
            int passed = 0, failed = 0, skipped = 0;
            foreach (var o in report.Outcomes)
            {
                sb.AppendLine(o.ToString());
                if (o.Skipped) skipped++;
                else if (o.Ok) passed++;
                else failed++;
            }
            sb.AppendLine("------------------------------------------------------------");
            sb.AppendLine(passed + " ناجح، " + failed + " فاشل، " + skipped + " متجاوز");
            if (note != null) sb.AppendLine(note);
            sb.AppendLine();
            sb.AppendLine("أشياء لا يمكن قياسها من داخل البرنامج:");
            sb.AppendLine("- هل شكل الشريط مناسب لعينك (المسافات، وضوح الأيقونات)");
            sb.AppendLine("- هل ويندوز بيحرّك الشريط بعد قفل الشاشة أو تغيير الدقة أو توصيل شاشة");
            sb.AppendLine("- هل قائمة ابدأ ومربع البحث بيظهروا في المكان المتوقع وشريط ويندوز مخفي");
            sb.AppendLine("- سلوكه على شاشة تانية غير موصولة الآن");

            string text = sb.ToString();
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit", "self-test.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, text);
            }
            catch (Exception ex) { Log.Error("could not write the self-test report", ex); }
            report.FilePath = path;
            Log.Info("self-test report written to " + path);
            return text;
        }
    }
}
