using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacLike
{
    /// <summary>
    /// Khung xem trước cửa sổ (ảnh trực tiếp qua DWM thumbnail) hiện phía trên icon Dock.
    /// Dùng cửa sổ không "layered" vì DWM không vẽ thumbnail lên cửa sổ AllowsTransparency.
    /// </summary>
    internal class PreviewWindow : Window
    {
        // ---------- DWM ----------
        [StructLayout(LayoutKind.Sequential)]
        private struct DWM_THUMBNAIL_PROPERTIES
        {
            public int dwFlags;
            public Native.RECT rcDestination;
            public Native.RECT rcSource;
            public byte opacity;
            [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
            [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PSIZE { public int x, y; }

        [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES props);
        [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out PSIZE size);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr rgn, bool redraw);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);

        private const int DWM_TNP_RECTDESTINATION = 0x1, DWM_TNP_OPACITY = 0x4, DWM_TNP_VISIBLE = 0x8, DWM_TNP_SOURCECLIENTAREAONLY = 0x10;

        private class Card
        {
            public AppWindow Win;
            public Border Placeholder;
            public IntPtr Thumb;
        }

        private readonly List<Card> _cards = new();
        private IntPtr _hwnd;
        private Point _anchor;
        private string _appName;

        /// <summary>Khoá nhận diện nhóm cửa sổ đang hiển thị (để không dựng lại khi rê trên cùng icon).</summary>
        public object CurrentKey { get; private set; }

        public PreviewWindow()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
            FontSize = 12;
            SourceInitialized += (s, e) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                Native.MakeToolWindow(_hwnd, noActivate: true);
            };
            // Không gọi SetWindowRgn trong SizeChanged: nó gây WM_WINDOWPOSCHANGED -> SizeChanged -> ... (vòng lặp treo máy)
            Closed += (s, e) => ClearThumbs();
        }

        public void ShowFor(object key, string appName, List<AppWindow> windows, Point anchorDip)
        {
            CurrentKey = key;
            _anchor = anchorDip;
            _appName = appName;
            _hwnd = new WindowInteropHelper(this).EnsureHandle();
            ClearThumbs();

            var wins = windows.Where(w => IsWindow(w.Handle)).Take(8).ToList();
            if (wins.Count == 0) { HidePreview(); return; }

            bool dark = Config.Current.DarkMode;
            var fg = dark ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
            Background = new SolidColorBrush(dark ? Color.FromRgb(0x2C, 0x2C, 0x2E) : Color.FromRgb(0xF2, 0xF2, 0xF4));
            Foreground = fg;

            // Thu nhỏ khung nếu nhiều cửa sổ để vừa màn hình
            double maxW = 230, maxH = 150;
            double avail = SystemParameters.PrimaryScreenWidth - 60;
            if (wins.Count * (maxW + 20) > avail)
            {
                double k = avail / (wins.Count * (maxW + 20));
                maxW *= k; maxH *= k;
            }

            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6) };
            foreach (var w in wins)
            {
                var card = new Card { Win = w };
                double tw = maxW, th = maxH * 0.75;
                if (DwmRegisterThumbnail(_hwnd, w.Handle, out IntPtr thumb) == 0)
                {
                    card.Thumb = thumb;
                    if (DwmQueryThumbnailSourceSize(thumb, out PSIZE sz) == 0 && sz.x > 0 && sz.y > 0)
                    {
                        double scale = Math.Min(maxW / sz.x, maxH / sz.y);
                        tw = Math.Max(60, sz.x * scale);
                        th = Math.Max(40, sz.y * scale);
                    }
                }
                row.Children.Add(BuildCard(card, tw, th, fg, dark));
                _cards.Add(card);
            }

            Content = new Border
            {
                Child = row,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                BorderBrush = new SolidColorBrush(dark ? Color.FromArgb(0x50, 255, 255, 255) : Color.FromArgb(0x30, 0, 0, 0))
            };

            if (!IsVisible) Show();
            UpdateLayout();
            Reposition();
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { ApplyRegion(); UpdateThumbs(); }
                catch (Exception ex) { App.Log(ex); }
            }), DispatcherPriority.Background);
        }

        private FrameworkElement BuildCard(Card card, double tw, double th, Brush fg, bool dark)
        {
            var title = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(card.Win.Title) ? _appName : card.Win.Title,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = fg
            };
            var close = new Button
            {
                Content = "✕", Width = 20, Height = 20, Padding = new Thickness(0), FontSize = 11,
                Cursor = Cursors.Hand, Foreground = fg, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                ToolTip = "Đóng cửa sổ", Visibility = Visibility.Hidden
            };
            close.Click += async (s, e) =>
            {
                e.Handled = true;
                Native.PostMessage(card.Win.Handle, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                await Task.Delay(350);
                var left = _cards.Select(c => c.Win).Where(w => IsWindow(w.Handle) && Native.IsWindowVisible(w.Handle)).ToList();
                if (left.Count == 0) HidePreview();
                else ShowFor(CurrentKey, _appName, left, _anchor);
            };

            var header = new DockPanel { Margin = new Thickness(2, 0, 0, 6), Width = tw };
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            header.Children.Add(title);

            card.Placeholder = new Border { Width = tw, Height = th, Background = Brushes.Transparent };
            if (card.Thumb == IntPtr.Zero)
            {
                // Không lấy được ảnh -> hiện icon app
                card.Placeholder.Child = new Image { Source = IconCache.Get(card.Win.ExePath, 128), Width = 64, Height = 64 };
            }

            var stack = new StackPanel();
            stack.Children.Add(header);
            stack.Children.Add(card.Placeholder);

            var hover = new SolidColorBrush(dark ? Color.FromArgb(0x26, 255, 255, 255) : Color.FromArgb(0x14, 0, 0, 0));
            var box = new Border
            {
                Child = stack, Padding = new Thickness(8), Margin = new Thickness(3),
                CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand
            };
            box.MouseEnter += (s, e) => { box.Background = hover; close.Visibility = Visibility.Visible; };
            box.MouseLeave += (s, e) => { box.Background = Brushes.Transparent; close.Visibility = Visibility.Hidden; };
            box.MouseLeftButtonUp += (s, e) =>
            {
                if (e.OriginalSource is DependencyObject d && IsInside(d, close)) return;
                HidePreview();
                RunningApps.Activate(card.Win.Handle);
            };
            return box;
        }

        private static bool IsInside(DependencyObject d, DependencyObject parent)
        {
            while (d != null)
            {
                if (d == parent) return true;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        private void Reposition()
        {
            double w = ActualWidth, h = ActualHeight;
            double left = _anchor.X - w / 2;
            left = Math.Max(8, Math.Min(left, SystemParameters.PrimaryScreenWidth - w - 8));
            Left = left;
            Top = Math.Max(MenuBarWindow.BarHeight + 4, _anchor.Y - h);
        }

        private int _rgnW, _rgnH;
        private bool _inRegion;

        private void ApplyRegion()
        {
            if (_inRegion || _hwnd == IntPtr.Zero || ActualWidth <= 0) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            int w = (int)Math.Round(ActualWidth * dpi.DpiScaleX), h = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
            if (w == _rgnW && h == _rgnH) return;   // chỉ đặt lại khi kích thước thật sự đổi
            _rgnW = w; _rgnH = h;
            int r = (int)(24 * dpi.DpiScaleX);
            _inRegion = true;
            try { SetWindowRgn(_hwnd, CreateRoundRectRgn(0, 0, w + 1, h + 1, r, r), false); }
            finally { _inRegion = false; }
        }

        private void UpdateThumbs()
        {
            if (!IsVisible) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            foreach (var c in _cards)
            {
                if (c.Thumb == IntPtr.Zero || c.Placeholder == null || !c.Placeholder.IsLoaded) continue;
                Point p;
                try { p = c.Placeholder.TransformToAncestor(this).Transform(new Point(0, 0)); }
                catch { continue; }
                var props = new DWM_THUMBNAIL_PROPERTIES
                {
                    dwFlags = DWM_TNP_RECTDESTINATION | DWM_TNP_VISIBLE | DWM_TNP_OPACITY | DWM_TNP_SOURCECLIENTAREAONLY,
                    opacity = 255,
                    fVisible = true,
                    fSourceClientAreaOnly = false,
                    rcDestination = new Native.RECT
                    {
                        left = (int)(p.X * dpi.DpiScaleX),
                        top = (int)(p.Y * dpi.DpiScaleY),
                        right = (int)((p.X + c.Placeholder.ActualWidth) * dpi.DpiScaleX),
                        bottom = (int)((p.Y + c.Placeholder.ActualHeight) * dpi.DpiScaleY)
                    }
                };
                DwmUpdateThumbnailProperties(c.Thumb, ref props);
            }
        }

        private void ClearThumbs()
        {
            foreach (var c in _cards)
                if (c.Thumb != IntPtr.Zero) DwmUnregisterThumbnail(c.Thumb);
            _cards.Clear();
        }

        public void HidePreview()
        {
            CurrentKey = null;
            _rgnW = _rgnH = 0;
            ClearThumbs();
            Hide();
        }
    }
}
