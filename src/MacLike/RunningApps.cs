using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace MacLike
{
    internal class AppWindow
    {
        public IntPtr Handle;
        public string Title;
        public string ExePath;
    }

    internal static class RunningApps
    {
        private static readonly int OwnPid = Environment.ProcessId;

        /// <summary>Tất cả cửa sổ top-level giống Alt+Tab.</summary>
        public static List<AppWindow> GetWindows()
        {
            var result = new List<AppWindow>();
            Native.EnumWindows((h, l) =>
            {
                if (!Native.IsAltTabWindow(h)) return true;
                Native.GetWindowThreadProcessId(h, out uint pid);
                if (pid == OwnPid) return true;
                string exe = Native.GetProcessPath(pid);
                if (exe == null) return true;
                // ApplicationFrameHost (UWP) - giữ lại, dùng tiêu đề làm tên
                result.Add(new AppWindow { Handle = h, Title = Native.GetTitle(h), ExePath = exe });
                return true;
            }, IntPtr.Zero);
            return result;
        }

        public static void Activate(IntPtr hwnd)
        {
            if (Native.IsIconic(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);
            Native.SetForegroundWindow(hwnd);
        }

        public static string FriendlyName(string exePath)
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrWhiteSpace(info.FileDescription)) return info.FileDescription.Trim();
                if (!string.IsNullOrWhiteSpace(info.ProductName)) return info.ProductName.Trim();
            }
            catch { }
            return Path.GetFileNameWithoutExtension(exePath);
        }

        public static void Launch(string path, string args = null)
        {
            try
            {
                Process.Start(new ProcessStartInfo(path, args ?? string.Empty) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("Không mở được: " + path + "\n" + ex.Message, "MacLike");
            }
        }
    }
}
