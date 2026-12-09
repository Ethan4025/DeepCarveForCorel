using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>What a cap-height sizing did: how many objects were sized, how many were left alone, and a note for the user (or null).</summary>
    internal sealed class TextSizeResult
    {
        public int Sized;
        public int Skipped;
        public string Message;
    }

    /// <summary>
    /// The drawing work of the Text tools and the lettering panel. Methods that change the drawing expect to
    /// run inside <see cref="ToolKit.Run"/> (inches, one undo step) unless they say they start it themselves.
    /// </summary>
    internal static class TextGeometry
    {
        private const string SizesKey = "text.sizes";
        private const string LastSizeKey = "text.cap-height";
        private const string KeyCharKey = "text.key-char";
        private static readonly double[] DefaultSizes = { 0.5, 0.75, 1, 1.25, 1.5 };

        /// <summary>Shadow lettering is built from copies this far apart (fine enough that the steps cannot be seen or cut).</summary>
        private const double ShadowStep = 0.004;
        /// <summary>Fallback chisel bevel (extrude bevel) depth and angle, when the Bevel effect cannot be made.</summary>
        private const double FallbackBevelDepth = 0.03, FallbackBevelAngle = 45;

        // ------------------------------------------------------------ remembered values

        /// <summary>The cap-height size list (remembered; .5, .75, 1, 1.25, 1.5 in at first).</summary>
        internal static List<double> Sizes()
        {
            var saved = ToolSettings.Get<List<double>>(SizesKey);
            var list = (saved ?? DefaultSizes.ToList()).Where(v => v > 0 && v < 1000).Distinct().OrderBy(v => v).ToList();
            return list.Count > 0 ? list : DefaultSizes.ToList();
        }

        internal static void SetSizes(IEnumerable<double> sizes)
        {
            ToolSettings.Put(SizesKey, sizes.Where(v => v > 0 && v < 1000).Select(v => Math.Round(v, 4)).Distinct().OrderBy(v => v).ToList());
        }

        /// <summary>The cap height used last (1 in at first).</summary>
        internal static double LastSize() => ToolSettings.Number(LastSizeKey, 1.0);

        /// <summary>The character whose height is the cap height (H unless the user chose another).</summary>
        internal static string KeyChar()
        {
            var k = ToolSettings.Text(KeyCharKey, "H");
            return string.IsNullOrWhiteSpace(k) ? "H" : k.Trim().Substring(0, 1);
        }

        internal static void SetKeyChar(string key)
        {
            key = (key ?? "").Trim();
            if (key.Length != 1) throw new ToolStop("The key character must be one letter, for example H.");
            ToolSettings.SetText(KeyCharKey, key);
        }

        // ------------------------------------------------------------ shapes

        /// <summary>The shapes of a range (CorelDRAW's ranges are not LINQ-friendly).</summary>
        internal static List<Shape> Each(ShapeRange r)
        {
            var list = new List<Shape>();
            if (r == null) return list;
            foreach (Shape s in r) list.Add(s);
            return list;
        }

        /// <summary>Every text object in the selection, also inside groups.</summary>
        internal static IEnumerable<Shape> Texts(ShapeRange sel) => Each(sel).SelectMany(ToolKit.Leaves).Where(ToolKit.IsText);

        /// <summary>The outline of a shape (a group: all its parts welded) as one curve, or null when it has none.</summary>
        private static Curve Silhouette(Shape s)
        {
            Curve all = null;
            foreach (var leaf in ToolKit.Leaves(s))
            {
                Curve c = null;
                try { c = leaf.DisplayCurve; } catch { }
                // live text has no display curve: take the outline of a temporary copy in curves
                if (c == null && ToolKit.IsText(leaf)) c = TextAsCurve(leaf);
                if (c == null) continue;
                try { if (c.SubPaths.Count == 0) continue; } catch { continue; }
                try { all = all == null ? c.GetCopy() : all.WeldWith(c); }
                catch (Exception ex) { Log.Write("tools: a part was left out of the outline: " + ex.Message); }
            }
            return all;
        }

        /// <summary>The letters of a text object as one curve (from a copy converted to curves, then removed).</summary>
        private static Curve TextAsCurve(Shape text)
        {
            Shape copy = null;
            try
            {
                copy = text.Duplicate();
                copy.ConvertToCurves();
                return copy.Curve.GetCopy();
            }
            catch (Exception ex) { Log.Write("tools: text outline not read: " + ex.Message); return null; }
            finally { try { copy?.Delete(); } catch { } }
        }

        private static Curve Shifted(Curve c, double dx, double dy)
        {
            var copy = c.GetCopy();
            foreach (SubPath p in copy.SubPaths) p.Move(dx, dy);
            return copy;
        }

        /// <summary>Puts a new black shape made from <paramref name="c"/> directly behind <paramref name="owner"/>.</summary>
        private static Shape BlackBehind(Shape owner, Curve c)
        {
            var shape = owner.Layer.CreateCurve(c);
            shape.Fill.ApplyUniformFill(ToolKit.Gray(100));
            shape.Outline.SetNoOutline();
            shape.OrderBackOf(owner);
            return shape;
        }

        // ------------------------------------------------------------ cap height

        /// <summary>
        /// Sizes the selection so the capitals are <paramref name="target"/> inches tall, as one undo step. Text: each text
        /// object on its own, by the height of <paramref name="key"/> in its font. Curves (one line of capitals): the whole
        /// selection together, by its tallest letter. Remembers the size.
        /// </summary>
        internal static TextSizeResult SizeSelection(ShapeRange sel, double target, string key, bool curves)
        {
            if (target <= 0) throw new ToolStop("Choose a Letter Size above 0.");
            if (!curves && !Texts(sel).Any())
                throw new ToolStop("There is no text in the selection. For lettering already in curves, tick \"one line of capitals\".");
            ToolSettings.SetNumber(LastSizeKey, target);
            var result = ToolKit.Run("Set Letter Size", d => curves ? SizeCurves(sel, target) : SizeTexts(sel, target, key));
            Log.Write("tools: cap height " + ToolDialogs.Num(target) + " in on " + result.Sized + " objects" + (curves ? " (curves)" : "") + ", skipped " + result.Skipped);
            return result;
        }

        private static TextSizeResult SizeTexts(ShapeRange sel, double target, string key)
        {
            var r = new TextSizeResult();
            int blocked = 0;
            foreach (var t in Texts(sel).ToList())
            {
                // locked text cannot be sized; text flowing through linked frames shares one story with other frames,
                // so a measuring copy could change them: both are left alone
                if (ToolKit.IsLocked(t) || Linked(t)) { blocked++; continue; }
                double h = MeasureCap(t, key);
                if (h <= 1e-6) { r.Skipped++; continue; }
                double f = target / h;
                try { if (Math.Abs(f - 1) > 1e-5) t.StretchEx(t.CenterX, t.CenterY, f, f, true); }
                catch (Exception ex) { Log.Write("tools: text not sized: " + ex.Message); blocked++; continue; }
                r.Sized++;
            }
            var notes = new List<string>();
            if (r.Skipped > 0)
                notes.Add(r.Skipped + (r.Skipped == 1 ? " text was" : " texts were") + " left as they were: their font has no \"" + key + "\" to measure.");
            if (blocked > 0)
                notes.Add(blocked + (blocked == 1 ? " text was" : " texts were") + " left as they were: locked, or flowing through linked text frames.");
            r.Skipped += blocked;
            if (notes.Count > 0) r.Message = string.Join(" ", notes);
            return r;
        }

        private static TextSizeResult SizeCurves(ShapeRange sel, double target)
        {
            double tallest = 0;
            foreach (var s in Each(sel))
            {
                var c = Silhouette(s);
                if (c == null) continue;
                foreach (SubPath p in c.SubPaths)
                {
                    double x = 0, y = 0, w = 0, h = 0;
                    if (p.GetBoundingBox(out x, out y, out w, out h)) tallest = Math.Max(tallest, h);
                }
            }
            if (tallest <= 1e-6) throw new ToolStop("The selection has no letters to measure.");
            double f = target / tallest;
            double sx = 0, sy = 0, sw = 0, sh = 0;
            sel.GetBoundingBox(out sx, out sy, out sw, out sh);
            if (Math.Abs(f - 1) > 1e-5) sel.StretchEx(sx + sw / 2, sy + sh / 2, f, f, true);
            return new TextSizeResult { Sized = sel.Count };
        }

        /// <summary>
        /// The true height of <paramref name="key"/> in this text's font, size and scaling: a copy holding only that
        /// character, turned upright and converted to curves, is measured and deleted (inside the caller's undo step).
        /// 0 when the font draws nothing for it.
        /// </summary>
        internal static double MeasureCap(Shape text, string key)
        {
            Shape copy = null;
            if (Linked(text)) return 0;
            try
            {
                copy = text.Duplicate();
                double angle = copy.RotationAngle;
                if (Math.Abs(angle) > 0.001) copy.Rotate(-angle);
                copy.Text.Story.Text = key;
                copy.ConvertToCurves();
                return copy.SizeHeight;
            }
            catch (Exception ex) { Log.Write("tools: cap height not measured: " + ex.Message); return 0; }
            finally { try { copy?.Delete(); } catch { } }
        }

        /// <summary>True for paragraph text flowing through more than one linked frame (its story is shared).</summary>
        internal static bool Linked(Shape text)
        {
            try { return text.Text.FramesInLink > 1; } catch { return false; }
        }

        /// <summary>
        /// A quick estimate of a text's cap height from the font file (no change to the drawing: for the panel's
        /// read-out). Null when the font cannot be read.
        /// </summary>
        internal static double? EstimateCap(Shape text, string key)
        {
            try
            {
                var story = text.Text.Story;
                double pt = story.Size;
                if (pt <= 0) return null;
                double d11 = 0, d12 = 0, d21 = 0, d22 = 0, tx = 0, ty = 0;
                text.GetMatrix(out d11, out d12, out d21, out d22, out tx, out ty);
                double scaleY = Math.Sqrt(d12 * d12 + d22 * d22);
                if (scaleY <= 0) scaleY = 1;
                var h = TextFontMetrics.GlyphHeight(story.Font, story.Bold, story.Italic, key[0], pt / 72.0);
                return h == null ? (double?)null : h.Value * scaleY;
            }
            catch { return null; }
        }

        // ------------------------------------------------------------ effects

        /// <summary>
        /// The finish shade <paramref name="face"/> (Frost, K10: Steeled outline; the Dusted shade: Dusted outline) on each
        /// selected object, no outline on it, and a black band <paramref name="width"/> wide behind it (its outline grown
        /// outward, round corners). Returns how many objects got one.
        /// </summary>
        internal static int Frost(ShapeRange sel, double width, GraniteFinish face = GraniteFinish.Frost)
        {
            int n = 0;
            foreach (var s in Each(sel))
            {
                if (ToolKit.IsLocked(s)) continue;
                var c = Silhouette(s);
                if (c == null) continue;
                Curve band;
                try { band = c.Contour(width, cdrContourDirection.cdrContourOutside, cdrContourEndCapType.cdrContourRoundCap, cdrContourCornerType.cdrContourCornerRound).WeldWith(c); }
                catch (Exception ex) { Log.Write("tools: frosted outline band not made: " + ex.Message); continue; }
                BlackBehind(s, band);
                foreach (var leaf in ToolKit.Leaves(s))
                {
                    try { if (leaf.CanHaveFill) leaf.Fill.ApplyUniformFill(ToolKit.Shade(FillsFinish.K(face))); }
                    catch (Exception ex) { Log.Write("tools: face fill not set (outline band): " + ex.Message); }
                    try { if (leaf.CanHaveOutline) leaf.Outline.SetNoOutline(); } catch { }
                }
                n++;
            }
            return n;
        }

        /// <summary>
        /// A solid black shadow behind each selected object, reaching <paramref name="depth"/> down and right (the shape
        /// swept along the diagonal, as one curve). Black faces become frost so the shadow shows. Returns how many.
        /// </summary>
        internal static int Shadow(ShapeRange sel, double depth)
        {
            int n = 0;
            int steps = Math.Max(1, (int)Math.Ceiling(depth / ShadowStep));
            foreach (var s in Each(sel))
            {
                if (ToolKit.IsLocked(s)) continue;
                var c = Silhouette(s);
                if (c == null) continue;
                var sweep = c.GetCopy();
                try
                {
                    for (int i = 1; i <= steps; i++)
                    {
                        double o = depth * i / steps;
                        sweep = sweep.WeldWith(Shifted(c, o, -o));
                    }
                }
                catch (Exception ex) { Log.Write("tools: shadow not made: " + ex.Message); continue; }
                BlackBehind(s, sweep);
                foreach (var leaf in ToolKit.Leaves(s))
                    if (ToolKit.GrayK(leaf) == 100)
                    {
                        try { leaf.Fill.ApplyUniformFill(ToolKit.Shade(FillsFinish.K(GraniteFinish.Frost))); }
                        catch (Exception ex) { Log.Write("tools: face fill not set (shadow): " + ex.Message); }
                    }
                n++;
            }
            return n;
        }

        /// <summary>The objects Chisel bevel works on: text and black (K100) shapes, also inside groups.</summary>
        internal static IEnumerable<Shape> BevelTargets(ShapeRange sel) =>
            Each(sel).SelectMany(ToolKit.Leaves).Where(s => ToolKit.IsText(s) || IsPlainShape(s) && ToolKit.GrayK(s) == 100);

        private static bool IsPlainShape(Shape s)
        {
            try
            {
                var t = s.Type;
                return t == cdrShapeType.cdrCurveShape || t == cdrShapeType.cdrRectangleShape || t == cdrShapeType.cdrEllipseShape
                    || t == cdrShapeType.cdrPolygonShape || t == cdrShapeType.cdrPerfectShape;
            }
            catch { return false; }
        }

        /// <summary>
        /// Gives each bevel target a chisel bevel: a bevel-only extrude (the faces stay as they are, the bevel
        /// facets are shaded) lit from the top left. Returns how many got one; <paramref name="failed"/>
        /// counts those left as they were. (CorelDRAW's Bevel docker effect cannot be made from the object
        /// model: CreateCustomEffect("Bevel") is refused with a type mismatch whatever is passed.)
        /// </summary>
        internal static int Bevel(ShapeRange sel, out int failed)
        {
            int n = 0;
            failed = 0;
            foreach (var s in BevelTargets(sel).ToList())
            {
                if (ExtrudeBevel(s)) n++;
                else failed++;
            }
            return n;
        }

        private static bool ExtrudeBevel(Shape s)
        {
            // CorelDRAW fails CreateExtrude (RPC_E_SERVERFAULT) while Optimization is on, and also when a
            // colour is left out; so Optimization is switched off for this call and every colour is passed.
            bool opt = false;
            try { opt = ToolKit.App.Optimization; ToolKit.App.Optimization = false; } catch { }
            try
            {
                var black = ToolKit.Gray(100);
                var effect = s.CreateExtrude(cdrExtrudeType.cdrExtrudeSmallBack, cdrExtrudeVPType.cdrVPLockedToShape, s.CenterX, s.CenterY,
                    1, cdrExtrudeShading.cdrExtrudeObjectFill, black, black, FallbackBevelDepth, FallbackBevelAngle, ToolKit.Gray(40), true);
                try { effect.Extrude.SetLight(1, cdrExtrudeLightPosition.cdrLightFrontTopLeft, 100); } catch { }
                return true;
            }
            catch (Exception ex) { Log.Write("tools: extrude bevel failed: " + ex.Message); return false; }
            finally { try { ToolKit.App.Optimization = opt; } catch { } }
        }

        // ------------------------------------------------------------ letters with holes

        private static bool IsPiece(Shape s)
        {
            try { return s.Type == cdrShapeType.cdrCurveShape && s.Curve.Closed; } catch { return false; }
        }

        /// <summary>The selection's closed curve pieces, in sets that may be combined (same layer, or same group).</summary>
        private static List<List<Shape>> PieceSets(ShapeRange sel)
        {
            var sets = new List<List<Shape>>();
            var byLayer = new Dictionary<string, List<Shape>>();
            foreach (var s in Each(sel))
            {
                if (IsPiece(s))
                {
                    string layer = "";
                    try { layer = s.Layer.Name; } catch { }
                    if (!byLayer.TryGetValue(layer, out var list)) byLayer[layer] = list = new List<Shape>();
                    list.Add(s);
                }
                else if (ToolKit.IsGroup(s)) GroupSets(s, sets);
            }
            sets.AddRange(byLayer.Values);
            return sets.Where(x => x.Count > 1).ToList();
        }

        private static void GroupSets(Shape group, List<List<Shape>> sets)
        {
            var mine = new List<Shape>();
            foreach (Shape c in group.Shapes)
            {
                if (IsPiece(c)) mine.Add(c);
                else if (ToolKit.IsGroup(c)) GroupSets(c, sets);
            }
            sets.Add(mine);
        }

        /// <summary>How many curve pieces Rebuild letters with holes would look at.</summary>
        internal static int CountPieces(ShapeRange sel) => PieceSets(sel).Sum(x => x.Count);

        /// <summary>A letter has at most this many holes (B, 8, g); a shape holding more pieces is a panel or border, not a letter.</summary>
        private const int MaxHolesPerLetter = 3;

        /// <summary>What Rebuild letters with holes did: letters rebuilt, holes put back, and shapes left alone
        /// (panels or borders holding many pieces, or pieces CorelDRAW would not combine, e.g. locked).</summary>
        internal sealed class RebuildResult
        {
            public int Letters, Holes, Panels, Failed;
        }

        /// <summary>
        /// Each loose piece lying inside another piece (an odd number of pieces deep) is a hole of the smallest piece
        /// around it: it takes that letter's fill and outline and is combined into it, so it cuts through.
        /// A piece that would take more than three holes is a panel or border around the lettering: it is left alone
        /// and the lettering inside it is looked at on its own.
        /// </summary>
        internal static RebuildResult RebuildHoles(ShapeRange sel)
        {
            var r = new RebuildResult();
            foreach (var set in PieceSets(sel)) RebuildSet(set, r);
            return r;
        }

        private sealed class Piece
        {
            public Shape Shape;
            public double X, Y, W, H, PX, PY;
            public double Area => W * H;
            public bool Holds(Piece o) => o.X >= X - 1e-6 && o.Y >= Y - 1e-6 && o.X + o.W <= X + W + 1e-6 && o.Y + o.H <= Y + H + 1e-6 && Area > o.Area;
        }

        private static void RebuildSet(List<Shape> set, RebuildResult result)
        {
            var pieces = new List<Piece>();
            foreach (var s in set)
            {
                var p = new Piece { Shape = s };
                try
                {
                    s.GetBoundingBox(out p.X, out p.Y, out p.W, out p.H);
                    var node = s.Curve.SubPaths[1].StartNode;
                    p.PX = node.PositionX; p.PY = node.PositionY;
                    pieces.Add(p);
                }
                catch { }
            }
            int n = pieces.Count;
            var inside = new bool[n, n];                          // [i, j]: piece i lies inside piece j
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    if (i == j || !pieces[j].Holds(pieces[i])) continue;
                    try { inside[i, j] = pieces[j].Shape.IsOnShape(pieces[i].PX, pieces[i].PY) == cdrPositionOfPointOverShape.cdrInsideShape; } catch { }
                }
            var active = Enumerable.Repeat(true, n).ToArray();
            Dictionary<int, List<int>> holesOf;
            while (true)
            {
                holesOf = HolesOf(pieces, inside, active);
                var panels = holesOf.Where(kv => kv.Value.Count > MaxHolesPerLetter).Select(kv => kv.Key).ToList();
                if (panels.Count == 0) break;
                foreach (var p in panels) active[p] = false;      // a panel or border: leave it, look inside it again
                result.Panels += panels.Count;
            }
            foreach (var kv in holesOf)
            {
                var letter = pieces[kv.Key].Shape;
                if (ToolKit.IsLocked(letter) || kv.Value.Any(i => ToolKit.IsLocked(pieces[i].Shape))) { result.Failed++; continue; }
                try
                {
                    var range = ToolKit.App.CreateShapeRange();
                    range.Add(letter);
                    foreach (var i in kv.Value)
                    {
                        var hole = pieces[i].Shape;
                        try { hole.CopyPropertiesFrom(letter, cdrCopyProperties.cdrCopyFill); } catch { }
                        try { hole.CopyPropertiesFrom(letter, cdrCopyProperties.cdrCopyOutlinePen); } catch { }
                        try { hole.CopyPropertiesFrom(letter, cdrCopyProperties.cdrCopyOutlineColor); } catch { }
                        range.Add(hole);
                    }
                    range.Combine();
                    result.Letters++;
                    result.Holes += kv.Value.Count;
                }
                catch (Exception ex) { result.Failed++; Log.Write("tools: a letter was not rebuilt: " + ex.Message); }
            }
        }

        /// <summary>
        /// For the active pieces: each piece an odd number of pieces deep is a hole of the smallest piece around it,
        /// when that piece is itself an even number deep (a letter, not a hole). Letter index → its hole indexes.
        /// </summary>
        private static Dictionary<int, List<int>> HolesOf(List<Piece> pieces, bool[,] inside, bool[] active)
        {
            int n = pieces.Count;
            var depth = new int[n];
            var parent = Enumerable.Repeat(-1, n).ToArray();
            for (int i = 0; i < n; i++)
            {
                if (!active[i]) continue;
                for (int j = 0; j < n; j++)
                {
                    if (!active[j] || !inside[i, j]) continue;
                    depth[i]++;
                    if (parent[i] < 0 || pieces[j].Area < pieces[parent[i]].Area) parent[i] = j;
                }
            }
            var holesOf = new Dictionary<int, List<int>>();
            for (int i = 0; i < n; i++)
            {
                if (!active[i] || depth[i] % 2 == 0 || parent[i] < 0 || depth[parent[i]] % 2 != 0) continue;
                if (!holesOf.TryGetValue(parent[i], out var list)) holesOf[parent[i]] = list = new List<int>();
                list.Add(i);
            }
            return holesOf;
        }

        // ------------------------------------------------------------ quick edit: the lines of a column

        /// <summary>How far (inches) a line's centre may be from the chosen line's centre and still be in its column.</summary>
        private const double ColumnTolerance = 0.1;

        /// <summary>
        /// The text lines in the same column as <paramref name="seed"/>, top to bottom: text objects on the page centred
        /// on the same vertical line (within 0.1 in) and stacked without a big gap (no more than three line heights).
        /// </summary>
        internal static List<Shape> Column(Page page, Shape seed)
        {
            double cx = seed.CenterX;
            var all = Each(page.FindShapes(Type: cdrShapeType.cdrTextShape))
                .Where(s => Math.Abs(s.CenterX - cx) <= ColumnTolerance && !Linked(s))
                .OrderByDescending(s => s.CenterY).ToList();
            int at = all.FindIndex(s => s.StaticID == seed.StaticID);
            if (at < 0) return new List<Shape> { seed };
            int first = at, last = at;
            while (first > 0 && Stacked(all[first - 1], all[first])) first--;
            while (last < all.Count - 1 && Stacked(all[last], all[last + 1])) last++;
            return all.GetRange(first, last - first + 1);
        }

        private static bool Stacked(Shape upper, Shape lower)
        {
            double gap = upper.BottomY - lower.TopY;
            return gap <= 3 * Math.Max(upper.SizeHeight, lower.SizeHeight);
        }

        /// <summary>A text object's words with line breaks as "\n".</summary>
        internal static string Words(Shape text)
        {
            try { return (text.Text.Story.Text ?? "").Replace("\r\n", "\n").Replace('\r', '\n'); } catch { return ""; }
        }

        /// <summary>
        /// Replaces a line's words, keeping its font and size, its horizontal centre and its baseline
        /// (inside the caller's undo step).
        /// </summary>
        internal static void SetWords(Shape text, string words)
        {
            double cx = text.CenterX, cy = text.CenterY;
            double? baseline = Baseline(text);
            text.Text.Story.Text = words.Replace("\r\n", "\n").Replace('\n', '\r');
            text.CenterX = cx;
            double? now = Baseline(text);
            if (baseline != null && now != null) text.Move(0, baseline.Value - now.Value);
            else text.CenterY = cy;
        }

        // the first line's baseline height, or null
        private static double? Baseline(Shape text)
        {
            try
            {
                var c = text.Text.Story.Baselines;
                double x = 0, y = 0, w = 0, h = 0;
                return c != null && c.GetBoundingBox(out x, out y, out w, out h) ? y + h : (double?)null;
            }
            catch { return null; }
        }
    }
}
