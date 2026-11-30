using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MacLike
{
    /// <summary>
    /// 3 nút đỏ‑vàng‑xanh kiểu macOS, nổi lên góc trái thanh tiêu đề của cửa sổ đang dùng.
    /// Không sửa file hệ thống: đây là một cửa sổ nhỏ trong suốt bám theo cửa sổ đích.
    /// </summary>
    internal class TrafficLightsWindow : Window
    {
        // ---------- Win32 ----------
        private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr hmod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Native.RECT rect, int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO { public int cbSize; public Native.RECT rcMonitor, rcWork; public uint dwFlags; }

        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003, EVENT_SYSTEM_MOVESIZESTART = 0x000A, EVENT_SYSTEM_MOVESIZEEND = 0x000B,
            EVENT_SYSTEM_MINIMIZESTART = 0x0016, EVENT_SYSTEM_MINIMIZEEND = 0x0017,
            EVENT_OBJECT_DESTROY = 0x8001, EVENT_OBJECT_HIDE = 0x8003, EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        private const uint WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
        private const int GWL_STYLE = -16;
        private const long WS_CAPTION = 0x00C00000, WS_SYSMENU = 0x00080000;
        private const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        private static readonly IntPtr HWND_TOPMOST = new(-1);
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const uint SC_MAXIMIZE = 0xF030, SC_RESTORE = 0xF120, WM_SYSCOMMAND = 0x0112;

        private readonly WinEventProc _proc;   // giữ tham chiếu để GC không thu hồi
        private IntPtr _hookFg, _hookLoc, _hookMin, _hookMove, _hookObj;
        private IntPtr _hwnd, _target;
        private readonly int _ownPid = Environment.ProcessId;
        private readonly StackPanel _buttons;
        private readonly TextBlock[] _glyphs = new TextBlock[3];

        public TrafficLightsWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;

            _buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2), Background = Brushes.Transparent };
            _buttons.Children.Add(MakeButton(0, "#FF5F57", "#E0443E", "×", "Đóng", CloseTarget));
            _buttons.Children.Add(MakeButton(1, "#FEBC2E", "#DEA123", "−", "Thu nhỏ", MinimizeTarget));
            _buttons.Children.Add(MakeButton(2, "#28C840", "#1AAB29", "+", "Phóng to / Khôi phục", ZoomTarget));
            _buttons.MouseEnter += (s, e) => { foreach (var g in _glyphs) g.Visibility = Visibility.Visible; };
            _buttons.MouseLeave += (s, e) => { foreach (var g in _glyphs) g.Visibility = Visibility.Hidden; };
            Content = _buttons;

            _proc = OnWinEvent;
            SourceInitialized += (s, e) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                Native.MakeToolWindow(_hwnd, noActivate: true);
                uint f = WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS;
                _hookFg = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, f);
                _hookMove = SetWinEventHook(EVENT_SYSTEM_MOVESIZESTART, EVENT_SYSTEM_MOVESIZEEND, IntPtr.Zero, _proc, 0, 0, f);
                _hookMin = SetWinEventHook(EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, _proc, 0, 0, f);
                _hookObj = SetWinEventHook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_HIDE, IntPtr.Zero, _proc, 0, 0, f);
                _hookLoc = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _proc, 0, 0, f);
            };
            Closed += (s, e) =>
            {
                foreach (var h in new[] { _hookFg, _hookLoc, _hookMin, _hookMove, _hookObj })
                    if (h != IntPtr.Zero) UnhookWinEvent(h);
            };
            Loaded += (s, e) => { Hide(); Retarget(Native.GetForegroundWindow()); };
        }

        private FrameworkElement MakeButton(int i, string fill, string stroke, string glyph, string tip, Action click)
        {
            var circle = new Ellipse
            {
                Width = 12, Height = 12,
                Fill = (Brush)new BrushConverter().ConvertFromString(fill),
                Stroke = (Brush)new BrushConverter().ConvertFromString(stroke),
                StrokeThickness = 0.6
            };
            _glyphs[i] = new TextBlock
            {
                Text = glyph, FontSize = i == 0 ? 12 : 11, FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xA0, 0x40, 0x10, 0x00)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -2, 0, 0), Visibility = Visibility.Hidden, IsHitTestVisible = false
            };
            var g = new Grid { Width = 12, Height = 12, Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0), Background = Brushes.Transparent, ToolTip = tip };
            g.Children.Add(circle);
            g.Children.Add(_glyphs[i]);
            g.MouseLeftButtonDown += (s, e) => { circle.Opacity = 0.7; e.Handled = true; };
            g.MouseLeftButtonUp += (s, e) => { circle.Opacity = 1; e.Handled = true; click(); };
            g.MouseLeave += (s, e) => circle.Opacity = 1;
            return g;
        }

        // ---------- Hành động ----------
        private void CloseTarget()
        {
            if (_target != IntPtr.Zero) Native.PostMessage(_target, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        private void MinimizeTarget()
        {
            if (_target == IntPtr.Zero) return;
            Native.ShowWindow(_target, Native.SW_MINIMIZE);
            Hide();
        }

        private void ZoomTarget()
        {
            if (_target == IntPtr.Zero) return;
            Native.PostMessage(_target, WM_SYSCOMMAND, (IntPtr)(IsZoomed(_target) ? SC_RESTORE : SC_MAXIMIZE), IntPtr.Zero);
        }

        // ---------- Theo dõi cửa sổ ----------
        private void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || idChild != 0) return; // chỉ quan tâm chính cửa sổ (OBJID_WINDOW)
            try
            {
                switch (ev)
                {
                    case EVENT_SYSTEM_FOREGROUND:
                    case EVENT_SYSTEM_MINIMIZEEND:
                        Retarget(hwnd);
                        break;
                    case EVENT_SYSTEM_MINIMIZESTART:
                    case EVENT_OBJECT_DESTROY:
                    case EVENT_OBJECT_HIDE:
                        if (hwnd == _target) { _target = IntPtr.Zero; Hide(); }
                        break;
                    case EVENT_SYSTEM_MOVESIZESTART:
                    case EVENT_SYSTEM_MOVESIZEEND:
                    case EVENT_OBJECT_LOCATIONCHANGE:
                        if (hwnd == _target) Follow();
                        break;
                }
            }
            catch (Exception ex) { App.Log(ex); }
        }

        private void Retarget(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == _ownPid) return; // bấm vào Dock/menu của MacLike -> giữ nguyên
            _target = Eligible(hwnd) ? hwnd : IntPtr.Zero;
            Follow();
        }

        private static bool Eligible(IntPtr hwnd)
        {
            if (!Native.IsAltTabWindow(hwnd) || Native.IsIconic(hwnd)) return false;
            var sb = new System.Text.StringBuilder(64);
            GetClassName(hwnd, sb, 64);
            string cls = sb.ToString();
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow") return false;
            if (Config.Current.TrafficLightsExclude != null)
            {
                string exe = System.IO.Path.GetFileName(Native.GetProcessPath(GetPid(hwnd)) ?? "");
                foreach (var x in Config.Current.TrafficLightsExclude)
                    if (string.Equals(x, exe, StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        private static uint GetPid(IntPtr hwnd) { Native.GetWindowThreadProcessId(hwnd, out uint pid); return pid; }

        private void Follow()
        {
            if (_target == IntPtr.Zero || !IsWindow(_target) || Native.IsIconic(_target) || !Native.IsWindowVisible(_target))
            {
                Hide();
                return;
            }
            if (DwmGetWindowAttribute(_target, DWMWA_EXTENDED_FRAME_BOUNDS, out Native.RECT r, Marshal.SizeOf<Native.RECT>()) != 0) return;

            // Ẩn khi cửa sổ toàn màn hình (game, video) và không có thanh tiêu đề
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            GetMonitorInfo(MonitorFromWindow(_target, 2), ref mi);
            long style = Native.GetWindowLongPtr(_target, GWL_STYLE).ToInt64();
            bool coversMonitor = r.left <= mi.rcMonitor.left && r.top <= mi.rcMonitor.top && r.right >= mi.rcMonitor.right && r.bottom >= mi.rcMonitor.bottom;
            if (coversMonitor && (style & WS_CAPTION) != WS_CAPTION) { Hide(); return; }

            double scale = GetDpiForWindow(_target) / 96.0;
            if (scale <= 0) scale = 1;
            // Thanh tiêu đề chuẩn Windows 10 cao ~31px ở 100% -> nút 12px đặt cách trên 9px là vừa giữa
            int x = r.left + (int)(10 * scale);
            int y = r.top + (int)(9 * scale);

            if (!IsVisible) Show();
            SetWindowPos(_hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
    }
}
