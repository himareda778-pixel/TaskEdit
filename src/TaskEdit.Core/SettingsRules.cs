using System;
using System.Collections.Generic;

namespace TaskEdit.Core
{
    /// <summary>
    /// Turns a stored BarSettings plus the measured Capabilities into the values that will actually be
    /// applied, and reports every value it had to change and why. Nothing in the app applies a setting
    /// without going through here first, so the UI can always say what was applied and what was refused.
    /// </summary>
    public static class SettingsRules
    {
        public sealed class Result
        {
            public BarSettings Applied { get; set; } = new BarSettings();
            public List<Adjustment> Adjustments { get; set; } = new List<Adjustment>();
            public bool BlurForcedOff { get; set; }

            public bool AnyAdjustment => Adjustments.Count > 0;
            public string Summary()
            {
                if (Adjustments.Count == 0) return "كل الإعدادات اتنفذت زي ما هي";
                var parts = new List<string>();
                foreach (var a in Adjustments) parts.Add(a.ToString());
                return string.Join("; ", parts);
            }
        }

        public static Result Apply(BarSettings asked, Capabilities caps)
        {
            var r = new Result();
            var a = asked.Clone();
            r.Applied = a;

            var hRange = CapabilityRanges.Height(caps);
            int h = hRange.Clamp(a.Height);
            if (h != a.Height) r.Adjustments.Add(new Adjustment { Setting = "Height", Requested = a.Height, Applied = h, Reason = hRange.Why });
            a.Height = h;

            var iRange = CapabilityRanges.IconSize(caps, a.Height);
            int icon = iRange.Clamp(a.IconSize);
            if (icon != a.IconSize) r.Adjustments.Add(new Adjustment { Setting = "IconSize", Requested = a.IconSize, Applied = icon, Reason = iRange.Why });
            a.IconSize = icon;

            var gRange = CapabilityRanges.IconGap(caps, a.Height);
            int gap = gRange.Clamp(a.IconGap);
            if (gap != a.IconGap) r.Adjustments.Add(new Adjustment { Setting = "IconGap", Requested = a.IconGap, Applied = gap, Reason = gRange.Why });
            a.IconGap = gap;

            var pRange = CapabilityRanges.Padding(caps, a.Height);
            int padding = pRange.Clamp(a.Padding);
            if (padding != a.Padding) r.Adjustments.Add(new Adjustment { Setting = "Padding", Requested = a.Padding, Applied = padding, Reason = pRange.Why });
            a.Padding = padding;

            var rRange = CapabilityRanges.CornerRadius(caps, a.Height);
            int radius = rRange.Clamp(a.CornerRadius);
            if (radius != a.CornerRadius) r.Adjustments.Add(new Adjustment { Setting = "CornerRadius", Requested = a.CornerRadius, Applied = radius, Reason = rRange.Why });
            a.CornerRadius = radius;

            var eRange = CapabilityRanges.EdgeMargin(caps);
            int edge = eRange.Clamp(a.EdgeMargin);
            if (edge != a.EdgeMargin) r.Adjustments.Add(new Adjustment { Setting = "EdgeMargin", Requested = a.EdgeMargin, Applied = edge, Reason = eRange.Why });
            a.EdgeMargin = edge;

            var wRange = CapabilityRanges.Width(caps, a.EdgeMargin);
            int width = wRange.Clamp(a.Width);
            if (width != a.Width) r.Adjustments.Add(new Adjustment { Setting = "Width", Requested = a.Width, Applied = width, Reason = wRange.Why });
            a.Width = width;

            int opacity = CapabilityRanges.Opacity().Clamp(a.Opacity);
            if (opacity != a.Opacity) r.Adjustments.Add(new Adjustment { Setting = "Opacity", Requested = a.Opacity, Applied = opacity, Reason = "opacity is 0..100" });
            a.Opacity = opacity;

            if (!string.Equals(a.Effect, "Blur", StringComparison.OrdinalIgnoreCase)) a.Effect = "Solid";
            if (string.Equals(a.Effect, "Blur", StringComparison.OrdinalIgnoreCase) && !caps.BlurSupported)
            {
                r.BlurForcedOff = true;
                r.Adjustments.Add(new Adjustment { Setting = "Effect", Requested = 1, Applied = 0, Reason = "blur unavailable: " + caps.BlurNote });
                a.Effect = "Solid";
            }

            if (!string.Equals(a.Align, "Start", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(a.Align, "End", StringComparison.OrdinalIgnoreCase))
                a.Align = "Center";

            if (!string.Equals(a.LayoutMode, "split", StringComparison.OrdinalIgnoreCase)) a.LayoutMode = "dock";
            else a.LayoutMode = "split";
            var clockRange = CapabilityRanges.ClockSize(caps, a.Height);
            int clockSize = clockRange.Clamp(a.ClockSize);
            if (clockSize != a.ClockSize) r.Adjustments.Add(new Adjustment { Setting = "ClockSize", Requested = a.ClockSize, Applied = clockSize, Reason = clockRange.Why });
            a.ClockSize = clockSize;

            if (a.Pinned == null) a.Pinned = new List<string>();
            return r;
        }
    }
}
