using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The DeepCarve window's own floating window (owner, 2026-12-07: "for the popout window I do not want it to be able
    /// to be docked. It should just float."). CorelDRAW's UI config has no way to make a docker float-only (a dockerData
    /// has no float or dock setting, and FrameWork only shows, hides and adds dockers), so the window is no longer a
    /// docker: it is a WPF tool window titled "DeepCarve" that holds the same <see cref="WindowDocker"/> page.
    ///
    /// Its owner is CorelDRAW's main window: it stays above CorelDRAW (not above other programs), hides when CorelDRAW is
    /// minimized and is closed by Windows when CorelDRAW closes. It is not in the taskbar and does not take the keyboard
    /// when it is shown. It can be resized. Its place and size are remembered on this PC. It always stays inside
    /// CorelDRAW's window, below CorelDRAW's title bar and above the taskbar (2026-12-09, WindowFit and FloatKeeper): when
    /// placed, when the user ends a move or resize, and when CorelDRAW's window is moved, sized, maximized or restored. Its X only hides it (the page keeps its browser until CorelDRAW closes). While
    /// CorelDRAW is busy with a dialog (its main window is disabled), this window is disabled too.
    /// One window per CorelDRAW; everything goes through the static calls (WindowDocker.Show / Hide / Toggle / IsShown).
    /// </summary>
    internal sealed class WindowFloat : System.Windows.Window
    {
        private static WindowFloat _win;
        private static bool _restoreTried;
        private static bool _ended;            // closed for good (CorelDRAW is closing): nothing is told or opened again

        /// <summary>True once the window was closed for good (CorelDRAW is closing).</summary>
        internal static bool Ended => _ended;

        /// <summary>The page this window shows.</summary>
        internal readonly WindowDocker Page;

        private IntPtr _owner;
        private DispatcherTimer _enableTimer;
        // the place the user (or the first placing) chose, before it was fitted into CorelDRAW's window: remembered, and
        // fitted again from it, so a window made smaller for a small CorelDRAW grows back (FloatKeeper)
        private ScreenBox? _want;

        private WindowFloat()
        {
            Title = "DeepCarve";
            WindowStyle = WindowStyle.ToolWindow;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.CanResize;
            ShowActivated = false;                 // shown from the toolbar or a menu: CorelDRAW keeps the keyboard
            WindowStartupLocation = WindowStartupLocation.Manual;
            Background = Brushes.White;
            Width = 340; Height = 640;
            MinWidth = 280; MinHeight = 280;       // the page is usable from 280 px wide (build plan C2)
            Page = new WindowDocker(ToolKit.App);
            Content = Page;

            _owner = OwnerWindow();
            if (_owner != IntPtr.Zero) new WindowInteropHelper(this).Owner = _owner;
            else Log.Write("window: CorelDRAW's window is not known; the DeepCarve window floats without it");

            SourceInitialized += (s, e) =>
            {
                try
                {
                    var hwnd = new WindowInteropHelper(this).Handle;
                    HwndSource.FromHwnd(hwnd)?.AddHook(Hook);
                    Place(hwnd);
                }
                catch (Exception ex) { Log.Write("window: not placed: " + ex.Message); }
            };
            // the X (or Alt+F4) only hides it; Windows closes it for good when CorelDRAW closes
            Closing += (s, e) =>
            {
                e.Cancel = true;
                if (OwnerUp()) Hide(true);
                else { SavePlace(); base.Hide(); } // CorelDRAW itself is closing: "it was open" is kept for the next start
            };
            Closed += (s, e) =>
            {
                _ended = true;
                StopEnableMirror();
                if (_win == this) _win = null;
                try { Page.LetGo(); } catch (Exception ex) { Log.Write("window: not let go: " + ex.Message); }
                // nobody is told: CorelDRAW is closing, and its menus must not be called now
            };
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible) { StartEnableMirror(); FloatKeeper.Track(this, Handle, MinWidth, MinHeight, true, "DeepCarve window", _want); }
                else { StopEnableMirror(); FloatKeeper.Untrack(this); }
            };
        }

        // ------------------------------------------------------------------ showing and hiding

        /// <summary>True while the window is on screen. False while CorelDRAW is minimized (Windows hides it with CorelDRAW,
        /// so the toolbar button and the check marks show Off then; "it was open" is not changed); it comes back with CorelDRAW.</summary>
        internal static bool Shown => _win != null && _win.Visibility == Visibility.Visible;

        /// <summary>Shows the window (made the first time). <paramref name="byUser"/>: remembered for the next CorelDRAW start.</summary>
        internal static void Open(bool byUser)
        {
            if (_ended) return;
            try
            {
                if (_win == null) _win = new WindowFloat();
                if (_win.Visibility != Visibility.Visible)
                {
                    _win.Show();
                    // opened by the user (or at start): what it missed comes now, even with the Text tool in hand
                    WindowWatch.Shown();
                }
                if (byUser) ToolSettings.RememberFlag(WindowSettings.OpenKey, true);
            }
            catch (Exception ex) { Log.Write("window: not shown: " + ex.Message); }
            WindowDocker.RaiseVisible();
        }

        /// <summary>Hides the window (it keeps its page). <paramref name="byUser"/>: remembered for the next CorelDRAW start.</summary>
        internal static void Close(bool byUser)
        {
            try { _win?.Hide(byUser); }
            catch (Exception ex) { Log.Write("window: not hidden: " + ex.Message); }
            WindowDocker.RaiseVisible();
        }

        private void Hide(bool byUser)
        {
            SavePlace();
            base.Hide();
            if (byUser) ToolSettings.RememberFlag(WindowSettings.OpenKey, false);
            WindowDocker.RaiseVisible();
        }

        /// <summary>
        /// Once per CorelDRAW, when the DeepCarve Tools toolbar first loads: the window comes back when it was open when
        /// CorelDRAW last closed (as CorelDRAW did for the docker). A few seconds later, so CorelDRAW has finished starting.
        /// </summary>
        internal static void RestoreOnce(Dispatcher dispatcher)
        {
            if (_restoreTried || dispatcher == null) return;
            _restoreTried = true;
            if (!ToolSettings.Flag(WindowSettings.OpenKey, false)) return;
            var t = new DispatcherTimer(DispatcherPriority.ApplicationIdle, dispatcher) { Interval = TimeSpan.FromSeconds(3) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                if (!Shown) { Log.Write("window: opened again (it was open when CorelDRAW closed)"); Open(false); }
            };
            t.Start();
        }

        // ------------------------------------------------------------------ CorelDRAW's window

        private static IntPtr OwnerWindow()
        {
            var main = ToolKit.MainWindow;
            if (main == IntPtr.Zero) return IntPtr.Zero;
            var root = WebHost.Root(main);
            return root != IntPtr.Zero ? root : main;
        }

        // while CorelDRAW's main window is disabled (one of its dialogs, or a DeepCarve dialog, is open) this window is
        // disabled too, so nothing is changed behind the dialog. Checked twice a second, only while the window shows.
        private void StartEnableMirror()
        {
            if (_owner == IntPtr.Zero || _enableTimer != null) return;
            _enableTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(500) };
            _enableTimer.Tick += (s, e) =>
            {
                try
                {
                    var hwnd = new WindowInteropHelper(this).Handle;
                    if (hwnd == IntPtr.Zero || !IsWindow(_owner)) return;
                    bool want = IsWindowEnabled(_owner);
                    if (IsWindowEnabled(hwnd) != want) EnableWindow(hwnd, want);
                }
                catch { }
            };
            _enableTimer.Start();
        }

        private void StopEnableMirror()
        {
            if (_enableTimer == null) return;
            _enableTimer.Stop();
            _enableTimer = null;
            try { var hwnd = new WindowInteropHelper(this).Handle; if (hwnd != IntPtr.Zero && !IsWindowEnabled(hwnd)) EnableWindow(hwnd, true); } catch { }
        }

        // ------------------------------------------------------------------ place and size (this PC only)

        private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // crash review 2026-12-09: inside the window's own messages: never an error out of here
            try
            {
                if (msg == 0x0232 /* WM_EXITSIZEMOVE */)
                {
                    // a move or resize ended: that is the wanted place now; back inside CorelDRAW's window (below its title
                    // bar, above the taskbar), then the wanted place is remembered
                    if (!FloatKeeper.FitNow(this, "moved"))
                    {
                        _want = null;
                        WindowFitNative.FitWindow(hwnd, MinWidth, MinHeight, "DeepCarve window moved");
                    }
                    SavePlace();
                }
                else if (msg == 0x0002 /* WM_DESTROY */) _ended = true;   // before the page's own visibility news
            }
            catch (Exception ex) { Log.Write("window: a move was not followed: " + ex.Message); }
            return IntPtr.Zero;
        }

        private IntPtr Handle() { try { return new WindowInteropHelper(this).Handle; } catch { return IntPtr.Zero; } }

        // the remembered place, or by CorelDRAW's right side the first time; then made to fit inside CorelDRAW's window
        // (below its title bar and caption buttons, above the taskbar: WindowFit). Only when CorelDRAW's window cannot be
        // read (not known, or minimized) the old rule is used: never a place no screen shows.
        private void Place(IntPtr hwnd)
        {
            var r = ParsePlace(ToolSettings.Text(WindowSettings.PlaceKey));
            if (WindowFitNative.CorelArea() is ScreenBox area)
            {
                if (r == null)
                {
                    if (!GetWindowRect(hwnd, out var cur)) return;
                    int cw = cur.Right - cur.Left, ch = cur.Bottom - cur.Top;
                    r = new[] { area.R - cw - 60, area.T + 140, cw, ch };   // by CorelDRAW's right side, under its toolbars
                }
                _want = ScreenBox.Of(r[0], r[1], r[2], r[3]);
                WindowFitNative.Place(hwnd, _want.Value, MinWidth, MinHeight, "DeepCarve window placed");
                return;
            }
            if (r != null && OnScreen(r[0], r[1], r[2]))
            {
                // a size kept from a taller or wider screen is made to fit the screen the title bar is on now
                var work = WorkArea(r[0], r[1], r[2]);
                if (work != null) r = FitPlace(r[0], r[1], r[2], r[3], work[0], work[1], work[2], work[3]);
                SetWindowPos(hwnd, IntPtr.Zero, r[0], r[1], r[2], r[3], SWP_NOZORDER | SWP_NOACTIVATE);
                return;
            }
            if (_owner == IntPtr.Zero || !GetWindowRect(_owner, out var main) || !GetWindowRect(hwnd, out var me)) return;
            int w = me.Right - me.Left, h = me.Bottom - me.Top;
            int x = main.Right - w - 60, y = main.Top + 170;
            if (OnScreen(x, y, w)) SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        private void SavePlace()
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd) || WindowState != WindowState.Normal) return;
                // the wanted place (not the one it was fitted to, which may be smaller for a small CorelDRAW for now)
                var want = FloatKeeper.WantOf(this);
                if (want == null)
                {
                    if (!GetWindowRect(hwnd, out var now)) return;
                    want = new ScreenBox(now.Left, now.Top, now.Right, now.Bottom);
                }
                var r = want.Value;
                _want = r;
                var text = FormatPlace(r.L, r.T, r.W, r.H);
                if (text != null) ToolSettings.RememberText(WindowSettings.PlaceKey, text);
            }
            catch (Exception ex) { Log.Write("window: place not remembered: " + ex.Message); }
        }

        /// <summary>"x,y,width,height" in screen pixels; null for sizes no window has.</summary>
        internal static string FormatPlace(int x, int y, int w, int h)
        {
            if (w < 50 || h < 50 || w > 20000 || h > 20000) return null;
            return string.Join(",", new[] { x, y, w, h }.Select(v => v.ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>The remembered place: x, y, width, height; null when it is missing or not four sensible numbers.</summary>
        internal static int[] ParsePlace(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var parts = text.Split(',');
            if (parts.Length != 4) return null;
            var v = new int[4];
            for (int i = 0; i < 4; i++)
                if (!int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i])) return null;
            if (v[2] < 50 || v[3] < 50 || v[2] > 20000 || v[3] > 20000) return null;
            return v;
        }

        /// <summary>True when the title bar strip of a window at x, y and this wide is mostly on a screen's work area.</summary>
        internal static bool TitleOnScreen(int x, int y, int w, int workLeft, int workTop, int workRight, int workBottom)
        {
            int left = Math.Max(x, workLeft), right = Math.Min(x + w, workRight);
            return right - left >= Math.Min(120, w) && y >= workTop && y + 24 <= workBottom;
        }

        /// <summary>x, y, width, height made to fit a screen's work area: no bigger than it (never under 280 x 280), and
        /// moved in so the right and bottom edges show.</summary>
        internal static int[] FitPlace(int x, int y, int w, int h, int workLeft, int workTop, int workRight, int workBottom)
        {
            w = Math.Max(280, Math.Min(w, workRight - workLeft));
            h = Math.Max(280, Math.Min(h, workBottom - workTop));
            if (x + w > workRight) x = Math.Max(workLeft, workRight - w);
            if (y + h > workBottom) y = Math.Max(workTop, workBottom - h);
            return new[] { x, y, w, h };
        }

        // the work area (left, top, right, bottom) of the screen a title bar strip is on; null when none
        private static int[] WorkArea(int x, int y, int w)
        {
            var strip = new RECT { Left = x, Top = y, Right = x + w, Bottom = y + 24 };
            var mon = MonitorFromRect(ref strip, 0 /* MONITOR_DEFAULTTONULL */);
            if (mon == IntPtr.Zero) return null;
            var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(mon, ref info)) return null;
            return new[] { info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom };
        }

        // CorelDRAW's window is still there and showing: a close of this window is then the user's own (X or Alt+F4)
        private bool OwnerUp()
        {
            try { return _owner == IntPtr.Zero || (IsWindow(_owner) && IsWindowVisible(_owner)); }
            catch { return true; }
        }

        private static bool OnScreen(int x, int y, int w)
        {
            var strip = new RECT { Left = x, Top = y, Right = x + w, Bottom = y + 24 };
            var mon = MonitorFromRect(ref strip, 0 /* MONITOR_DEFAULTTONULL */);
            if (mon == IntPtr.Zero) return false;
            var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(mon, ref info)) return false;
            return TitleOnScreen(x, y, w, info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom);
        }

        // ------------------------------------------------------------------ Win32

        private const uint SWP_NOSIZE = 0x0001, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref RECT rect, uint flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr hWnd, bool enable);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    }
}
