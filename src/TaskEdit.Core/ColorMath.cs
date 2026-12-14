using System;
using System.Globalization;

namespace TaskEdit.Core
{
    /// <summary>Colour parsing and the one place that decides how transparent a colour becomes.</summary>
    public static class ColorMath
    {
        public sealed class Rgba
        {
            public int A { get; set; }
            public int R { get; set; }
            public int G { get; set; }
            public int B { get; set; }
            public override string ToString() => "#" + A.ToString("X2") + R.ToString("X2") + G.ToString("X2") + B.ToString("X2");
        }

        /// <summary>Accepts #RGB, #RRGGBB and #AARRGGBB, with or without the hash. Falls back to the given default.</summary>
        public static Rgba Parse(string? text, Rgba fallback)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            var s = text!.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 3)
                s = "" + s[0] + s[0] + s[1] + s[1] + s[2] + s[2];
            int a = 255, r, g, b;
            try
            {
                if (s.Length == 6)
                {
                    r = int.Parse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    g = int.Parse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    b = int.Parse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                }
                else if (s.Length == 8)
                {
                    a = int.Parse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    r = int.Parse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    g = int.Parse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    b = int.Parse(s.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                }
                else return fallback;
            }
            catch (FormatException) { return fallback; }
            catch (OverflowException) { return fallback; }
            return new Rgba { A = a, R = r, G = g, B = b };
        }

        public static Rgba DefaultBarColor() => new Rgba { A = 255, R = 0x15, G = 0x17, B = 0x1E };

        /// <summary>Applies the 0..100 opacity to a colour, keeping its RGB.</summary>
        public static Rgba WithOpacity(Rgba c, int opacityPercent)
        {
            int o = Num.Clamp(opacityPercent, 0, 100);
            return new Rgba { A = Num.Round(c.A * (o / 100.0)), R = c.R, G = c.G, B = c.B };
        }

        public static double Luminance(Rgba c)
            => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

        /// <summary>Glyph colour that stays readable on the bar colour instead of a fixed white.</summary>
        public static Rgba GlyphColor(Rgba background)
            => Luminance(background) > 0.55
                ? new Rgba { A = 235, R = 0x11, G = 0x11, B = 0x14 }
                : new Rgba { A = 235, R = 0xF2, G = 0xF2, B = 0xF5 };

        public static Rgba Blend(Rgba over, Rgba under)
        {
            double a = over.A / 255.0;
            return new Rgba
            {
                A = 255,
                R = Num.Clamp(Num.Round(over.R * a + under.R * (1 - a)), 0, 255),
                G = Num.Clamp(Num.Round(over.G * a + under.G * (1 - a)), 0, 255),
                B = Num.Clamp(Num.Round(over.B * a + under.B * (1 - a)), 0, 255)
            };
        }
    }
}
