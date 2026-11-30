using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MacLike
{
    public partial class DockWindow : Window
    {
        private const string TrashId = "::{645FF040-5081-101B-9F08-00AA002F954E}";

        private class Entry
        {
            public string Name;
            public string Path;
            public string Args;
            public string Match;        // exe dùng để so khớp app đang chạy
            public bool Pinned;
            public bool IsTrash;
            public int PinIndex = -1;
            public List<AppWindow> Windows = new();
            public FrameworkElement Visual;
            public Image Img;
            public Ellipse Dot;
            public double BaseCenter;
            public double Target;   // tâm khi chưa phóng to (tính từ trái của dải icon)
        }

        private readonly List<Entry> _entries = new();
        private readonly List<FrameworkElement> _separators = new();
        private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(1500) };
        private readonly DispatcherTimer _autoHide = new() { Interval = TimeSpan.FromMilliseconds(60) };
        private string _signature = "";
        private AppBarHelper _appBar;
        private bool _hiddenByAutoHide;
        private bool _fullscreen;
        private ContextMenu _openMenu;
        private double _baseWidth;

        // Xem trước cửa sổ khi rê chuột
        private PreviewWindow _preview;
        private Entry _hoverEntry;
        private FrameworkElement _hoverHost;
        private readonly DispatcherTimer _previewShowTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
        private readonly DispatcherTimer _previewHideTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };

        private int Size => Math.Clamp(Config.Current.DockIconSize, 28, 96);
        private double MaxScale => Config.Current.DockMagnify ? Math.Clamp(Config.Current.DockMagnifyScale, 1.0, 2.2) : 1.0;
        private const double ItemPad = 8;     // khoảng cách 2 bên mỗi icon
        private const double SepWidth = 17;

        public DockWindow()
        {
            InitializeComponent();
            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                Native.MakeToolWindow(hwnd, noActivate: true);
            };
            Loaded += (s, e) =>
            {
                _appBar = new AppBarHelper(this, top: false);
                _appBar.FullscreenChanged += fs => { _fullscreen = fs; Visibility = fs ? Visibility.Hidden : Visibility.Visible; };
                ApplyTheme();
                Rebuild();
            };
            Closed += (s, e) => { _appBar?.Unregister(); _refresh.Stop(); _autoHide.Stop(); _preview?.Close(); };

            _previewShowTimer.Tick += (s, e) => { _previewShowTimer.Stop(); SafeShowPreview(); };
            _previewHideTimer.Tick += (s, e) =>
            {
                _previewHideTimer.Stop();
                if (_hoverEntry == null && _preview != null && !_preview.IsMouseOver) _preview.HidePreview();
            };

            _refresh.Tick += (s, e) => RefreshRunning();
            _refresh.Start();
            _autoHide.Tick += AutoHideTick;

            Root.MouseMove += (s, e) => Magnify(e.GetPosition(Root).X, e.GetPosition(Root).Y);
            Root.MouseLeave += (s, e) => ResetMagnify();
            // Nền dock nới rộng theo icon đang phóng to (như macOS)
            IconsPanel.SizeChanged += (s, e) =>
            {
                DockBg.Width = Math.Max(_baseWidth, IconsPanel.ActualWidth) + 16;
                DockShadow.Width = DockBg.Width + 2;
            };
            Drop += OnDrop;
            DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
        }

        public void ApplyTheme()
        {
            bool dark = Config.Current.DarkMode;
            DockBg.Background = new SolidColorBrush(dark ? Color.FromArgb(0xB8, 0x28, 0x28, 0x2C) : Color.FromArgb(0xB0, 0xF4, 0xF4, 0xF6));
            DockBg.BorderBrush = new SolidColorBrush(dark ? Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
        }

        // ================== Dựng danh sách ==================

        public void Rebuild()
        {
            if (!IsLoaded) return;
            ApplyTheme();
            _entries.Clear();
            var pins = Config.Current.DockItems;
            for (int i = 0; i < pins.Count; i++)
            {
                var p = pins[i];
                _entries.Add(new Entry
                {
                    Name = p.Name, Path = p.Path, Args = p.Args, Pinned = true, PinIndex = i,
                    Match = !string.IsNullOrEmpty(p.Target) ? p.Target : p.Path
                });
            }
            _signature = "";
            RefreshRunning(force: true);
            Reposition();

            if (Config.Current.DockAutoHide) { _appBar.Unregister(); _autoHide.Start(); }
            else { _autoHide.Stop(); ShowDock(); _appBar.Register(Size + 22); }
        }

        private void RefreshRunning(bool force = false)
        {
            var wins = Config.Current.DockShowRunning || _entries.Any(e => e.Pinned) ? RunningApps.GetWindows() : new List<AppWindow>();
            foreach (var e in _entries) e.Windows.Clear();
            _entries.RemoveAll(e => !e.Pinned && !e.IsTrash);
            _entries.RemoveAll(e => e.IsTrash);

            foreach (var w in wins)
            {
                var entry = _entries.FirstOrDefault(e => string.Equals(e.Match, w.ExePath, StringComparison.OrdinalIgnoreCase));
                if (entry == null)
                {
                    if (!Config.Current.DockShowRunning) continue;
                    string exe = System.IO.Path.GetFileName(w.ExePath).ToLowerInvariant();
                    if (exe == "textinputhost.exe") continue;
                    if (exe == "applicationframehost.exe")
                        // App UWP (Cài đặt, Máy tính...) -> mỗi cửa sổ một mục, đặt tên theo tiêu đề
                        entry = new Entry { Name = w.Title, Path = w.ExePath, Match = "uwp:" + w.Handle };
                    else
                        entry = new Entry { Name = RunningApps.FriendlyName(w.ExePath), Path = w.ExePath, Match = w.ExePath };
                    _entries.Add(entry);
                }
                entry.Windows.Add(w);
            }
            _entries.Add(new Entry { Name = "Thùng rác", Path = TrashId, IsTrash = true });

            string sig = string.Join("|", _entries.Select(e => e.Path + ":" + (e.Windows.Count > 0 ? 1 : 0)));
            if (!force && sig == _signature) return;
            _signature = sig;
            BuildVisuals();
        }

        private void BuildVisuals()
        {
            IconsPanel.Children.Clear();
            _separators.Clear();
            bool sepAfterPins = false;
            double x = 0;

            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                bool prevPinned = i > 0 && _entries[i - 1].Pinned;
                if ((!e.Pinned && !e.IsTrash && prevPinned && !sepAfterPins) || (e.IsTrash && i > 0))
                {
                    AddSeparator();
                    x += SepWidth;
                    if (!e.IsTrash) sepAfterPins = true;
                }
                e.Visual = CreateItem(e);
                e.BaseCenter = x + (Size + ItemPad) / 2;
                x += Size + ItemPad;
                IconsPanel.Children.Add(e.Visual);
            }
            _baseWidth = x;
            DockBg.Width = x + 16;
            DockBg.Height = Size + 16;
            DockShadow.Width = DockBg.Width + 2;
            DockShadow.Height = DockBg.Height + 2;
            ResetMagnify(instant: true);
            Reposition();
        }

        private void AddSeparator()
        {
            var sep = new Border
            {
                Width = 1, Height = Size * 0.75, Margin = new Thickness(8, 0, 8, 6 + Size * 0.12),
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(Config.Current.DarkMode ? Color.FromArgb(0x50, 255, 255, 255) : Color.FromArgb(0x40, 0, 0, 0))
            };
            _separators.Add(sep);
            IconsPanel.Children.Add(sep);
        }

        private FrameworkElement CreateItem(Entry e)
        {
            var img = new Image
            {
                Source = IconCache.Get(e.IsTrash ? TrashId : e.Path, 128),
                Width = Size, Height = Size, Stretch = Stretch.Uniform,
                RenderTransformOrigin = new Point(0.5, 1),
                RenderTransform = new TranslateTransform()
            };

            var dot = new Ellipse
            {
                Width = 4, Height = 4, Margin = new Thickness(0, 2, 0, 0),
                Fill = new SolidColorBrush(Config.Current.DarkMode ? Color.FromRgb(0xEE, 0xEE, 0xEE) : Color.FromRgb(0x30, 0x30, 0x30)),
                Visibility = e.Windows.Count > 0 ? Visibility.Visible : Visibility.Hidden,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Transparent };
            stack.Children.Add(img);
            stack.Children.Add(dot);

            var host = new Border
            {
                Child = stack, Padding = new Thickness(ItemPad / 2, 0, ItemPad / 2, 0),
                VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Transparent,
            };
            // Có khung xem trước thì không cần tooltip tên app (tránh chồng lên nhau)
            if (!(Config.Current.DockPreview && e.Windows.Count > 0))
                host.ToolTip = new ToolTip { Content = e.Name, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, VerticalOffset = -6 };
            ToolTipService.SetInitialShowDelay(host, 0);
            ToolTipService.SetBetweenShowDelay(host, 0);

            host.MouseLeftButtonUp += (s, a) => { _preview?.HidePreview(); _previewShowTimer.Stop(); OnClick(e); };
            host.MouseEnter += (s, a) => OnItemEnter(e, host);
            host.MouseLeave += (s, a) => OnItemLeave(e);
            host.MouseRightButtonUp += (s, a) => { ShowMenu(e, host); a.Handled = true; };

            e.Img = img;
            e.Dot = dot;
            return host;
        }

        // ================== Hiệu ứng phóng to ==================

        // Hiệu ứng phóng to mượt: chuột chỉ đặt "kích thước đích", mỗi khung hình (60fps)
        // kích thước hiện tại tiến dần tới đích -> chuyển động êm, kể cả khi rời chuột.
        private bool _animating;
        private double _mouseX = double.NaN;

        private void Magnify(double mouseX, double mouseY)
        {
            if (MaxScale <= 1.01) return;
            double bandTop = Root.ActualHeight - (Size * MaxScale + 30);
            _mouseX = mouseY < bandTop ? double.NaN : mouseX;
            StartAnimation();
        }

        private void ComputeTargets()
        {
            double baseLeft = (Root.ActualWidth - _baseWidth) / 2;
            double range = (Size + ItemPad) * 2.6;
            foreach (var e in _entries)
            {
                double t = 0;
                if (!double.IsNaN(_mouseX))
                {
                    double d = Math.Abs(_mouseX - baseLeft - e.BaseCenter);
                    t = d >= range ? 0 : (Math.Cos(d / range * Math.PI) + 1) / 2;
                }
                e.Target = Size * (1 + (MaxScale - 1) * t);
            }
        }

        private void StartAnimation()
        {
            if (_animating) return;
            _animating = true;
            RenderOptions.SetBitmapScalingMode(IconsPanel, BitmapScalingMode.Linear); // nhanh khi đang chuyển động
            CompositionTarget.Rendering += OnFrame;
        }

        private void OnFrame(object sender, EventArgs args)
        {
            ComputeTargets();
            bool settled = true;
            foreach (var e in _entries)
            {
                if (e.Img == null) continue;
                double cur = e.Img.Width;
                double next = cur + (e.Target - cur) * 0.32;
                if (Math.Abs(e.Target - next) < 0.4) next = e.Target;
                else settled = false;
                if (next != cur) { e.Img.Width = next; e.Img.Height = next; }
            }
            if (settled)
            {
                CompositionTarget.Rendering -= OnFrame;
                _animating = false;
                RenderOptions.SetBitmapScalingMode(IconsPanel, BitmapScalingMode.HighQuality); // nét khi đứng yên
            }
        }

        /// <summary>Thu nhỏ về bình thường. instant=true dùng khi dựng lại / ẩn dock.</summary>
        private void ResetMagnify(bool instant = false)
        {
            _mouseX = double.NaN;
            if (!instant) { StartAnimation(); return; }
            foreach (var e in _entries)
            {
                if (e.Img == null) continue;
                e.Img.Width = Size;
                e.Img.Height = Size;
            }
        }

        private void Bounce(Entry e)
        {
            if (e.Img?.RenderTransform is not TranslateTransform tt) return;
            var anim = new DoubleAnimationUsingKeyFrames { RepeatBehavior = new RepeatBehavior(2) };
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(-Size * 0.45, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(440)), new BounceEase { Bounces = 1, Bounciness = 3, EasingMode = EasingMode.EaseOut }));
            tt.BeginAnimation(TranslateTransform.YProperty, anim);
        }

        // ================== Tương tác ==================

        // ================== Xem trước cửa sổ ==================

        private void OnItemEnter(Entry e, FrameworkElement host)
        {
            _previewHideTimer.Stop();
            _hoverEntry = e;
            _hoverHost = host;
            if (!Config.Current.DockPreview || e.Windows.Count == 0 || e.IsTrash)
            {
                _previewShowTimer.Stop();
                if (_preview?.IsVisible == true) _preview.HidePreview();
                return;
            }
            // Khung đang mở (rê từ icon này sang icon khác) -> đổi ngay, không chờ
            if (_preview?.IsVisible == true) { _previewShowTimer.Stop(); SafeShowPreview(); }
            else _previewShowTimer.Start();
        }

        private void OnItemLeave(Entry e)
        {
            if (_hoverEntry == e) _hoverEntry = null;
            _previewShowTimer.Stop();
            _previewHideTimer.Start();
        }

        private void SafeShowPreview()
        {
            try { ShowPreview(); }
            catch (Exception ex)
            {
                App.Log(ex);
                try { _preview?.HidePreview(); } catch { }
            }
        }

        private void ShowPreview()
        {
            var e = _hoverEntry;
            if (e == null || _hoverHost == null || e.Windows.Count == 0 || _openMenu?.IsOpen == true) return;
            if (_preview?.IsVisible == true && Equals(_preview.CurrentKey, e.Match)) return;

            if (_preview == null)
            {
                _preview = new PreviewWindow();
                _preview.MouseEnter += (s, a) => _previewHideTimer.Stop();
                _preview.MouseLeave += (s, a) => _previewHideTimer.Start();
            }

            // Toạ độ (DIP) điểm giữa icon và mép trên dock (đã tính phần icon phóng to)
            if (!_hoverHost.IsLoaded || PresentationSource.FromVisual(_hoverHost) == null) return; // icon vừa được dựng lại
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            Point hostPx = _hoverHost.PointToScreen(new Point(_hoverHost.ActualWidth / 2, 0));
            Point bgPx = DockBg.PointToScreen(new Point(0, 0));
            double anchorY = bgPx.Y / scale - Size * (MaxScale - 1) - 12;
            _preview.ShowFor(e.Match, e.Name, e.Windows, new Point(hostPx.X / scale, anchorY));
        }

        private void OnClick(Entry e)
        {
            if (e.IsTrash)
            {
                RunningApps.Launch("explorer.exe", "shell:RecycleBinFolder");
                return;
            }
            if (e.Windows.Count == 0)
            {
                Bounce(e);
                RunningApps.Launch(e.Path, e.Args);
                return;
            }
            IntPtr fg = Native.GetForegroundWindow();
            var current = e.Windows.FirstOrDefault(w => w.Handle == fg);
            if (current != null)
            {
                // Đang ở trước -> chuyển sang cửa sổ kế tiếp của app, hoặc thu nhỏ nếu chỉ có 1
                if (e.Windows.Count == 1) Native.ShowWindow(current.Handle, Native.SW_MINIMIZE);
                else
                {
                    int idx = e.Windows.IndexOf(current);
                    RunningApps.Activate(e.Windows[(idx + 1) % e.Windows.Count].Handle);
                }
            }
            else RunningApps.Activate(e.Windows[0].Handle);
        }

        private void ShowMenu(Entry e, FrameworkElement target)
        {
            var menu = new ContextMenu { PlacementTarget = target, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
            _openMenu = menu;

            if (e.IsTrash)
            {
                Add(menu, "Mở", () => OnClick(e));
                Add(menu, "Dọn sạch Thùng rác", () => RunningApps.Launch("powershell.exe", "-NoProfile -WindowStyle Hidden -Command Clear-RecycleBin -Force -Confirm:$false"));
                menu.IsOpen = true;
                return;
            }

            foreach (var w in e.Windows.Take(12))
            {
                var title = w.Title.Length > 50 ? w.Title.Substring(0, 50) + "…" : w.Title;
                Add(menu, title, () => RunningApps.Activate(w.Handle));
            }
            if (e.Windows.Count > 0) menu.Items.Add(new Separator());

            Add(menu, "Mở cửa sổ mới", () => { Bounce(e); RunningApps.Launch(e.Path, e.Args); });
            if (File.Exists(e.Path) || Directory.Exists(e.Path))
                Add(menu, "Hiện trong File Explorer", () => RunningApps.Launch("explorer.exe", "/select,\"" + e.Path + "\""));

            menu.Items.Add(new Separator());
            if (e.Pinned)
            {
                if (e.PinIndex > 0) Add(menu, "◀  Dời sang trái", () => MovePin(e.PinIndex, -1));
                if (e.PinIndex < Config.Current.DockItems.Count - 1) Add(menu, "▶  Dời sang phải", () => MovePin(e.PinIndex, +1));
                Add(menu, "Gỡ khỏi Dock", () => { Config.Current.DockItems.RemoveAt(e.PinIndex); Config.Save(); });
            }
            else if (!e.Match.StartsWith("uwp:"))
            {
                Add(menu, "Giữ trong Dock", () =>
                {
                    Config.Current.DockItems.Add(new DockItem { Name = e.Name, Path = e.Path });
                    Config.Save();
                });
            }

            if (e.Windows.Count > 0)
            {
                menu.Items.Add(new Separator());
                Add(menu, "Thoát", () => { foreach (var w in e.Windows) Native.PostMessage(w.Handle, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero); });
            }
            menu.IsOpen = true;
        }

        private static void Add(ContextMenu m, string header, Action a)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (s, e) => a();
            m.Items.Add(mi);
        }

        private static void MovePin(int index, int delta)
        {
            var list = Config.Current.DockItems;
            int j = index + delta;
            if (j < 0 || j >= list.Count) return;
            (list[index], list[j]) = (list[j], list[index]);
            Config.Save();
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            foreach (string f in (string[])e.Data.GetData(DataFormats.FileDrop))
            {
                string target = null;
                if (f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) target = ShortcutTarget(f);
                Config.Current.DockItems.Add(new DockItem
                {
                    Name = System.IO.Path.GetFileNameWithoutExtension(f),
                    Path = f,
                    Target = target
                });
            }
            Config.Save();
        }

        public static string ShortcutTarget(string lnk)
        {
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                dynamic shell = Activator.CreateInstance(t);
                dynamic sc = shell.CreateShortcut(lnk);
                string path = sc.TargetPath;
                return string.IsNullOrEmpty(path) ? null : path;
            }
            catch { return null; }
        }

        // ================== Vị trí & tự ẩn ==================

        /// <summary>
        /// Cửa sổ dock chỉ rộng vừa đủ (dải icon + chỗ phình khi phóng to) thay vì cả màn hình:
        /// cửa sổ trong suốt vẽ bằng CPU nên càng nhỏ càng mượt.
        /// </summary>
        private void Reposition()
        {
            double screenW = SystemParameters.PrimaryScreenWidth;
            double grow = Size * (Math.Max(MaxScale, 1.0) - 1) * 3.2;
            double w = Math.Min(screenW, _baseWidth + 16 + grow + 60);
            Width = w;
            Height = Size * Math.Max(MaxScale, 1.0) + 40;
            Left = (screenW - w) / 2;
            Top = SystemParameters.PrimaryScreenHeight - Height;
        }

        private void AutoHideTick(object s, EventArgs e)
        {
            if (_fullscreen) return;
            var p = System.Windows.Forms.Cursor.Position;
            var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
            double dockPx = (Size + 30) * scale;

            bool overDockArea = p.Y >= b.Bottom - dockPx && p.X >= b.Left && p.X <= b.Right;
            if (_hiddenByAutoHide && p.Y >= b.Bottom - 2) ShowDock();
            else if (!_hiddenByAutoHide && !overDockArea && !(ContextMenuOpen())) HideDock();
        }

        private bool ContextMenuOpen()
        {
            return _openMenu?.IsOpen == true || Mouse.Captured != null || _preview?.IsVisible == true;
        }

        private void ShowDock()
        {
            _hiddenByAutoHide = false;
            SlideTransform.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        private void HideDock()
        {
            _hiddenByAutoHide = true;
            ResetMagnify();
            SlideTransform.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(Size + 30, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
        }
    }
}
