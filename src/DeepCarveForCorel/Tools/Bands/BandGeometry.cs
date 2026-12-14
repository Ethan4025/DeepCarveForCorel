using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The band builder's geometry (docs\BandBuilder-Plan.md, B4; 2026-12-14). Pure C#: inches, y up, no CorelDRAW calls,
    /// so all of it is checked by <see cref="BandGeometrySelfTest"/>.
    ///
    /// A band is a strip of even height from one side edge of a face to the other, always sunk (blasted down, frosted). It
    /// runs either along the top (it follows the top's shape at an offset) or straight across at a height from the stone's
    /// bottom. Its strip is made here a little longer than the stone and is then cut to the stone's outline in CorelDRAW
    /// (so slanted or curved sides cut its ends exactly). A pattern is one designed section (<see cref="Art"/>) repeated
    /// along the band's middle line (<see cref="PlanTiles"/>) and bent along it (<see cref="MapArt"/>).
    ///
    /// Owner, 2026-12-14 (answers to the plan): "pattern finish and fitting are per-band choices" (stretch slightly so whole
    /// sections fit, or keep the exact size with cut ends); an end band that wraps "all the way" runs "from the end across
    /// the front, round the other end and across the back, a closed ring round the tablet" (<see cref="Unroll"/>); the
    /// name is not part of the band builder ("After placing the band we will add in the name"), so there is no name gap.
    /// </summary>
    internal static class BandGeometry
    {
        // ================================================================== the section's art (pure model)

        /// <summary>One segment of a curve: a line, or a bezier with its two handles.</summary>
        internal struct Seg
        {
            public bool Curve;
            public double X0, Y0, C1X, C1Y, C2X, C2Y, X1, Y1;

            public static Seg Line(double x0, double y0, double x1, double y1) => new Seg { X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 };

            public static Seg Bezier(double x0, double y0, double c1x, double c1y, double c2x, double c2y, double x1, double y1) =>
                new Seg { Curve = true, X0 = x0, Y0 = y0, C1X = c1x, C1Y = c1y, C2X = c2x, C2Y = c2y, X1 = x1, Y1 = y1 };
        }

        /// <summary>One sub-path: its segments in order, closed or open.</summary>
        internal sealed class Sub
        {
            public readonly List<Seg> Segs = new List<Seg>();
            public bool Closed;
        }

        /// <summary>One shape of the section: its sub-paths and its style (fill and outline), so every tile of a style can
        /// become ONE curve that is welded across the tiles (plan B3: no seams at the tiles).</summary>
        internal sealed class ArtItem
        {
            /// <summary>"f:&lt;fill&gt;|o:&lt;width&gt;:&lt;color&gt;" (<see cref="StyleKey"/>).</summary>
            public string Style;
            public bool Filled;
            public double Outline;
            public readonly List<Sub> Subs = new List<Sub>();
        }

        /// <summary>
        /// A designed section, read once from its frame (BandSection.Read): the frame's size (W along the band, H across)
        /// and the shapes drawn in it, in inches from the frame's bottom-left corner. Art may run past the frame's left and
        /// right edges (a vine that carries on into the next section); it is welded with its neighbours.
        /// </summary>
        internal sealed class Art
        {
            public double W, H;
            public readonly List<ArtItem> Items = new List<ArtItem>();
            /// <summary>Shapes left out while reading, in plain words (for the band window).</summary>
            public readonly List<string> Notes = new List<string>();
        }

        /// <summary>The style key of a section shape: shapes with the same fill and outline become one curve.</summary>
        internal static string StyleKey(string fill, double outlineWidth, string outlineColor) =>
            "f:" + (string.IsNullOrEmpty(fill) ? "none" : fill) + "|o:" + (outlineWidth > 0 ? Math.Round(outlineWidth, 4).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + (outlineColor ?? "") : "none");

        // ================================================================== where the band goes

        /// <summary>A band's strip and its middle line, before it is cut to the stone's outline (in CorelDRAW).</summary>
        internal sealed class Strip
        {
            /// <summary>The closed strip, a little past the stone at both ends: the upper line left to right, then the lower
            /// line back. Null when refused.</summary>
            public List<(double X, double Y)> Polygon;
            public ShapesLine Upper, Lower;
            /// <summary>The band's middle, left to right, carried on past both ends; the pattern runs along it.</summary>
            public ShapesLine Middle;
            /// <summary>Where <see cref="Middle"/> is inside the stone: the band's own length is S1 - S0.</summary>
            public double S0, S1;
            public double Height;
            /// <summary>The middle line is not one straight line (so sections are bent; straight bands map them exactly).</summary>
            public bool Bends;
            public string Refusal;

            public double Length => S1 - S0;
        }

        /// <summary>Steepest the line along the top may get (degrees from level, plan B4): the top line stops before a
        /// shoulder goes upright and the band carries on straight from there.</summary>
        internal const double MaxTopSteepDeg = 60;

        /// <summary>
        /// The top of an outline, left to right, without its steep ends (<see cref="ShapesLine.EdgeRun"/> up, then cut where
        /// it gets steeper than <paramref name="maxDeg"/>). Null when the outline has no top.
        /// </summary>
        internal static ShapesLine TopLine(ShapesLine outline, double maxDeg = MaxTopSteepDeg)
        {
            if (outline == null || !outline.Closed) return null;
            // band builder review, 2026-12-14: "On a peaked (gable) top, the band follows only one slope", so a peak does
            // not end the top (ShapesLine.EdgeRun joinPeaks); a corner where the top meets a side still does
            var run = outline.EdgeRun(0, 1, joinPeaks: true);
            if (run == null || run.P.Count < 2) return null;
            run = run.LeftToRight();
            double len = run.Length, step = Math.Min(0.02, len / 50), span = Math.Min(0.1, len / 10);
            double sinMax = Math.Sin(maxDeg * Math.PI / 180);
            bool Gentle(double s) => Math.Abs(run.Direction(s, span).TY) <= sinMax + 1e-9;
            double a = 0, b = len;
            while (a < len && !Gentle(a)) a += step;
            while (b > a && !Gentle(b)) b -= step;
            if (b - a < Math.Max(1e-3, len * 0.05)) return null;
            return a <= 0 && b >= len ? run : run.Part(Math.Max(0, a), Math.Min(len, b));
        }

        /// <summary>
        /// A band along the top (plan B4): the top line moved in by <paramref name="offset"/> (upper line) and by
        /// <paramref name="offset"/> + <paramref name="height"/> (lower line), with their loops taken out
        /// (<see cref="ShapesLine.OffsetClean"/>), each carried on past its ends along its own end direction
        /// (<see cref="ShapesLine.ExtendedAlongEnds"/>), and closed into one strip.
        /// </summary>
        internal static Strip AlongTop(ShapesLine outline, double offset, double height)
        {
            var r = new Strip { Height = height };
            if (outline == null || !outline.Closed) { r.Refusal = "The stone's outline could not be read."; return r; }
            if (!(height > 0)) { r.Refusal = "The band height must be more than 0."; return r; }
            if (offset < 0) { r.Refusal = "The offset from the top cannot be less than 0."; return r; }
            var top = TopLine(outline);
            if (top == null) { r.Refusal = "This shape has no top for the band to follow. Use Straight across instead."; return r; }
            var box = outline.Box();
            if (offset + height >= box.T - box.B) { r.Refusal = "The band does not fit: the offset and the band height are taller than the stone."; return r; }
            ShapesLine Line(double d) => (d > 0 ? top.OffsetClean(-d) : top).ExtendedAlongEnds(box, 1);
            r.Upper = Line(offset);
            r.Lower = Line(offset + height);
            r.Middle = Line(offset + height / 2);
            r.Polygon = new List<(double, double)>(r.Upper.P);
            r.Polygon.AddRange(Enumerable.Reverse(r.Lower.P));
            r.Bends = !IsStraight(top);
            var run = InsideRun(r.Middle, outline);
            if (run == null) { r.Refusal = "The band's middle does not cross the stone."; return r; }
            r.S0 = run.Value.S0; r.S1 = run.Value.S1;
            return r;
        }

        /// <summary>
        /// A band straight across (plan B4): <paramref name="fromBottom"/> up from the bottom of the outline, the rectangle
        /// from 1" left of the stone to 1" right of it (CorelDRAW then cuts it to the outline).
        /// </summary>
        internal static Strip Straight(ShapesLine outline, double fromBottom, double height)
        {
            var r = new Strip { Height = height };
            if (outline == null || !outline.Closed) { r.Refusal = "The stone's outline could not be read."; return r; }
            if (!(height > 0)) { r.Refusal = "The band height must be more than 0."; return r; }
            var box = outline.Box();
            double y = box.B + fromBottom;
            if (fromBottom < 0 || y + height > box.T + 1e-9) { r.Refusal = "The band is not on the stone: its height from the bottom puts it below or above it."; return r; }
            double x0 = box.L - 1, x1 = box.R + 1;
            r.Upper = new ShapesLine(new[] { (x0, y + height), (x1, y + height) }, false);
            r.Lower = new ShapesLine(new[] { (x0, y), (x1, y) }, false);
            r.Middle = new ShapesLine(new[] { (x0, y + height / 2), (x1, y + height / 2) }, false);
            r.Polygon = new List<(double, double)> { (x0, y + height), (x1, y + height), (x1, y), (x0, y) };
            var run = InsideRun(r.Middle, outline);
            if (run == null) { r.Refusal = "The band's middle does not cross the stone."; return r; }
            r.S0 = run.Value.S0; r.S1 = run.Value.S1;
            return r;
        }

        private static bool IsStraight(ShapesLine l)
        {
            if (l.P.Count <= 2) return true;
            var a = l.P[0]; var b = l.P[l.P.Count - 1];
            double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9) return false;
            return l.P.All(p => Math.Abs((p.X - a.X) * dy - (p.Y - a.Y) * dx) / len < 1e-4);
        }

        /// <summary>
        /// Where an open line is inside a closed outline: from where it first goes in to where it last comes out (along the
        /// line), or null when it never is.
        /// </summary>
        internal static (double S0, double S1)? InsideRun(ShapesLine line, ShapesLine outline)
        {
            if (line == null || outline == null || line.P.Count < 2 || outline.P.Count < 3) return null;
            var o = outline.P; int m = o.Count;
            var cuts = new List<double>();
            double along = 0;
            for (int i = 0; i + 1 < line.P.Count; i++)
            {
                var a = line.P[i]; var b = line.P[i + 1];
                double seg = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                double lx = Math.Min(a.X, b.X), hx = Math.Max(a.X, b.X), ly = Math.Min(a.Y, b.Y), hy = Math.Max(a.Y, b.Y);
                for (int j = 0; j < m; j++)
                {
                    var c = o[j]; var d = o[(j + 1) % m];
                    if (Math.Max(c.X, d.X) < lx || Math.Min(c.X, d.X) > hx || Math.Max(c.Y, d.Y) < ly || Math.Min(c.Y, d.Y) > hy) continue;
                    if (ShapesLine.Cross(a, b, c, d, out double ta, out _)) cuts.Add(along + ta * seg);
                }
                along += seg;
            }
            cuts.Sort();
            bool startIn = Inside(line.P[0], o), endIn = Inside(line.P[line.P.Count - 1], o);
            double s0 = startIn ? 0 : cuts.Count > 0 ? cuts[0] : double.NaN;
            double s1 = endIn ? line.Length : cuts.Count > 0 ? cuts[cuts.Count - 1] : double.NaN;
            if (double.IsNaN(s0) || double.IsNaN(s1) || s1 - s0 < 1e-9) return null;
            return (s0, s1);
        }

        /// <summary>True when the point is inside the closed polygon (even-odd).</summary>
        internal static bool Inside((double X, double Y) p, IList<(double X, double Y)> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var a = poly[i]; var b = poly[j];
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        // ================================================================== how the sections repeat

        /// <summary>One section along the band: from S0 to S1 along the run, mirrored or not.</summary>
        internal struct Tile
        {
            public double S0, S1;
            public bool Mirrored;
            /// <summary>Keep exact size: the band ends part way through this section.</summary>
            public bool Clipped;
            /// <summary>A closed ring kept at exact size: only CutLo..CutHi of this section is drawn (where the ring's two
            /// ends meet). Null: all of it (an open band is cut by its strip).</summary>
            public double? CutLo, CutHi;
        }

        /// <summary>A band's repeat choices (owner, 2026-12-14: fitting is a per-band choice).</summary>
        internal sealed class TileOptions
        {
            /// <summary>One section's length along the band (the section frame's width).</summary>
            public double Width;
            public double Gap;
            /// <summary>True: fit whole sections, stretched or squeezed slightly. False: keep the exact size, ends cut.</summary>
            public bool Whole = true;
            /// <summary>The centre piece's length (0: none). The pattern is fitted on each side of it.</summary>
            public double Centre;
            /// <summary>The left half is a mirror image of the right.</summary>
            public bool Mirror;
        }

        internal sealed class TilePlan
        {
            public readonly List<Tile> Tiles = new List<Tile>();
            /// <summary>Sections drawn (whole and cut).</summary>
            public int Count => Tiles.Count;
            /// <summary>How much each section is stretched (0.02 = 2% longer; less than 0 squeezed). 0 at exact size.</summary>
            public double Stretch;
            /// <summary>Where the centre piece goes along the run (its length on the band), or null.</summary>
            public (double S0, double S1)? Centre;
            public string Refusal;

            /// <summary>For the band window: "12 sections, stretched 2%".</summary>
            public string Summary
            {
                get
                {
                    if (Refusal != null) return Refusal;
                    string n = Count + (Count == 1 ? " section" : " sections");
                    if (Tiles.Any(t => t.Clipped)) return n + ", exact size, ends cut";
                    double pc = Math.Round(Math.Abs(Stretch) * 100, 1);
                    if (pc < 0.05) return n + ", exact fit";
                    return n + (Stretch > 0 ? ", stretched " : ", squeezed ") + pc.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
                }
            }
        }

        /// <summary>The most sections one band may have.</summary>
        internal const int MaxTiles = 5000;

        /// <summary>
        /// The sections along an open run of <paramref name="length"/> (plan B4, owner 2026-12-14):
        ///   - Whole: n = round((L + gap) / (w + gap)) sections and n - 1 gaps fill the run exactly, all stretched alike
        ///     (the same fit as the molding patterns, ShapesMoldings.Run), so the band ends on whole sections at both edges.
        ///   - Exact: sections at their own size, centred on the run's middle; the end ones are cut by the strip.
        ///   - Centre piece or mirror: the run is split at its middle (round the centre piece, a gap from it), each half is
        ///     fitted from the middle outward, and the left half is placed as the mirror image of the right (its sections
        ///     flipped when Mirror is on).
        /// </summary>
        internal static TilePlan PlanTiles(double length, TileOptions o)
        {
            var plan = new TilePlan();
            if (o == null || !(o.Width > 0)) { plan.Refusal = "The section has no length."; return plan; }
            double w = o.Width, g = Math.Max(0, o.Gap), c = Math.Max(0, o.Centre);
            if (!(length > 0)) { plan.Refusal = "The band has no length."; return plan; }
            if (c <= 0 && !o.Mirror)
            {
                if (o.Whole)
                {
                    var fit = FitWhole(length, w, g);
                    if (fit.Refusal != null) { plan.Refusal = fit.Refusal; return plan; }
                    foreach (var (a, b) in fit.Tiles) plan.Tiles.Add(new Tile { S0 = a, S1 = b });
                    plan.Stretch = fit.K - 1;
                }
                else
                {
                    // centred on the middle: one section's middle on the run's middle
                    double mid = length / 2, period = w + g;
                    int each = (int)Math.Ceiling((mid + w / 2) / period) + 1;
                    if (2 * each + 1 > MaxTiles) { plan.Refusal = TooMany(2 * each + 1); return plan; }
                    for (int i = -each; i <= each; i++)
                    {
                        double a = mid - w / 2 + i * period, b = a + w;
                        if (b <= 1e-9 || a >= length - 1e-9) continue;
                        plan.Tiles.Add(new Tile { S0 = a, S1 = b, Clipped = a < -1e-9 || b > length + 1e-9 });
                    }
                }
                return Check(plan);
            }
            // halves round the middle: a gap from the centre piece, or half a gap each side of the middle
            return PlanAround(length / 2, length / 2, o);
        }

        /// <summary>
        /// The sections of an open run split at a middle that is not always its middle (band builder review, 2026-12-14: a
        /// part-way wrapped band with a centre piece or mirror is centred on the end face's middle, not on the whole run):
        /// <paramref name="left"/> of the run before the middle and <paramref name="right"/> after it. Round the centre piece
        /// (a gap from it), or half a gap each side of the middle; each side is fitted from the middle outward on its own
        /// (whole: stretched alike within that side; exact: the end ones cut), and the left side is placed as the mirror image
        /// of the right (its sections flipped when Mirror is on). Run t is 0 at the run's left end. Pure.
        /// </summary>
        internal static TilePlan PlanAround(double left, double right, TileOptions o)
        {
            var plan = new TilePlan();
            if (o == null || !(o.Width > 0)) { plan.Refusal = "The section has no length."; return plan; }
            if (!(left + right > 0) || left < 0 || right < 0) { plan.Refusal = "The band has no length."; return plan; }
            double w = o.Width, g = Math.Max(0, o.Gap), c = Math.Max(0, o.Centre);
            double length = left + right, mid = left, inner = c > 0 ? c / 2 + g : g / 2;
            if (c > 0) plan.Centre = (mid - c / 2, mid + c / 2);
            string tooShort = c > 0 ? "The centre piece leaves too little room for the pattern on each side of it." : "The band is too short for two mirrored halves of this section.";
            double runL = left - inner, runR = right - inner;
            if (runL < w * 0.5 || runR < w * 0.5) { plan.Refusal = tooShort; return plan; }
            List<(double A, double B)> Side(double run, out double k, out string why)
            {
                k = 1; why = null;
                if (o.Whole)
                {
                    var fit = FitWhole(run, w, g);
                    if (fit.Refusal != null) { why = fit.Refusal; return null; }
                    k = fit.K;
                    return fit.Tiles;
                }
                var list = new List<(double, double)>();
                for (double a = 0; a < run - 1e-9; a += w + g)
                {
                    list.Add((a, a + w));
                    if (list.Count * 2 > MaxTiles) { why = TooMany(list.Count * 2); return null; }
                }
                return list;
            }
            var rightTiles = Side(runR, out var kR, out var whyR);
            if (whyR != null) { plan.Refusal = whyR; return plan; }
            var leftTiles = Side(runL, out var kL, out var whyL);
            if (whyL != null) { plan.Refusal = whyL; return plan; }
            plan.Stretch = Math.Abs(kL - 1) > Math.Abs(kR - 1) ? kL - 1 : kR - 1;
            double start = mid + inner, back = mid - inner;
            foreach (var (a, b) in rightTiles)
                plan.Tiles.Add(new Tile { S0 = start + a, S1 = start + b, Clipped = !o.Whole && start + b > length + 1e-9 });
            foreach (var (a, b) in leftTiles)
                plan.Tiles.Add(new Tile { S0 = back - b, S1 = back - a, Mirrored = o.Mirror, Clipped = !o.Whole && back - b < -1e-9 });
            plan.Tiles.Sort((p, q) => p.S0.CompareTo(q.S0));
            return Check(plan);
        }

        /// <summary>
        /// The sections round a closed ring of <paramref name="perimeter"/> (an end band wrapped all the way round, owner
        /// 2026-12-14). One section (or the centre piece) is centred on <paramref name="anchor"/> (the middle of the end
        /// the band is made from). Whole: n sections and n gaps go round exactly, so there is no seam. Exact size, or a
        /// centre piece or mirror: the ring is fitted as an open run from the far side round to the far side again, and
        /// where its two ends meet (opposite the anchor) the sections there are cut (<see cref="Tile.CutLo"/>).
        /// </summary>
        internal static TilePlan PlanRing(double perimeter, double anchor, TileOptions o)
        {
            var plan = new TilePlan();
            if (o == null || !(o.Width > 0)) { plan.Refusal = "The section has no length."; return plan; }
            if (!(perimeter > 0)) { plan.Refusal = "The band has no length."; return plan; }
            double w = o.Width, g = Math.Max(0, o.Gap);
            if (o.Whole && o.Centre <= 0 && !o.Mirror)
            {
                int n = Math.Max(1, (int)Math.Round(perimeter / (w + g)));
                if (n > MaxTiles) { plan.Refusal = TooMany(n); return plan; }
                double k = perimeter / (n * (w + g));
                if (k > 1.5 || k < 0.5) { plan.Refusal = "The band is too short for this section."; return plan; }
                for (int i = 0; i < n; i++)
                {
                    double a = anchor - w * k / 2 + i * (w + g) * k;
                    plan.Tiles.Add(new Tile { S0 = a, S1 = a + w * k });
                }
                plan.Stretch = k - 1;
                return plan;
            }
            // band builder review, 2026-12-14: whole sections round a centre piece or a mirror are fitted to the ring less one
            // gap, so where the two halves meet (opposite the anchor) they keep the same gap as at the middle (they met with
            // none before); at exact size the sections there are cut, as before
            double run = o.Whole ? perimeter - g : perimeter;
            double start = anchor - run / 2, end = anchor + run / 2;
            var open = PlanTiles(run, o);
            if (open.Refusal != null) return open;
            plan.Stretch = open.Stretch;
            if (open.Centre != null) plan.Centre = (open.Centre.Value.S0 + start, open.Centre.Value.S1 + start);
            foreach (var t in open.Tiles)
            {
                var m = new Tile { S0 = t.S0 + start, S1 = t.S1 + start, Mirrored = t.Mirrored, Clipped = t.Clipped };
                if (m.S0 < start - 1e-9 || m.S1 > end + 1e-9) { m.CutLo = start; m.CutHi = end; }
                plan.Tiles.Add(m);
            }
            return plan;
        }

        private static (List<(double, double)> Tiles, double K, string Refusal) FitWhole(double length, double w, double g)
        {
            int n = Math.Max(1, (int)Math.Round((length + g) / (w + g)));
            if (n > MaxTiles) return (null, 1, TooMany(n));
            double k = length / (n * w + (n - 1) * g);
            if (k > 1.5 || k < 0.5) return (null, k, "The band is too short for this section: make the section shorter or the band longer.");
            var list = new List<(double, double)>(n);
            for (int i = 0; i < n; i++) { double a = i * (w + g) * k; list.Add((a, i == n - 1 ? length : a + w * k)); }
            return (list, k, null);
        }

        /// <summary>
        /// The length of the line y(t) from t = <paramref name="a"/> to <paramref name="b"/> (inches; a wrapped band's middle
        /// round the unrolled ring, for the quote: owner, 2026-12-14, answer 6 "By length"). A null y is level: b - a. Summed
        /// in short straight steps (about 0.02 in, at least 200). Pure.
        /// </summary>
        internal static double PathLength(Func<double, double> y, double a, double b)
        {
            if (!(b > a)) return 0;
            if (y == null) return b - a;
            int n = (int)Math.Min(200000, Math.Max(200, Math.Ceiling((b - a) / 0.02)));
            double sum = 0, t0 = a, y0 = y(a);
            for (int i = 1; i <= n; i++)
            {
                double t1 = a + (b - a) * i / n, y1 = y(t1);
                sum += Math.Sqrt((t1 - t0) * (t1 - t0) + (y1 - y0) * (y1 - y0));
                t0 = t1; y0 = y1;
            }
            return sum;
        }

        private static string TooMany(int n) => "That would be " + n + " sections. Make the section longer or the band shorter.";

        private static TilePlan Check(TilePlan p)
        {
            if (p.Refusal == null && p.Tiles.Count == 0) p.Refusal = "No section fits on the band.";
            return p;
        }

        // ================================================================== bending the sections along the band

        /// <summary>
        /// The map of a section placed along the band from <paramref name="s0"/> to <paramref name="s1"/>: u (0 to 1) runs
        /// along it, v (0 to 1) across it from the lower line to the upper line. Along a line it is
        /// <see cref="ShapesLine.Band"/> (across along the line's normal); a straight line makes it a plain stretch and move.
        /// </summary>
        internal static Func<double, double, (double X, double Y)> AlongLine(ShapesLine middle, double s0, double s1, double height) =>
            middle.Band(s0, s1, height);

        /// <summary>
        /// The map of a section on a wrapped band (plan B4, unrolled ring): t runs round the stone and across is measured
        /// UPRIGHT (not along the normal), so the band's height matches exactly at the corners where two faces meet.
        /// <paramref name="middleAt"/> gives the band's middle height at t.
        /// </summary>
        internal static Func<double, double, (double X, double Y)> Upright(Func<double, double> middleAt, double s0, double s1, double height) =>
            (u, v) => { double t = s0 + u * (s1 - s0); return (t, middleAt(t) + (v - 0.5) * height); };

        /// <summary>
        /// Every tile of the section mapped onto the band, one list of sub-paths per style (plan B4, "Mapping"):
        /// <paramref name="bandFor"/>(s0, s1) is the map of a section placed from s0 to s1 (<see cref="AlongLine"/> or
        /// <see cref="Upright"/>). <paramref name="affine"/> (a straight band) keeps lines as lines and beziers as they are;
        /// otherwise each segment is cut into pieces about <paramref name="step"/> long so it bends with the band.
        /// </summary>
        internal static Dictionary<string, List<Sub>> MapArt(Art art, IEnumerable<Tile> tiles,
            Func<double, double, Func<double, double, (double X, double Y)>> bandFor, bool affine, double step)
        {
            var byStyle = new Dictionary<string, List<Sub>>(StringComparer.Ordinal);
            if (art == null || !(art.W > 0) || !(art.H > 0)) return byStyle;
            foreach (var t in tiles)
            {
                var band = bandFor(t.S0, t.S1);
                bool mirror = t.Mirrored;
                Func<double, double, (double X, double Y)> map = (x, y) =>
                {
                    double u = x / art.W, v = y / art.H;
                    return band(mirror ? 1 - u : u, v);
                };
                foreach (var item in art.Items)
                {
                    if (!byStyle.TryGetValue(item.Style ?? "", out var list)) byStyle[item.Style ?? ""] = list = new List<Sub>();
                    list.AddRange(Warp(item.Subs, map, step, affine));
                }
            }
            return byStyle;
        }

        /// <summary>
        /// Sub-paths carried through a map (pure). Affine: each node and handle is mapped (exact for a straight band).
        /// Otherwise each segment is cut into pieces about <paramref name="step"/> long and each piece's ends and handles
        /// are mapped, so straight lines bend with the band too (lines become beziers). (Moved from ShapesBand.Warp.)
        /// </summary>
        internal static List<Sub> Warp(IEnumerable<Sub> subs, Func<double, double, (double X, double Y)> map, double step, bool affine)
        {
            var result = new List<Sub>();
            foreach (var sub in subs)
            {
                if (sub.Segs.Count == 0) continue;
                var o = new Sub { Closed = sub.Closed };
                foreach (var g in sub.Segs)
                {
                    if (affine)
                    {
                        var a0 = map(g.X0, g.Y0); var a1 = map(g.X1, g.Y1);
                        if (!g.Curve) { o.Segs.Add(Seg.Line(a0.X, a0.Y, a1.X, a1.Y)); continue; }
                        var c1 = map(g.C1X, g.C1Y); var c2 = map(g.C2X, g.C2Y);
                        o.Segs.Add(Seg.Bezier(a0.X, a0.Y, c1.X, c1.Y, c2.X, c2.Y, a1.X, a1.Y));
                        continue;
                    }
                    double c1x, c1y, c2x, c2y;
                    if (g.Curve) { c1x = g.C1X; c1y = g.C1Y; c2x = g.C2X; c2y = g.C2Y; }
                    else
                    {
                        c1x = g.X0 + (g.X1 - g.X0) / 3; c1y = g.Y0 + (g.Y1 - g.Y0) / 3;
                        c2x = g.X0 + 2 * (g.X1 - g.X0) / 3; c2y = g.Y0 + 2 * (g.Y1 - g.Y0) / 3;
                    }
                    double chord = D(g.X0, g.Y0, c1x, c1y) + D(c1x, c1y, c2x, c2y) + D(c2x, c2y, g.X1, g.Y1);
                    int k = Math.Max(1, Math.Min(64, (int)Math.Ceiling(chord / Math.Max(1e-3, step))));
                    var prev = map(g.X0, g.Y0);
                    for (int j = 0; j < k; j++)
                    {
                        double t0 = (double)j / k, t1 = (double)(j + 1) / k;
                        var q = SubBezier(g.X0, g.Y0, c1x, c1y, c2x, c2y, g.X1, g.Y1, t0, t1);
                        var a = map(q[2], q[3]); var b = map(q[4], q[5]); var e = map(q[6], q[7]);
                        o.Segs.Add(Seg.Bezier(prev.X, prev.Y, a.X, a.Y, b.X, b.Y, e.X, e.Y));
                        prev = e;
                    }
                }
                result.Add(o);
            }
            return result;
        }

        private static double D(double x0, double y0, double x1, double y1) => Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));

        /// <summary>The part of a cubic bezier from t0 to t1, as its 4 points (x0 y0 c1x c1y c2x c2y x1 y1).</summary>
        internal static double[] SubBezier(double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3, double t0, double t1)
        {
            (double, double) P(double t)
            {
                double u = 1 - t;
                return (u * u * u * x0 + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t * x3,
                        u * u * u * y0 + 3 * u * u * t * y1 + 3 * u * t * t * y2 + t * t * t * y3);
            }
            (double, double) Dv(double t)
            {
                double u = 1 - t;
                return (3 * u * u * (x1 - x0) + 6 * u * t * (x2 - x1) + 3 * t * t * (x3 - x2),
                        3 * u * u * (y1 - y0) + 6 * u * t * (y2 - y1) + 3 * t * t * (y3 - y2));
            }
            var a = P(t0); var b = P(t1); var da = Dv(t0); var db = Dv(t1);
            double s = (t1 - t0) / 3;
            return new[] { a.Item1, a.Item2, a.Item1 + da.Item1 * s, a.Item2 + da.Item2 * s, b.Item1 - db.Item1 * s, b.Item2 - db.Item2 * s, b.Item1, b.Item2 };
        }

        /// <summary>A point on a segment at t (0 to 1).</summary>
        internal static (double X, double Y) PointOn(Seg g, double t)
        {
            if (!g.Curve) return (g.X0 + (g.X1 - g.X0) * t, g.Y0 + (g.Y1 - g.Y0) * t);
            double u = 1 - t;
            return (u * u * u * g.X0 + 3 * u * u * t * g.C1X + 3 * u * t * t * g.C2X + t * t * t * g.X1,
                    u * u * u * g.Y0 + 3 * u * u * t * g.C1Y + 3 * u * t * t * g.C2Y + t * t * t * g.Y1);
        }

        /// <summary>Mapped sub-paths as a <see cref="ShapesPath"/> (one CorelDRAW curve), moved by (dx, dy).</summary>
        internal static ShapesPath ToPath(IEnumerable<Sub> subs, double dx = 0, double dy = 0)
        {
            var path = new ShapesPath();
            foreach (var s in subs)
            {
                if (s.Segs.Count == 0) continue;
                path.MoveTo(s.Segs[0].X0 + dx, s.Segs[0].Y0 + dy);
                foreach (var g in s.Segs)
                {
                    if (g.Curve) path.CurveTo(g.C1X + dx, g.C1Y + dy, g.C2X + dx, g.C2Y + dy, g.X1 + dx, g.Y1 + dy);
                    else path.LineTo(g.X1 + dx, g.Y1 + dy);
                }
                if (s.Closed) path.Close();
            }
            return path;
        }

        /// <summary>A closed polygon as a <see cref="ShapesPath"/> (the strip).</summary>
        internal static ShapesPath PolygonPath(IList<(double X, double Y)> poly, double dx = 0, double dy = 0)
        {
            var path = new ShapesPath();
            if (poly == null || poly.Count < 3) return path;
            path.MoveTo(poly[0].X + dx, poly[0].Y + dy);
            for (int i = 1; i < poly.Count; i++) path.LineTo(poly[i].X + dx, poly[i].Y + dy);
            return path.Close();
        }

        // ================================================================== end bands that wrap (an unrolled ring)

        /// <summary>
        /// One face of the ring round a tablet, in ring order: each face as it is seen from outside the stone, its page's
        /// left to its right. The ring runs front, right end, back, left end (the turn rules of sb-flatten.js: the front's
        /// right edge meets the right end's left, "the front of the stone at the left of a right end and at the right of a
        /// left end"; the back is seen with the stone's right end at its left). An edge strip page (a chamfered or rounded
        /// upright arris) sits between two faces with <see cref="Edge"/> on.
        /// </summary>
        internal sealed class RingFace
        {
            /// <summary>The face page's key, "&lt;part&gt;.front", ".right", ".back", ".left" (or an edge strip's key).</summary>
            public string Key;
            /// <summary>Its width along the ring (front and back: the stone's length; ends: its thickness).</summary>
            public double Width;
            public bool Edge;
        }

        /// <summary>The four faces round a plain tablet, in ring order (front, right end, back, left end).</summary>
        internal static List<RingFace> StandardRing(string part, double length, double thickness) => new List<RingFace>
        {
            new RingFace { Key = part + ".front", Width = length },
            new RingFace { Key = part + ".right", Width = thickness },
            new RingFace { Key = part + ".back", Width = length },
            new RingFace { Key = part + ".left", Width = thickness },
        };

        /// <summary>The piece of a wrapped band on one face page.</summary>
        internal sealed class RingPart
        {
            public string Key;
            public int Face;
            /// <summary>Where the piece runs round the ring (t; 0 is the left edge of the end the band is made from).</summary>
            public double T0, T1;
            /// <summary>Ring t of this face page's left edge: page x (from the face's left edge) = t - FaceT.</summary>
            public double FaceT;
            /// <summary>The band carries on across this page's left / right border (no end and no wall there: plan B4/B5.9).</summary>
            public bool OpenLeft, OpenRight;
            /// <summary>"end", "front", "back", "far end" or "edge" (the record's part, plan B2).</summary>
            public string Role;

            public double X0 => T0 - FaceT;
            public double X1 => T1 - FaceT;
        }

        internal sealed class RingPlan
        {
            public List<RingFace> Faces;
            public int EndFace;
            public double Perimeter;
            /// <summary>The band runs round from Start to End (t). A full ring: 0 to <see cref="Perimeter"/>.</summary>
            public double Start, End;
            public bool Full;
            public readonly List<RingPart> Parts = new List<RingPart>();
            public string Refusal;

            /// <summary>The middle of the end the band is made from (the ring's anchor: a section or the centre piece sits there).</summary>
            public double Anchor => Faces == null ? 0 : Faces[EndFace].Width / 2;

            /// <summary>The face page and the x on it (from its left edge) of ring position t, or null when t is off the band.</summary>
            public (RingPart Part, double X)? Locate(double t)
            {
                if (Full) { t %= Perimeter; if (t < 0) t += Perimeter; }
                foreach (var p in Parts)
                    if (t >= p.T0 - 1e-9 && t <= p.T1 + 1e-9) return (p, t - p.FaceT);
                return null;
            }

            /// <summary>
            /// The sections that reach onto a face page, each with the shift that moves its ring t to the page's x (minus the
            /// face's own t, plus a whole turn for a full ring near its start). <paramref name="reach"/>: how far past the
            /// page's borders a section may start and still be counted (art that runs past its frame).
            /// </summary>
            public List<(Tile Tile, double Shift)> TilesOn(RingPart part, IEnumerable<Tile> tiles, double reach)
            {
                var list = new List<(Tile, double)>();
                foreach (var t in tiles)
                {
                    int turns = Full ? 1 : 0;
                    for (int k = -turns; k <= turns; k++)
                    {
                        double a = t.S0 + k * Perimeter, b = t.S1 + k * Perimeter;
                        if (b < part.T0 - reach || a > part.T1 + reach) continue;
                        list.Add((t, k * Perimeter - part.FaceT));
                    }
                }
                return list;
            }
        }

        /// <summary>
        /// The unrolled ring of an end band (plan B4, owner 2026-12-14). <paramref name="ring"/> is the faces in ring order
        /// (<see cref="StandardRing"/>, edge strips between them), <paramref name="endKey"/> the end the band is designed
        /// on. Ring t is 0 at that end's left edge. Part way: <paramref name="onBefore"/> inches onto the broad face before
        /// the end in ring order (for a right end the front, for a left end the back) and <paramref name="onAfter"/> onto
        /// the one after it; an edge strip between is crossed whole. <paramref name="full"/>: the closed ring right round the
        /// tablet ("from the end across the front, round the other end and across the back").
        /// </summary>
        internal static RingPlan Unroll(IList<RingFace> ring, string endKey, double onBefore, double onAfter, bool full)
        {
            var plan = new RingPlan { Faces = ring?.ToList() ?? new List<RingFace>(), Full = full };
            int n = plan.Faces.Count;
            int e = plan.Faces.FindIndex(f => string.Equals(f.Key, endKey, StringComparison.Ordinal));
            if (e < 0) { plan.Refusal = "The end face page was not found round the stone."; return plan; }
            if (plan.Faces.Any(f => !(f.Width > 0))) { plan.Refusal = "A face round the stone has no width."; return plan; }
            plan.EndFace = e;
            plan.Perimeter = plan.Faces.Sum(f => f.Width);
            if (full)
            {
                plan.Start = 0; plan.End = plan.Perimeter;
                double t = 0;
                for (int k = 0; k < n; k++)
                {
                    int i = (e + k) % n;
                    var f = plan.Faces[i];
                    plan.Parts.Add(new RingPart { Key = f.Key, Face = i, T0 = t, T1 = t + f.Width, FaceT = t, OpenLeft = true, OpenRight = true, Role = RoleOf(plan.Faces, i, e) });
                    t += f.Width;
                }
                return plan;
            }
            onBefore = Math.Max(0, onBefore); onAfter = Math.Max(0, onAfter);
            var parts = new List<RingPart>();
            parts.Add(new RingPart { Key = plan.Faces[e].Key, Face = e, T0 = 0, T1 = plan.Faces[e].Width, FaceT = 0, Role = "end" });
            // before the end (ring order backwards)
            if (onBefore > 0)
            {
                double t = 0;
                for (int k = 1; k < n; k++)
                {
                    int i = ((e - k) % n + n) % n;
                    var f = plan.Faces[i];
                    double faceT = t - f.Width;
                    if (f.Edge) { parts.Insert(0, new RingPart { Key = f.Key, Face = i, T0 = faceT, T1 = t, FaceT = faceT, Role = "edge" }); t = faceT; continue; }
                    double d = Math.Min(onBefore, f.Width);
                    parts.Insert(0, new RingPart { Key = f.Key, Face = i, T0 = t - d, T1 = t, FaceT = faceT, Role = RoleOf(plan.Faces, i, e) });
                    break;
                }
            }
            if (onAfter > 0)
            {
                double t = plan.Faces[e].Width;
                for (int k = 1; k < n; k++)
                {
                    int i = (e + k) % n;
                    var f = plan.Faces[i];
                    if (f.Edge) { parts.Add(new RingPart { Key = f.Key, Face = i, T0 = t, T1 = t + f.Width, FaceT = t, Role = "edge" }); t += f.Width; continue; }
                    double d = Math.Min(onAfter, f.Width);
                    parts.Add(new RingPart { Key = f.Key, Face = i, T0 = t, T1 = t + d, FaceT = t, Role = RoleOf(plan.Faces, i, e) });
                    break;
                }
            }
            for (int k = 0; k < parts.Count; k++) { parts[k].OpenLeft = k > 0; parts[k].OpenRight = k < parts.Count - 1; }
            plan.Parts.AddRange(parts);
            plan.Start = parts[0].T0; plan.End = parts[parts.Count - 1].T1;
            return plan;
        }

        // front / back / far end, by the face's key
        private static string RoleOf(List<RingFace> faces, int i, int e)
        {
            if (i == e) return "end";
            if (faces[i].Edge) return "edge";
            string k = faces[i].Key ?? "";
            if (k.EndsWith(".front", StringComparison.Ordinal)) return "front";
            if (k.EndsWith(".back", StringComparison.Ordinal)) return "back";
            return "far end";
        }

        /// <summary>
        /// The tops of the faces joined round the ring (plan B4: "each face's top line is joined along t"): the height of
        /// the top at ring t, measured from the STONE'S BOTTOM, read from the face page t is on. <paramref name="tops"/>
        /// holds each face by key, in its page's x (from the face's left edge) and y from the stone's bottom: its closed
        /// face outline (the top is the outline's highest point at each x, right out to the arris), or an open top line
        /// (past its ends the nearest end's height is used). Null when a face on the band has none.
        /// Band builder review, 2026-12-14: a face's top read from its 60-degree trimmed line (<see cref="TopLine"/>) held the
        /// cut end's height flat out to the arris, so a rounded or serp corner met the next face higher than that face's own
        /// top ("a 0.5 inch step at the arris"); the outline's real height at the arris is the same on both faces (B4: "heights
        /// match exactly at the corners").
        /// </summary>
        internal static Func<double, double> RingTop(RingPlan plan, IDictionary<string, ShapesLine> tops)
        {
            if (plan == null || plan.Faces == null || tops == null) return null;
            var faceT = new double[plan.Faces.Count];
            // ring t of each face's left edge, from the end (0) forwards round the ring
            double acc = 0;
            for (int k = 0; k < plan.Faces.Count; k++) { int i = (plan.EndFace + k) % plan.Faces.Count; faceT[i] = acc; acc += plan.Faces[i].Width; }
            foreach (var p in plan.Parts) if (!tops.ContainsKey(p.Key) || tops[p.Key] == null) return null;
            var heightOf = new Dictionary<string, Func<double, double>>(StringComparer.Ordinal);
            foreach (var kv in tops)
                if (kv.Value != null && kv.Value.P.Count >= 2) heightOf[kv.Key] = kv.Value.Closed ? HighestAt(kv.Value) : TopHeight(kv.Value);
            foreach (var p in plan.Parts) if (!heightOf.ContainsKey(p.Key)) return null;
            double P = plan.Perimeter;
            return t =>
            {
                double r = t % P; if (r < 0) r += P;
                int face = -1;
                for (int i = 0; i < faceT.Length; i++) if (r >= faceT[i] - 1e-9 && r <= faceT[i] + plan.Faces[i].Width + 1e-9) { face = i; break; }
                if (face < 0) face = plan.EndFace;
                // a part-way band also reads a face it does not reach (its strip runs a little past an open border)
                if (!heightOf.TryGetValue(plan.Faces[face].Key, out var at))
                {
                    var near = plan.Parts.OrderBy(p => Math.Min(Math.Abs(t - p.T0), Math.Abs(t - p.T1))).First();
                    double xn = Math.Max(near.X0, Math.Min(near.X1, t - near.FaceT));
                    return heightOf[near.Key](xn);
                }
                return at(r - faceT[face]);
            };
        }

        // an open top line's height at x; past its ends, the nearest end's
        private static Func<double, double> TopHeight(ShapesLine top)
        {
            var l = top.LeftToRight();
            return x =>
            {
                var y = l.YAt(x);
                if (y.HasValue) return y.Value;
                return x < l.P[0].X ? l.P[0].Y : l.P[l.P.Count - 1].Y;
            };
        }

        /// <summary>
        /// The highest point of a closed outline at each x (its top, right out to its left and right edges: at an upright
        /// side the side's top), sampled every 0.01" or so and read between the samples; outside the outline the nearest
        /// edge's height. Each edge is laid on the sample columns it spans, so it costs about one pass over the outline.
        /// </summary>
        internal static Func<double, double> HighestAt(ShapesLine outline)
        {
            var pts = outline.P;
            var (l, _, r, _) = outline.Box();
            double w = r - l;
            if (!(w > 1e-9)) { double top = pts.Max(p => p.Y); return x => top; }
            int n = Math.Max(2, Math.Min(20000, (int)Math.Ceiling(w / 0.01)));
            double dx = w / n;
            var ys = new double[n + 1];
            for (int i = 0; i <= n; i++) ys[i] = double.NegativeInfinity;
            int m = pts.Count;
            for (int k = 0; k < m; k++)
            {
                var a = pts[k]; var b = pts[(k + 1) % m];
                double lo = Math.Min(a.X, b.X), hi = Math.Max(a.X, b.X);
                int i0 = Math.Max(0, (int)Math.Ceiling((lo - l) / dx - 1e-9)), i1 = Math.Min(n, (int)Math.Floor((hi - l) / dx + 1e-9));
                for (int i = i0; i <= i1; i++)
                {
                    double x = l + i * dx, y;
                    if (hi - lo < 1e-12) y = Math.Max(a.Y, b.Y);
                    else y = a.Y + (b.Y - a.Y) * Math.Max(0, Math.Min(1, (x - a.X) / (b.X - a.X)));
                    if (y > ys[i]) ys[i] = y;
                }
            }
            // a column no edge reached (never for a closed outline): its neighbour's height
            for (int i = 1; i <= n; i++) if (double.IsNegativeInfinity(ys[i])) ys[i] = ys[i - 1];
            for (int i = n - 1; i >= 0; i--) if (double.IsNegativeInfinity(ys[i])) ys[i] = ys[i + 1];
            return x =>
            {
                if (x <= l) return ys[0];
                if (x >= r) return ys[n];
                double f = (x - l) / dx;
                int i = Math.Min(n - 1, (int)f);
                return ys[i] + (ys[i + 1] - ys[i]) * (f - i);
            };
        }

        /// <summary>
        /// The strip of a wrapped band on one face page, in that page's x and y from the stone's bottom (plan B4): between
        /// the top less <paramref name="offset"/> and that less <paramref name="height"/> when <paramref name="topAt"/> is
        /// given (offset UPRIGHT, so the heights match at the corners), or from <paramref name="fromBottom"/> to that plus
        /// the height when it is null (straight). It runs <paramref name="past"/> beyond each open border (the face outline
        /// cuts it there at the arris) and stops exactly at a closed one (where a part-way band ends).
        /// </summary>
        internal static List<(double X, double Y)> RingStrip(RingPart part, Func<double, double> topAt, double offset, double fromBottom, double height, double past = 0.5)
        {
            double t0 = part.T0 - (part.OpenLeft ? past : 0), t1 = part.T1 + (part.OpenRight ? past : 0);
            if (topAt == null)
                return new List<(double, double)> { (t0 - part.FaceT, fromBottom + height), (t1 - part.FaceT, fromBottom + height), (t1 - part.FaceT, fromBottom), (t0 - part.FaceT, fromBottom) };
            int n = Math.Max(2, Math.Min(4000, (int)Math.Ceiling((t1 - t0) / 0.03)));
            var ts = new List<double>(n + 3);
            for (int i = 0; i <= n; i++) ts.Add(t0 + (t1 - t0) * i / n);
            // a point right on each page border too (band builder review, 2026-12-14), so the strip has the face's own height
            // at the arris, where the next face's strip has the same one
            foreach (var edge in new[] { part.T0, part.T1 })
                if (edge > t0 + 1e-9 && edge < t1 - 1e-9 && !ts.Any(t => Math.Abs(t - edge) < 1e-9)) ts.Add(edge);
            ts.Sort();
            var upper = new List<(double, double)>(ts.Count);
            foreach (var t in ts) upper.Add((t - part.FaceT, topAt(t) - offset));
            var poly = new List<(double X, double Y)>(upper);
            for (int i = upper.Count - 1; i >= 0; i--) poly.Add((upper[i].Item1, upper[i].Item2 - height));
            return poly;
        }
    }
}
