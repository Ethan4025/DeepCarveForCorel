using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The cutting of Compound emblems (docs\Emblem-Editor-Plan.md section 3 steps 5-14 and 11.4; round 3, 2026-12-09).
    /// Owner, 2026-12-08: the higher one in drawing order wins. The lines and fills of a lower emblem are cut away where a
    /// higher one sits on it, the top one keeps all its inner detail, and the outer lines of all of them become ONE joined
    /// outer line with no gap, drawn with the top emblem's line (owner Q5).
    ///
    /// Everything here works on COPIES of the emblems (the made parts); the user's own shapes are only read. Every shape
    /// made is put in the caller's list at once, so a failure can delete all of them.
    ///
    /// The rules (EmblemRules holds the same rules on plain numbers, self-tested in the build check):
    ///   - an emblem's area is its silhouette (Emblems.Silhouette: closed outer lines only, no holes);
    ///   - a line is split where it crosses the edge of a higher or a lower emblem (a place crossed twice split once), and each
    ///     piece is judged by its middle: under a higher emblem it goes; on the emblem's own outer edge it is a seam when
    ///     it runs across a lower emblem (kept) or outer (drawn once by the joined outer line); any other line is kept;
    ///   - a fill is cut by area (the higher emblems taken away) and drawn with no outline, so no second line appears along
    ///     the higher emblem's edge; a shape with a fill and a line becomes two: the fill behind, the line in front;
    ///   - pieces shorter than 0.01 in left over from cutting are dropped;
    ///   - the pieces keep each emblem's own drawing order (lowest emblem first) and the joined outer line goes in front.
    /// Where CorelDRAW refuses a step, that emblem keeps its lines whole and a plain warning says so.
    /// </summary>
    internal static class EmblemClip
    {
        /// <summary>How far (inches) each side of a line its two probe points are taken, to tell which side is inside.</summary>
        private const double Probe = 0.003;
        private const double TinyArea = 1e-8;

        // ------------------------------------------------------------------ curve helpers

        /// <summary>True for a missing curve or one with nothing in it.</summary>
        internal static bool Empty(Curve c)
        {
            try { return c == null || c.SubPaths.Count == 0 || c.Nodes.Count < 2; } catch { return true; }
        }

        /// <summary>True for a curve that encloses some area.</summary>
        internal static bool HasArea(Curve c)
        {
            try { return !Empty(c) && Math.Abs(c.Area) > TinyArea; } catch { return false; }
        }

        /// <summary>
        /// a WeldEx b (union, intersect ...). Null when CorelDRAW refuses (logged). <paramref name="knife"/> also takes off
        /// the hair-thin spikes a union can leave (the joined outer line, plan 3 step 11).
        /// </summary>
        internal static Curve Weld(Curve a, Curve b, cdrWeldMethod how, bool knife = false)
        {
            if (a == null || b == null) return null;
            try
            {
                int flags = (int)cdrWeldFlags.cdrWeldFlagAutoCloseOnFailure | (knife ? (int)cdrWeldFlags.cdrWeldFlagRemoveKnifeEdges : 0);
                return Retry(() => a.WeldEx(b, how, false, false, flags), "weld (" + how + ")");
            }
            catch (Exception ex)
            {
                Log.Write("tools: emblem weld (" + how + ") failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Runs a boolean once more with Optimization off when CorelDRAW fails it with RPC_E_SERVERFAULT (plan 3 step 21 and
        /// 11.5; round 4, 2026-12-09), as TextGeometry does for CreateExtrude. Optimization is put back as it was. Any other
        /// failure, or a second fault, goes to the caller.
        /// </summary>
        internal static T Retry<T>(Func<T> f, string what)
        {
            try { return f(); }
            catch (COMException ex) when (EmblemRules.IsServerFault(ex.HResult))
            {
                bool opt = false;
                try { opt = ToolKit.App.Optimization; ToolKit.App.Optimization = false; } catch { }
                Log.Write("tools: emblem " + what + ": CorelDRAW server fault, tried again with Optimization off");
                try { return f(); }
                finally { try { ToolKit.App.Optimization = opt; } catch { } }
            }
        }

        internal static (double L, double B, double R, double T)? BoxOf(Curve c)
        {
            try { if (c != null && c.GetBoundingBox(out double x, out double y, out double w, out double h)) return (x, y, x + w, y + h); } catch { }
            return null;
        }

        private static (double L, double B, double R, double T)? BoxOf(SubPath sp)
        {
            try { if (sp != null && sp.GetBoundingBox(out double x, out double y, out double w, out double h)) return (x, y, x + w, y + h); } catch { }
            return null;
        }

        private static bool Meet((double L, double B, double R, double T)? a, (double L, double B, double R, double T)? b) =>
            a == null || b == null || EmblemRules.BoxesMeet(a.Value, b.Value, Probe);

        private static bool In(Curve c, double x, double y)
        {
            try { return c != null && c.IsPointInside(x, y); } catch { return false; }
        }

        /// <summary>A copy of the curve's closed outlines only (open lines hold no fill); null when it has none.</summary>
        private static Curve ClosedOnly(Curve c)
        {
            if (c == null) return null;
            var r = c.GetCopy();
            for (int i = r.SubPaths.Count; i >= 1; i--) if (!r.SubPaths[i].Closed) r.SubPaths[i].Delete();
            return r.SubPaths.Count == 0 ? null : r;
        }

        /// <summary>
        /// True when two emblem silhouettes really meet (plan 3 step 5; owner Q4): the boxes first, then an overlap with
        /// some area, or edges that touch. When CorelDRAW can't tell (the weld is refused) the box answer stands.
        /// </summary>
        internal static bool Meet(Curve a, Curve b)
        {
            if (a == null || b == null) return false;
            if (!Meet(BoxOf(a), BoxOf(b))) return false;
            var x = Weld(a, b, cdrWeldMethod.cdrWeldMethodIntersect);
            if (x == null) return true;
            if (HasArea(x)) return true;
            try { return a.IntersectsWith(b); } catch { return false; }
        }

        // ------------------------------------------------------------------ the made parts

        /// <summary>What <see cref="Make"/> made, back to front: each emblem's pieces in that emblem's own drawing order
        /// (lowest emblem first; a part split in two keeps its place, its fill just behind its line), then the joined outer
        /// line at the very front. Review fix, 2026-12-09: all fills used to go behind all lines, so a black dot drawn on a
        /// white circle went behind it; the order inside each emblem is now kept as the owner drew it. The joined outer line
        /// runs only along the outside edge, so in front nothing hides half of it and it matches the top emblem's line.</summary>
        internal sealed class Made
        {
            public List<Shape> Parts = new List<Shape>();
            public Shape Outer;
            public List<string> Warnings = new List<string>();

            public IEnumerable<Shape> BackToFront()
            {
                foreach (var s in Parts) if (LinesGeometry.Alive(s)) yield return s;
                if (Outer != null && LinesGeometry.Alive(Outer)) yield return Outer;
            }
        }

        /// <summary>
        /// Makes the cut copies and the joined outer line for emblems given bottom to top: their shapes
        /// (<paramref name="members"/>), names (for warnings) and silhouettes (<paramref name="sils"/>, none null).
        /// Every shape made goes into <paramref name="temps"/> at once. Throws only when CorelDRAW fails outside the
        /// guarded steps; the caller then deletes <paramref name="temps"/>.
        /// </summary>
        internal static Made Make(IList<List<Shape>> members, IList<string> names, IList<Curve> sils, List<Shape> temps)
        {
            var made = new Made();
            int n = members.Count;
            string Name(int i) => i < names.Count && !string.IsNullOrWhiteSpace(names[i]) ? "\"" + names[i].Trim() + "\"" : "One emblem";

            // 1. the copies, each broken into its single parts, back to front (plan 3 step 8)
            var leaves = new List<List<Shape>>();
            for (int i = 0; i < n; i++) leaves.Add(CopyLeaves(members[i], Name(i), temps, made.Warnings));

            // 2. the joined outer line (plan 3 steps 11 and 13): every silhouette united, the outside only
            Curve outer = null;
            bool joined = true;
            foreach (var s in sils)
            {
                if (outer == null) { outer = s.GetCopy(); continue; }
                var next = Weld(outer, s, cdrWeldMethod.cdrWeldMethodUnion, true);
                if (next == null || Empty(next)) { joined = false; break; }
                outer = next;
            }
            if (joined)
            {
                try { outer = LinesGeometry.OuterOutline(outer); } catch { outer = null; }
                if (Empty(outer)) joined = false;
            }
            if (!joined) made.Warnings.Add("The outer lines could not be joined into one, so each emblem keeps its own outer line.");

            // its look: the top emblem's line (owner Q5, 2026-12-08). Taken from the top emblem's biggest part with a line,
            // copied BEFORE that part is cut. When the top emblem has no line there is no joined outer line (the owner
            // asked for the top emblem's line, so none is made up), and each emblem keeps its own outer line.
            Shape pen = null;
            if (joined)
            {
                var top = leaves[n - 1].Where(x => LinesGeometry.OutlineWidth(x) > 0).OrderByDescending(Area).FirstOrDefault();
                if (top == null)
                {
                    joined = false;
                    if (leaves.Take(n - 1).Any(l => l.Any(x => LinesGeometry.OutlineWidth(x) > 0)))
                        made.Warnings.Add(Name(n - 1) + " (the top emblem) has no outline, so there is no joined outer line: each emblem keeps its own outer line.");
                }
                else
                {
                    pen = top.Duplicate();
                    temps.Add(pen);
                }
            }

            // 3. each emblem cut by the ones above it (the top one is not cut, only its outer edge sorted)
            for (int i = 0; i < n; i++)
            {
                var higher = sils.Skip(i + 1).ToList();
                var lower = sils.Take(i).ToList();
                int refused = 0;
                foreach (var leaf in leaves[i]) refused += CutLeaf(leaf, sils[i], higher, lower, joined, made, temps);
                if (refused > 0)
                    made.Warnings.Add(Name(i) + ": " + EmblemRules.Count(refused, "line", "lines") + " could not be cut or joined, so " +
                                      (refused == 1 ? "it was" : "they were") + " kept whole. Check the piece there.");
            }

            // 4. the joined outer line itself: a line only, no fill, with the top emblem's line thickness and colour
            if (pen != null)
            {
                try
                {
                    pen.Curve.CopyAssign(outer);
                    try { pen.Fill.ApplyNoFill(); } catch { }
                    made.Outer = pen;
                }
                catch (Exception ex)
                {
                    Log.Write("tools: emblem outer line not drawn: " + ex.Message);
                    throw new ToolStop("Could not compound these emblems: the joined outer line could not be drawn (CorelDRAW said \"" +
                                       (ex.Message ?? "").Trim().TrimEnd('.') + "\"). Nothing was changed.");
                }
            }
            return made;
        }

        private static double Area(Shape s)
        {
            try { s.GetBoundingBox(out double x, out double y, out double w, out double h); return w * h; } catch { return 0; }
        }

        private static int ZOf(Shape s)
        {
            try { return s.ZOrder; } catch { return 0; }
        }

        /// <summary>Copies of an emblem's shapes, broken into single parts in curves, back to front, without the tags that
        /// would make them a second emblem, panel or granite piece. A part that can't be turned into curves (a picture or
        /// an effect) is left out and said; it stays in the hidden originals.</summary>
        private static List<Shape> CopyLeaves(List<Shape> member, string name, List<Shape> temps, List<string> warnings)
        {
            var list = new List<Shape>();
            int left = 0;
            foreach (var s in member)
            {
                var c = s.Duplicate();
                temps.Add(c);
                EmblemCompound.Untag(c);
                var parts = new List<Shape>();
                if (ToolKit.IsGroup(c))
                {
                    foreach (Shape q in c.UngroupAllEx()) { temps.Add(q); parts.Add(q); }
                }
                else parts.Add(c);
                // leaf overlays are not cut: the piece's own paint makes them again on the made parts (plan 9.3, round 5)
                foreach (var lf in parts.Where(EmblemColours.IsLeafOverlay).ToList()) { try { lf.Delete(); } catch { } parts.Remove(lf); }
                foreach (var p in parts.OrderByDescending(ZOf))
                {
                    if (LinesGeometry.ToCurves(p)) { list.Add(p); continue; }
                    left++;
                    try { p.Delete(); } catch { }
                }
            }
            if (left > 0)
                warnings.Add(name + ": " + EmblemRules.Count(left, "part", "parts") + " could not be turned into lines (a picture or an effect), so " +
                             (left == 1 ? "it was" : "they were") + " left out of the piece. Uncompound brings " + (left == 1 ? "it" : "them") + " back.");
            return list;
        }

        /// <summary>
        /// Cuts one part (a curve shape) of emblem with silhouette <paramref name="own"/>, given the silhouettes of the
        /// emblems above and below it. Its pieces go to made.Parts in the part's own place (the parts are taken back to
        /// front; a split part's fill piece first, then its line piece); a part with nothing left is deleted. Returns 1 when CorelDRAW refused a step and the part was kept whole, else 0.
        /// </summary>
        private static int CutLeaf(Shape leaf, Curve own, List<Curve> higher, List<Curve> lower, bool outerDrawn, Made made, List<Shape> temps)
        {
            bool fill = LinesGeometry.HasFill(leaf);
            bool line = LinesGeometry.OutlineWidth(leaf) > 0;
            Curve path;
            try { path = leaf.Curve; } catch { made.Parts.Add(leaf); return 1; }
            if (!fill && !line) { made.Parts.Add(leaf); return 0; }   // shows nothing: kept as it is
            var box = BoxOf(path);
            int refused = 0;

            // the fill: the higher emblems taken away by area (plan 3 step 9)
            Curve fillCurve = null;
            bool fillCut = false, fillGone = false;
            if (fill && higher.Count > 0 && higher.Any(h => Meet(box, BoxOf(h))))
            {
                try
                {
                    var area = ClosedOnly(path);
                    foreach (var h in higher)
                    {
                        if (area == null) break;
                        if (!Meet(BoxOf(area), BoxOf(h))) continue;
                        var cut = area;
                        var rest = Retry(() => Blastable.Subtract(cut, h), "fill cut");
                        if (rest == null) { fillGone = true; area = null; break; }
                        if (!ReferenceEquals(rest, area)) { fillCut = true; area = rest; }
                    }
                    fillCurve = area;
                }
                catch (Exception ex)
                {
                    Log.Write("tools: emblem fill not cut: " + ex.Message);
                    fillCut = fillGone = false;
                    refused = 1;
                }
            }

            // the line: split and sorted piece by piece (plan 3 steps 9 and 12)
            Curve lineCurve = null;
            bool lineCut = false;
            if (line)
            {
                try { lineCurve = CutLine(path, own, higher, lower, outerDrawn, out lineCut, ref refused); }
                catch (Exception ex)
                {
                    Log.Write("tools: emblem line not cut: " + ex.Message);
                    lineCut = false;
                    refused = 1;
                }
            }

            if (!fillCut && !fillGone && !lineCut)
            {
                // nothing to take away: the part stays whole, in its place
                made.Parts.Add(leaf);
                return Math.Min(1, refused);
            }
            if (fill && line)
            {
                // one fill and one line become two shapes: the fill with no outline behind, the line with no fill in front,
                // so no second line appears along the higher emblem's edge (owner, 2026-12-08: no gap and no extra outline)
                if (!fillGone)
                {
                    var f = leaf.Duplicate();
                    temps.Add(f);
                    if (fillCut) f.Curve.CopyAssign(fillCurve);
                    try { f.Outline.SetNoOutline(); } catch { }
                    made.Parts.Add(f);
                }
                try { leaf.Fill.ApplyNoFill(); } catch { }
                if (!lineCut) made.Parts.Add(leaf);
                else if (Empty(lineCurve)) leaf.Delete();
                else { leaf.Curve.CopyAssign(lineCurve); made.Parts.Add(leaf); }
            }
            else if (fill)
            {
                if (fillGone || Empty(fillCurve)) leaf.Delete();
                else { leaf.Curve.CopyAssign(fillCurve); made.Parts.Add(leaf); }
            }
            else
            {
                if (Empty(lineCurve)) leaf.Delete();
                else { leaf.Curve.CopyAssign(lineCurve); made.Parts.Add(leaf); }
            }
            return Math.Min(1, refused);
        }

        /// <summary>
        /// The kept pieces of a line (all its parts), or null when nothing is kept. <paramref name="cut"/> is false when
        /// every part is kept whole (the line is then left exactly as it was). A part that is cut and keeps more than one
        /// piece has its touching pieces joined again, so a kept stretch is one line.
        /// </summary>
        private static Curve CutLine(Curve path, Curve own, List<Curve> higher, List<Curve> lower, bool outerDrawn, out bool cut, ref int refused)
        {
            cut = false;
            Curve result = null;
            int count = path.SubPaths.Count;
            for (int k = 1; k <= count; k++)
            {
                var sp = path.SubPaths[k];
                var t = sp.GetCopy();
                var piece = t.SubPaths[1];
                bool failed = false;
                var cuts = Crossings(piece, higher, ref failed);
                cuts.AddRange(Crossings(piece, lower, ref failed));
                if (failed) refused = 1;
                if (cuts.Count == 0)
                {
                    if (!Keep(piece, own, higher, lower, outerDrawn)) { cut = true; continue; }
                }
                else
                {
                    // split at every crossing (plan 3 step 9); each split is found by its point, so an earlier split can't
                    // move a later one and no order is needed. A place crossed twice (where two edges meet) is split once.
                    // Review fix, 2026-12-09: repeats are told apart by their point, not by CrossPoint.Offset, which counts
                    // only within one segment, so two real crossings on different segments were taken for one and a line
                    // running from beside a higher emblem to under it was left whole (as LinesStencil already avoids)
                    var used = new List<(double X, double Y)>();
                    foreach (var x in cuts)
                    {
                        if (EmblemRules.SamePoint(used, x.X, x.Y)) continue;
                        used.Add((x.X, x.Y));
                        BreakAt(t, x.X, x.Y);
                    }
                    bool dropped = false;
                    for (int j = t.SubPaths.Count; j >= 1; j--)
                    {
                        var p = t.SubPaths[j];
                        double len = 0;
                        try { len = p.Length; } catch { }
                        if (len < EmblemRules.MinPiece || !Keep(p, own, higher, lower, outerDrawn)) { p.Delete(); dropped = true; }
                    }
                    if (!dropped) t = sp.GetCopy();   // every piece kept: the part stays exactly as it was
                    else
                    {
                        cut = true;
                        if (t.SubPaths.Count == 0) continue;
                        if (t.SubPaths.Count > 1) { try { t.JoinTouchingSubpaths(false, 0.0005); } catch { } }
                    }
                }
                if (result == null) result = t; else result.AppendCurve(t);
            }
            return result;
        }

        /// <summary>Where a line crosses the edges of these silhouettes (box test first): the points only (CorelDRAW's offset
        /// counts within one segment, so it is not used).</summary>
        private static List<(double X, double Y)> Crossings(SubPath piece, List<Curve> sils, ref bool failed)
        {
            var list = new List<(double X, double Y)>();
            var pb = BoxOf(piece);
            foreach (var c in sils)
            {
                if (c == null || !Meet(pb, BoxOf(c))) continue;
                int n;
                try { n = c.SubPaths.Count; } catch { failed = true; continue; }
                for (int i = 1; i <= n; i++)
                {
                    SubPath edge;
                    try { edge = c.SubPaths[i]; } catch { failed = true; continue; }
                    if (!Meet(pb, BoxOf(edge))) continue;
                    try
                    {
                        foreach (CrossPoint x in piece.GetIntersections(edge, cdrSegmentOffsetType.cdrAbsoluteSegmentOffset))
                            list.Add((x.PositionX, x.PositionY));
                    }
                    catch (Exception ex) { failed = true; Log.Write("tools: emblem crossing not found: " + ex.Message); }
                }
            }
            return list;
        }

        /// <summary>Splits the curve at the point (x, y) of its line. Never throws.</summary>
        private static void BreakAt(Curve t, double x, double y)
        {
            try
            {
                var seg = t.FindClosestSegment(x, y, out double param);
                if (seg == null) return;
                if (param <= 1e-6) seg.StartNode.BreakApart();
                else if (param >= 1 - 1e-6) seg.EndNode.BreakApart();
                else seg.BreakApartAt(param, cdrSegmentOffsetType.cdrParamSegmentOffset);
            }
            catch (Exception ex) { Log.Write("tools: emblem line not split: " + ex.Message); }
        }

        /// <summary>
        /// Whether a piece of line stays (plan 3 steps 9 and 12). It is judged at its middle and at two probe points just
        /// either side of it: any of them under a higher emblem and it goes. When exactly one probe is inside the emblem's
        /// own silhouette the piece is on its outer edge, sorted by <see cref="EmblemRules.SortEdge(bool, bool)"/> with the
        /// probe outside (across a lower emblem = seam, kept; else outer, drawn once by the joined outer line). Any other
        /// line inside the emblem stays. Unreadable pieces stay.
        /// </summary>
        private static bool Keep(SubPath p, Curve own, List<Curve> higher, List<Curve> lower, bool outerDrawn)
        {
            double len, mx, my, ax, ay, bx, by;
            try
            {
                len = p.Length;
                if (len <= 0) return false;
                double d = Math.Min(0.001, len / 4);
                p.GetPointPositionAt(out mx, out my, len / 2, cdrSegmentOffsetType.cdrAbsoluteSegmentOffset);
                p.GetPointPositionAt(out ax, out ay, len / 2 - d, cdrSegmentOffsetType.cdrAbsoluteSegmentOffset);
                p.GetPointPositionAt(out bx, out by, len / 2 + d, cdrSegmentOffsetType.cdrAbsoluteSegmentOffset);
            }
            catch { return true; }
            double tx = bx - ax, ty = by - ay, tl = Math.Sqrt(tx * tx + ty * ty);
            bool under;
            if (tl < 1e-9)
            {
                under = higher.Any(h => In(h, mx, my));
                return !under;
            }
            double nx = -ty / tl * Probe, ny = tx / tl * Probe;
            double x1 = mx + nx, y1 = my + ny, x2 = mx - nx, y2 = my - ny;
            under = higher.Any(h => In(h, mx, my) || In(h, x1, y1) || In(h, x2, y2));
            bool i1 = In(own, x1, y1), i2 = In(own, x2, y2);
            if (own == null || i1 == i2) return !under;          // a line inside the emblem, not its outer edge
            double ox = i1 ? x2 : x1, oy = i1 ? y2 : y1;          // the probe outside the emblem
            bool across = lower.Any(l => In(l, ox, oy));
            var kind = EmblemRules.SortEdge(under, across);
            return kind == EmblemRules.Edge.Seam || (kind == EmblemRules.Edge.Outer && !outerDrawn);
        }
    }
}
