using System;
using System.Globalization;

namespace DeepCarve.Corel
{
    /// <summary>A screen rectangle in device pixels: left, top, right, bottom (right and bottom not included).</summary>
    internal struct ScreenBox
    {
        public int L, T, R, B;

        public ScreenBox(int l, int t, int r, int b) { L = l; T = t; R = r; B = b; }

        public int W => R - L;
        public int H => B - T;
        public bool Empty => R <= L || B <= T;

        public static ScreenBox Of(int x, int y, int w, int h) => new ScreenBox(x, y, x + w, y + h);

        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "{0},{1} {2}x{3}", L, T, W, H);
    }

    /// <summary>
    /// The one rule for every window DeepCarve floats or opens (owner, 2026-12-09: the dockers must not go over CorelDRAW's
    /// close and minimize buttons or the bar at the bottom of the screen, only over the artboard and CorelDRAW's buttons).
    /// A window must stay inside CorelDRAW's own window area: below CorelDRAW's title bar (never over its minimize,
    /// maximize and close buttons) and above the Windows taskbar (inside the usable area of CorelDRAW's monitor).
    /// Pure: no Win32 here (WindowFitNative reads the rectangles), so tools\check-build.ps1 checks it (WindowFitSelfTest).
    /// Everything is in device pixels.
    /// </summary>
    internal static class WindowFit
    {
        /// <summary>An area smaller than this (wide or high) is not used: something is wrong with the rectangles read.</summary>
        internal const int SmallestArea = 120;

        /// <summary>
        /// The area a DeepCarve window must stay in: CorelDRAW's window inside (client) area, below its title bar and its
        /// caption buttons, cut to the usable area of CorelDRAW's monitor (the screen minus the taskbar). Null when that
        /// is empty or too small (CorelDRAW off screen, or the rectangles are not sensible).
        /// </summary>
        /// <param name="corelWindow">CorelDRAW's main window rectangle (GetWindowRect).</param>
        /// <param name="corelClient">CorelDRAW's client rectangle on the screen (GetClientRect + ClientToScreen).</param>
        /// <param name="captionBottom">The bottom of CorelDRAW's title bar and caption buttons on the screen.</param>
        /// <param name="work">The usable area of the monitor CorelDRAW is on.</param>
        internal static ScreenBox? Area(ScreenBox corelWindow, ScreenBox corelClient, int captionBottom, ScreenBox work)
        {
            if (corelWindow.Empty || work.Empty) return null;
            var inside = corelClient.Empty ? corelWindow : corelClient;
            int l = Math.Max(Math.Max(inside.L, corelWindow.L), work.L);
            int r = Math.Min(Math.Min(inside.R, corelWindow.R), work.R);
            int b = Math.Min(Math.Min(inside.B, corelWindow.B), work.B);
            int t = Math.Max(Math.Max(inside.T, corelWindow.T), Math.Max(captionBottom, work.T));
            var a = new ScreenBox(l, t, r, b);
            if (a.W < SmallestArea || a.H < SmallestArea) return null;
            return a;
        }

        /// <summary>
        /// A window made to fit the area: no wider or higher than the area (but never made smaller than
        /// <paramref name="minW"/> x <paramref name="minH"/>, the window's own smallest size), then moved inside it. When the
        /// area is smaller than the window's smallest size, the left and top edges win: the title bar always shows, below
        /// CorelDRAW's title bar. A window already inside comes back unchanged. No area (CorelDRAW minimized): unchanged.
        /// </summary>
        internal static ScreenBox Fit(ScreenBox win, ScreenBox? area, int minW, int minH)
        {
            if (area == null || win.Empty) return win;
            var a = area.Value;
            int w = win.W, h = win.H;
            if (w > a.W) w = Math.Max(a.W, Math.Min(minW, w));
            if (h > a.H) h = Math.Max(a.H, Math.Min(minH, h));
            int x = win.L, y = win.T;
            if (x + w > a.R) x = a.R - w;
            if (y + h > a.B) y = a.B - h;
            if (x < a.L) x = a.L;
            if (y < a.T) y = a.T;
            var fit = ScreenBox.Of(x, y, w, h);
            return Same(fit, win) ? win : fit;
        }

        /// <summary>A window of this share of the area (but at least min, at most the area), centred in it.</summary>
        internal static ScreenBox Centred(ScreenBox area, double shareW, double shareH, int minW, int minH)
        {
            int w = Math.Min(area.W, Math.Max(minW, (int)(area.W * shareW)));
            int h = Math.Min(area.H, Math.Max(minH, (int)(area.H * shareH)));
            return ScreenBox.Of(area.L + (area.W - w) / 2, area.T + (area.H - h) / 2, w, h);
        }

        /// <summary>True when both are the same rectangle.</summary>
        internal static bool Same(ScreenBox a, ScreenBox b) => a.L == b.L && a.T == b.T && a.R == b.R && a.B == b.B;

        /// <summary>WPF units (1/96 inch) to device pixels at this DPI (96 when the DPI is not known).</summary>
        internal static int Px(double dip, int dpi) => (int)Math.Round(dip * (dpi > 0 ? dpi : 96) / 96.0);
    }
}
