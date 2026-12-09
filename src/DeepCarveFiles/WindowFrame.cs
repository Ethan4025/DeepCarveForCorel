using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;
using DeepCarve.Corel;

namespace DeepCarve.Files
{
    /// <summary>
    /// DeepCarve Files without the Windows title bar: the page draws its own top bar (ui\index.html, the "topbar" header,
    /// app.css .app-files) with More, Pin, Minimize and Exit, and asks for the window actions through the bridge
    /// (FilesBridge "window": drag, maximize, minimize, close). Here: WindowChrome takes the caption away but keeps a
    /// normal resizable window (Windows snap, Win+arrows, Alt+F4, the taskbar's minimize and close), and
    /// WM_GETMINMAXINFO keeps a maximized window inside the work area of its own screen (it never covers the taskbar or
    /// spills past the screen edges, on any screen and at any scaling).
    /// </summary>
    public static class WindowFrame
    {
        /// <summary>The band around the page, in DIPs, that resizes the window (the page itself is a separate window,
        /// WebView2, so the edges have to be the WPF window's own). Its outer pixel is a gray line.</summary>
        public const double Edge = 5;

        public static void Attach(Window w)
        {
            // CaptionHeight 0: the page's top bar is the caption (it asks for "drag"). The one-pixel glass frame keeps
            // the shadow Windows draws around windows; the WPF background paints over it.
            WindowChrome.SetWindowChrome(w, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(Edge),
                GlassFrameThickness = new Thickness(1),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false
            });
            w.SourceInitialized += (s, e) =>
            {
                var src = HwndSource.FromHwnd(new WindowInteropHelper(w).Handle);
                src?.AddHook(Hook);
            };
        }

        /// <summary>A window action asked for by the page's top bar. Answers what was done, for the page and the log.</summary>
        public static object Run(Window w, string what)
        {
            switch (what)
            {
                case "drag":
                    // Moves the window the Windows way (snap to the screen edges, drag a maximized window down to restore).
                    // Only while the button is still held: a move started after it was let go would wait for the next click.
                    if (!ButtonDown()) return new { ok = false };
                    if (w.WindowState == WindowState.Minimized) return new { ok = false };
                    var h = new WindowInteropHelper(w).Handle;
                    ReleaseCapture();
                    SendMessage(h, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                    return new { ok = true };
                case "maximize":                  // double-click on the top bar: maximize, or back to its size
                    w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                    return new { ok = true, maximized = w.WindowState == WindowState.Maximized };
                case "minimize":
                    w.WindowState = WindowState.Minimized;
                    return new { ok = true };
                case "close":                     // the same as the old X: Closing runs (the window's place is saved)
                    w.Close();
                    return new { ok = true };
                default:
                    return new { error = "Not a window action: '" + what + "'" };
            }
        }

        private static bool ButtonDown()
        {
            int vk = GetSystemMetrics(SM_SWAPBUTTON) != 0 ? VK_RBUTTON : VK_LBUTTON;
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        // ---- a maximized window fills the work area of its own screen ---------------------------------

        private static IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_WINDOWPOSCHANGING) { ClampMaximized(hwnd, lParam); return IntPtr.Zero; }
            if (msg != WM_GETMINMAXINFO) return IntPtr.Zero;
            try
            {
                var mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                RECT work, screen;
                if (!WorkArea(mon, out work, out screen)) return IntPtr.Zero;
                // read, change the maximized place and size only, write back: WPF's own handler (MinWidth, MinHeight)
                // still runs after this one and keeps its track sizes
                var mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
                mmi.ptMaxPosition.x = work.left - screen.left;   // relative to the screen it maximizes on
                mmi.ptMaxPosition.y = work.top - screen.top;
                mmi.ptMaxSize.x = work.right - work.left;
                mmi.ptMaxSize.y = work.bottom - work.top;
                Marshal.StructureToPtr(mmi, lParam, false);
            }
            catch (Exception ex) { Log.Write("files: maximized size: " + ex.Message); }
            return IntPtr.Zero;                   // not handled: WPF still sets the smallest size
        }

        /// <summary>The work area of a screen; with a taskbar that hides itself (it takes no room) a 2-pixel strip is
        /// kept free on its edge so it still comes up.</summary>
        private static bool WorkArea(IntPtr mon, out RECT work, out RECT screen)
        {
            work = default(RECT); screen = default(RECT);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (mon == IntPtr.Zero || !GetMonitorInfo(mon, ref mi)) return false;
            work = mi.rcWork; screen = mi.rcMonitor;
            if (work.Equals(screen)) AutoHideGap(ref work, screen);
            return true;
        }

        /// <summary>The last word on a maximized window's place and size. Windows reads ptMaxSize against the main
        /// screen and can grow it again on a bigger second screen (it then spills past the edges or covers the
        /// taskbar), so every move or size of a maximized window is held to the work area of the screen it lands on.</summary>
        private static void ClampMaximized(IntPtr hwnd, IntPtr lParam)
        {
            try
            {
                if (!IsZoomed(hwnd)) return;
                var wp = (WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(WINDOWPOS));
                if ((wp.flags & (SWP_NOMOVE | SWP_NOSIZE)) != 0) return;   // a z-order or show change only: leave it
                var target = new RECT { left = wp.x, top = wp.y, right = wp.x + wp.cx, bottom = wp.y + wp.cy };
                RECT work, screen;
                if (!WorkArea(MonitorFromRect(ref target, MONITOR_DEFAULTTONEAREST), out work, out screen)) return;
                int w = work.right - work.left, h = work.bottom - work.top;
                if (wp.x == work.left && wp.y == work.top && wp.cx == w && wp.cy == h) return;
                wp.x = work.left; wp.y = work.top; wp.cx = w; wp.cy = h;
                Marshal.StructureToPtr(wp, lParam, false);
            }
            catch (Exception ex) { Log.Write("files: maximized place: " + ex.Message); }
        }

        private static void AutoHideGap(ref RECT work, RECT screen)
        {
            var abd = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)) };
            if (((int)SHAppBarMessage(ABM_GETSTATE, ref abd) & ABS_AUTOHIDE) == 0) return;
            if (SHAppBarMessage(ABM_GETTASKBARPOS, ref abd) == IntPtr.Zero) { work.bottom -= 2; return; }
            switch (abd.uEdge)
            {
                case ABE_LEFT: work.left += 2; break;
                case ABE_TOP: work.top += 2; break;
                case ABE_RIGHT: work.right -= 2; break;
                default: work.bottom -= 2; break;
            }
        }

        // ---- Windows -----------------------------------------------------------------------------------

        private const int WM_GETMINMAXINFO = 0x0024, WM_WINDOWPOSCHANGING = 0x0046, WM_NCLBUTTONDOWN = 0x00A1, HTCAPTION = 2;
        private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002;
        private const int MONITOR_DEFAULTTONEAREST = 2, SM_SWAPBUTTON = 23, VK_LBUTTON = 0x01, VK_RBUTTON = 0x02;
        private const int ABM_GETSTATE = 4, ABM_GETTASKBARPOS = 5, ABS_AUTOHIDE = 1;
        private const int ABE_LEFT = 0, ABE_TOP = 1, ABE_RIGHT = 2;

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO { public POINT ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }
        [StructLayout(LayoutKind.Sequential)]
        private struct APPBARDATA { public int cbSize; public IntPtr hWnd; public int uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref RECT rc, int flags);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO mi);
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(int msg, ref APPBARDATA data);
    }
}
