using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace MacLike
{
    /// <summary>Các tinh chỉnh hệ thống (chỉ HKCU, không cần quyền admin, đều hoàn tác được).</summary>
    internal static class SystemTweaks
    {
        private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string DwmKey = @"Software\Microsoft\Windows\DWM";
        private const string DesktopKey = @"Control Panel\Desktop";

        public static void SetDarkMode(bool dark)
        {
            using var k = Registry.CurrentUser.CreateSubKey(Personalize);
            k.SetValue("AppsUseLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
            k.SetValue("SystemUsesLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
            Native.BroadcastSettingChange("ImmersiveColorSet");
        }

        public static bool IsDarkMode()
        {
            using var k = Registry.CurrentUser.OpenSubKey(Personalize);
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }

        public static void SetTransparency(bool on)
        {
            using var k = Registry.CurrentUser.CreateSubKey(Personalize);
            k.SetValue("EnableTransparency", on ? 1 : 0, RegistryValueKind.DWord);
            Native.BroadcastSettingChange("ImmersiveColorSet");
        }

        /// <summary>Màu nhấn kiểu macOS (xanh dương #007AFF) cho thanh tiêu đề.</summary>
        public static void SetAccentColor(byte r, byte g, byte b, bool colorTitleBars)
        {
            uint abgr = 0xFF000000u | ((uint)b << 16) | ((uint)g << 8) | r;
            using (var k = Registry.CurrentUser.CreateSubKey(DwmKey))
            {
                k.SetValue("AccentColor", unchecked((int)abgr), RegistryValueKind.DWord);
                k.SetValue("ColorizationColor", unchecked((int)(0xC4000000u | ((uint)r << 16) | ((uint)g << 8) | b)), RegistryValueKind.DWord);
                k.SetValue("ColorPrevalence", colorTitleBars ? 1 : 0, RegistryValueKind.DWord);
            }
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                k.SetValue("AccentColorMenu", unchecked((int)abgr), RegistryValueKind.DWord);
            Native.BroadcastSettingChange("ImmersiveColorSet");
        }

        public static void SetWallpaper(string file)
        {
            if (!File.Exists(file)) return;
            using (var k = Registry.CurrentUser.CreateSubKey(DesktopKey))
            {
                k.SetValue("WallpaperStyle", "10"); // Fill
                k.SetValue("TileWallpaper", "0");
            }
            Native.SystemParametersInfo(Native.SPI_SETDESKWALLPAPER, 0, file, Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE);
        }

        /// <summary>Font smoothing ClearType + làm mượt kiểu mac (gamma thấp hơn).</summary>
        public static void SetSmoothFonts()
        {
            using var k = Registry.CurrentUser.CreateSubKey(DesktopKey);
            k.SetValue("FontSmoothing", "2");
            k.SetValue("FontSmoothingType", 2, RegistryValueKind.DWord);
            k.SetValue("FontSmoothingGamma", 1000, RegistryValueKind.DWord);
            Native.BroadcastSettingChange("WindowMetrics");
        }

        public static void SetStartWithWindows(bool on)
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) k.SetValue("MacLike", "\"" + Environment.ProcessPath + "\"");
            else k.DeleteValue("MacLike", false);
        }

        /// <summary>Hoạt ảnh thu nhỏ/phóng to cửa sổ (giống hiệu ứng genie nhẹ).</summary>
        public static void SetWindowAnimations(bool on)
        {
            using var k = Registry.CurrentUser.CreateSubKey(DesktopKey + @"\WindowMetrics");
            k.SetValue("MinAnimate", on ? "1" : "0");
        }

        /// <summary>Đặt bộ con trỏ chuột (nếu có thư mục cursor kiểu mac do người dùng cung cấp).</summary>
        public static bool ApplyCursorFolder(string folder)
        {
            if (!Directory.Exists(folder)) return false;
            string[,] map =
            {
                { "Arrow", "arrow" }, { "Help", "help" }, { "AppStarting", "working" }, { "Wait", "busy" },
                { "Crosshair", "cross" }, { "IBeam", "text" }, { "No", "unavailable" }, { "SizeNS", "vert" },
                { "SizeWE", "horz" }, { "SizeNWSE", "dgn1" }, { "SizeNESW", "dgn2" }, { "SizeAll", "move" },
                { "Hand", "link" }, { "UpArrow", "alternate" }
            };
            using var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Cursors");
            for (int i = 0; i < map.GetLength(0); i++)
            {
                foreach (var ext in new[] { ".cur", ".ani" })
                {
                    string f = Path.Combine(folder, map[i, 1] + ext);
                    if (File.Exists(f)) { k.SetValue(map[i, 0], f); break; }
                }
            }
            Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, IntPtr.Zero, Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE);
            return true;
        }

        public static void ResetCursors()
        {
            using var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Cursors");
            foreach (var n in new[] { "Arrow", "Help", "AppStarting", "Wait", "Crosshair", "IBeam", "No", "SizeNS",
                         "SizeWE", "SizeNWSE", "SizeNESW", "SizeAll", "Hand", "UpArrow" })
                k.SetValue(n, "");
            Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, IntPtr.Zero, Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE);
        }

        public static void ApplyTaskbar(bool hide)
        {
            Native.SetTaskbarAutoHide(hide);
            Native.SetTaskbarVisible(!hide);
        }

        public static void RestartExplorer()
        {
            foreach (var p in Process.GetProcessesByName("explorer"))
                try { p.Kill(); } catch { }
            // Windows tự khởi động lại explorer; phòng khi không:
            System.Threading.Thread.Sleep(1500);
            if (Process.GetProcessesByName("explorer").Length == 0) Process.Start("explorer.exe");
        }

        /// <summary>Áp dụng "gói macOS" trọn bộ.</summary>
        public static void ApplyMacPreset(string wallpaper)
        {
            SetTransparency(true);
            SetAccentColor(0x00, 0x7A, 0xFF, false);
            SetSmoothFonts();
            SetWindowAnimations(true);
            if (wallpaper != null) SetWallpaper(wallpaper);
        }
    }
}
