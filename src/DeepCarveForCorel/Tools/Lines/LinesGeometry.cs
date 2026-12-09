using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>A bounding box in inches (left, bottom, right, top).</summary>
    internal struct LinesBox
    {
        public double L, B, R, T;
        public double W => R - L;
        public double H => T - B;
        public double Area => W * H;

        /// <summary>True when <paramref name="o"/> lies inside this box (touching edges allowed).</summary>
        public bool Holds(LinesBox o, double eps = 1e-6) => o.L >= L - eps && o.R <= R + eps && o.B >= B - eps && o.T <= T + eps;

        /// <summary>True when the two boxes share any area.</summary>
        public bool Meets(LinesBox o) => o.L <= R && o.R >= L && o.B <= T && o.T >= B;

        public bool HoldsPoint(double x, double y) => x >= L && x <= R && y >= B && y <= T;
    }

    /// <summary>
    /// What the Lines tools share: walking the selection down to single shapes, boxes, contours, our mark
    /// layers and the shop grayscale (black pieces, 10 % frost counters, black text on top).
    /// Everything here runs inside ToolKit.Run or ToolKit.Look, so lengths are inches.
    /// </summary>
    internal static class LinesGeometry
    {
        /// <summary>The layer where "Mark open shapes" puts its red copies.</summary>
        internal const string OpenLayer = "Open shapes";
        /// <summary>The layer where "Remove stacked duplicates" puts its blue copies.</summary>
        internal const string OverlapLayer = "Overlaps";

        /// <summary>The shop grayscale: K100 for pieces, K10 frost for their counters.</summary>
        internal const int Black = 100, Frost = 10;
        /// <summary>The cutting outline: 0.003 in black, no fill.</summary>
        internal const double CutLine = 0.003;

        // ------------------------------------------------------------------ walking shapes

        /// <summary>Every shape in the range that is not a group (inside groups too), leaving out our mark layers.</summary>
        internal static List<Shape> Leaves(ShapeRange range)
        {
            var list = new List<Shape>();
            if (range == null) return list;
            foreach (Shape s in range) Walk(s, list);
            return list;
        }

        /// <summary>Every shape on the page's usable layers (visible, unlocked, not master or special), groups opened.</summary>
        internal static List<Shape> PageLeaves(Page page)
        {
            var list = new List<Shape>();
            foreach (var layer in UsableLayers(page))
                foreach (Shape s in layer.Shapes) Walk(s, list);
            return list;
        }

        /// <summary>The page's own layers a tool may change: visible, unlocked, not master, special or one of our mark layers.</summary>
        internal static List<Layer> UsableLayers(Page page)
        {
            var list = new List<Layer>();
            foreach (Layer l in page.Layers)
            {
                try
                {
                    if (l.IsSpecialLayer || l.Master || !l.Visible || !l.Editable) continue;
                    if (IsMarkLayerName(l.Name)) continue;
                    list.Add(l);
                }
                catch { }
            }
            return list;
        }

        private static void Walk(Shape s, List<Shape> into)
        {
            cdrShapeType t;
            try { t = s.Type; } catch { return; }
            if (t == cdrShapeType.cdrGroupShape)
            {
                foreach (Shape c in s.Shapes) Walk(c, into);
                return;
            }
            if (IsMark(s)) return;
            into.Add(s);
        }

        /// <summary>True for a shape on one of our mark layers ("Open shapes", "Overlaps", "Thin lines"), the joint-lines
        /// layer or the proof info bar's layer.</summary>
        internal static bool IsMark(Shape s)
        {
            try { return IsMarkLayerName(s.Layer.Name); } catch { return false; }
        }

        /// <summary>Layers no Lines tool may change: our check-mark layers, the granite pieces' joint lines and the proof info bar.</summary>
        internal static bool IsMarkLayerName(string n)
            => n == OpenLayer || n == OverlapLayer || n == Blastable.ThinLayer
               || n == Pieces.JointLayerName || n == Proofs.ProofInfoBar.LayerName;

        internal static bool Is(Shape s, cdrShapeType t)
        {
            try { return s.Type == t; } catch { return false; }
        }

        internal static bool IsCurve(Shape s) => Is(s, cdrShapeType.cdrCurveShape);
        internal static bool IsBitmap(Shape s) => Is(s, cdrShapeType.cdrBitmapShape);
        internal static bool IsMedia(Shape s) => Is(s, cdrShapeType.cdrArtisticMediaGroupShape);

        /// <summary>True when the shape holds PowerClip contents (combining or welding it would throw them away).</summary>
        internal static bool HasPowerClip(Shape s)
        {
            try { var pc = s.PowerClip; return pc != null && pc.Shapes.Count > 0; } catch { return false; }
        }

        /// <summary>True while the shape is still in the drawing (a deleted shape no longer answers).</summary>
        internal static bool Alive(Shape s)
        {
            if (s == null) return false;
            try { _ = s.StaticID; return true; } catch { return false; }
        }

        /// <summary>A shape range of these shapes.</summary>
        internal static ShapeRange Range(IEnumerable<Shape> shapes)
        {
            var r = ToolKit.App.CreateShapeRange();
            foreach (var s in shapes) r.Add(s);
            return r;
        }

        // ------------------------------------------------------------------ measuring

        internal static LinesBox BoxOf(Shape s)
        {
            double x, y, w, h;
            s.GetBoundingBox(out x, out y, out w, out h);
            return new LinesBox { L = x, B = y, R = x + w, T = y + h };
        }

        internal static bool HasFill(Shape s)
        {
            try { return s.CanHaveFill && s.Fill.Type != cdrFillType.cdrNoFill; } catch { return false; }
        }

        /// <summary>The outline width in inches, 0 when there is none.</summary>
        internal static double OutlineWidth(Shape s)
        {
            try { return s.CanHaveOutline && s.Outline.Type != cdrOutlineType.cdrNoOutline ? s.Outline.Width : 0; } catch { return 0; }
        }

        /// <summary>The shape's path: its own curve, or the drawn outline of other shapes (ellipses, text...). Null for bitmaps.</summary>
        internal static Curve PathOf(Shape s)
        {
            try
            {
                if (IsBitmap(s)) return null;
                return IsCurve(s) ? s.Curve : s.DisplayCurve;
            }
            catch { return null; }
        }

        /// <summary>The unclosed parts of a curve or arc (text, bitmaps and effect groups have none).</summary>
        internal static List<SubPath> OpenPaths(Shape s)
        {
            var list = new List<SubPath>();
            if (!IsCurve(s) && !Is(s, cdrShapeType.cdrEllipseShape)) return list;
            var c = PathOf(s);
            if (c == null) return list;
            foreach (SubPath sp in c.SubPaths)
                if (!sp.Closed) list.Add(sp);
            return list;
        }

        /// <summary>True when every part of the curve is closed (so it can be filled, contoured and cut cleanly).</summary>
        internal static bool AllClosed(Curve c)
        {
            foreach (SubPath sp in c.SubPaths) if (!sp.Closed) return false;
            return true;
        }

        /// <summary>True when the shape has a fill dark enough to be artwork (traced white areas are not).</summary>
        internal static bool IsDark(Shape s)
        {
            try
            {
                if (s.Fill.Type != cdrFillType.cdrUniformFill) return false;
                var k = ToolKit.GrayK(s);
                if (k >= 0) return k >= 50;
                var c = s.Fill.UniformColor.GetCopy();
                c.ConvertToRGB();
                return 0.30 * c.RGBRed + 0.59 * c.RGBGreen + 0.11 * c.RGBBlue < 128;
            }
            catch { return false; }
        }

        /// <summary>A point key rounded to a thousandth of an inch, for comparing geometry.</summary>
        internal static string Key(double x, double y) =>
            Math.Round(x, 3).ToString("0.000", CultureInfo.InvariantCulture) + "," + Math.Round(y, 3).ToString("0.000", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ changing shapes

        /// <summary>Turns text, rectangles, ellipses and the like into curves. False when it can't (bitmaps, effect groups).</summary>
        internal static bool ToCurves(Shape s)
        {
            if (IsCurve(s)) return true;
            if (IsBitmap(s) || IsMedia(s)) return false;
            try { s.ConvertToCurves(); } catch { return false; }
            return IsCurve(s);
        }

        /// <summary>
        /// Grows (outward) or shrinks (inward) a curve's outline by <paramref name="by"/> inches, in place.
        /// False, and the shape is left as it was, when the result would be empty (a stroke too thin to shrink).
        /// </summary>
        internal static bool Offset(Shape s, double by, bool outward)
            => Offset(s, by, outward, cdrContourCornerType.cdrContourCornerMiteredOffsetBevel, true);

        /// <summary>
        /// The same, with the corner type (square: mitered, round or bevel) and whether the holes are contoured too.
        /// <paramref name="holes"/> on: every outline of the shape, the outside and its holes (a P grows outside and its
        /// hole shrinks). Off: only the outermost outlines; the holes (and any open line) stay as they were.
        /// </summary>
        internal static bool Offset(Shape s, double by, bool outward, cdrContourCornerType corner, bool holes)
        {
            try
            {
                var c = s.Curve;
                var dir = outward ? cdrContourDirection.cdrContourOutside : cdrContourDirection.cdrContourInside;
                var outer = holes ? null : OuterSubPaths(c);
                if (outer == null)
                {
                    var r = c.Contour(by, dir, cdrContourEndCapType.cdrContourRoundCap, corner);
                    if (r == null || r.Nodes.Count < 2) return false;
                    c.CopyAssign(r);
                    return true;
                }
                // only the outermost outlines: contour a copy holding just those, then put the rest back unchanged
                var outside = c.GetCopy();
                var rest = c.GetCopy();
                int n = c.SubPaths.Count;
                for (int i = n; i >= 1; i--)
                {
                    if (outer.Contains(i)) rest.SubPaths[i].Delete();
                    else outside.SubPaths[i].Delete();
                }
                var grown = outside.Contour(by, dir, cdrContourEndCapType.cdrContourRoundCap, corner);
                if (grown == null || grown.Nodes.Count < 2) return false;
                // shrinking with the holes left as they were: a hole that no longer sits inside the shrunken outline
                // (the wall was thinner than the shrink) would break the shape, so the piece is kept as it was
                if (!outward && !HolesStayInside(rest, grown)) return false;
                if (rest.SubPaths.Count > 0) grown.AppendCurve(rest);
                c.CopyAssign(grown);
                return true;
            }
            catch (Exception ex)
            {
                // CorelDRAW refuses some contours (e.g. a stroke too thin to shrink): the shape stays as it was
                Log.Write("tools: lines offset failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>The contour corner for a corner word: "Round", "Bevel", else "Square" (sharp, mitered corners).</summary>
        internal static cdrContourCornerType ContourCorner(string corner)
        {
            switch (corner)
            {
                case "Round": return cdrContourCornerType.cdrContourCornerRound;
                case "Bevel": return cdrContourCornerType.cdrContourCornerBevel;
                default: return cdrContourCornerType.cdrContourCornerMiteredOffsetBevel;   // Square: sharp corners
            }
        }

        /// <summary>What <see cref="ContourAll"/> did: the parts looked at, the ones contoured, the ones CorelDRAW
        /// could not contour (too thin to shrink), which were left as before, and the locked ones left alone.</summary>
        internal struct ContourCount { public int Total, Done, Kept, Locked; }

        /// <summary>The refusal when nothing was contoured: locked words when only locked parts stopped it.</summary>
        internal static string ContourNothing(ContourCount n)
            => n.Locked > 0 ? "The selected shapes are locked, or on a locked layer. Unlock them first (right-click > Unlock)."
                            : "Select filled shapes or lettering: lines and pictures can't be contoured.";

        /// <summary>
        /// Contour for the toolbar tool and the DeepCarve window (one set of rules): every part of the selection, inside
        /// groups too, grows (outward) or shrinks by <paramref name="by"/> inches with the corner word's corners. Pictures,
        /// locked parts, parts on a locked layer and shapes made only of open lines are left alone. With
        /// <paramref name="keep"/> the parts stay and contoured copies are added. Runs inside ToolKit.Run.
        /// </summary>
        internal static ContourCount ContourAll(ShapeRange sel, double by, bool outward, string corner, bool holes, bool keep)
        {
            var n = new ContourCount();
            var type = ContourCorner(corner);
            var leaves = Leaves(sel);
            n.Total = leaves.Count;
            foreach (var original in leaves)
            {
                if (IsBitmap(original)) continue;
                if (ToolKit.IsLockedOrLayer(original)) { n.Locked++; continue; }
                var s = original;
                if (keep) { try { s = original.Duplicate(); } catch { continue; } }
                if (!ToCurves(s) || AllOpen(s)) { if (keep) Drop(s); continue; }
                if (Offset(s, by, outward, type, holes)) n.Done++;
                else { n.Kept++; if (keep) Drop(s); }
            }
            return n;
        }

        private static bool AllOpen(Shape s)
        {
            try { foreach (SubPath sp in s.Curve.SubPaths) if (sp.Closed) return false; return true; }
            catch { return false; }
        }

        private static void Drop(Shape s) { try { s.Delete(); } catch { } }

        /// <summary>True when every node of every closed hole in <paramref name="holes"/> lies inside a closed outline of
        /// <paramref name="outline"/>.</summary>
        private static bool HolesStayInside(Curve holes, Curve outline)
        {
            for (int i = 1; i <= holes.SubPaths.Count; i++)
            {
                var sp = holes.SubPaths[i];
                if (!sp.Closed) continue;
                for (int k = 1; k <= sp.Nodes.Count; k++)
                {
                    double x = sp.Nodes[k].PositionX, y = sp.Nodes[k].PositionY;
                    bool inside = false;
                    for (int j = 1; j <= outline.SubPaths.Count && !inside; j++)
                    {
                        var o = outline.SubPaths[j];
                        if (o.Closed && o.IsPointInside(x, y)) inside = true;
                    }
                    if (!inside) return false;
                }
            }
            return true;
        }

        /// <summary>The indexes (from 1) of a curve's closed outlines that lie inside no other closed outline, or null when
        /// no closed outline lies inside another (no holes to leave out).</summary>
        private static HashSet<int> OuterSubPaths(Curve c)
        {
            int n = c.SubPaths.Count;
            if (n < 2) return null;
            var outer = new HashSet<int>();
            bool any = false;
            for (int i = 1; i <= n; i++)
            {
                var sp = c.SubPaths[i];
                if (!sp.Closed) continue;       // an open line is not an outline: it stays as it is when holes are left out
                double x = sp.PositionX, y = sp.PositionY;
                bool inside = false;
                for (int j = 1; j <= n && !inside; j++)
                {
                    if (j == i) continue;
                    var other = c.SubPaths[j];
                    if (other.Closed && other.IsPointInside(x, y)) inside = true;
                }
                if (inside) any = true; else outer.Add(i);
            }
            return any && outer.Count > 0 ? outer : null;
        }

        /// <summary>
        /// A new curve holding the closed outlines of <paramref name="c"/> that lie inside no other closed outline: the
        /// outside of a shape without its holes (the whole closed part when there are no holes). Open lines are left out.
        /// Null when <paramref name="c"/> has no closed outline. Same inside test as <see cref="OuterSubPaths"/>. The
        /// curve given is not changed. Emblem plan 3 step 6, round 3 (owner, 2026-12-08: an emblem's holes do not let the
        /// lines under it show through).
        /// </summary>
        internal static Curve OuterOutline(Curve c)
        {
            if (c == null) return null;
            var r = c.GetCopy();
            int n = r.SubPaths.Count;
            var keep = new bool[n + 1];
            for (int i = 1; i <= n; i++)
            {
                var sp = r.SubPaths[i];
                if (!sp.Closed) continue;
                double x = sp.PositionX, y = sp.PositionY;
                bool inside = false;
                for (int j = 1; j <= n && !inside; j++)
                {
                    if (j == i) continue;
                    var other = r.SubPaths[j];
                    if (other.Closed && other.IsPointInside(x, y)) inside = true;
                }
                keep[i] = !inside;
            }
            for (int i = n; i >= 1; i--) if (!keep[i]) r.SubPaths[i].Delete();
            return r.SubPaths.Count == 0 ? null : r;
        }

        internal static Color Rgb(int r, int g, int b)
        {
            var c = new Color();
            c.RGBAssign(r, g, b);
            return c;
        }

        /// <summary>Gives a shape the cutting outline: 0.003 in black, no fill.</summary>
        internal static void CuttingOutline(Shape s)
        {
            try { if (s.CanHaveFill) s.Fill.ApplyNoFill(); } catch { }
            try { if (s.CanHaveOutline) s.Outline.SetProperties(CutLine, Color: ToolKit.Gray(Black)); } catch { }
        }

        /// <summary>A uniform gray fill and no outline.</summary>
        internal static void Solid(Shape s, int k)
        {
            s.Fill.ApplyUniformFill(ToolKit.Shade(k));
            try { s.Outline.SetNoOutline(); } catch { }
        }

        // ------------------------------------------------------------------ mark layers

        /// <summary>Empties our mark layer on the page (it only ever holds marks), when it is there.</summary>
        internal static void ClearMarks(Page page, string name)
        {
            var l = FindLayer(page, name);
            if (l == null) return;
            var all = l.Shapes.All();
            if (all.Count > 0) all.Delete();
        }

        /// <summary>Our mark layer on the page, emptied, or made: visible, on top, never printed.</summary>
        internal static Layer MarkLayer(Page page, string name)
        {
            // keep the person's working layer active: new drawing must never land on a mark layer
            // (it would be ignored by the tools and deleted with the layer)
            Layer active = null;
            try { active = page.ActiveLayer; } catch { }
            var l = FindLayer(page, name);
            if (l == null) l = page.CreateLayer(name);
            else ClearMarks(page, name);
            try { l.Visible = true; l.Editable = true; l.Printable = false; } catch { }
            try { if (active != null && active.Name != name) active.Activate(); } catch { }
            return l;
        }

        /// <summary>True when the page has our mark layer and it holds something.</summary>
        internal static bool HasMarks(Page page, string name)
        {
            try { var l = FindLayer(page, name); return l != null && l.Shapes.Count > 0; } catch { return false; }
        }

        private static Layer FindLayer(Page page, string name)
        {
            foreach (Layer l in page.Layers)
            {
                try { if (!l.Master && l.Name == name) return l; } catch { }
            }
            return null;
        }

        /// <summary>A coloured copy of a path on a mark layer: outline only, optionally with arrowheads at the ends.</summary>
        internal static Shape Mark(Layer layer, Curve path, Color color, double width, bool arrows)
        {
            var m = layer.CreateCurve(path.GetCopy());
            m.Fill.ApplyNoFill();
            m.Outline.SetProperties(width, Color: color);
            if (arrows)
            {
                var head = Arrow();
                if (head != null)
                {
                    try { m.Outline.StartArrow = head; m.Outline.EndArrow = head; } catch { }
                }
            }
            return m;
        }

        // CorelDRAW's first arrowhead (null when there is none)
        private static ArrowHead Arrow()
        {
            try { var heads = ToolKit.App.ArrowHeads; return heads.Count > 0 ? heads[1] : null; } catch { return null; }
        }

        // ------------------------------------------------------------------ shop grayscale

        /// <summary>What <see cref="Grayscale"/> made.</summary>
        internal sealed class GrayResult
        {
            public int Pieces, Counters, Open, Text, Left;
            public List<Shape> Shapes = new List<Shape>();
        }

        /// <summary>
        /// The shop grayscale of an outline drawing: the shapes are ungrouped, combined and broken apart
        /// into pieces; pieces are filled black (K100) and pieces inside them (counters) 10 % frost, with
        /// each counter in front of the piece around it; unclosed lines get the thin black cutting outline;
        /// text is filled black and put on top. Bitmaps, PowerClips and effect groups are left as they were.
        /// <paramref name="joins"/> (inches), when given, joins and closes line ends that far apart first.
        /// </summary>
        internal static GrayResult Grayscale(IEnumerable<Shape> shapes, double[] joins = null, bool sharedEdges = false)
        {
            var res = new GrayResult();
            var text = new List<Shape>();
            var curves = new List<Shape>();
            foreach (var s in shapes)
            {
                if (ToolKit.IsText(s)) text.Add(s);
                else if (!HasPowerClip(s) && ToCurves(s)) curves.Add(s);
                else res.Left++;
            }

            var pieces = CombineAndBreak(curves, joins);
            if (sharedEdges) pieces = CloseSharedEdges(pieces);
            Colour(pieces, res);

            foreach (var t in text)
            {
                try { Solid(t, Black); t.OrderToFront(); res.Text++; res.Shapes.Add(t); } catch { res.Left++; }
            }
            return res;
        }

        /// <summary>Combines curves into one and breaks it apart again: one shape per closed outline or line.</summary>
        internal static List<Shape> CombineAndBreak(List<Shape> curves, double[] joins = null)
        {
            var list = new List<Shape>();
            if (curves.Count == 0) return list;
            var one = curves.Count == 1 ? curves[0] : Range(curves).Combine();
            if (joins != null) foreach (var tol in joins) Join(one.Curve, tol);
            return Break(one);
        }

        /// <summary>Breaks a curve into one shape per part (a one-part curve comes back as it is).</summary>
        internal static List<Shape> Break(Shape one)
        {
            var list = new List<Shape>();
            if (one.Curve.SubPaths.Count <= 1) { list.Add(one); return list; }
            foreach (Shape p in one.BreakApartEx()) list.Add(p);
            return list;
        }

        /// <summary>
        /// Closes lines that end on another line instead of on their own start: CAD drawings (EGA DXFs among them) draw
        /// two pieces that touch with one shared edge, so a base or a wing is an open line whose ends land on the die's
        /// side. For each still-open line, CorelDRAW's boundary (as the Smart Fill tool makes it) is taken on both sides
        /// of each of its segments. A boundary is kept when its probe point is not inside a closed piece already there
        /// (so it is an area that only the open lines enclose) and it is not a copy of one. A line is replaced by the
        /// kept boundaries when every one of its segments borders one; otherwise it stays as it was, with its outline.
        /// Lines that hang in the air (no enclosed area on either side) stay open. Tested 2026-12-04 on EGA-713.
        /// </summary>
        internal static List<Shape> CloseSharedEdges(List<Shape> pieces)
        {
            const double eps = 0.02, same = 0.003;
            const int maxProbes = 800;
            var open = pieces.Where(p => { try { return !AllClosed(p.Curve); } catch { return false; } }).ToList();
            if (open.Count == 0 || pieces.Count < 2) return pieces;

            var all = Range(pieces);
            var closed = pieces.Where(p => !open.Contains(p)).ToList();
            var known = new List<LinesBox>();
            foreach (var p in closed) { try { known.Add(BoxOf(p)); } catch { } }
            bool Copy(LinesBox b) => known.Any(k => Math.Abs(k.L - b.L) < same && Math.Abs(k.B - b.B) < same && Math.Abs(k.R - b.R) < same && Math.Abs(k.T - b.T) < same);
            bool InClosed(double x, double y) => closed.Any(c => { try { return c.Curve.IsPointInside(x, y); } catch { return false; } });

            var made = new List<Shape>();
            var replaced = new HashSet<Shape>();
            int probes = 0;
            foreach (var line in open)
            {
                var sides = new List<double[][]>();     // per segment: the probe points on its two sides
                try
                {
                    foreach (SubPath sp in line.Curve.SubPaths)
                    {
                        if (sp.Closed) continue;
                        foreach (Segment seg in sp.Segments)
                        {
                            double mx, my;
                            seg.GetPointPositionAt(out mx, out my, 0.5, cdrSegmentOffsetType.cdrParamSegmentOffset);
                            double dx = seg.EndNode.PositionX - seg.StartNode.PositionX, dy = seg.EndNode.PositionY - seg.StartNode.PositionY;
                            double len = Math.Sqrt(dx * dx + dy * dy);
                            if (len < 4 * eps) continue;
                            sides.Add(new[] { new[] { mx - dy / len * eps, my + dx / len * eps }, new[] { mx + dy / len * eps, my - dx / len * eps } });
                        }
                    }
                }
                catch (Exception ex) { Log.Write("tools: shared edges read failed: " + ex.Message); continue; }
                if (sides.Count == 0) continue;

                int covered = 0;
                foreach (var seg in sides)
                {
                    bool hit = false;
                    foreach (var pt in seg)
                    {
                        if (made.Any(m => { try { return m.Curve.IsPointInside(pt[0], pt[1]); } catch { return false; } })) { hit = true; continue; }
                        if (probes >= maxProbes || InClosed(pt[0], pt[1])) continue;
                        probes++;
                        Shape b = null;
                        try { b = all.CreateBoundary(pt[0], pt[1], true, false); } catch { }
                        if (b == null) continue;
                        LinesBox box;
                        try { box = BoxOf(b); } catch { try { b.Delete(); } catch { } continue; }
                        bool holds;
                        try { holds = b.Curve.IsPointInside(pt[0], pt[1]); } catch { holds = false; }
                        // a point outside the drawing gets the whole outer outline back from CorelDRAW: not an area
                        if (!holds || Copy(box)) { b.Delete(); continue; }
                        made.Add(b); known.Add(box); hit = true;
                    }
                    if (hit) covered++;
                }
                if (covered == sides.Count) replaced.Add(line);
            }
            if (probes >= maxProbes) Log.Write("tools: shared edges stopped after " + maxProbes + " probes");

            foreach (var r in replaced) { try { r.Delete(); } catch { } }
            Log.Write("tools: shared edges: " + open.Count + " open, " + replaced.Count + " replaced by " + made.Count + " shapes, " + probes + " probes");
            var list = pieces.Where(p => !replaced.Contains(p)).ToList();
            // a boundary carries the pieces inside it as holes: those pieces are on the page already, so only its outer outline is kept
            foreach (var m in made)
            {
                var parts = Break(m);
                var outer = parts.OrderByDescending(s => { try { return BoxOf(s).Area; } catch { return 0; } }).First();
                foreach (var s in parts) if (s != outer) { try { s.Delete(); } catch { } }
                list.Add(outer);
            }
            return list;
        }
        /// <summary>Joins line ends closer than <paramref name="tol"/> inches, then closes lines whose own two ends are that close.</summary>
        internal static void Join(Curve c, double tol)
        {
            try { c.JoinTouchingSubpaths(true, tol); } catch (Exception ex) { Log.Write("tools: lines join " + tol + " failed: " + ex.Message); }
            foreach (SubPath sp in c.SubPaths)
            {
                try
                {
                    if (sp.Closed || sp.Segments.Count < 2) continue;
                    double dx = sp.StartNode.PositionX - sp.EndNode.PositionX, dy = sp.StartNode.PositionY - sp.EndNode.PositionY;
                    if (Math.Sqrt(dx * dx + dy * dy) <= tol) sp.Closed = true;
                }
                catch { }
            }
        }

        /// <summary>Colours broken-apart pieces: black, with frost counters in front of the piece around them (and black
        /// islands inside counters, and so on); unclosed pieces get the cutting outline.</summary>
        internal static void Colour(List<Shape> pieces, GrayResult res)
        {
            var closed = new List<Shape>();
            foreach (var p in pieces)
            {
                if (p.Curve.SubPaths.Count == 0) { res.Left++; continue; }    // an empty curve: nothing to colour
                if (AllClosed(p.Curve)) closed.Add(p);
                else { CuttingOutline(p); res.Open++; res.Shapes.Add(p); }
            }

            int n = closed.Count;
            var box = closed.Select(BoxOf).ToArray();
            var probe = new double[n, 2];
            for (int i = 0; i < n; i++)
            {
                var start = closed[i].Curve.SubPaths[1].StartNode;
                probe[i, 0] = start.PositionX;
                probe[i, 1] = start.PositionY;
            }

            // depth = how many pieces a piece lies inside; parent = the innermost of them
            var depth = new int[n];
            var parent = Enumerable.Repeat(-1, n).ToArray();
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    if (i == j || box[j].Area <= box[i].Area || !box[j].Holds(box[i])) continue;
                    bool inside;
                    try { inside = closed[j].Curve.IsPointInside(probe[i, 0], probe[i, 1]); } catch { inside = false; }
                    if (!inside) continue;
                    depth[i]++;
                    if (parent[i] < 0 || box[j].Area < box[parent[i]].Area) parent[i] = j;
                }
            }

            foreach (int i in Enumerable.Range(0, n).OrderBy(i => depth[i]))
            {
                bool counter = depth[i] % 2 == 1;
                Solid(closed[i], counter ? Frost : Black);
                if (parent[i] >= 0) { try { closed[i].OrderFrontOf(closed[parent[i]]); } catch { } }
                if (counter) res.Counters++; else res.Pieces++;
                res.Shapes.Add(closed[i]);
            }
        }

        // ------------------------------------------------------------------ artistic media

        /// <summary>
        /// Breaks an artistic-media stroke into its drawn shapes and deletes its control path (the thin
        /// unfilled line it was drawn along). Returns the drawn shapes.
        /// </summary>
        internal static List<Shape> ReleaseMedia(Shape media)
        {
            var kept = new List<Shape>();
            foreach (Shape p in media.BreakApartEx())
            {
                if (IsControlPath(p)) p.Delete();
                else kept.Add(p);
            }
            return kept;
        }

        private static bool IsControlPath(Shape p)
        {
            if (!IsCurve(p) || HasFill(p)) return false;
            try { return !AllClosed(p.Curve); } catch { return false; }
        }
    }
}
