using System;
using System.Collections.Generic;

namespace TaskEdit.Core
{
    /// <summary>net472 and netstandard2.0 have no Math.Clamp, so every clamp in the app goes through here.</summary>
    public static class Num
    {
        public static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);
        public static double Clamp(double v, double min, double max) => v < min ? min : (v > max ? max : v);
        public static int Round(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);
        public static int Scale(int px, int dpi) => Round(px * (dpi / 96.0));
        public static int Unscale(int px, int dpi) => dpi <= 0 ? px : Round(px * (96.0 / dpi));
    }

    /// <summary>One record of a setting whose requested value was not the value that could be applied.</summary>
    public sealed class Adjustment
    {
        public string Setting { get; set; } = "";
        public int Requested { get; set; }
        public int Applied { get; set; }
        public string Reason { get; set; } = "";

        public override string ToString() => Setting + ": " + Requested + " -> " + Applied + " (" + Reason + ")";
    }

    /// <summary>A slider's real range, derived from a measured capability rather than a constant.</summary>
    public sealed class Range
    {
        public int Min { get; }
        public int Max { get; }
        public string Why { get; }

        public Range(int min, int max, string why)
        {
            Min = min;
            Max = max < min ? min : max;
            Why = why;
        }

        public bool Contains(int v) => v >= Min && v <= Max;
        public int Clamp(int v) => Num.Clamp(v, Min, Max);
        public override string ToString() => Min + ".." + Max;
    }

    public static class Strings
    {
        public static List<string> SplitList(string? s, char sep)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(s)) return list;
            foreach (var part in s!.Split(new[] { sep }, StringSplitOptions.RemoveEmptyEntries))
            {
                var t = part.Trim();
                if (t.Length > 0 && !list.Contains(t)) list.Add(t);
            }
            return list;
        }
    }
}
