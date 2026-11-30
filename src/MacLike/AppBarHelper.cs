using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace MacLike
{
    /// <summary>
    /// Đăng ký cửa sổ là "AppBar" để Windows chừa chỗ (cửa sổ phóng to không đè lên),
    /// và nhận thông báo khi có ứng dụng toàn màn hình để tự ẩn.
    /// </summary>
    internal class AppBarHelper
    {
        private const int ABE_TOP = 1, ABE_BOTTOM = 3;
        private const int ABN_POSCHANGED = 1, ABN_FULLSCREENAPP = 2;

        private readonly Window _window;
        private readonly bool _top;
        private IntPtr _hwnd;
        private int _callbackMsg;
        private bool _registered;
        private double _thicknessDip;
        private HwndSource _source;

        public event Action<bool> FullscreenChanged;

        public AppBarHelper(Window window, bool top)
        {
            _window = window;
            _top = top;
        }

        public void Register(double thicknessDip)
        {
            _thicknessDip = thicknessDip;
            _hwnd = new WindowInteropHelper(_window).Handle;
            if (_hwnd == IntPtr.Zero) return;
            if (!_registered)
            {
                _callbackMsg = Native.RegisterWindowMessage("MacLikeAppBar_" + (_top ? "Top" : "Bottom"));
                var abd = NewData();
                abd.uCallbackMessage = _callbackMsg;
                Native.SHAppBarMessage(Native.ABM_NEW, ref abd);
                _registered = true;
                _source = HwndSource.FromHwnd(_hwnd);
                _source.AddHook(WndProc);
            }
            SetPos();
        }

        public void Unregister()
        {
            if (!_registered) return;
            var abd = NewData();
            Native.SHAppBarMessage(Native.ABM_REMOVE, ref abd);
            _registered = false;
            _source?.RemoveHook(WndProc);
        }

        public void ReRegister()
        {
            if (_hwnd == IntPtr.Zero) return;
            _registered = false;
            _source?.RemoveHook(WndProc);
            Register(_thicknessDip);
        }

        private Native.APPBARDATA NewData()
        {
            return new Native.APPBARDATA { cbSize = Marshal.SizeOf(typeof(Native.APPBARDATA)), hWnd = _hwnd };
        }

        private void SetPos()
        {
            var screen = System.Windows.Forms.Screen.PrimaryScreen.Bounds; // pixel vật lý
            double scale = VisualTreeHelper.GetDpi(_window).DpiScaleY;
            int px = (int)Math.Ceiling(_thicknessDip * scale);

            var abd = NewData();
            abd.uEdge = _top ? ABE_TOP : ABE_BOTTOM;
            abd.rc.left = screen.Left;
            abd.rc.right = screen.Right;
            if (_top) { abd.rc.top = screen.Top; abd.rc.bottom = screen.Top + px; }
            else { abd.rc.bottom = screen.Bottom; abd.rc.top = screen.Bottom - px; }

            Native.SHAppBarMessage(Native.ABM_QUERYPOS, ref abd);
            if (_top) abd.rc.bottom = abd.rc.top + px;
            else abd.rc.top = abd.rc.bottom - px;
            Native.SHAppBarMessage(Native.ABM_SETPOS, ref abd);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_registered && msg == _callbackMsg)
            {
                switch (wParam.ToInt32())
                {
                    case ABN_POSCHANGED:
                        SetPos();
                        break;
                    case ABN_FULLSCREENAPP:
                        FullscreenChanged?.Invoke(lParam != IntPtr.Zero);
                        break;
                }
            }
            return IntPtr.Zero;
        }
    }
}
