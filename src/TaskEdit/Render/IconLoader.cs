using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using TaskEdit.Native;

namespace TaskEdit.Render
{
    /// <summary>
    /// Loads the icon a window or a shortcut actually has, at the size the bar draws, and caches it.
    /// When a window exposes no icon at all the bar draws a lettered tile rather than an empty hole.
    /// </summary>
    internal sealed class IconLoader : IDisposable
    {
        private readonly Dictionary<string, Bitmap> _cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private readonly object _gate = new object();

        public Bitmap ForWindow(IntPtr hwnd, string path, int size)
        {
            string key = "w" + hwnd.ToInt64() + ":" + size;
            var cached = Get(key);
            if (cached != null) return cached;

            Bitmap result = null;
            try
            {
                IntPtr hIcon = Native.Native.SendMessage(hwnd, Native.Native.WM_GETICON, new IntPtr(Native.Native.ICON_BIG), IntPtr.Zero);
                if (hIcon == IntPtr.Zero) hIcon = Native.Native.SendMessage(hwnd, Native.Native.WM_GETICON, new IntPtr(Native.Native.ICON_SMALL2), IntPtr.Zero);
                if (hIcon == IntPtr.Zero) hIcon = Native.Native.SendMessage(hwnd, Native.Native.WM_GETICON, new IntPtr(Native.Native.ICON_SMALL), IntPtr.Zero);
                if (hIcon == IntPtr.Zero) hIcon = Native.Native.GetClassLongPtr(hwnd, Native.Native.GCLP_HICON);
                if (hIcon == IntPtr.Zero) hIcon = Native.Native.GetClassLongPtr(hwnd, Native.Native.GCLP_HICONSM);
                if (hIcon != IntPtr.Zero) result = FromHIcon(hIcon, size, false);
            }
            catch (Exception) { }

            if (result == null && !string.IsNullOrEmpty(path)) result = ForPath(path, size);
            if (result == null) result = LetterTile(path != null ? Path.GetFileNameWithoutExtension(path) : "?", size);
            Put(key, result);
            return result;
        }

        public Bitmap ForPath(string path, int size)
        {
            string key = "p" + path + ":" + size;
            var cached = Get(key);
            if (cached != null) return cached;

            Bitmap result = null;
            try
            {
                if (!string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path)))
                {
                    using (var icon = Icon.ExtractAssociatedIcon(path))
                    {
                        if (icon != null) result = Resize(icon.ToBitmap(), size);
                    }
                }
            }
            catch (Exception) { }

            if (result == null)
            {
                try
                {
                    var info = new Native.Native.SHFILEINFO();
                    IntPtr ok = Native.Native.SHGetFileInfo(path, 0, ref info, System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.Native.SHFILEINFO)),
                        Native.Native.SHGFI_ICON | Native.Native.SHGFI_LARGEICON);
                    if (ok != IntPtr.Zero && info.hIcon != IntPtr.Zero) result = FromHIcon(info.hIcon, size, true);
                }
                catch (Exception) { }
            }

            if (result == null) result = LetterTile(Path.GetFileNameWithoutExtension(path ?? "?"), size);
            Put(key, result);
            return result;
        }

        private static Bitmap FromHIcon(IntPtr hIcon, int size, bool ownsIcon)
        {
            try
            {
                using (var icon = Icon.FromHandle(hIcon))
                {
                    var bmp = icon.ToBitmap();
                    return Resize(bmp, size);
                }
            }
            finally
            {
                if (ownsIcon) Native.Native.DestroyIcon(hIcon);
            }
        }

        public static Bitmap Resize(Bitmap source, int size)
        {
            var target = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(target))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.Clear(Color.Transparent);
                g.DrawImage(source, new Rectangle(0, 0, size, size));
            }
            return target;
        }

        public static Bitmap LetterTile(string label, int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                var rect = new Rectangle(1, 1, size - 2, size - 2);
                using (var path = Round(rect, Math.Max(3, size / 5)))
                using (var brush = new SolidBrush(Color.FromArgb(210, 70, 76, 96)))
                    g.FillPath(brush, path);
                string letter = string.IsNullOrEmpty(label) ? "?" : label.Substring(0, 1).ToUpperInvariant();
                using (var font = new Font("Segoe UI", size * 0.45f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var brush = new SolidBrush(Color.White))
                using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(letter, font, brush, new RectangleF(0, 0, size, size), format);
            }
            return bmp;
        }

        public static GraphicsPath Round(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            int d = radius * 2;
            d = Math.Min(d, Math.Min(rect.Width, rect.Height));
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private Bitmap Get(string key)
        {
            lock (_gate)
            {
                Bitmap b;
                return _cache.TryGetValue(key, out b) ? b : null;
            }
        }

        private void Put(string key, Bitmap bitmap)
        {
            lock (_gate) _cache[key] = bitmap;
        }

        public void Clear()
        {
            lock (_gate)
            {
                foreach (var b in _cache.Values) b.Dispose();
                _cache.Clear();
            }
        }

        public void Dispose() { Clear(); }
    }
}
