using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        // Tên giá trị registry -> các từ khoá trong tên file (thứ tự quan trọng: "handwriting" trước "hand")
        private static readonly (string Reg, string[] Keys)[] CursorMap =
        {
            ("NWPen", new[] { "handwriting", "pen" }),
            ("Hand", new[] { "link", "pointinghand", "hand" }),
            ("AppStarting", new[] { "work", "progress", "appstarting", "halfbusy" }),
            ("Wait", new[] { "busy", "wait" }),
            ("Help", new[] { "help" }),
            ("Crosshair", new[] { "cross", "precision" }),
            ("IBeam", new[] { "text", "beam" }),
            ("No", new[] { "unavailable", "unavailiable", "notallowed", "no" }),
            ("SizeNS", new[] { "vert", "sizens", "ns" }),
            ("SizeWE", new[] { "horz", "horizontal", "sizewe", "ew" }),
            ("SizeNWSE", new[] { "dng1", "dgn1", "diagonal1", "nwse" }),
            ("SizeNESW", new[] { "dng2", "dgn2", "diagonal2", "nesw" }),
            ("SizeAll", new[] { "move", "sizeall" }),
            ("UpArrow", new[] { "alternate", "uparrow", "up" }),
            ("Person", new[] { "person" }),
            ("Pin", new[] { "pin" }),
            ("Arrow", new[] { "pointer", "arrow", "normal", "default" }),
        };

        private static readonly string[] AllCursorRegs =
            { "Arrow", "Help", "AppStarting", "Wait", "Crosshair", "IBeam", "NWPen", "No", "SizeNS", "SizeWE",
              "SizeNWSE", "SizeNESW", "SizeAll", "UpArrow", "Hand", "Person", "Pin" };

        public static string CursorsRoot => Path.Combine(App.AppDir, "Cursors");

        /// <summary>Áp dụng bộ con trỏ macOS đi kèm. style: "macOS" (đen) / "macOS-White"; size: Regular / Large / Extra-Large.</summary>
        public static bool ApplyBundledCursors(string style, string size)
        {
            string root = Path.Combine(CursorsRoot, style);
            if (!Directory.Exists(root)) return false;
            // Tìm thư mục con theo cỡ, nếu không có thì dùng thư mục có nhiều file .cur nhất
            var dirs = Directory.GetDirectories(root, "*", SearchOption.AllDirectories).Append(root)
                .Where(d => Directory.GetFiles(d).Any(f => f.EndsWith(".cur", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ani", StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (dirs.Count == 0) return false;
            // Thư mục có dạng macOS-Regular-Windows / macOS-Large-Windows / macOS-Extra-Large-Windows
            bool Match(string d, string sz)
            {
                string n = Normalize(Path.GetFileName(d)), k = Normalize(sz);
                return n.Contains(k) && (k != "large" || !n.Contains("extralarge"));
            }
            string pick = dirs.FirstOrDefault(d => Match(d, size))
                          ?? dirs.FirstOrDefault(d => Match(d, "Regular"))
                          ?? dirs.OrderByDescending(d => Directory.GetFiles(d).Length).First();
            return ApplyCursorFolder(pick, "MacLike " + style);
        }

        private static string Normalize(string s) => new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

        /// <summary>Đặt bộ con trỏ từ một thư mục chứa file .cur/.ani (nhận diện theo tên file).</summary>
        public static bool ApplyCursorFolder(string folder, string schemeName = "MacLike")
        {
            if (!Directory.Exists(folder)) return false;
            var files = Directory.GetFiles(folder)
                .Where(f => f.EndsWith(".cur", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ani", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (files.Count == 0) return false;

            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var chosen = new Dictionary<string, string>();
            foreach (var (reg, keys) in CursorMap)
            {
                foreach (var key in keys)
                {
                    string hit = files.FirstOrDefault(f =>
                    {
                        if (used.Contains(f)) return false;
                        string n = Normalize(Path.GetFileNameWithoutExtension(f));
                        return key.Length >= 4 ? n.Contains(key) : n == key;
                    });
                    if (hit != null) { chosen[reg] = hit; used.Add(hit); break; }
                }
            }
            if (!chosen.ContainsKey("Arrow")) return false;

            using (var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Cursors"))
            {
                foreach (var reg in AllCursorRegs)
                    k.SetValue(reg, chosen.TryGetValue(reg, out var f) ? f : "", RegistryValueKind.ExpandString);
                k.SetValue("", schemeName);
                k.SetValue("Scheme Source", 1, RegistryValueKind.DWord);
            }
            using (var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Cursors\Schemes"))
                k.SetValue(schemeName, string.Join(",", AllCursorRegs.Select(r => chosen.TryGetValue(r, out var f) ? f : "")), RegistryValueKind.ExpandString);

            Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, IntPtr.Zero, Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE);
            return true;
        }

        /// <summary>Con trỏ hiện tại có phải của MacLike không (để trả lại khi gỡ cài đặt).</summary>
        public static bool UsingMacLikeCursors()
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors");
            return (k?.GetValue("Arrow", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "")
                .StartsWith(CursorsRoot, StringComparison.OrdinalIgnoreCase);
        }

        public static void ResetCursors()
        {
            using var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Cursors");
            foreach (var n in AllCursorRegs) k.SetValue(n, "", RegistryValueKind.ExpandString);
            k.SetValue("", "Windows Default");
            k.SetValue("Scheme Source", 2, RegistryValueKind.DWord);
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
        public static void ApplyMacPreset(string wallpaper, bool dark = false)
        {
            ApplyBundledCursors("macOS", "Regular");
            SetTransparency(true);
            SetAccentColor(0x00, 0x7A, 0xFF, false);
            SetSmoothFonts();
            SetWindowAnimations(true);
            if (wallpaper != null) SetWallpaper(wallpaper);
        }
    }
}
