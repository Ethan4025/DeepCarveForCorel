using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Exact gaps between the selected objects (Horizontal / Vertical spacing, once Space across / Space down) and even spacing between two
    /// clicks (Spread). The leftmost or topmost object stays; the others move along one direction only.
    /// Lettering is measured by cap height and baseline, the shop's way of spacing lines.
    /// </summary>
    internal static class PanelsSpacing
    {
        public const string AcrossKey = "panels.space-across";
        public const string DownKey = "panels.space-down";

        /// <summary>Horizontal measuring choices, as the panel names them.</summary>
        public static readonly string[] AcrossModes = { "objects", "left", "centers", "right" };
        /// <summary>Vertical measuring choices. "text-top" = cap top to cap top, "text-bottom" = baseline to baseline.</summary>
        public static readonly string[] DownModes = { "objects", "top", "centers", "bottom", "text-top", "text-bottom" };

        public static string Mode(bool across)
        {
            var m = ToolSettings.Text((across ? AcrossKey : DownKey) + ".mode", "objects");
            return Array.IndexOf(across ? AcrossModes : DownModes, m) >= 0 ? m : "objects";
        }

        public static void SetMode(bool across, string mode)
        {
            if (Array.IndexOf(across ? AcrossModes : DownModes, mode) < 0) throw new ToolStop("Unknown spacing choice.");
            ToolSettings.RememberText((across ? AcrossKey : DownKey) + ".mode", mode);          // this PC only
        }

        /// <summary>Spaces the selection across or down by <paramref name="gap"/> inches, measured as <paramref name="mode"/> says.</summary>
        public static void Space(bool across, string mode, double gap)
        {
            var sel = ToolKit.Selection(2, across ? "Select at least two objects to space left to right (Horizontal)." : "Select at least two objects to space top to bottom (Vertical).");
            PanelsTools.CheckUnlocked(sel);
            var shapes = sel.Cast<Shape>().ToList();
            ToolKit.Run(across ? "Horizontal spacing" : "Vertical spacing", doc =>
            {
                var items = shapes.Select(PanelsText.Measure).ToList();
                items = across ? items.OrderBy(i => i.Left).ToList() : items.OrderByDescending(i => i.Top).ToList();
                for (int n = 1; n < items.Count; n++)
                {
                    var prev = items[n - 1];
                    var cur = items[n];
                    if (across) cur.Move(AcrossTarget(prev, mode, gap) - AcrossNow(cur, mode), 0);
                    else cur.Move(0, DownTarget(prev, mode, gap) - DownNow(cur, mode));
                }
            });
            Log.Write("tools: panels: spaced " + shapes.Count + (across ? " across " : " down ") + mode + " " + ToolDialogs.Num(gap));
        }

        // where the next object's measured edge goes, and where it is now
        private static double AcrossTarget(PanelsItem prev, string mode, double gap)
        {
            switch (mode)
            {
                case "left": return prev.Left + gap;
                case "centers": return prev.CenterX + gap;
                case "right": return prev.Right + gap;
                default: return prev.Right + gap;
            }
        }

        private static double AcrossNow(PanelsItem cur, string mode)
        {
            switch (mode)
            {
                case "centers": return cur.CenterX;
                case "right": return cur.Right;
                default: return cur.Left;
            }
        }

        private static double DownTarget(PanelsItem prev, string mode, double gap)
        {
            switch (mode)
            {
                case "top": return prev.Top - gap;
                case "centers": return prev.CenterY - gap;
                case "bottom": return prev.Bottom - gap;
                case "text-top": return prev.CapTop - gap;
                case "text-bottom": return prev.LastBase - gap;
                default: return prev.LastBase - gap;   // objects: baseline (or bottom) of the upper to cap top (or top) of the lower
            }
        }

        private static double DownNow(PanelsItem cur, string mode)
        {
            switch (mode)
            {
                case "top": return cur.Top;
                case "centers": return cur.CenterY;
                case "bottom": return cur.Bottom;
                case "text-bottom": return cur.LastBase;
                default: return cur.CapTop;   // objects and text-top
            }
        }

        /// <summary>
        /// Spread between two clicks: the user clicks two points on the drawing, and the selected objects are
        /// spaced evenly between them (across when the clicks are further apart sideways, else down; lettering
        /// from cap top to baseline so the baselines come out even). One object is centred between the clicks.
        /// Returns a note when the objects did not fit, else null.
        /// </summary>
        public static string Spread()
        {
            var sel = ToolKit.Selection(1, "Select the objects to spread, then click two points on the drawing.");
            PanelsTools.CheckUnlocked(sel);
            var shapes = sel.Cast<Shape>().ToList();
            var pts = ToolKit.Look(doc => Clicks(doc));
            if (pts == null) return null;   // Esc or no clicks: quietly stop
            double x1 = pts[0], y1 = pts[1], x2 = pts[2], y2 = pts[3];
            bool across = Math.Abs(x2 - x1) >= Math.Abs(y2 - y1);
            if (Math.Max(Math.Abs(x2 - x1), Math.Abs(y2 - y1)) < 0.01) throw new ToolStop("The two clicks were in the same place. Click the start, then the end of the space.");

            bool overlap = ToolKit.Run("Space between points", doc =>
            {
                var items = shapes.Select(PanelsText.Measure).ToList();
                return across ? SpreadAcross(items, Math.Min(x1, x2), Math.Max(x1, x2))
                              : SpreadDown(items, Math.Max(y1, y2), Math.Min(y1, y2));
            });
            Log.Write("tools: panels: spread " + shapes.Count + (across ? " across" : " down"));
            return overlap ? "The objects are bigger than the space between the clicks, so they overlap. Edit > Undo (Ctrl+Z) puts them back." : null;
        }

        // two clicks in inches (x1, y1, x2, y2), or null when the user pressed Esc or waited too long
        private static double[] Clicks(Document doc)
        {
            if (doc.GetUserClick(out double x1, out double y1, out int shift, 30, true, cdrCursorShape.cdrCursorSmallcrosshair) != 0) return null;
            if (doc.GetUserClick(out double x2, out double y2, out shift, 30, true, cdrCursorShape.cdrCursorSmallcrosshair) != 0) return null;
            return new[] { x1, y1, x2, y2 };
        }

        private static bool SpreadAcross(List<PanelsItem> items, double from, double to)
        {
            items = items.OrderBy(i => i.Left).ToList();
            if (items.Count == 1) { items[0].Move((from + to) / 2 - items[0].CenterX, 0); return items[0].Right - items[0].Left > to - from; }
            double used = items.Sum(i => i.Right - i.Left);
            double gap = (to - from - used) / (items.Count - 1);
            double x = from;
            foreach (var it in items) { it.Move(x - it.Left, 0); x = it.Right + gap; }
            return gap < 0;
        }

        private static bool SpreadDown(List<PanelsItem> items, double top, double bottom)
        {
            items = items.OrderByDescending(i => i.Top).ToList();
            if (items.Count == 1)
            {
                var one = items[0];
                one.Move(0, (top + bottom) / 2 - (one.CapTop + one.LastBase) / 2);
                return one.CapTop - one.LastBase > top - bottom;
            }
            double used = items.Sum(i => i.CapTop - i.LastBase);
            double gap = (top - bottom - used) / (items.Count - 1);
            double y = top;
            foreach (var it in items) { it.Move(0, y - it.CapTop); y = it.LastBase - gap; }
            return gap < 0;
        }
    }
}
