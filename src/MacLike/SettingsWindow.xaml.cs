using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WinForms = System.Windows.Forms;

namespace MacLike
{
    public partial class SettingsWindow : Window
    {
        private bool _loading = true;
        private Config C => Config.Current;

        public SettingsWindow(bool welcome)
        {
            InitializeComponent();
            WelcomeCard.Visibility = welcome ? Visibility.Visible : Visibility.Collapsed;
            VersionText.Text = "MacLike " + typeof(App).Assembly.GetName().Version?.ToString(3) + " · dữ liệu lưu tại %AppData%\\MacLike";
            LoadValues();
            Wire();
            _loading = false;
        }

        private void LoadValues()
        {
            ChkDark.IsChecked = C.DarkMode;
            ChkStartup.IsChecked = C.StartWithWindows;

            ChkDock.IsChecked = C.DockEnabled;
            ChkDockAutoHide.IsChecked = C.DockAutoHide;
            ChkDockRunning.IsChecked = C.DockShowRunning;
            ChkDockMagnify.IsChecked = C.DockMagnify;
            ChkDockPreview.IsChecked = C.DockPreview;
            SldSize.Value = C.DockIconSize;
            SldMagnify.Value = C.DockMagnifyScale;
            RefreshPins();

            ChkMenuBar.IsChecked = C.MenuBarEnabled;
            ChkMenuReserve.IsChecked = C.MenuBarReserveSpace;
            Chk24h.IsChecked = C.Use24h;

            ChkSpotlight.IsChecked = C.SpotlightEnabled;
            CmbHotkey.SelectedItem = CmbHotkey.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Content == C.SpotlightHotkey)
                                     ?? CmbHotkey.Items[0];

            ChkHideTaskbar.IsChecked = C.HideWindowsTaskbar;
            ChkTransparency.IsChecked = true;
            ChkAnimations.IsChecked = true;
            ChkLights.IsChecked = C.TrafficLights;
            TxtLightsExclude.Text = string.Join(", ", C.TrafficLightsExclude ?? new System.Collections.Generic.List<string>());
        }

        private void Bind(CheckBox cb, Action<bool> apply)
        {
            cb.Checked += (s, e) => { if (!_loading) apply(true); };
            cb.Unchecked += (s, e) => { if (!_loading) apply(false); };
        }

        private void Wire()
        {
            Bind(ChkDark, v => { C.DarkMode = v; SystemTweaks.SetDarkMode(v); Config.Save(); });
            Bind(ChkStartup, v => { C.StartWithWindows = v; SystemTweaks.SetStartWithWindows(v); Config.Save(false); });

            Bind(ChkDock, v => { C.DockEnabled = v; Config.Save(); });
            Bind(ChkDockAutoHide, v => { C.DockAutoHide = v; Config.Save(); });
            Bind(ChkDockRunning, v => { C.DockShowRunning = v; Config.Save(); });
            Bind(ChkDockMagnify, v => { C.DockMagnify = v; Config.Save(); });
            Bind(ChkDockPreview, v => { C.DockPreview = v; Config.Save(); });
            SldSize.ValueChanged += (s, e) => { if (_loading) return; C.DockIconSize = (int)SldSize.Value; Config.Save(); };
            SldMagnify.ValueChanged += (s, e) => { if (_loading) return; C.DockMagnifyScale = Math.Round(SldMagnify.Value, 1); Config.Save(); };

            Bind(ChkMenuBar, v => { C.MenuBarEnabled = v; Config.Save(); });
            Bind(ChkMenuReserve, v => { C.MenuBarReserveSpace = v; Config.Save(); });
            Bind(Chk24h, v => { C.Use24h = v; Config.Save(); });

            Bind(ChkSpotlight, v => { C.SpotlightEnabled = v; Config.Save(); });
            CmbHotkey.SelectionChanged += (s, e) =>
            {
                if (_loading || CmbHotkey.SelectedItem is not ComboBoxItem it) return;
                C.SpotlightHotkey = (string)it.Content;
                Config.Save();
            };

            Bind(ChkHideTaskbar, v => { C.HideWindowsTaskbar = v; Config.Save(); });
            Bind(ChkTransparency, v => SystemTweaks.SetTransparency(v));
            Bind(ChkAnimations, v => SystemTweaks.SetWindowAnimations(v));
            Bind(ChkLights, v => { C.TrafficLights = v; Config.Save(); });
            TxtLightsExclude.LostFocus += (s, e) =>
            {
                C.TrafficLightsExclude = TxtLightsExclude.Text.Split(',', ';')
                    .Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                Config.Save(false);
            };
        }

        private void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (PageGeneral == null) return;
            string tag = (string)((RadioButton)sender).Tag;
            PageGeneral.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
            PageDock.Visibility = tag == "Dock" ? Visibility.Visible : Visibility.Collapsed;
            PageMenuBar.Visibility = tag == "MenuBar" ? Visibility.Visible : Visibility.Collapsed;
            PageSpotlight.Visibility = tag == "Spotlight" ? Visibility.Visible : Visibility.Collapsed;
            PageSystem.Visibility = tag == "System" ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---------- Chung ----------

        private void ApplyPreset(bool dark)
        {
            string wp = dark ? Path.Combine(App.AppDir, "Assets", "wallpaper-dark.jpg") : App.WallpaperPath;
            if (!File.Exists(wp)) wp = App.WallpaperPath;
            SystemTweaks.ApplyMacPreset(wp);
            SystemTweaks.SetDarkMode(dark);
            C.DarkMode = dark;
            C.HideWindowsTaskbar = true;
            C.DockEnabled = C.MenuBarEnabled = C.SpotlightEnabled = true;
            Config.Save();
            _loading = true;
            LoadValues();
            _loading = false;
            MessageBox.Show(this, "Đã áp dụng giao diện macOS " + (dark ? "tối" : "sáng") + ".\nMột số ứng dụng cần mở lại để nhận màu mới.", "MacLike");
        }

        private void PresetLight_Click(object sender, RoutedEventArgs e) => ApplyPreset(false);
        private void PresetDark_Click(object sender, RoutedEventArgs e) => ApplyPreset(true);

        private void RestoreWindows_Click(object sender, RoutedEventArgs e)
        {
            C.HideWindowsTaskbar = false;
            C.DarkMode = false;
            Config.Save();
            SystemTweaks.ApplyTaskbar(false);
            SystemTweaks.SetDarkMode(false);
            SystemTweaks.ResetCursors();
            SystemTweaks.SetAccentColor(0x00, 0x78, 0xD7, false);
            _loading = true;
            LoadValues();
            _loading = false;
            MessageBox.Show(this, "Đã khôi phục giao diện Windows. Dock và thanh menu vẫn chạy — tắt ở các mục bên trái, hoặc bấm Thoát MacLike.", "MacLike");
        }

        private void Quit_Click(object sender, RoutedEventArgs e) => App.Instance.ExitApp();

        // ---------- Dock ----------

        private void RefreshPins()
        {
            int sel = LstPins.SelectedIndex;
            LstPins.ItemsSource = null;
            LstPins.ItemsSource = C.DockItems;
            if (sel >= 0 && sel < C.DockItems.Count) LstPins.SelectedIndex = sel;
        }

        private void PinAdd_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Chọn ứng dụng để ghim vào Dock",
                Filter = "Ứng dụng và shortcut|*.exe;*.lnk;*.url|Tất cả|*.*",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                DereferenceLinks = false
            };
            if (dlg.ShowDialog(this) != true) return;
            string f = dlg.FileName;
            C.DockItems.Add(new DockItem
            {
                Name = f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? RunningApps.FriendlyName(f) : Path.GetFileNameWithoutExtension(f),
                Path = f,
                Target = f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? DockWindow.ShortcutTarget(f) : null
            });
            Config.Save();
            RefreshPins();
        }

        private void PinRemove_Click(object sender, RoutedEventArgs e)
        {
            int i = LstPins.SelectedIndex;
            if (i < 0) return;
            C.DockItems.RemoveAt(i);
            Config.Save();
            RefreshPins();
        }

        private void MovePin(int delta)
        {
            int i = LstPins.SelectedIndex, j = i + delta;
            if (i < 0 || j < 0 || j >= C.DockItems.Count) return;
            (C.DockItems[i], C.DockItems[j]) = (C.DockItems[j], C.DockItems[i]);
            Config.Save();
            LstPins.SelectedIndex = j;
            RefreshPins();
            LstPins.SelectedIndex = j;
        }

        private void PinUp_Click(object sender, RoutedEventArgs e) => MovePin(-1);
        private void PinDown_Click(object sender, RoutedEventArgs e) => MovePin(+1);

        // ---------- Hệ thống ----------

        private void Wallpaper_Click(object sender, RoutedEventArgs e)
        {
            string wp = C.DarkMode ? Path.Combine(App.AppDir, "Assets", "wallpaper-dark.jpg") : App.WallpaperPath;
            SystemTweaks.SetWallpaper(File.Exists(wp) ? wp : App.WallpaperPath);
        }

        private void WallpaperPick_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Ảnh|*.jpg;*.jpeg;*.png;*.bmp", Title = "Chọn hình nền" };
            if (dlg.ShowDialog(this) == true) SystemTweaks.SetWallpaper(dlg.FileName);
        }

        private void Accent_Click(object sender, RoutedEventArgs e) => SystemTweaks.SetAccentColor(0x00, 0x7A, 0xFF, false);

        private void Fonts_Click(object sender, RoutedEventArgs e)
        {
            SystemTweaks.SetSmoothFonts();
            MessageBox.Show(this, "Đã bật làm mượt phông chữ. Đăng xuất rồi đăng nhập lại để thấy rõ nhất.", "MacLike");
        }

        private void Cursor_Click(object sender, RoutedEventArgs e)
        {
            using var dlg = new WinForms.FolderBrowserDialog { Description = "Chọn thư mục chứa bộ con trỏ (.cur/.ani)" };
            if (dlg.ShowDialog() == WinForms.DialogResult.OK)
                if (!SystemTweaks.ApplyCursorFolder(dlg.SelectedPath))
                    MessageBox.Show(this, "Không tìm thấy thư mục.", "MacLike");
        }

        private void CursorReset_Click(object sender, RoutedEventArgs e) => SystemTweaks.ResetCursors();

        private void Explorer_Click(object sender, RoutedEventArgs e) => SystemTweaks.RestartExplorer();
    }
}
