using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using static DeepCarve.Corel.Tools.LinesGeometry;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Lines "Check" tools: finding open shapes (marked on their own layer, never by recolouring the
    /// artwork) and removing stacked duplicates without combining the artwork into one shape.
    /// </summary>
    internal static class LinesCheck
    {
        // ------------------------------------------------------------------ open shapes

        /// <summary>The selected shapes, or every shape on the page when nothing is selected (for tools that only look or mark).</summary>
        private static List<Shape> SelectionOrPage(Document d, out bool page)
        {
            var sel = ToolKit.Selection(0);
            page = sel == null || sel.Count == 0;
            return page ? PageLeaves(d.ActivePage) : Leaves(sel);
        }

        /// <summary>Red copies, with arrowheads, of every unclosed line on a layer "Open shapes". The artwork is not changed.</summary>
        internal static void MarkOpen(ToolArgs a)
        {
            bool page = false;
            var open = ToolKit.Look(d => SelectionOrPage(d, out page).SelectMany(OpenPaths).ToList());
            var where = page ? "on this page" : "in the selection";
            if (open.Count == 0)
            {
                // old marks from an earlier run are cleared (no empty undo step when there are none)
                if (ToolKit.Look(d => HasMarks(d.ActivePage, OpenLayer)))
                    ToolKit.Run("Mark open lines", d => ClearMarks(d.ActivePage, OpenLayer));
                ToolDialogs.Info("Mark open lines", "No open lines " + where + ". Everything is closed.");
                return;
            }
            ToolKit.Run("Mark open lines", d =>
            {
                var layer = MarkLayer(d.ActivePage, OpenLayer);
                foreach (var sp in open) Mark(layer, sp.GetCopy(), Rgb(220, 0, 0), 0.02, true);
            });
            Log.Write("tools: lines.open-mark " + open.Count);
            ToolDialogs.Info("Mark open lines", "Found " + open.Count + (open.Count == 1 ? " open line " : " open lines ") + where
                + ". " + (open.Count == 1 ? "It is" : "They are") + " drawn in red on the layer \"" + OpenLayer + "\" (it does not print).\n\nDelete that layer when you are done.");
        }

        /// <summary>Selects the unclosed curves in the selection, or on the page when nothing is selected.</summary>
        internal static void SelectOpen(ToolArgs a)
        {
            bool page = false;
            var open = ToolKit.Look(d => SelectionOrPage(d, out page).Where(s => OpenPaths(s).Count > 0).ToList());
            if (open.Count == 0)
            {
                ToolDialogs.Info("Select open curves", "No open curves " + (page ? "on this page." : "in the selection."));
                return;
            }
            Range(open).CreateSelection();
            ToolKit.Redraw();
            Log.Write("tools: lines.open-select " + open.Count);
        }

        // ------------------------------------------------------------------ stacked duplicates

        /// <summary>
        /// Deletes shapes lying exactly on top of an identical shape (the front one is kept), then marks the
        /// shapes that still overlap with blue copies on a layer "Overlaps". With Ctrl it also compares every
        /// part and segment of the curves, removing lines drawn twice. Groups, fills and order are kept.
        /// </summary>
        internal static void Duplicates(ToolArgs a)
        {
            bool deep = a.Ctrl;
            var sel = ToolKit.Selection(1, "Select the artwork to check for stacked duplicates.");
            int shapes = 0, parts = 0, overlaps = 0;
            ToolKit.Run("Remove stacked duplicates", d =>
            {
                var leaves = Leaves(sel).Where(s => !IsBitmap(s)).ToList();
                shapes = RemoveShapes(leaves);
                leaves = leaves.Where(Alive).ToList();
                if (deep) parts = RemoveParts(leaves);
                leaves = leaves.Where(Alive).ToList();
                overlaps = MarkOverlaps(d.ActivePage, leaves);
            });
            Log.Write("tools: lines.duplicates" + (deep ? " deep" : "") + " shapes " + shapes + ", parts " + parts + ", overlaps " + overlaps);

            var msg = shapes == 0 && parts == 0 ? "No stacked duplicates found." : "Deleted " + ToolKit.Count(shapes, "stacked duplicate") + ".";
            if (deep && parts > 0) msg = (shapes > 0 ? msg + " " : "") + "Removed " + ToolKit.Count(parts, "doubled line or part") + " inside curves.";
            msg += overlaps == 0 ? "\n\nNothing else overlaps."
                : "\n\n" + ToolKit.Count(overlaps, "piece") + " still overlap" + (overlaps == 1 ? "s" : "") + " another: marked in blue on the layer \"" + OverlapLayer + "\" (it does not print).";
            ToolDialogs.Info("Remove stacked duplicates", msg);
        }

        // the whole-shape pass: same geometry (or same text in the same place) = duplicate
        private static int RemoveShapes(List<Shape> leaves)
        {
            int removed = 0;
            foreach (var same in leaves.GroupBy(Signature).Where(g => g.Key != null && g.Count() > 1))
            {
                var keep = same.First();
                foreach (var s in same.Skip(1))
                    try { if (s.OrderIsInFrontOf(keep)) keep = s; } catch { }
                foreach (var s in same)
                {
                    if (s == keep) continue;
                    try { s.Delete(); removed++; } catch { }
                }
            }
            return removed;
        }

        // the geometry of a shape, independent of where its nodes start or which way it runs; null = don't compare
        private static string Signature(Shape s)
        {
            try
            {
                var b = BoxOf(s);
                var where = Key(b.L, b.B) + ";" + Key(b.R, b.T) + "|" + Style(s);
                if (ToolKit.IsText(s)) return "T|" + s.Text.Story.Text + "|" + where;
                var c = PathOf(s);
                if (c == null) return null;
                var nodes = new List<string>();
                foreach (Node n in c.Nodes) nodes.Add(Key(n.PositionX, n.PositionY));
                nodes.Sort(StringComparer.Ordinal);
                return "P|" + c.SubPaths.Count + "|" + where + "|" + string.Join(" ", nodes);
            }
            catch { return null; }
        }

        // fill and outline, so a black piece is never taken for a duplicate of a frost counter or an outline-only copy
        private static string Style(Shape s)
        {
            string fill = "none", line = "none";
            try
            {
                if (s.CanHaveFill)
                {
                    var t = s.Fill.Type;
                    fill = t == cdrFillType.cdrUniformFill ? "u" + s.Fill.UniformColor.HexValue : t.ToString();
                }
            }
            catch { }
            var w = OutlineWidth(s);
            if (w > 0) { try { line = Math.Round(w, 4).ToString(System.Globalization.CultureInfo.InvariantCulture) + s.Outline.Color.HexValue; } catch { } }
            return fill + "/" + line;
        }

        // the deep pass: parts (sub-paths) of a curve that repeat another part of the SAME curve, or open
        // parts whose every segment is also drawn by another part. A closed part that repeats a part of
        // ANOTHER shape is kept: that is how a knocked-out letter and the hole in its panel look.
        private static int RemoveParts(List<Shape> leaves)
        {
            var curves = leaves.Where(IsCurve).ToList();
            var parts = new List<(Shape shape, int index, bool closed, string key, List<string> segs)>();
            foreach (var s in curves)
            {
                foreach (SubPath sp in s.Curve.SubPaths)
                {
                    var segs = new List<string>();
                    var nodes = new List<string>();
                    foreach (Segment g in sp.Segments) segs.Add(SegmentKey(g));
                    foreach (Node n in sp.Nodes) nodes.Add(Key(n.PositionX, n.PositionY));
                    nodes.Sort(StringComparer.Ordinal);
                    parts.Add((s, sp.Index, sp.Closed, (sp.Closed ? "C|" : "O|") + string.Join(" ", nodes), segs));
                }
            }

            // how many parts draw each segment (a part that doubles back on itself counts once)
            var uses = new Dictionary<string, int>();
            foreach (var p in parts) foreach (var k in p.segs.Distinct()) uses[k] = uses.TryGetValue(k, out var n) ? n + 1 : 1;
            void Drop((Shape shape, int index, bool closed, string key, List<string> segs) p) { foreach (var k in p.segs.Distinct()) uses[k]--; }

            var gone = new List<(Shape shape, int index)>();
            // closed parts: an exact repeat inside the same curve goes
            var seen = new Dictionary<Shape, HashSet<string>>();
            foreach (var p in parts.Where(p => p.closed))
            {
                if (!seen.TryGetValue(p.shape, out var mine)) seen[p.shape] = mine = new HashSet<string>();
                if (mine.Add(p.key)) continue;
                gone.Add((p.shape, p.index));
                Drop(p);
            }
            // open parts, shortest first: a line whose every segment is also drawn elsewhere goes
            foreach (var p in parts.Where(p => !p.closed && p.segs.Count > 0).OrderBy(p => p.segs.Count))
            {
                if (!p.segs.All(k => uses[k] > 1)) continue;
                gone.Add((p.shape, p.index));
                Drop(p);
            }

            foreach (var byShape in gone.GroupBy(g => g.shape))
            {
                var s = byShape.Key;
                if (byShape.Count() >= s.Curve.SubPaths.Count) { s.Delete(); continue; }
                foreach (var i in byShape.Select(g => g.index).OrderByDescending(i => i))
                    s.Curve.SubPaths[i].Delete();
            }
            return gone.Count;
        }

        // a segment's ends and handles, the same whichever way it runs
        private static string SegmentKey(Segment g)
        {
            string a = Key(g.StartNode.PositionX, g.StartNode.PositionY), b = Key(g.EndNode.PositionX, g.EndNode.PositionY);
            if (g.Type == cdrSegmentType.cdrCurveSegment)
            {
                a += ";" + Key(g.StartingControlPointX, g.StartingControlPointY);
                b += ";" + Key(g.EndingControlPointX, g.EndingControlPointY);
            }
            return string.CompareOrdinal(a, b) <= 0 ? a + "|" + b : b + "|" + a;
        }

        // pieces whose outlines cross another piece's outline get a blue copy on the "Overlaps" layer
        private static int MarkOverlaps(Page page, List<Shape> leaves)
        {
            var pieces = leaves.Where(s => !ToolKit.IsText(s)).Select(s => (shape: s, path: PathOf(s))).Where(p => p.path != null).ToList();
            var box = pieces.Select(p => BoxOf(p.shape)).ToArray();
            var hit = new bool[pieces.Count];
            for (int i = 0; i < pieces.Count; i++)
                for (int j = i + 1; j < pieces.Count; j++)
                {
                    if ((hit[i] && hit[j]) || !box[i].Meets(box[j])) continue;
                    if (!Cross(pieces[i].path, pieces[j].path)) continue;
                    hit[i] = hit[j] = true;
                }

            ClearMarks(page, OverlapLayer);
            int n = hit.Count(h => h);
            if (n == 0) return 0;
            var layer = MarkLayer(page, OverlapLayer);
            for (int i = 0; i < pieces.Count; i++)
                if (hit[i]) Mark(layer, pieces[i].path, Rgb(0, 90, 255), 0.01, false);
            return n;
        }

        private static bool Cross(Curve a, Curve b)
        {
            foreach (SubPath x in a.SubPaths)
                foreach (SubPath y in b.SubPaths)
                {
                    try { if (x.GetIntersections(y).Count > 0) return true; } catch { }
                }
            return false;
        }
    }
}
