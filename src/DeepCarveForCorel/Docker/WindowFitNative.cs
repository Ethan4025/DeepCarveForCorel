using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel
{
    /// <summary>
    /// Reads CorelDRAW's window area and fits DeepCarve's windows into it (the rule itself is <see cref="WindowFit"/>).
    /// Win32 only, device pixels only: never WPF Left/Top or SystemParameters.WorkArea (that is the main screen in WPF
    /// units, wrong on a second monitor or a monitor with another scale).
    /// </summary>
    internal static class WindowFitNative
    {
        /// <summary>What was read of CorelDRAW's window, for the area and the log.</summary>
        internal sealed class CorelView
        {
            public ScreenBox Window, Client, Work;
            public int Caption, Dpi;
            public ScreenBox? Area;
            public override string ToString() =>
                "corel=" + Window + " client=" + Client + " caption=" + Caption + " work=" + Work + " dpi=" + Dpi;
        }

        private static IntPtr _main;
        private static DateTime _mainTried = DateTime.MinValue;
        private static readonly Dictionary<IntPtr, bool> _frames = new Dictionary<IntPtr, bool>();

        /// <summary>
        /// CorelDRAW's main (top) window; zero when not known. Read once through CorelDRAW (a COM call) and kept: read
        /// again only when that window is gone, and then at most every 5 s while it cannot be read. So the keeper's timer
        /// does not call CorelDRAW (also not while CorelDRAW's own Print or Export dialogs are open).
        /// </summary>
        internal static IntPtr CorelMain()
        {
            var m = _main;
            if (m != IntPtr.Zero && IsWindow(m)) return m;
            if (m == IntPtr.Zero && (DateTime.UtcNow - _mainTried).TotalSeconds < 5) return IntPtr.Zero;
            _mainTried = DateTime.UtcNow;
            _main = IntPtr.Zero;
            _frames.Clear();
            try
            {
                var main = ToolKit.MainWindow;
                if (main == IntPtr.Zero) return IntPtr.Zero;
                var root = WebHost.Root(main);
                _main = root != IntPtr.Zero ? root : main;
                return _main;
            }
            catch { return IntPtr.Zero; }
        }

        /// <summary>CorelDRAW's window as it is now; null when it is not known, minimized or hidden (then nothing is moved).</summary>
        internal static CorelView ReadCorel() => Read(CorelMain());

        /// <summary>The area DeepCarve's windows must stay in (device pixels); null when CorelDRAW is minimized or not known.</summary>
        internal static ScreenBox? CorelArea() => ReadCorel()?.Area;

        /// <summary>The height of CorelDRAW's area in WPF units at CorelDRAW's DPI; null when it is not known.</summary>
        internal static double? CorelAreaHeightDip()
        {
            var v = ReadCorel();
            if (v?.Area == null) return null;
            return v.Area.Value.H * 96.0 / (v.Dpi > 0 ? v.Dpi : 96);
        }

        // the area of a main window: inside it, below its title bar and caption buttons, inside its monitor's usable area
        private static CorelView Read(IntPtr main)
        {
            if (main == IntPtr.Zero || !IsWindow(main) || !IsWindowVisible(main) || IsIconic(main)) return null;
            if (!GetWindowRect(main, out var wr)) return null;
            var v = new CorelView { Window = Box(wr), Dpi = Dpi(main) };
            if (GetClientRect(main, out var cr))
            {
                var p = new POINT { X = 0, Y = 0 };
                if (ClientToScreen(main, ref p)) v.Client = ScreenBox.Of(p.X, p.Y, cr.Right - cr.Left, cr.Bottom - cr.Top);
            }
            // the caption buttons (minimize, maximize, close). DWM gives them relative to the window; this also covers a
            // program that draws its own title bar inside its client area.
            int caption = int.MinValue;
            try
            {
                if (DwmGetWindowAttribute(main, 5 /* DWMWA_CAPTION_BUTTON_BOUNDS */, out var cb, Marshal.SizeOf(typeof(RECT))) == 0
                    && cb.Bottom > cb.Top && cb.Bottom < v.Window.H / 2)
                    caption = v.Window.T + cb.Bottom;
            }
            catch { }
            if (caption == int.MinValue)
            {
                int c = Metric(4 /* SM_CYCAPTION */, v.Dpi) + Metric(33 /* SM_CYFRAME */, v.Dpi) + Metric(92 /* SM_CXPADDEDBORDER */, v.Dpi);
                caption = v.Window.T + c;
            }
            v.Caption = caption;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(MonitorFromWindow(main, 2 /* MONITOR_DEFAULTTONEAREST */), ref mi)) return null;
            v.Work = Box(mi.rcWork);
            v.Area = WindowFit.Area(v.Window, v.Client, v.Caption, v.Work);
            return v.Area == null ? null : v;
        }

        /// <summary>
        /// Fits a window into CorelDRAW's area (moved in, and made smaller when it does not fit; never smaller than
        /// minDipW x minDipH WPF units). Nothing happens when CorelDRAW is minimized or not known, or when the window is
        /// minimized or maximized. True when the window was moved or sized.
        /// </summary>
        internal static bool FitWindow(IntPtr hwnd, double minDipW, double minDipH, string why) =>
            FitFrom(hwnd, null, minDipW, minDipH, why, null);

        /// <summary>
        /// As <see cref="FitWindow"/>, but fitted from <paramref name="want"/> (the place and size the user or DeepCarve
        /// last chose) instead of from where the window is now: a window made smaller for a small CorelDRAW grows back when
        /// CorelDRAW is made large again. One move (a second one only when the window was sized again by WPF or CorelDRAW,
        /// e.g. for another monitor's scale). <paramref name="beforeSize"/> runs just before the size is changed.
        /// </summary>
        internal static bool FitFrom(IntPtr hwnd, ScreenBox? want, double minDipW, double minDipH, string why, Action beforeSize)
        {
            try
            {
                if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsIconic(hwnd) || IsZoomed(hwnd)) return false;
                var main = CorelMain();
                if (main == IntPtr.Zero || hwnd == main) return false;
                var corel = Read(main);
                if (corel == null || !GetWindowRect(hwnd, out var r)) return false;
                var now = Box(r);
                var from = want != null && !want.Value.Empty ? want.Value : now;
                // the window ends up on CorelDRAW's monitor: its smallest size at that monitor's scale
                int dpi = corel.Dpi;
                var to = WindowFit.Fit(from, corel.Area, WindowFit.Px(minDipW, dpi), WindowFit.Px(minDipH, dpi));
                if (WindowFit.Same(now, to)) return false;
                if (to.W != now.W || to.H != now.H) { try { beforeSize?.Invoke(); } catch { } }
                Move(hwnd, to);
                // sized again on the way (another monitor's scale): fitted once more from where it is now
                if (GetWindowRect(hwnd, out var r2) && !WindowFit.Same(Box(r2), to))
                {
                    int dpi2 = Dpi(hwnd);
                    var again = WindowFit.Fit(Box(r2), corel.Area, WindowFit.Px(minDipW, dpi2), WindowFit.Px(minDipH, dpi2));
                    if (!WindowFit.Same(Box(r2), again)) Move(hwnd, again);
                    to = again;
                }
                Log.Write("fit " + why + ": " + corel + " area=" + corel.Area + " windowDpi=" + Dpi(hwnd) + " from=" + now
                    + (want != null ? " want=" + from : "") + " to=" + to);
                return true;
            }
            catch (Exception ex) { Log.Write("fit " + why + ": not done: " + ex.Message); return false; }
        }

        /// <summary>
        /// Puts a window at this rectangle, made to fit CorelDRAW's area first: one move (see <see cref="FitFrom"/>).
        /// When CorelDRAW's area is not known (minimized), the window is put at the rectangle as it is.
        /// </summary>
        internal static void Place(IntPtr hwnd, ScreenBox want, double minDipW, double minDipH, string why)
        {
            if (hwnd == IntPtr.Zero || want.Empty) return;
            try
            {
                if (CorelArea() == null) { Move(hwnd, want); return; }
                FitFrom(hwnd, want, minDipW, minDipH, why, null);
            }
            catch (Exception ex) { Log.Write("fit " + why + ": not placed: " + ex.Message); }
        }

        /// <summary>The window's rectangle; null when it cannot be read.</summary>
        internal static ScreenBox? Rect(IntPtr hwnd) => hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var r) ? Box(r) : (ScreenBox?)null;

        /// <summary>WPF units to device pixels at this window's DPI.</summary>
        internal static int Px(IntPtr hwnd, double dip) => WindowFit.Px(dip, Dpi(hwnd));

        /// <summary>
        /// True when a docker's top window floats in a window of its own: owned by CorelDRAW (a window without an owner is
        /// a main window) and not CorelDRAW's main window or one of its frame windows (documents and docked dockers live
        /// there). Docked dockers are CorelDRAW's own and are never moved.
        /// </summary>
        internal static bool IsFloatingDocker(IntPtr root, IntPtr main)
        {
            if (root == IntPtr.Zero || main == IntPtr.Zero) return false;
            if (GetWindow(root, 4 /* GW_OWNER */) == IntPtr.Zero) return false;
            return !IsCorelFrame(root, main);
        }

        /// <summary>
        /// The window is CorelDRAW's main window, or one of its frame windows (documents and docked dockers). Asking
        /// CorelDRAW for its frame windows is a COM call, so the answer is kept for each window. When CorelDRAW could not
        /// be asked, the answer is "CorelDRAW's own" (never moved) and it is asked again next time.
        /// </summary>
        internal static bool IsCorelFrame(IntPtr root, IntPtr main)
        {
            if (root == main || root == WebHost.Root(main)) return true;
            if (_frames.TryGetValue(root, out var known) && IsWindow(root)) return known;
            bool frame = false;
            try
            {
                var fw = ToolKit.App.FrameWork;
                try
                {
                    var h = new IntPtr(fw.MainFrameWindow.Handle);
                    if (h != IntPtr.Zero && (root == h || root == WebHost.Root(h))) frame = true;
                }
                catch { }
                if (!frame)
                    foreach (global::Corel.Interop.VGCore.FrameWindow f in fw.FrameWindows)
                    {
                        try
                        {
                            var h = new IntPtr(f.Handle);
                            if (h != IntPtr.Zero && (root == h || root == WebHost.Root(h))) { frame = true; break; }
                        }
                        catch { }
                    }
            }
            catch { return true; }   // not sure: treat it as CorelDRAW's own window (never moved)
            if (_frames.Count > 64)
            {
                var gone = new List<IntPtr>();
                foreach (var k in _frames.Keys) if (!IsWindow(k)) gone.Add(k);
                foreach (var k in gone) _frames.Remove(k);
                if (_frames.Count > 64) _frames.Clear();
            }
            _frames[root] = frame;
            return frame;
        }

        /// <summary>True while a window of this thread is being moved or sized by the user, or the left mouse button is
        /// down (a docker may be dragged by CorelDRAW's own code): windows are then left alone.</summary>
        internal static bool UserMoving(IntPtr main)
        {
            try
            {
                if ((GetAsyncKeyState(0x01 /* VK_LBUTTON */) & 0x8000) != 0) return true;
                var info = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
                uint thread = main != IntPtr.Zero ? GetWindowThreadProcessId(main, IntPtr.Zero) : 0;
                if (GetGUIThreadInfo(thread, ref info) && (info.flags & 0x2 /* GUI_INMOVESIZE */) != 0) return true;
                info = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
                if (GetGUIThreadInfo(GetCurrentThreadId(), ref info) && (info.flags & 0x2) != 0) return true;
            }
            catch { }
            return false;
        }

        internal static bool Showing(IntPtr hwnd) => hwnd != IntPtr.Zero && IsWindow(hwnd) && IsWindowVisible(hwnd) && !IsIconic(hwnd) && !IsZoomed(hwnd);

        internal static bool Exists(IntPtr hwnd) => hwnd != IntPtr.Zero && IsWindow(hwnd);

        internal static bool Minimized(IntPtr hwnd) => hwnd != IntPtr.Zero && IsIconic(hwnd);

        internal static bool Maximized(IntPtr hwnd) => hwnd != IntPtr.Zero && IsZoomed(hwnd);

        internal static ScreenBox? ClientOnScreen(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !GetClientRect(hwnd, out var cr)) return null;
            var p = new POINT();
            return ClientToScreen(hwnd, ref p) ? ScreenBox.Of(p.X, p.Y, cr.Right - cr.Left, cr.Bottom - cr.Top) : (ScreenBox?)null;
        }

        private static void Move(IntPtr hwnd, ScreenBox b) =>
            SetWindowPos(hwnd, IntPtr.Zero, b.L, b.T, b.W, b.H, 0x0004 /* SWP_NOZORDER */ | 0x0010 /* SWP_NOACTIVATE */);

        private static ScreenBox Box(RECT r) => new ScreenBox(r.Left, r.Top, r.Right, r.Bottom);

        // the window's DPI (Windows 10 1607 and later); 96 before that
        private static int Dpi(IntPtr hwnd)
        {
            try { int d = (int)GetDpiForWindow(hwnd); return d > 0 ? d : 96; }
            catch { return 96; }   // EntryPointNotFoundException on older Windows
        }

        private static int Metric(int index, int dpi)
        {
            try { return GetSystemMetricsForDpi(index, (uint)dpi); }
            catch { return GetSystemMetrics(index); }
        }

        // ------------------------------------------------------------------ Win32

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

        [StructLayout(LayoutKind.Sequential)]
        private struct GUITHREADINFO
        {
            public int cbSize; public uint flags;
            public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
            public RECT rcCaret;
        }

        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr processId);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);
    }
}
