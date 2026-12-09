using System;
using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The window-fit rule (Docker\WindowFit.cs), checked without CorelDRAW: every DeepCarve window stays inside
    /// CorelDRAW's window, below its title bar and caption buttons and above the taskbar. tools\check-build.ps1 runs it
    /// with the other self-tests. Reads no settings and no windows.
    /// </summary>
    internal static class WindowFitSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.Message); } }
            ScreenBox B(int l, int t, int r, int b) => new ScreenBox(l, t, r, b);
            bool Is(ScreenBox a, int l, int t, int r, int b) => WindowFit.Same(a, B(l, t, r, b));

            // CorelDRAW maximized on a 1920 x 1080 screen with a 40 px taskbar: its window reaches past the screen by its
            // frame, its client starts under the 23 px title bar, its caption buttons end at 22
            var work = B(0, 0, 1920, 1040);
            var maxWin = B(-8, -8, 1928, 1048);
            var maxClient = B(0, 23, 1920, 1040);
            var area = WindowFit.Area(maxWin, maxClient, -8 + 30, work);

            Try("area", () =>
            {
                Check(area != null && Is(area.Value, 0, 23, 1920, 1040), "maximized: the area is the screen below the title bar, above the taskbar: " + area);
                // a program that draws its own title bar inside its client: the caption buttons decide the top
                var own = WindowFit.Area(maxWin, B(0, 0, 1920, 1040), 40, work);
                Check(own != null && own.Value.T == 40, "client rect plus caption buttons: the top is under the buttons: " + own);
                // restored and partly below the taskbar: cut at the taskbar
                var low = WindowFit.Area(B(200, 600, 1400, 1300), B(208, 631, 1392, 1292), 631, work);
                Check(low != null && Is(low.Value, 208, 631, 1392, 1040), "restored over the taskbar: cut at the taskbar: " + low);
                Check(WindowFit.Area(B(0, 0, 100, 100), B(8, 31, 92, 92), 31, work) == null, "a tiny CorelDRAW gives no area");
                Check(WindowFit.Area(B(3000, 0, 3800, 600), B(3008, 31, 3792, 592), 31, work) == null, "CorelDRAW not on this monitor gives no area");
            });

            Try("fit", () =>
            {
                var a = area.Value;
                Check(Is(WindowFit.Fit(B(1500, 200, 1840, 840), a, 280, 280), 1500, 200, 1840, 840), "a window inside stays the same");
                Check(Is(WindowFit.Fit(B(1560, 0, 1900, 640), a, 280, 280), 1560, 23, 1900, 663), "a window over the close and minimize buttons is moved down under the title bar");
                Check(Is(WindowFit.Fit(B(1500, 600, 1840, 1240), a, 280, 280), 1500, 400, 1840, 1040), "a window over the taskbar is moved up");
                Check(Is(WindowFit.Fit(B(100, 100, 2000, 1500), a, 280, 280), 20, 23, 1920, 1040), "a 1900 x 1400 place from a bigger screen is made to fit");
                Check(Is(WindowFit.Fit(B(1800, 100, 2140, 740), a, 280, 280), 1580, 100, 1920, 740), "past the right edge: moved in");
                Check(Is(WindowFit.Fit(B(-200, 100, 140, 740), a, 280, 280), 0, 100, 340, 740), "past the left edge: moved in");

                // an area smaller than the window's smallest size: the window keeps that size, left and top edges show
                var tiny = B(500, 300, 700, 500);
                Check(Is(WindowFit.Fit(B(400, 200, 740, 840), tiny, 280, 280), 500, 300, 780, 580), "area smaller than the smallest size: title bar and left edge show");

                // a second monitor left of the main one (negative x), CorelDRAW maximized there
                var left = WindowFit.Area(B(-1288, -8, 8, 992), B(-1280, 23, 0, 984), 22, B(-1280, 0, 0, 984));
                Check(left != null && Is(left.Value, -1280, 23, 0, 984), "second monitor at negative x: the area is there: " + left);
                Check(Is(WindowFit.Fit(B(-100, 100, 240, 740), left.Value, 280, 280), -340, 100, 0, 740), "a window between the monitors goes onto CorelDRAW's monitor, below its title bar");

                // CorelDRAW restored narrower than the window: the window is made as narrow as CorelDRAW (not under its minimum)
                var narrow = WindowFit.Area(B(300, 100, 600, 900), B(308, 131, 592, 892), 131, work).Value;
                var n = WindowFit.Fit(B(200, 150, 540, 790), narrow, 280, 280);
                Check(n.W == 284 && n.L == 308 && n.T == 150, "restored CorelDRAW narrower than the window: made narrower and moved in: " + n);
                var n2 = WindowFit.Fit(B(200, 150, 540, 790), narrow, 300, 280);
                Check(n2.W == 300 && n2.L == 308, "never narrower than the window's smallest size: " + n2);

                // CorelDRAW minimized: no area, nothing moves
                Check(Is(WindowFit.Fit(B(1560, 0, 1900, 640), null, 280, 280), 1560, 0, 1900, 640), "minimized CorelDRAW (no area): nothing moves");
            });

            Try("device pixels", () =>
            {
                Check(WindowFit.Px(280, 144) == 420, "280 WPF units at 150% are 420 device pixels");
                Check(WindowFit.Px(280, 96) == 280 && WindowFit.Px(280, 0) == 280, "at 100% (or unknown) 280 stays 280");
                Check(WindowFit.Px(340, 120) == 425, "340 at 125% is 425");
                // at 150%: the 280 minimum is 420 px; an area 400 px high keeps the window 420 px high, top showing
                var a = B(0, 50, 1000, 450);
                var f = WindowFit.Fit(B(100, 0, 610, 960), a, WindowFit.Px(280, 144), WindowFit.Px(280, 144));
                Check(f.T == 50 && f.H == 420 && f.W == 510, "minimum in device pixels at 150%: " + f);
            });

            Try("centred", () =>
            {
                var a = area.Value;   // 1920 x 1017 below the title bar
                var c = WindowFit.Centred(a, 0.8, 0.85, 1000, 720);
                Check(c.W == 1536 && c.H == 864 && c.L == 192 && c.T == 23 + (1017 - 864) / 2, "large: 80% x 85% of CorelDRAW's area, centred: " + c);
                var small = WindowFit.Centred(B(100, 100, 900, 700), 0.8, 0.85, 1000, 720);
                Check(WindowFit.Same(small, B(100, 100, 900, 700)), "large on a small CorelDRAW: never more than its area: " + small);
            });

            return fails;
        }
    }
}
