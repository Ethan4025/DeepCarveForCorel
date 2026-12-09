using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The paint packet for the quote (docs\Emblem-Editor-Plan.md 9.8 and 11.6; round 5, 2026-12-09). Owner Q10-4,
    /// 2026-12-08: "one field per paint colour, each with the total square inches that paint covers" on each stone piece
    /// (it helps price leafing); DeepCarve prices it, the add-on only counts. The Pricing work reads it through
    /// ShapeBuilder.PaintCount.Source, which the add-on's start-up sets to <see cref="ForPiece"/>.
    ///
    /// The area of one use (owner, 2026-12-09; an estimate, the help page says so):
    ///   - fill paint (DeepCarvePaint while it still shows): |Curve.Area| of the shape (text by its drawn outline, else its box; never a copy, so reading changes nothing);
    ///   - line paint (DeepCarveLinePaint while the line still shows it): line length × line width;
    ///   - leaf keeps its own name ("Gold leaf").
    /// Left out: leaf overlays, "Emblem granite" shapes and the hidden originals of compounded pieces. A painted shape
    /// belongs to the stone it is 50% or more on (owner Q10-5, EmblemStone); one on no stone is logged and left out.
    /// </summary>
    internal static class PaintPacket
    {
        // ------------------------------------------------------------------ pure

        /// <summary>Adds <paramref name="sqIn"/> square inches of <paramref name="paint"/> to the totals (names match
        /// without case; blank names, NaN and negative areas are ignored).</summary>
        internal static void Add(Dictionary<string, PaintUse> totals, string paint, double sqIn)
        {
            if (totals == null || string.IsNullOrWhiteSpace(paint) || double.IsNaN(sqIn) || double.IsInfinity(sqIn) || sqIn < 0) return;
            var name = paint.Trim();
            var key = name.ToLowerInvariant();
            if (!totals.TryGetValue(key, out var u)) { u = new PaintUse { Paint = name, SquareInches = 0 }; totals[key] = u; }
            u.SquareInches += sqIn;
        }

        /// <summary>The packet's list: one entry per paint, sorted by name, each rounded to 0.1 sq in; entries that round to
        /// 0 are dropped.</summary>
        internal static IList<PaintUse> Totals(Dictionary<string, PaintUse> totals)
        {
            var list = new List<PaintUse>();
            if (totals == null) return list;
            foreach (var u in totals.Values.OrderBy(x => x.Paint, StringComparer.OrdinalIgnoreCase))
            {
                double r = Math.Round(u.SquareInches, 1, MidpointRounding.AwayFromZero);
                if (r <= 0) continue;
                list.Add(new PaintUse { Paint = u.Paint, SquareInches = r });
            }
            return list;
        }

        /// <summary>The area a painted line covers: its length × its width (inches; 0 for bad numbers).</summary>
        internal static double LineArea(double length, double width) =>
            double.IsNaN(length) || double.IsNaN(width) || length <= 0 || width <= 0 ? 0 : length * width;

        /// <summary>
        /// The Shape Builder's key for the one stone piece a part belongs to (as ShapesBand: <c>stone + "|" + piece</c>):
        /// the piece id, else the part id before "-" (a wing "p2-wingL" belongs to "p2"), else "main" (a single stone's
        /// one piece, as the quote names it: SbArt.PartIds). Null for no tag, no stone, a preview or an end view.
        /// </summary>
        internal static string PieceKeyOf(JObject tag)
        {
            if (tag == null) return null;
            try
            {
                var stone = ((string)tag["stone"] ?? "").Trim();
                if (stone.Length == 0) return null;
                if ((bool?)tag["preview"] ?? false) return null;
                if ((string)tag["view"] == "end") return null;
                var piece = ((string)tag["pieceId"] ?? "").Trim();
                if (piece.Length == 0) piece = (((string)tag["partId"] ?? "").Split('-')[0]).Trim();
                if (piece.Length == 0) piece = "main";
                return stone + "|" + piece;
            }
            catch { return null; }
        }

        /// <summary>
        /// True when the quote's key <paramref name="want"/> names the piece whose own key is <paramref name="own"/>. The
        /// quote may name a one-piece stone "main" (SbArt.PartIds) while its part carries an id of its own, so "main"
        /// also matches the only piece of that stone (<paramref name="onlyPiece"/>).
        /// </summary>
        internal static bool Matches(string want, string own, bool onlyPiece)
        {
            if (want == null || own == null) return false;
            if (string.Equals(want.Trim(), own, StringComparison.Ordinal)) return true;
            int a = want.IndexOf('|'), b = own.IndexOf('|');
            if (a < 0 || b < 0) return false;
            if (!string.Equals(want.Substring(0, a).Trim(), own.Substring(0, b), StringComparison.Ordinal)) return false;
            var wp = want.Substring(a + 1).Trim();
            if (wp == "main" && onlyPiece) return true;
            // a part id with its wing ("p2-wingL") names the piece "p2" too
            return wp.Split('-')[0] == own.Substring(b + 1);
        }

        // ------------------------------------------------------------------ the drawing (reads only)

        /// <summary>
        /// The paint on one stone piece of the drawing in front (ShapeBuilder.PaintCount.Source; owner Q10-4): every stone
        /// page (not the Shape Builder's face pages, no previews, no end views), the stone parts whose key matches, and the
        /// paint of every painted shape that belongs to them by the 50% rule. Never throws: an empty list on any problem,
        /// logged as "paint packet: ...". Uses CorelDRAW, so call it on CorelDRAW's thread.
        /// </summary>
        internal static IList<PaintUse> ForPiece(string pieceKey)
        {
            var empty = new List<PaintUse>();
            if (string.IsNullOrWhiteSpace(pieceKey)) return empty;
            try
            {
                return ToolKit.Look(d =>
                {
                    var totals = new Dictionary<string, PaintUse>();
                    foreach (Page page in d.Pages)
                    {
                        try
                        {
                            if (SbLinks.Mark(page) != null) continue;   // a face page shows a picture of the stone
                            Count(page, pieceKey, totals);
                        }
                        catch (Exception ex) { Log.Write("paint packet: a page not read: " + ex.Message); }
                    }
                    var list = Totals(totals);
                    Log.Write("paint packet: " + pieceKey + ": " + (list.Count == 0 ? "no paint" :
                              string.Join(", ", list.Select(u => u.Paint + " " + u.SquareInches.ToString("0.0", CultureInfo.InvariantCulture) + " sq in"))));
                    return list;
                });
            }
            catch (Exception ex) { Log.Write("paint packet: " + ex.Message); return empty; }
        }

        // the stone parts of a page (Shape Builder parts, not previews or end views) with their piece key
        private static List<(Shape Shape, string Key)> StoneParts(Page page)
        {
            var list = new List<(Shape, string)>();
            foreach (var top in FillsGranite.PageShapes(page))
                foreach (var leaf in ToolKit.Leaves(top))
                {
                    var t = ToolKit.GetTag(leaf, ShapesBuilder.Tag);
                    if (string.IsNullOrEmpty(t) || !t.TrimStart().StartsWith("{")) continue;
                    JObject o;
                    try { o = JObject.Parse(t); } catch { continue; }
                    var key = PieceKeyOf(o);
                    if (key != null) list.Add((leaf, key));
                }
            return list;
        }

        private static void Count(Page page, string want, Dictionary<string, PaintUse> totals)
        {
            var parts = StoneParts(page);
            if (parts.Count == 0) return;
            var stone = want.Split('|')[0].Trim();
            bool only = parts.Where(p => p.Key.StartsWith(stone + "|", StringComparison.Ordinal)).Select(p => p.Key).Distinct().Count() == 1;
            var mine = new HashSet<int>();
            foreach (var p in parts) if (Matches(want, p.Key, only)) { try { mine.Add(p.Shape.StaticID); } catch { } }
            if (mine.Count == 0) return;
            var stones = parts.Select(p => p.Shape).ToList();
            var partIds = new HashSet<int>();
            foreach (var p in stones) { try { partIds.Add(p.StaticID); } catch { } }

            foreach (var top in FillsGranite.PageShapes(page))
            {
                try
                {
                    if (Proofs.ProofInfoBar.IsInfoBar(top)) continue;
                    var uses = Uses(top, partIds);
                    if (uses.Count == 0) continue;
                    var on = StoneOf(top, stones);
                    int id = -1;
                    try { id = on?.StaticID ?? -1; } catch { }
                    if (on == null) { Log.Write("paint packet: paint on no stone left out (" + string.Join(", ", uses.Select(u => u.Paint).Distinct()) + ")"); continue; }
                    if (!mine.Contains(id)) continue;
                    foreach (var u in uses) Add(totals, u.Paint, u.SquareInches);
                }
                catch (Exception ex) { Log.Write("paint packet: a shape not read: " + ex.Message); }
            }
        }

        // the stone a painted top-level shape belongs to: by its outline (50% rule); a shape with no closed outline by the
        // smallest stone under its middle
        private static Shape StoneOf(Shape top, List<Shape> stones)
        {
            Curve sil = null;
            // textToo false (review, 2026-12-09): the packet only reads, and reading lettering through a copy in curves
            // would add undo steps and mark the drawing changed; lettering alone goes by its middle below
            try { sil = Emblems.Silhouette(new[] { top }, null, false); } catch { }
            if (sil != null) return EmblemStone.Under(sil, stones);
            double cx = top.CenterX, cy = top.CenterY;
            return stones.Where(st => { try { return cx >= st.LeftX && cx <= st.RightX && cy >= st.BottomY && cy <= st.TopY; } catch { return false; } })
                         .OrderBy(st => { try { return st.SizeWidth * st.SizeHeight; } catch { return double.MaxValue; } }).FirstOrDefault();
        }

        /// <summary>The paint uses inside one top-level shape (stone parts, leaf overlays, emblem granite and the hidden
        /// originals left out).</summary>
        private static List<PaintUse> Uses(Shape top, HashSet<int> stoneParts)
        {
            var list = new List<PaintUse>();
            foreach (var leaf in ToolKit.Leaves(top))
            {
                try
                {
                    try { if (stoneParts.Contains(leaf.StaticID)) continue; } catch { }
                    var role = ToolKit.GetTag(leaf, Emblems.RoleTag);
                    if (role == EmblemColours.RoleLeaf || role == EmblemColours.RoleGranite) continue;
                    if (EmblemColours.OwnGranite(leaf)) continue;
                    // fill paint: the mark on the leaf or a group around it (the Paint tool marks the whole lettering)
                    var fill = FillPaint(leaf, top);
                    if (fill != null)
                    {
                        double a = FillArea(leaf);
                        if (a > 0) list.Add(new PaintUse { Paint = fill, SquareInches = a });
                    }
                    if (ToolKit.IsText(leaf)) continue;
                    var line = EmblemColours.LinePaintOf(leaf);
                    if (line != null)
                    {
                        double len = 0;
                        try { len = LinesGeometry.PathOf(leaf)?.Length ?? 0; } catch { }
                        double a = LineArea(len, LinesGeometry.OutlineWidth(leaf));
                        if (a > 0) list.Add(new PaintUse { Paint = line.Name, SquareInches = a });
                    }
                }
                catch { }
            }
            return list;
        }

        private static string FillPaint(Shape leaf, Shape top)
        {
            var p = leaf;
            for (int depth = 0; p != null && depth < 12; depth++)
            {
                try
                {
                    if (EngravingTypes.PaintOf(p) != null && FillsPaints.StillPainted(p))
                    {
                        var name = EngravingTypes.PaintOf(p).Paint;
                        // the leaf itself must show paint (a granite panel inside painted lettering does not)
                        bool can = false;
                        try { can = leaf.CanHaveFill && leaf.Fill.Type != cdrFillType.cdrNoFill; } catch { }
                        return can && !FillsGranite.IsPattern(leaf) ? name : null;
                    }
                }
                catch { }
                if (SameShape(p, top)) break;
                Shape up = null;
                try { up = p.ParentGroup; } catch { }
                p = up;
            }
            return null;
        }

        private static double FillArea(Shape leaf)
        {
            try
            {
                // lettering is read from its drawn outline, never from a copy in curves (review, 2026-12-09: the packet
                // only reads, so it must not add undo steps or mark the drawing changed). When CorelDRAW gives no drawn
                // outline for it, its box is counted (a little more paint than it takes, never less) and that is logged.
                var c = LinesGeometry.PathOf(leaf);
                if (c == null && ToolKit.IsText(leaf))
                {
                    leaf.GetBoundingBox(out double x, out double y, out double w, out double h);
                    Log.Write("paint packet: lettering counted by its box (its outline could not be read)");
                    return Math.Abs(w * h);
                }
                return c == null ? 0 : Math.Abs(c.Area);
            }
            catch { return 0; }
        }

        private static bool SameShape(Shape a, Shape b)
        {
            try { return a.StaticID == b.StaticID; } catch { return false; }
        }
    }
}
