using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace MacLike
{
    public class DockItem
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public string Args { get; set; }
        /// <summary>File .exe thực (khi Path là shortcut .lnk) để nhận biết app đang chạy.</summary>
        public string Target { get; set; }
    }

    public class Config
    {
        // Dock
        public bool DockEnabled { get; set; } = true;
        public int DockIconSize { get; set; } = 48;
        public bool DockMagnify { get; set; } = true;
        public double DockMagnifyScale { get; set; } = 1.6;
        public bool DockAutoHide { get; set; } = false;
        public bool DockShowRunning { get; set; } = true;
        public bool DockPreview { get; set; } = true;
        public List<DockItem> DockItems { get; set; }

        // Thanh menu
        public bool MenuBarEnabled { get; set; } = true;
        public bool MenuBarReserveSpace { get; set; } = true;
        public bool Use24h { get; set; } = true;

        // Spotlight
        public bool SpotlightEnabled { get; set; } = true;
        public string SpotlightHotkey { get; set; } = "Alt+Space";

        // Nút đỏ-vàng-xanh
        public bool TrafficLights { get; set; } = true;
        public List<string> TrafficLightsExclude { get; set; } = new();

        // Hệ thống
        public bool HideWindowsTaskbar { get; set; } = true;
        public bool DarkMode { get; set; } = false;
        public bool StartWithWindows { get; set; } = true;
        public bool FirstRunDone { get; set; } = false;

        private static readonly string Dir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MacLike");
        private static readonly string FilePath = System.IO.Path.Combine(Dir, "config.json");

        public static Config Current { get; private set; }

        public static event Action Changed;

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    Current = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath));
            }
            catch { }
            Current ??= new Config();
            Current.DockItems ??= DefaultDockItems();
        }

        public static void Save(bool notify = true)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
            if (notify) Changed?.Invoke();
        }

        private static List<DockItem> DefaultDockItems()
        {
            var list = new List<DockItem>();
            void Add(string name, string path, string args = null)
            {
                string p = Environment.ExpandEnvironmentVariables(path);
                if (File.Exists(p) || Directory.Exists(p) || path.StartsWith("shell:") || path.StartsWith("ms-"))
                    list.Add(new DockItem { Name = name, Path = p, Args = args });
            }
            Add("Finder", @"%WINDIR%\explorer.exe");
            Add("Edge", @"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe");
            Add("Chrome", @"%ProgramFiles%\Google\Chrome\Application\chrome.exe");
            Add("Chrome", @"%LocalAppData%\Google\Chrome\Application\chrome.exe");
            Add("Notepad", @"%WINDIR%\System32\notepad.exe");
            Add("Calculator", @"%WINDIR%\System32\calc.exe");
            Add("Terminal", @"%WINDIR%\System32\WindowsPowerShell\v1.0\powershell.exe");
            Add("Control Panel", @"%WINDIR%\System32\control.exe");

            // Bỏ trùng (ví dụ Chrome cài 2 chỗ)
            var seen = new HashSet<string>();
            list.RemoveAll(i => !seen.Add(i.Name));
            return list;
        }
    }
}
