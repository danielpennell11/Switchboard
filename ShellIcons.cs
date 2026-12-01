using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Switchboard
{
    /// <summary>High-resolution icons for apps, files and folders, straight from Explorer.</summary>
    internal static class ShellIcons
    {
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static bool IsUrl(string target) =>
            target != null && (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                               target.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

        public static ImageSource Get(string target, int px = 128)
        {
            if (string.IsNullOrWhiteSpace(target) || IsUrl(target)) return null;
            if (cache.TryGetValue(target, out var cached)) return cached;

            ImageSource img = null;
            try
            {
                string path = Environment.ExpandEnvironmentVariables(target);
                Native.SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(Native.IShellItemImageFactory).GUID, out var factory);
                try
                {
                    // SIIGBF_ICONONLY: the app/folder icon rather than a content thumbnail
                    if (factory.GetImage(new Native.SIZE { cx = px, cy = px }, 0x4, out IntPtr hbm) == 0 && hbm != IntPtr.Zero)
                    {
                        try { img = FromHBitmap(hbm); }
                        finally { Native.DeleteObject(hbm); }
                    }
                }
                finally { Marshal.ReleaseComObject(factory); }
            }
            catch { }

            cache[target] = img;
            return img;
        }

        public static void Forget(string target)
        {
            if (target != null) cache.Remove(target);
        }

        static BitmapSource FromHBitmap(IntPtr hbm)
        {
            Native.GetObject(hbm, Marshal.SizeOf<Native.BITMAP>(), out var bm);
            int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
            if (w <= 0 || h <= 0) return null;

            var header = new Native.BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf<Native.BITMAPINFOHEADER>(),
                biWidth = w,
                biHeight = -h, // top-down
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0,
            };
            var buf = new byte[w * h * 4];
            IntPtr dc = Native.GetDC(IntPtr.Zero);
            try { Native.GetDIBits(dc, hbm, 0, (uint)h, buf, ref header, 0); }
            finally { Native.ReleaseDC(IntPtr.Zero, dc); }

            bool hasAlpha = false;
            for (int i = 3; i < buf.Length; i += 4) if (buf[i] != 0) { hasAlpha = true; break; }

            var bs = BitmapSource.Create(w, h, 96, 96, hasAlpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, buf, w * 4);
            bs.Freeze();
            return bs;
        }

        /// <summary>A friendly name: "DaVinci Resolve" rather than "Resolve".</summary>
        public static string NameFor(string target)
        {
            try
            {
                if (IsUrl(target)) return new Uri(target).Host.Replace("www.", "");
                string path = Environment.ExpandEnvironmentVariables(target).TrimEnd('\\', '/');
                if (Directory.Exists(path))
                {
                    string n = Path.GetFileName(path);
                    return string.IsNullOrEmpty(n) ? path : n;
                }
                if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                {
                    var vi = FileVersionInfo.GetVersionInfo(path);
                    var d = (vi.FileDescription ?? "").Trim();
                    if (d.Length > 1 && d.Length <= 28) return d;
                }
                return Path.GetFileNameWithoutExtension(path);
            }
            catch
            {
                return target;
            }
        }
    }
}
