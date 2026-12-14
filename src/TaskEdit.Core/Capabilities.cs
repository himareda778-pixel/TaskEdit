using System;

namespace TaskEdit.Core
{
    /// <summary>
    /// What the machine can actually do, measured at runtime. Every slider range and every
    /// "is this setting possible" answer comes from here, never from a constant in the UI.
    /// </summary>
    public sealed class Capabilities
    {
        public int ScreenWidth { get; set; } = 1280;
        public int ScreenHeight { get; set; } = 1024;
        public int Dpi { get; set; } = 96;
        public int MonitorCount { get; set; } = 1;

        /// <summary>Height of the real Windows taskbar on this monitor, measured. 0 when it could not be read.</summary>
        public int TaskbarHeight { get; set; }

        /// <summary>True when the blur probe actually made the composition call succeed on a test window.</summary>
        public bool BlurSupported { get; set; }
        public string BlurNote { get; set; } = "not probed";
        public bool CompositionEnabled { get; set; } = true;
        public string OsVersion { get; set; } = "";
        public string PrimaryMonitorName { get; set; } = "";

        public double ScaleFactor => Dpi / 96.0;

        public Capabilities Clone() => (Capabilities)MemberwiseClone();

        public override string ToString()
            => ScreenWidth + "x" + ScreenHeight + " @" + Dpi + "dpi, taskbar=" + TaskbarHeight + "px, blur=" + (BlurSupported ? "yes" : "no");
    }

    /// <summary>
    /// The real range of every numeric setting, derived from Capabilities. The settings window takes
    /// its slider bounds from these and shows Why next to each one, so a slider can never offer a value
    /// the machine will not take (defect 2).
    /// </summary>
    public static class CapabilityRanges
    {
        public const int MinBarHeight = 32;

        public static Range Height(Capabilities c)
        {
            int byScreen = Num.Round(c.ScreenHeight / 6.0);
            int byDpi = Num.Scale(120, c.Dpi);
            int max = Math.Min(byScreen, byDpi);
            if (max < MinBarHeight) max = MinBarHeight;
            return new Range(MinBarHeight, max, "أطول شريط ممكن مع ترك مساحة قابلة للاستخدام من الشاشة (" + c.ScreenHeight + " بكسل)");
        }

        public static Range IconSize(Capabilities c, int barHeight)
        {
            int max = Math.Max(16, barHeight - Num.Scale(10, c.Dpi));
            return new Range(12, max, "الأيقونة مع حشوها لازم تدخل في شريط ارتفاعه " + barHeight + " بكسل");
        }

        public static Range IconGap(Capabilities c, int barHeight)
        {
            int max = Math.Max(4, barHeight / 2);
            return new Range(0, max, "المسافة الأوسع من نصف الشريط تُخرج الأيقونات منه");
        }

        public static Range CornerRadius(Capabilities c, int barHeight)
        {
            int max = Math.Max(0, barHeight / 2);
            return new Range(0, max, "استدارة أكبر من نصف الارتفاع ما تعتبرش حافة");
        }

        public static Range Padding(Capabilities c, int barHeight)
        {
            int max = Math.Max(4, barHeight / 2);
            return new Range(0, max, "الحشو لازم يسيب مكان لأيقونة واحدة على الأقل");
        }

        public static Range EdgeMargin(Capabilities c)
        {
            int max = Math.Max(0, Math.Min(c.ScreenWidth / 4, c.ScreenHeight / 4));
            return new Range(0, max, "المسافة محدودة بربع الشاشة حتى يحتفظ الشريط بمكانه");
        }

        public static Range Width(Capabilities c, int edgeMargin)
        {
            int max = Math.Max(240, c.ScreenWidth - 2 * edgeMargin);
            return new Range(0, max, "0 = على قد المحتوى، و" + max + " بكسل هو أوسع شريط تستوعبه الشاشة");
        }

        public static Range ClockSize(Capabilities c, int barHeight)
        {
            int max = Math.Max(9, barHeight - Num.Scale(12, c.Dpi));
            return new Range(9, max, "نص الساعة لازم يدخل جوه شريط ارتفاعه " + barHeight + " بكسل");
        }

        public static Range Opacity() => new Range(0, 100, "0 = شفاف تمامًا، 100 = معتم تمامًا");
    }
}
