using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacLike
{
    internal static class IconCache
    {
        private static readonly Dictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAP
        {
            public int bmType, bmWidth, bmHeight, bmWidthBytes;
            public ushort bmPlanes, bmBitsPixel;
            public IntPtr bmBits;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth, biHeight;
            public ushort biPlanes, biBitCount;
            public uint biCompression, biSizeImage;
            public int biXPelsPerMeter, biYPelsPerMeter;
            public uint biClrUsed, biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DIBSECTION
        {
            public BITMAP dsBm;
            public BITMAPINFOHEADER dsBmih;
            public uint f0, f1, f2;
            public IntPtr dshSection;
            public uint dsOffset;
        }

        [DllImport("gdi32.dll")]
        private static extern int GetObject(IntPtr h, int size, ref DIBSECTION ds);

        public static ImageSource Get(string path, int size = 128)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string key = path + "|" + size;
            if (Cache.TryGetValue(key, out var img)) return img;

            IntPtr hbm = Native.GetShellBitmap(path, size);
            if (hbm != IntPtr.Zero)
            {
                try { img = FromHBitmap(hbm); }
                catch { img = null; }
                finally { Native.DeleteObject(hbm); }
            }
            Cache[key] = img;
            return img;
        }

        /// <summary>Đọc trực tiếp pixel 32-bit (có alpha) từ DIB section để giữ nền trong suốt.</summary>
        private static BitmapSource FromHBitmap(IntPtr hbm)
        {
            var ds = new DIBSECTION();
            if (GetObject(hbm, Marshal.SizeOf<DIBSECTION>(), ref ds) == 0) return null;
            var bm = ds.dsBm;
            if (bm.bmBits == IntPtr.Zero || bm.bmBitsPixel != 32) return null;

            int w = bm.bmWidth, h = Math.Abs(bm.bmHeight), stride = bm.bmWidthBytes;
            var px = new byte[stride * h];
            Marshal.Copy(bm.bmBits, px, 0, px.Length);

            // DIB "bottom-up" (biHeight > 0) thì lật dọc
            if (ds.dsBmih.biHeight > 0)
            {
                var flipped = new byte[px.Length];
                for (int y = 0; y < h; y++)
                    Buffer.BlockCopy(px, y * stride, flipped, (h - 1 - y) * stride, stride);
                px = flipped;
            }

            // Nếu ảnh không có kênh alpha (toàn 0) thì coi như đục hoàn toàn
            bool hasAlpha = false;
            for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { hasAlpha = true; break; }
            if (!hasAlpha) for (int i = 3; i < px.Length; i += 4) px[i] = 255;

            var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, stride);
            src.Freeze();
            return src;
        }
    }
}
