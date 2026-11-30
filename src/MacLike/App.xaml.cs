using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace MacLike
{
    public partial class App : Application
    {
        private static Mutex _mutex;
        private WinForms.NotifyIcon _tray;
        private HwndSource _msgWindow;
        private DispatcherTimer _taskbarGuard;
        private int _taskbarCreatedMsg;
        private const int HotkeyId = 0x4D41;
        private bool _taskbarHidden;

        public DockWindow Dock { get; private set; }
        public MenuBarWindow MenuBar { get; private set; }
        public SpotlightWindow Spotlight { get; private set; }
        private SettingsWindow _settings;
        private TrafficLightsWindow _lights;

        public static App Instance => (App)Current;
        public static string AppDir => AppContext.BaseDirectory;
        public static string WallpaperPath => Path.Combine(AppDir, "Assets", "wallpaper.jpg");

        protected override void OnStartup(StartupEventArgs e)
        {
            if (e.Args.Length > 0 && e.Args[0] == "--restore")
            {
                // Dùng khi gỡ cài đặt: hiện lại taskbar Windows rồi thoát
                try { SystemTweaks.ApplyTaskbar(false); } catch { }
                Shutdown();
                return;
            }

            _mutex = new Mutex(true, "MacLike.SingleInstance", out bool isNew);
            if (!isNew)
            {
                // Đã chạy rồi -> mở cài đặt của bản đang chạy (đơn giản: thoát)
                MessageBox.Show("MacLike đang chạy rồi (xem biểu tượng ở khay hệ thống).", "MacLike");
                Shutdown();
                return;
            }

            base.OnStartup(e);
            DispatcherUnhandledException += (s, ex) =>
            {
                ex.Handled = true;
                Log(ex.Exception);
            };

            Config.Load();
            CreateMessageWindow();
            CreateTray();
            ApplyConfig();
            Config.Changed += () => Dispatcher.Invoke(ApplyConfig);

            if (!Config.Current.FirstRunDone)
            {
                Config.Current.FirstRunDone = true;
                Config.Save(false);
                SystemTweaks.SetStartWithWindows(Config.Current.StartWithWindows);
                ShowSettings(welcome: true);
            }
        }

        /// <summary>Bật/tắt từng thành phần theo cấu hình.</summary>
        public void ApplyConfig()
        {
            var c = Config.Current;

            if (c.MenuBarEnabled) { MenuBar ??= new MenuBarWindow(); MenuBar.Show(); MenuBar.ApplySettings(); }
            else if (MenuBar != null) { MenuBar.Close(); MenuBar = null; }

            if (c.DockEnabled) { Dock ??= new DockWindow(); Dock.Show(); Dock.Rebuild(); }
            else if (Dock != null) { Dock.Close(); Dock = null; }

            Spotlight ??= new SpotlightWindow();
            RegisterSpotlightHotkey();

            if (c.TrafficLights && _lights == null) { _lights = new TrafficLightsWindow(); _lights.Show(); }
            else if (!c.TrafficLights && _lights != null) { _lights.Close(); _lights = null; }

            if (c.HideWindowsTaskbar || _taskbarHidden) SystemTweaks.ApplyTaskbar(c.HideWindowsTaskbar);
            _taskbarHidden = c.HideWindowsTaskbar;
            if (c.HideWindowsTaskbar)
            {
                _taskbarGuard ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                _taskbarGuard.Tick -= GuardTick;
                _taskbarGuard.Tick += GuardTick;
                _taskbarGuard.Start();
            }
            else _taskbarGuard?.Stop();
        }

        private void GuardTick(object s, EventArgs e)
        {
            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            if (tray != IntPtr.Zero && Native.IsWindowVisible(tray)) Native.SetTaskbarVisible(false);
        }

        private void CreateMessageWindow()
        {
            var p = new HwndSourceParameters("MacLikeMsg") { Width = 0, Height = 0, WindowStyle = 0 };
            _msgWindow = new HwndSource(p);
            _taskbarCreatedMsg = Native.RegisterWindowMessage("TaskbarCreated");
            _msgWindow.AddHook((IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == Native.WM_HOTKEY && w.ToInt32() == HotkeyId)
                {
                    ToggleSpotlight();
                    handled = true;
                }
                else if (msg == _taskbarCreatedMsg)
                {
                    // Explorer khởi động lại -> áp dụng lại
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_taskbarHidden) SystemTweaks.ApplyTaskbar(true);
                        MenuBar?.ReRegisterAppBar();
                        if (_tray != null) { _tray.Visible = false; _tray.Visible = true; }
                    }), DispatcherPriority.Background);
                }
                return IntPtr.Zero;
            });
        }

        private void RegisterSpotlightHotkey()
        {
            Native.UnregisterHotKey(_msgWindow.Handle, HotkeyId);
            if (!Config.Current.SpotlightEnabled) return;
            uint mods = Native.MOD_NOREPEAT;
            string hk = Config.Current.SpotlightHotkey ?? "Alt+Space";
            if (hk.Contains("Ctrl")) mods |= Native.MOD_CONTROL;
            if (hk.Contains("Alt")) mods |= Native.MOD_ALT;
            if (hk.Contains("Shift")) mods |= Native.MOD_SHIFT;
            if (!Native.RegisterHotKey(_msgWindow.Handle, HotkeyId, mods, 0x20 /*VK_SPACE*/))
                _tray?.ShowBalloonTip(3000, "MacLike", "Phím tắt " + hk + " đang bị ứng dụng khác dùng. Hãy chọn phím khác trong Cài đặt.", WinForms.ToolTipIcon.Warning);
        }

        private void CreateTray()
        {
            System.Drawing.Icon icon;
            try
            {
                var s = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico")).Stream;
                icon = new System.Drawing.Icon(s);
            }
            catch { icon = System.Drawing.SystemIcons.Application; }

            _tray = new WinForms.NotifyIcon { Icon = icon, Text = "MacLike", Visible = true };
            var menu = new WinForms.ContextMenuStrip();
            menu.Items.Add("Cài đặt MacLike…", null, (s, e) => ShowSettings());
            menu.Items.Add("Spotlight (" + Config.Current.SpotlightHotkey + ")", null, (s, e) => ToggleSpotlight());
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Tạm hiện lại taskbar Windows", null, (s, e) => Native.SetTaskbarVisible(true));
            menu.Items.Add("Xem nhật ký lỗi", null, (s, e) =>
            {
                if (File.Exists(LogPath)) RunningApps.Launch("notepad.exe", "\"" + LogPath + "\"");
                else MessageBox.Show("Chưa có lỗi nào được ghi lại.", "MacLike");
            });
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Thoát MacLike", null, (s, e) => ExitApp());
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += (s, e) => ShowSettings();
        }

        public static string LogPath => Path.Combine(Path.GetTempPath(), "maclike-error.log");

        public static void Log(Exception ex)
        {
            try { File.AppendAllText(LogPath, DateTime.Now + " " + ex + "\n\n"); } catch { }
        }

        public void ToggleSpotlight()
        {
            if (!Config.Current.SpotlightEnabled) return;
            Spotlight ??= new SpotlightWindow();
            if (Spotlight.IsVisible) Spotlight.HideSpotlight();
            else Spotlight.ShowSpotlight();
        }

        public void ShowSettings(bool welcome = false)
        {
            if (_settings == null || !_settings.IsLoaded)
            {
                _settings = new SettingsWindow(welcome);
                _settings.Closed += (s, e) => _settings = null;
                _settings.Show();
            }
            _settings.Activate();
        }

        public void ExitApp()
        {
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // Luôn trả lại taskbar khi thoát
            try { if (_taskbarHidden) SystemTweaks.ApplyTaskbar(false); } catch { }
            try { MenuBar?.Close(); } catch { }
            try { if (_tray != null) { _tray.Visible = false; _tray.Dispose(); } } catch { }
            try { if (_msgWindow != null) Native.UnregisterHotKey(_msgWindow.Handle, HotkeyId); } catch { }
            base.OnExit(e);
        }
    }
}
