using System;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace MacLike
{
    public partial class MenuBarWindow : Window
    {
        public const double BarHeight = 25;

        private readonly DispatcherTimer _fast = new() { Interval = TimeSpan.FromMilliseconds(400) };
        private readonly DispatcherTimer _slow = new() { Interval = TimeSpan.FromSeconds(5) };
        private AppBarHelper _appBar;
        private IntPtr _hwnd;
        private IntPtr _lastApp;          // cửa sổ ứng dụng đang dùng gần nhất (không phải MacLike)
        private string _lastExe;
        private readonly int _ownPid = Environment.ProcessId;

        public MenuBarWindow()
        {
            InitializeComponent();
            SourceInitialized += (s, e) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                Native.MakeToolWindow(_hwnd, noActivate: true);
                Native.EnableBlur(_hwnd, 0, acrylic: false);
            };
            Loaded += (s, e) =>
            {
                PositionBar();
                _appBar = new AppBarHelper(this, top: true);
                _appBar.FullscreenChanged += fs => Visibility = fs ? Visibility.Hidden : Visibility.Visible;
                if (Config.Current.MenuBarReserveSpace) _appBar.Register(BarHeight);
                UpdateClock();
                UpdateStatus();
            };
            Closed += (s, e) => { _appBar?.Unregister(); _fast.Stop(); _slow.Stop(); };

            _fast.Tick += (s, e) => { UpdateActiveApp(); UpdateClock(); };
            _slow.Tick += (s, e) => UpdateStatus();
            _fast.Start();
            _slow.Start();
            ApplySettings();
        }

        public void ApplySettings()
        {
            bool dark = Config.Current.DarkMode;
            Bar.Background = new SolidColorBrush(dark ? Color.FromArgb(0x99, 0x1E, 0x1E, 0x20) : Color.FromArgb(0x8C, 0xF6, 0xF6, 0xF6));
            Foreground = dark ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
            Resources["BarHover"] = new SolidColorBrush(dark ? Color.FromArgb(0x33, 255, 255, 255) : Color.FromArgb(0x22, 0, 0, 0));
            Resources["BarPress"] = new SolidColorBrush(dark ? Color.FromArgb(0x55, 255, 255, 255) : Color.FromArgb(0x38, 0, 0, 0));

            if (_appBar != null)
            {
                if (Config.Current.MenuBarReserveSpace) _appBar.Register(BarHeight);
                else _appBar.Unregister();
            }
        }

        public void ReRegisterAppBar()
        {
            if (Config.Current.MenuBarReserveSpace) _appBar?.ReRegister();
            PositionBar();
        }

        private void PositionBar()
        {
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = BarHeight;
        }

        // ================== Cập nhật trạng thái ==================

        private void UpdateActiveApp()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return;
            Native.GetWindowThreadProcessId(fg, out uint pid);
            if (pid == _ownPid) return; // menu của chính mình đang mở

            string exe = Native.GetProcessPath(pid);
            if (exe == null) return;
            _lastApp = fg;
            if (exe == _lastExe) return;
            _lastExe = exe;

            string file = System.IO.Path.GetFileName(exe).ToLowerInvariant();
            string name = file switch
            {
                "explorer.exe" => "Finder",
                "applicationframehost.exe" => Native.GetTitle(fg),
                _ => RunningApps.FriendlyName(exe)
            };
            if (string.IsNullOrWhiteSpace(name)) name = "Finder";
            if (name.Length > 40) name = name.Substring(0, 40) + "…";
            AppNameText.Text = name;
        }

        private static readonly string[] Days = { "CN", "T2", "T3", "T4", "T5", "T6", "T7" };

        private void UpdateClock()
        {
            var now = DateTime.Now;
            string time = Config.Current.Use24h ? now.ToString("HH:mm") : now.ToString("h:mm tt", CultureInfo.InvariantCulture);
            ClockText.Text = $"{Days[(int)now.DayOfWeek]} {now.Day} thg {now.Month}   {time}";
        }

        private void UpdateStatus()
        {
            // Pin
            var ps = WinForms.SystemInformation.PowerStatus;
            if (ps.BatteryChargeStatus.HasFlag(WinForms.BatteryChargeStatus.NoSystemBattery) || ps.BatteryLifePercent > 1.0f)
            {
                BatteryButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                BatteryButton.Visibility = Visibility.Visible;
                int pct = (int)Math.Round(ps.BatteryLifePercent * 100);
                bool charging = ps.PowerLineStatus == WinForms.PowerLineStatus.Online;
                BatteryText.Text = pct + "%";
                BatteryFill.Width = Math.Max(1.5, 20.0 * pct / 100);
                BatteryFill.Background = !charging && pct <= 20
                    ? new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30))
                    : charging ? new SolidColorBrush(Color.FromRgb(0x34, 0xC7, 0x59)) : Foreground;
                BatteryBolt.Visibility = charging ? Visibility.Visible : Visibility.Collapsed;
                BatteryButton.ToolTip = charging ? $"Đang sạc · {pct}%" : $"Pin còn {pct}%";
            }

            // Mạng
            Task.Run(() =>
            {
                var vis = Visibility.Visible; double opacity = 0.35; string tip = "Không có kết nối";
                try
                {
                    var up = NetworkInterface.GetAllNetworkInterfaces()
                        .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                                    n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                                    n.NetworkInterfaceType != NetworkInterfaceType.Tunnel &&
                                    !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    var wifi = up.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
                    if (wifi != null) { opacity = 1; tip = "Wi‑Fi: " + wifi.Name; }
                    else if (up.Count > 0) { vis = Visibility.Collapsed; } // cắm dây mạng: macOS không hiện icon
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(() => { WifiButton.Visibility = vis; WifiIcon.Opacity = opacity; WifiButton.ToolTip = tip; }));
            });
        }

        // ================== Menu ==================

        private ContextMenu NewMenu(FrameworkElement target)
        {
            return new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom, VerticalOffset = 2 };
        }

        private static MenuItem Item(ContextMenu m, string header, Action a, string gesture = null, bool enabled = true)
        {
            var mi = new MenuItem { Header = header, InputGestureText = gesture ?? "", IsEnabled = enabled };
            mi.Click += (s, e) => a();
            m.Items.Add(mi);
            return mi;
        }

        private static void Sep(ContextMenu m) => m.Items.Add(new Separator());

        private static void Open(string uri) => RunningApps.Launch(uri);

        private static bool Confirm(string text)
        {
            return MessageBox.Show(text, "MacLike", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        }

        /// <summary>Đưa ứng dụng trước đó lên rồi gửi tổ hợp phím (vd Ctrl+C).</summary>
        private void SendToApp(params byte[] keys)
        {
            IntPtr target = _lastApp;
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                if (target != IntPtr.Zero) Native.SetForegroundWindow(target);
                await Task.Delay(80);
                foreach (var k in keys) Native.keybd_event(k, 0, 0, UIntPtr.Zero);
                foreach (var k in keys.Reverse()) Native.keybd_event(k, 0, 2, UIntPtr.Zero);
            }), DispatcherPriority.Background);
        }

        private const byte VK_CONTROL = 0x11, VK_SHIFT = 0x10, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_TAB = 0x09,
            VK_F4 = 0x73, VK_LEFT = 0x25, VK_RIGHT = 0x27, VK_UP = 0x26, VK_ESC = 0x1B;

        private void Logo_Click(object sender, RoutedEventArgs e)
        {
            var m = NewMenu(LogoButton);
            Item(m, "Giới thiệu về máy này", () => Open("ms-settings:about"));
            Sep(m);
            Item(m, "Cài đặt hệ thống…", () => Open("ms-settings:"));
            Item(m, "Tuỳ chỉnh MacLike…", () => App.Instance.ShowSettings());
            Item(m, "Microsoft Store…", () => Open("ms-windows-store:"));
            Sep(m);
            Item(m, "Mục gần đây", () => RunningApps.Launch("explorer.exe", "shell:Recent"));
            Sep(m);
            Item(m, "Buộc thoát…", () => RunningApps.Launch("taskmgr.exe"), "Ctrl+Shift+Esc");
            Sep(m);
            Item(m, "Ngủ", () => Native.SetSuspendState(false, false, false));
            Item(m, "Khởi động lại…", () => { if (Confirm("Khởi động lại máy tính ngay bây giờ?")) RunningApps.Launch("shutdown.exe", "/r /t 0"); });
            Item(m, "Tắt máy…", () => { if (Confirm("Tắt máy tính ngay bây giờ?")) RunningApps.Launch("shutdown.exe", "/s /t 0"); });
            Sep(m);
            Item(m, "Khoá màn hình", () => Native.LockWorkStation(), "Win+L");
            Item(m, "Đăng xuất " + Environment.UserName + "…", () => { if (Confirm("Đăng xuất khỏi Windows?")) RunningApps.Launch("shutdown.exe", "/l"); });
            m.IsOpen = true;
        }

        private void AppName_Click(object sender, RoutedEventArgs e)
        {
            var m = NewMenu(AppNameButton);
            string name = AppNameText.Text;
            IntPtr target = _lastApp;
            Item(m, "Ẩn " + name, () => Native.ShowWindow(target, Native.SW_MINIMIZE), "Ctrl+H");
            Item(m, "Ẩn các ứng dụng khác", () =>
            {
                foreach (var w in RunningApps.GetWindows())
                    if (w.Handle != target) Native.ShowWindow(w.Handle, Native.SW_MINIMIZE);
                RunningApps.Activate(target);
            });
            Sep(m);
            Item(m, "Thoát " + name, () => Native.PostMessage(target, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero), "Alt+F4");
            m.IsOpen = true;
        }

        private void FileMenu_Click(object sender, RoutedEventArgs e)
        {
            var m = NewMenu((FrameworkElement)sender);
            Item(m, "Cửa sổ Finder mới", () => RunningApps.Launch("explorer.exe"), "Win+E");
            Item(m, "Mở Tải về", () => RunningApps.Launch("explorer.exe", "shell:Downloads"));
            Item(m, "Mở Tài liệu", () => RunningApps.Launch("explorer.exe", "shell:Personal"));
            Sep(m);
            Item(m, "Mới", () => SendToApp(VK_CONTROL, 0x4E), "Ctrl+N");
            Item(m, "Mở…", () => SendToApp(VK_CONTROL, 0x4F), "Ctrl+O");
            Item(m, "Lưu", () => SendToApp(VK_CONTROL, 0x53), "Ctrl+S");
            Item(m, "In…", () => SendToApp(VK_CONTROL, 0x50), "Ctrl+P");
            Sep(m);
            Item(m, "Đóng cửa sổ", () => SendToApp(VK_MENU, VK_F4), "Alt+F4");
            m.IsOpen = true;
        }

        private void EditMenu_Click(object sender, RoutedEventArgs e)
        {
            var m = NewMenu((FrameworkElement)sender);
            Item(m, "Hoàn tác", () => SendToApp(VK_CONTROL, 0x5A), "Ctrl+Z");
            Item(m, "Làm lại", () => SendToApp(VK_CONTROL, 0x59), "Ctrl+Y");
            Sep(m);
            Item(m, "Cắt", () => SendToApp(VK_CONTROL, 0x58), "Ctrl+X");
            Item(m, "Sao chép", () => SendToApp(VK_CONTROL, 0x43), "Ctrl+C");
            Item(m, "Dán", () => SendToApp(VK_CONTROL, 0x56), "Ctrl+V");
            Item(m, "Chọn tất cả", () => SendToApp(VK_CONTROL, 0x41), "Ctrl+A");
            Sep(m);
            Item(m, "Tìm…", () => SendToApp(VK_CONTROL, 0x46), "Ctrl+F");
            Item(m, "Biểu tượng cảm xúc", () => SendToApp(VK_LWIN, 0xBE), "Win+.");
            m.IsOpen = true;
        }

        private void ViewMenu_Click(object sender, RoutedEventArgs e)
        {
            var m = NewMenu((FrameworkElement)sender);
            Item(m, "Phóng to nội dung", () => SendToApp(VK_CONTROL, 0xBB), "Ctrl +");
            Item(m, "Thu nhỏ nội dung", () => SendToApp(VK_CONTROL, 0xBD), "Ctrl −");
            Item(m, "Cỡ thật", () => SendToApp(VK_CONTROL, 0x30), "Ctrl 0");
            Sep(m);
            Item(m, "Làm mới", () => SendToApp(0x74), "F5");
            Item(m, "Vào chế độ toàn màn hình", () => SendToApp(0x7A), "F11");
            m.IsOpen = true;
        }

        private void WindowMenu_Click(object sender, RoutedEventArgs e)
        {
            var m = NewMenu((FrameworkElement)sender);
            IntPtr target = _lastApp;
            Item(m, "Thu nhỏ", () => Native.ShowWindow(target, Native.SW_MINIMIZE), "Win+↓");
            Item(m, "Phóng to", () => SendToApp(VK_LWIN, VK_UP), "Win+↑");
            Sep(m);
            Item(m, "Xếp sang trái màn hình", () => SendToApp(VK_LWIN, VK_LEFT), "Win+←");
            Item(m, "Xếp sang phải màn hình", () => SendToApp(VK_LWIN, VK_RIGHT), "Win+→");
            Sep(m);
            Item(m, "Mission Control (xem mọi cửa sổ)", () => SendToApp(VK_LWIN, VK_TAB), "Win+Tab");
            Item(m, "Hiện màn hình nền", () => SendToApp(VK_LWIN, 0x44), "Win+D");
            Sep(m);
            foreach (var w in RunningApps.GetWindows().Take(15))
            {
                string t = w.Title.Length > 45 ? w.Title.Substring(0, 45) + "…" : w.Title;
                var mi = Item(m, t, () => RunningApps.Activate(w.Handle));
                mi.IsChecked = w.Handle == target;
            }
            m.IsOpen = true;
        }

        private void HelpMenu_Click(object sender, RoutedEventArgs e)
        {
            var m = NewMenu((FrameworkElement)sender);
            Item(m, "Phím tắt MacLike", () => MessageBox.Show(
                Config.Current.SpotlightHotkey + "  –  Mở Spotlight\n" +
                "Kéo file/app thả vào Dock  –  Ghim vào Dock\n" +
                "Chuột phải icon Dock  –  Gỡ, dời vị trí, thoát app\n" +
                "Lăn chuột trên biểu tượng loa  –  Chỉnh âm lượng\n" +
                "Chuột phải biểu tượng khay  –  Thoát MacLike",
                "Phím tắt MacLike"));
            Item(m, "Tuỳ chỉnh MacLike…", () => App.Instance.ShowSettings());
            Item(m, "Mẹo Windows", () => Open("ms-get-started:"));
            m.IsOpen = true;
        }

        private void Clock_Click(object sender, RoutedEventArgs e) => Open("ms-actioncenter:");

        private void ControlCenter_Click(object sender, RoutedEventArgs e)
        {
            var m = NewMenu((FrameworkElement)sender);
            m.Placement = PlacementMode.Bottom;
            var dark = Item(m, "Chế độ tối", () =>
            {
                Config.Current.DarkMode = !Config.Current.DarkMode;
                SystemTweaks.SetDarkMode(Config.Current.DarkMode);
                Config.Save();
            });
            dark.IsChecked = Config.Current.DarkMode;
            Sep(m);
            Item(m, "Wi‑Fi…", () => Open("ms-availablenetworks:"));
            Item(m, "Bluetooth…", () => Open("ms-settings:bluetooth"));
            Item(m, "Âm thanh…", () => Open("ms-settings:sound"));
            Item(m, "Màn hình…", () => Open("ms-settings:display"));
            Item(m, "Tập trung (Không làm phiền)…", () => Open("ms-settings:quiethours"));
            Item(m, "Pin & tiết kiệm điện…", () => Open("ms-settings:batterysaver"));
            Sep(m);
            Item(m, "Trung tâm thông báo", () => Open("ms-actioncenter:"));
            m.IsOpen = true;
        }

        private void Spotlight_Click(object sender, RoutedEventArgs e) => App.Instance.ToggleSpotlight();

        private void Volume_Click(object sender, RoutedEventArgs e) => Native.PressKey(Native.VK_VOLUME_MUTE);

        private void Volume_Wheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            Native.PressKey(e.Delta > 0 ? Native.VK_VOLUME_UP : Native.VK_VOLUME_DOWN);
            e.Handled = true;
        }

        private void Wifi_Click(object sender, RoutedEventArgs e) => Open("ms-availablenetworks:");

        private void Battery_Click(object sender, RoutedEventArgs e) => Open("ms-settings:batterysaver");
    }
}
