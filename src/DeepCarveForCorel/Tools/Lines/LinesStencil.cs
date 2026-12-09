using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using static DeepCarve.Corel.Tools.LinesGeometry;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// "Stencil stroke width": measures one stroke of the artwork along a line the person drew across it,
    /// then grows or shrinks the artwork so its strokes come out at the preset width (what a sandblast
    /// stencil needs), and gives it the shop grayscale.
    /// </summary>
    internal static class LinesStencil
    {
        private const string Title = "Match stencil stroke width";
        private const string How = "Draw a straight line across one stroke of the artwork, select it, then Shift-select the artwork.";

        internal static void Run(ToolArgs a)
        {
            if (!LinesTools.Preset(a, "lines.stencil", Title, "Stroke width the stencil needs:")) return;
            var target = ToolSettings.Number("lines.stencil");
            var sel = ToolKit.Selection(2, How);

            var top = new List<Shape>();
            foreach (Shape s in sel) top.Add(s);
            var line = FindLine(top);
            var art = top.Where(s => s != line).ToList();

            var measured = ToolKit.Look(d => Measure(line, Leaves(Range(art))));
            if (measured <= 0)
                throw new ToolStop("The line has to cross one stroke of the artwork, starting and ending outside it. " + How);

            var change = (target - measured) / 2;    // each side of the stroke moves by half the difference
            if (Math.Abs(change) < 0.0005)
            {
                ToolDialogs.Info(Title, "The strokes are already " + LinesTools.In(target) + " wide.");
                return;
            }

            int kept = 0;
            GrayResult res = null;
            ToolKit.Run(Title, d =>
            {
                var leaves = Leaves(Range(art));
                foreach (var s in leaves)
                {
                    if (!ToCurves(s) || !AnyClosed(s.Curve)) continue;    // text becomes curves; lines and bitmaps stay
                    if (!Offset(s, Math.Abs(change), change > 0)) kept++;
                }
                try { Range(art).UngroupAll(); } catch { }
                res = Grayscale(leaves.Where(Alive).ToList());
                line.CreateSelection();    // the measuring line stays, selected, ready to delete
            });
            Log.Write("tools: lines.stencil measured " + LinesTools.In(measured) + " -> " + LinesTools.In(target) + ", kept " + kept);

            var msg = "The stroke measured " + LinesTools.In(measured) + "; the artwork was made " + (change > 0 ? "thicker" : "thinner")
                      + " so it is now " + LinesTools.In(target) + ".\n\nThe measuring line is still there and selected: press Delete if you don't need it.";
            if (kept > 0) msg += "\n\n" + kept + (kept == 1 ? " piece was" : " pieces were") + " too thin to shrink and " + (kept == 1 ? "was" : "were") + " left as before.";
            var gray = LinesTools.GrayNote(res);
            if (gray.Length > 0) msg += "\n\n" + gray;
            ToolDialogs.Info(Title, msg);
        }

        private static bool AnyClosed(Curve c)
        {
            foreach (SubPath sp in c.SubPaths) if (sp.Closed) return true;
            return false;
        }

        // the measuring line: the one selected object that is a single open line (a straight one preferred)
        private static Shape FindLine(List<Shape> top)
        {
            var lines = top.Where(s =>
            {
                try { return IsCurve(s) && s.Curve.SubPaths.Count == 1 && !s.Curve.SubPaths[1].Closed; } catch { return false; }
            }).ToList();
            if (lines.Count > 1) lines = lines.Where(s => s.Curve.Nodes.Count == 2).ToList();
            if (lines.Count != 1) throw new ToolStop(How);
            return lines[0];
        }

        /// <summary>
        /// The width of the stroke the line crosses: the line is cut where it meets the artwork's outlines,
        /// and of the stretches that lie inside the artwork, the one nearest the middle of the line is taken.
        /// 0 when the line does not cross a stroke.
        /// </summary>
        private static double Measure(Shape line, List<Shape> art)
        {
            var path = line.Curve.SubPaths[1];
            var paths = art.Select(PathOf).Where(c => c != null).ToList();
            // crossings are ordered by their distance from the line's start (the line is drawn straight across,
            // so this does not depend on how CorelDRAW counts offsets along a multi-segment line)
            double sx = path.StartNode.PositionX, sy = path.StartNode.PositionY;
            double Along(double x, double y) => Math.Sqrt((x - sx) * (x - sx) + (y - sy) * (y - sy));
            var cuts = new List<(double at, double x, double y)>();
            foreach (var c in paths)
                foreach (SubPath sp in c.SubPaths)
                {
                    CrossPoints cps;
                    try { cps = path.GetIntersections(sp); } catch { continue; }
                    foreach (CrossPoint cp in cps) cuts.Add((Along(cp.PositionX, cp.PositionY), cp.PositionX, cp.PositionY));
                }
            cuts.Sort((p, q) => p.at.CompareTo(q.at));

            double middle = Along(path.EndNode.PositionX, path.EndNode.PositionY) / 2, best = 0, bestDistance = double.MaxValue;
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                double mx = (cuts[i].x + cuts[i + 1].x) / 2, my = (cuts[i].y + cuts[i + 1].y) / 2;
                if (!paths.Any(c => Inside(c, mx, my))) continue;
                double dx = cuts[i + 1].x - cuts[i].x, dy = cuts[i + 1].y - cuts[i].y;
                double width = Math.Sqrt(dx * dx + dy * dy);
                if (width < 1e-4) continue;
                double distance = Math.Abs((cuts[i].at + cuts[i + 1].at) / 2 - middle);
                if (distance < bestDistance) { bestDistance = distance; best = width; }
            }
            return best;
        }

        private static bool Inside(Curve c, double x, double y)
        {
            try { return c.IsPointInside(x, y); } catch { return false; }
        }
    }
}
