using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Which stone piece an emblem (or a painted shape) belongs to (docs\Emblem-Editor-Plan.md 11.6; round 5, 2026-12-09).
    /// Owner Q10-5, 2026-12-08: "it belongs to the stone it is 50% or more on" (by area). Used for the emblem's granite
    /// inside and for the paint packet. WindowQuiet.StoneUnder (letters: the smallest stone under the middle) is not changed.
    /// </summary>
    internal static class EmblemStone
    {
        /// <summary>
        /// The stone for an emblem of area <paramref name="emblemArea"/>, given each stone's overlap with it and the stone's
        /// own area: the stone with the largest overlap of 50% or more of the emblem (a tie goes to the smaller stone); when
        /// none reaches 50%, the stone with the largest overlap (a tie again to the smaller stone); null when nothing
        /// overlaps (or the area is not a number above 0). Pure.
        /// </summary>
        internal static string Pick(double emblemArea, IList<(string Key, double Overlap, double StoneArea)> stones)
        {
            if (stones == null || stones.Count == 0 || double.IsNaN(emblemArea) || emblemArea <= 0) return null;
            const double eps = 1e-9;
            var touching = stones.Where(s => s.Key != null && s.Overlap > eps).ToList();
            if (touching.Count == 0) return null;
            var half = touching.Where(s => s.Overlap >= emblemArea * 0.5 - eps).ToList();
            var from = half.Count > 0 ? half : touching;
            double best = from.Max(s => s.Overlap);
            // owner Q10-5: 50/50 has no majority; the smaller stone is the one the emblem is most "on"
            return from.Where(s => Math.Abs(s.Overlap - best) <= Math.Max(eps, best * 1e-6))
                       .OrderBy(s => s.StoneArea).First().Key;
        }

        /// <summary>The granite stone pieces of a page that emblems can sit on: WindowQuiet.Stones without built panel
        /// pieces, "Emblem granite" shapes and other shapes that follow their stone. Empty for no page.</summary>
        internal static List<Shape> Stones(Page page)
        {
            if (page == null) return new List<Shape>();
            return WindowQuiet.Stones(page).Where(s =>
            {
                try
                {
                    if (EmblemColours.OwnGranite(s) || PanelsModel.PieceOf(s) != null) return false;
                    var role = ToolKit.GetTag(s, Emblems.RoleTag);
                    return string.IsNullOrEmpty(role);
                }
                catch { return false; }
            }).ToList();
        }

        /// <summary>
        /// The stone an area (an emblem's outline, a painted shape's path) belongs to by the 50% rule: the area of the
        /// outline (|Curve.Area|), and for each stone whose box meets it, the area of outline ∩ stone (a WeldEx intersect;
        /// the curves are CorelDRAW curves in memory, nothing is drawn). Null when it is on no stone. Never throws.
        /// </summary>
        internal static Shape Under(Curve outline, List<Shape> stones)
        {
            if (outline == null || stones == null || stones.Count == 0) return null;
            try
            {
                double area = Math.Abs(outline.Area);
                if (!(area > 1e-9)) return null;
                var box = EmblemClip.BoxOf(outline);
                var rows = new List<(string, double, double)>();
                for (int i = 0; i < stones.Count; i++)
                {
                    var st = stones[i];
                    try
                    {
                        if (box != null && (st.RightX < box.Value.L || st.LeftX > box.Value.R || st.TopY < box.Value.B || st.BottomY > box.Value.T)) continue;
                        var sc = LinesGeometry.PathOf(st);
                        if (sc == null) continue;
                        var meet = EmblemClip.Weld(outline, sc, cdrWeldMethod.cdrWeldMethodIntersect);
                        double over = 0;
                        try { over = meet == null || EmblemClip.Empty(meet) ? 0 : Math.Abs(meet.Area); } catch { }
                        double sa = 0;
                        try { sa = Math.Abs(sc.Area); } catch { sa = st.SizeWidth * st.SizeHeight; }
                        rows.Add((i.ToString(), over, sa));
                    }
                    catch (Exception ex) { Log.Write("tools: emblem stone: a stone not read: " + ex.Message); }
                }
                var key = Pick(area, rows);
                return key == null ? null : stones[int.Parse(key)];
            }
            catch (Exception ex) { Log.Write("tools: emblem stone not found: " + ex.Message); return null; }
        }

        /// <summary>The stone an emblem (one member: its shapes) belongs to, by its outline; null when none.</summary>
        internal static Shape Under(IEnumerable<Shape> member, List<Shape> stones)
        {
            var sil = Emblems.Silhouette(member);
            return Under(sil, stones);
        }

        /// <summary>
        /// The smallest stone under the middle of these shapes' box, or null (review, 2026-12-09): for the window's read
        /// of an emblem that is only lettering, whose outline the read leaves out (reading lettering takes a copy in
        /// curves, and a read must never change the drawing). Reads only, never throws.
        /// </summary>
        internal static Shape UnderMiddle(IEnumerable<Shape> member, List<Shape> stones)
        {
            try
            {
                var list = (member ?? Enumerable.Empty<Shape>()).ToList();
                if (list.Count == 0 || stones == null || stones.Count == 0) return null;
                double l = double.MaxValue, b = double.MaxValue, r = double.MinValue, t = double.MinValue;
                foreach (var s in list)
                {
                    s.GetBoundingBox(out double x, out double y, out double w, out double h);
                    l = Math.Min(l, x); b = Math.Min(b, y); r = Math.Max(r, x + w); t = Math.Max(t, y + h);
                }
                double cx = (l + r) / 2, cy = (b + t) / 2;
                return stones.Where(st => { try { return cx >= st.LeftX && cx <= st.RightX && cy >= st.BottomY && cy <= st.TopY; } catch { return false; } })
                             .OrderBy(st => { try { return st.SizeWidth * st.SizeHeight; } catch { return double.MaxValue; } }).FirstOrDefault();
            }
            catch { return null; }
        }
    }
}
