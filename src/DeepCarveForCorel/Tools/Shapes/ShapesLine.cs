using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// A line through many points (inches, y up), read from a shape's outline: what the band builder, the border and
    /// molding patterns and the 3-D view walk along. Pure geometry apart from <see cref="FromShape"/>, so it can be
    /// checked on its own (<see cref="SelfTest"/>).
    /// </summary>
    internal sealed class ShapesLine
    {
        public readonly List<(double X, double Y)> P;
        /// <summary>The last point joins the first.</summary>
        public readonly bool Closed;
        private double[] _cum;

        public ShapesLine(IEnumerable<(double X, double Y)> points, bool closed)
        {
            P = new List<(double, double)>();
            foreach (var p in points)
            {
                if (double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsInfinity(p.X) || double.IsInfinity(p.Y)) continue;
                if (P.Count > 0 && Near(P[P.Count - 1], p)) continue;
                P.Add(p);
            }
            if (closed && P.Count > 2 && Near(P[0], P[P.Count - 1])) P.RemoveAt(P.Count - 1);
            Closed = closed && P.Count > 2;
            Measure();
        }

        private static bool Near((double X, double Y) a, (double X, double Y) b) => Math.Abs(a.X - b.X) < 1e-7 && Math.Abs(a.Y - b.Y) < 1e-7;

        private void Measure()
        {
            int n = SegCount;
            _cum = new double[n + 1];
            for (int i = 0; i < n; i++)
            {
                var a = P[i]; var b = P[(i + 1) % P.Count];
                _cum[i + 1] = _cum[i] + Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            }
        }

        private int SegCount => P.Count < 2 ? 0 : Closed ? P.Count : P.Count - 1;

        /// <summary>Length along the line (all the way round for a closed one).</summary>
        public double Length => _cum[_cum.Length - 1];

        /// <summary>Area with sign: more than 0 when a closed line runs counterclockwise.</summary>
        public double SignedArea
        {
            get
            {
                double a = 0;
                for (int i = 0; i < P.Count; i++) { var p = P[i]; var q = P[(i + 1) % P.Count]; a += p.X * q.Y - q.X * p.Y; }
                return a / 2;
            }
        }

        public (double L, double B, double R, double T) Box()
        {
            if (P.Count == 0) return (0, 0, 0, 0);
            return (P.Min(p => p.X), P.Min(p => p.Y), P.Max(p => p.X), P.Max(p => p.Y));
        }

        public ShapesLine Reversed() { var q = new List<(double, double)>(P); q.Reverse(); return new ShapesLine(q, Closed); }

        /// <summary>A closed line running counterclockwise (its inside is on the left).</summary>
        public ShapesLine Ccw() => Closed && SignedArea < 0 ? Reversed() : this;

        /// <summary>An open line running from left to right (by its ends).</summary>
        public ShapesLine LeftToRight() => !Closed && P.Count > 1 && P[P.Count - 1].X < P[0].X ? Reversed() : this;

        /// <summary>
        /// The point <paramref name="s"/> along the line and the direction there (unit). An open line carries on straight
        /// past its ends; a closed one wraps round.
        /// </summary>
        public (double X, double Y, double TX, double TY) At(double s)
        {
            int n = SegCount;
            if (n == 0) return P.Count == 1 ? (P[0].X, P[0].Y, 1, 0) : (0, 0, 1, 0);
            double len = Length;
            if (Closed && len > 0) { s %= len; if (s < 0) s += len; }
            int i;
            if (s <= 0) i = 0;
            else if (s >= len) i = n - 1;
            else
            {
                i = Array.BinarySearch(_cum, s);
                if (i < 0) i = ~i - 1;
                i = Math.Max(0, Math.Min(n - 1, i));
            }
            var a = P[i]; var b = P[(i + 1) % P.Count];
            double seg = _cum[i + 1] - _cum[i];
            double tx = seg > 0 ? (b.X - a.X) / seg : 1, ty = seg > 0 ? (b.Y - a.Y) / seg : 0;
            double d = s - _cum[i];
            return (a.X + tx * d, a.Y + ty * d, tx, ty);
        }

        /// <summary>The direction at <paramref name="s"/>, smoothed over about <paramref name="span"/> (so a tile is not turned
        /// by one short sample segment).</summary>
        public (double TX, double TY) Direction(double s, double span)
        {
            var a = At(s - span / 2); var b = At(s + span / 2);
            double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
            if (l < 1e-9) { var p = At(s); return (p.TX, p.TY); }
            return (dx / l, dy / l);
        }

        /// <summary>
        /// The line moved sideways by <paramref name="d"/>: to the left of the way it runs (inside a counterclockwise closed
        /// line), to the right when negative. Corners keep the distance (up to three times it at very sharp ones).
        /// </summary>
        public ShapesLine Offset(double d)
        {
            int n = P.Count;
            if (n < 2 || Math.Abs(d) < 1e-12) return this;
            var q = new List<(double, double)>(n);
            for (int i = 0; i < n; i++)
            {
                (double X, double Y)? nPrev = null, nNext = null;
                if (Closed || i > 0) nPrev = LeftNormal(P[(i - 1 + n) % n], P[i]);
                if (Closed || i < n - 1) nNext = LeftNormal(P[i], P[(i + 1) % n]);
                var a = nPrev ?? nNext.Value; var b = nNext ?? nPrev.Value;
                double mx = a.X + b.X, my = a.Y + b.Y, ml = Math.Sqrt(mx * mx + my * my);
                if (ml < 1e-9) { mx = b.X; my = b.Y; ml = 1; }
                mx /= ml; my /= ml;
                double cos = mx * b.X + my * b.Y;
                double k = 1 / Math.Max(1.0 / 3.0, cos);
                q.Add((P[i].X + mx * d * k, P[i].Y + my * d * k));
            }
            return new ShapesLine(q, Closed);
        }

        /// <summary>
        /// <see cref="Offset"/> with its loops taken out (band builder, 2026-12-14): where the line bends towards the side it
        /// is moved to more tightly than <paramref name="d"/> (a tight dip or bump in a serp top), the moved line crosses
        /// itself and makes a small loop; the old band builder drew those loops. Each crossing is cut out, from the first
        /// segment of the crossing to the last, so the line runs on through the crossing point. Segments are looked up in a
        /// grid, so a line of 4000 points is quick. A closed line is cleaned as one run from its first point round to it.
        /// </summary>
        public ShapesLine OffsetClean(double d)
        {
            var raw = Offset(d);
            if (ReferenceEquals(raw, this) || raw.P.Count < 4) return raw;
            var pts = new List<(double X, double Y)>(raw.P);
            if (raw.Closed) pts.Add(raw.P[0]);
            var clean = WithoutLoops(pts);
            if (raw.Closed && clean.Count > 1 && Near(clean[0], clean[clean.Count - 1])) clean.RemoveAt(clean.Count - 1);
            return new ShapesLine(clean, raw.Closed);
        }

        /// <summary>The number of places an open line (or a closed one, round to its start) crosses itself (segments next to
        /// each other do not count). For the self-tests and the band builder's checks.</summary>
        public int SelfCrossings()
        {
            var pts = new List<(double X, double Y)>(P);
            if (Closed && P.Count > 2) pts.Add(P[0]);
            var grid = SegmentGrid(pts, out double cell);
            int n = pts.Count - 1, count = 0;
            for (int i = 0; i < n; i++)
                foreach (int j in Candidates(grid, cell, pts[i], pts[i + 1]))
                {
                    if (j <= i + 1) continue;
                    if (Closed && i == 0 && j == n - 1) continue;          // the closing segment meets the first one
                    if (Cross(pts[i], pts[i + 1], pts[j], pts[j + 1], out _, out _)) count++;
                }
            return count;
        }

        // the loop cutter: walks the line; from each segment it jumps to the LAST later segment that crosses it (2026-12-14)
        private static List<(double X, double Y)> WithoutLoops(List<(double X, double Y)> pts)
        {
            int n = pts.Count - 1;
            var grid = SegmentGrid(pts, out double cell);
            var outPts = new List<(double X, double Y)> { pts[0] };
            var cur = pts[0];
            int i = 0, guard = 0;
            while (i < n && guard++ < 4 * n + 10)
            {
                int best = -1; double bestTb = -1; (double X, double Y) hit = (0, 0);
                foreach (int j in Candidates(grid, cell, cur, pts[i + 1]))
                {
                    if (j < i + 2 || j < best) continue;
                    if (!Cross(cur, pts[i + 1], pts[j], pts[j + 1], out double ta, out double tb)) continue;
                    if (ta < 1e-9) continue;                                // the point we are standing on
                    if (j > best || tb > bestTb)
                    {
                        best = j; bestTb = tb;
                        hit = (cur.X + (pts[i + 1].X - cur.X) * ta, cur.Y + (pts[i + 1].Y - cur.Y) * ta);
                    }
                }
                if (best < 0) { cur = pts[i + 1]; outPts.Add(cur); i++; continue; }
                cur = hit; outPts.Add(cur); i = best;                       // on along segment best, from the crossing
            }
            return outPts;
        }

        private static Dictionary<long, List<int>> SegmentGrid(List<(double X, double Y)> pts, out double cell)
        {
            int n = pts.Count - 1;
            double total = 0;
            for (int i = 0; i < n; i++) total += Math.Sqrt(Sq(pts[i + 1].X - pts[i].X) + Sq(pts[i + 1].Y - pts[i].Y));
            cell = Math.Max(1e-6, n > 0 ? 2 * total / n : 1);
            var grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < n; i++)
                foreach (long k in Cells(cell, pts[i], pts[i + 1]))
                {
                    if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                    l.Add(i);
                }
            return grid;
        }

        private static IEnumerable<long> Cells(double cell, (double X, double Y) a, (double X, double Y) b)
        {
            long x0 = (long)Math.Floor(Math.Min(a.X, b.X) / cell), x1 = (long)Math.Floor(Math.Max(a.X, b.X) / cell);
            long y0 = (long)Math.Floor(Math.Min(a.Y, b.Y) / cell), y1 = (long)Math.Floor(Math.Max(a.Y, b.Y) / cell);
            if ((x1 - x0 + 1) * (y1 - y0 + 1) > 4096) { x1 = x0 + 63; y1 = y0 + 63; }     // a very long segment: never in a sampled line
            for (long x = x0; x <= x1; x++)
                for (long y = y0; y <= y1; y++)
                    yield return (x * 73856093L) ^ (y * 19349663L);
        }

        private static IEnumerable<int> Candidates(Dictionary<long, List<int>> grid, double cell, (double X, double Y) a, (double X, double Y) b)
        {
            var seen = new HashSet<int>();
            foreach (long k in Cells(cell, a, b))
                if (grid.TryGetValue(k, out var l))
                    foreach (int j in l) if (seen.Add(j)) yield return j;
        }

        /// <summary>True when segment a-b crosses segment c-d (touching counts); ta and tb say where along each.</summary>
        internal static bool Cross((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d, out double ta, out double tb)
        {
            ta = tb = 0;
            double rx = b.X - a.X, ry = b.Y - a.Y, sx = d.X - c.X, sy = d.Y - c.Y;
            double den = rx * sy - ry * sx;
            if (Math.Abs(den) < 1e-15) return false;                        // parallel: never a loop of an offset line
            double qx = c.X - a.X, qy = c.Y - a.Y;
            ta = (qx * sy - qy * sx) / den;
            tb = (qx * ry - qy * rx) / den;
            const double e = 1e-12;
            return ta >= -e && ta <= 1 + e && tb >= -e && tb <= 1 + e;
        }

        private static double Sq(double v) => v * v;

        /// <summary>
        /// An open line carried on past both ends along its OWN end directions (band builder, 2026-12-14), far enough to be
        /// outside the box (<paramref name="box"/> grown by <paramref name="margin"/>). The old builder always carried a
        /// band on level (<see cref="Extended"/> with (1, 0)), so a band along a serp top kinked at the shoulders. The end
        /// direction is taken over the last <paramref name="span"/> of the line, so one short sample does not turn it.
        /// </summary>
        public ShapesLine ExtendedAlongEnds((double L, double B, double R, double T) box, double margin, double span = 0.1)
        {
            if (Closed || P.Count < 2) return this;
            double len = Length;
            span = Math.Max(1e-6, Math.Min(span, len / 4));
            double cx = (box.L + box.R) / 2, cy = (box.B + box.T) / 2;
            double diag = Math.Sqrt(Sq(box.R - box.L) + Sq(box.T - box.B)) + 2 * margin;
            var s = P[0]; var s1 = At(span);
            var e = P[P.Count - 1]; var e1 = At(len - span);
            (double X, double Y) Unit(double dx, double dy) { double l = Math.Sqrt(dx * dx + dy * dy); return l < 1e-12 ? (0, 0) : (dx / l, dy / l); }
            var us = Unit(s.X - s1.X, s.Y - s1.Y); var ue = Unit(e.X - e1.X, e.Y - e1.Y);
            double rs = Math.Sqrt(Sq(s.X - cx) + Sq(s.Y - cy)) + diag, re = Math.Sqrt(Sq(e.X - cx) + Sq(e.Y - cy)) + diag;
            var pts = new List<(double, double)>();
            pts.Add((s.X + us.X * rs, s.Y + us.Y * rs));
            pts.AddRange(P);
            pts.Add((e.X + ue.X * re, e.Y + ue.Y * re));
            return new ShapesLine(pts, false);
        }

        private static (double X, double Y) LeftNormal((double X, double Y) a, (double X, double Y) b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
            if (l < 1e-12) return (0, 1);
            return (-dy / l, dx / l);
        }

        /// <summary>
        /// The top edge of a closed outline: the longest run of edges that face upward (their outside points up by at least
        /// <paramref name="minUp"/>), as an open line from left to right. Null when there is none.
        /// </summary>
        public ShapesLine TopRun(double minUp = 0.3)
        {
            if (!Closed) return LeftToRight();
            var c = Ccw();
            int n = c.P.Count;
            var up = new bool[n];
            for (int i = 0; i < n; i++)
            {
                var a = c.P[i]; var b = c.P[(i + 1) % n];
                double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
                up[i] = l > 1e-12 && (-dx / l) >= minUp;     // outward normal (right of travel) = (dy, -dx)/l; its y is -dx/l
            }
            if (up.All(u => u)) return null;                  // no bottom: not an outline with a top
            int start = Array.FindIndex(up, u => !u);
            int bestStart = -1, bestLen = 0; double bestLength = 0;
            int runStart = -1, runLen = 0;
            for (int k = 1; k <= n; k++)
            {
                int i = (start + k) % n;
                if (up[i])
                {
                    if (runLen == 0) runStart = i;
                    runLen++;
                }
                if (!up[i] || k == n)
                {
                    if (runLen > 0)
                    {
                        double len = 0;
                        for (int j = 0; j < runLen; j++) len += c.SegLength((runStart + j) % n);
                        if (len > bestLength) { bestLength = len; bestStart = runStart; bestLen = runLen; }
                    }
                    runLen = 0;
                }
            }
            if (bestLen == 0) return null;
            var pts = new List<(double, double)>();
            for (int j = 0; j <= bestLen; j++) pts.Add(c.P[(bestStart + j) % n]);
            pts.Reverse();                                    // a counterclockwise outline runs right to left along its top
            return new ShapesLine(pts, false);
        }

        private double SegLength(int i) => _cum[i + 1] - _cum[i];

        /// <summary>
        /// One side of a closed outline (owner, 2026-12-08, the band builder: "it is not going all the way across or along
        /// the top curve"): the longest run of edges whose outside faces the way (<paramref name="dx"/>, <paramref name="dy"/>)
        /// by at least <paramref name="minDot"/>, broken at sharp corners (a turn of more than <paramref name="cornerDeg"/>
        /// degrees between two edges). Up (0, 1) is the top, so a serpentine or French curve top runs right down to its
        /// shoulders (TopRun stops where the curve gets steep). Returned in the outline's counterclockwise order: the top
        /// runs right to left, the bottom left to right, the left side top to bottom, the right side bottom to top. Null
        /// when there is none.
        /// </summary>
        /// <param name="joinPeaks">Band builder review, 2026-12-14 (a gable top gave a band on one slope only): a peak, where
        /// the outline rises toward (<paramref name="dx"/>, <paramref name="dy"/>) and falls away again (a gable's ridge),
        /// does not end the run when both edges face that way within 60 degrees, however sharply they turn; a corner where a
        /// top meets a side (one edge level or steep) still does.</param>
        public ShapesLine EdgeRun(double dx, double dy, double minDot = 0.05, double cornerDeg = 35, bool joinPeaks = false)
        {
            if (!Closed) return this;
            var c = Ccw();
            int n = c.P.Count;
            if (n < 3) return null;
            double dl = Math.Sqrt(dx * dx + dy * dy);
            if (dl < 1e-12) return null;
            dx /= dl; dy /= dl;
            var ok = new bool[n];
            var dot = new double[n];
            var dir = new (double X, double Y)[n];
            for (int i = 0; i < n; i++)
            {
                var a = c.P[i]; var b = c.P[(i + 1) % n];
                double ex = b.X - a.X, ey = b.Y - a.Y, l = Math.Sqrt(ex * ex + ey * ey);
                if (l < 1e-12) { dir[i] = (0, 0); ok[i] = false; continue; }
                dir[i] = (ex / l, ey / l);
                dot[i] = (ey / l) * dx + (-ex / l) * dy;              // outward normal of a counterclockwise outline: (ey, -ex)/l
                ok[i] = dot[i] >= minDot;
            }
            double cosMax = Math.Cos(cornerDeg * Math.PI / 180);
            // review, owner 2026-12-08: where the outline is steep (faces less than about 45 degrees the band's way) a smaller
            // corner also ends the run, so a Top band stops where a French curve meets a convex or tapered side (a 25 degree
            // corner) instead of running on down the side. Measured over two edges, since the outline is sampled every 0.03"
            // and a corner can fall inside one sample (two half turns); a smooth serp shoulder turns far less than this there.
            const double steepDot = 0.7;
            double cosSteep = Math.Cos(15 * Math.PI / 180);
            double Cos(int a, int b) => dir[a].X * dir[b].X + dir[a].Y * dir[b].Y;
            // band builder review, 2026-12-14 ("On a peaked (gable) top, the band follows only one slope"): edges j then i make
            // a peak when j rises toward (dx, dy) and i falls away, both facing that way within 60 degrees; a short level
            // sample right at the ridge (under 0.1") may sit between them
            double Up(int e) => dir[e].X * dx + dir[e].Y * dy;
            bool Gable(int e) => ok[e] && dot[e] >= 0.5;
            bool Peak(int j, int i)
            {
                if (!Gable(j) || !Gable(i)) return false;
                double uj = Up(j), ui = Up(i);
                if (uj > 0.05 && ui < -0.05) return true;
                int h = (j - 1 + n) % n, k = (i + 1) % n;
                if (uj > 0.05 && Math.Abs(ui) <= 0.05 && c.SegLength(i) < 0.1 && Gable(k) && Up(k) < -0.05) return true;
                if (ui < -0.05 && Math.Abs(uj) <= 0.05 && c.SegLength(j) < 0.1 && Gable(h) && Up(h) > 0.05) return true;
                return false;
            }
            // a run breaks before edge i when edge i is not on this side, or when edges i-1 and i meet at a sharp corner
            bool Joined(int i)
            {
                int j = (i - 1 + n) % n;
                if (!ok[i] || !ok[j]) return false;
                if (joinPeaks && Peak(j, i)) return true;
                if (Cos(j, i) < cosMax) return false;
                if (dot[i] < steepDot || dot[j] < steepDot)
                {
                    if (Cos(j, i) < cosSteep) return false;
                    int k2 = (i + 1) % n;
                    // a corner split over edge i (two half turns); a whole corner just after edge i ends the run there instead
                    if (ok[k2] && Cos(j, k2) < cosSteep && Cos(i, k2) >= cosSteep) return false;
                }
                return true;
            }
            int start = -1;
            for (int i = 0; i < n; i++) if (!Joined(i)) { start = i; break; }
            if (start < 0) return null;                       // every edge faces that way with no corner: no run with ends
            int bestStart = -1, bestLen = 0; double bestLength = 0;
            int k = 0;
            while (k < n)
            {
                int i = (start + k) % n;
                if (!ok[i]) { k++; continue; }
                int runStart = i, runLen = 0; double len = 0;
                do
                {
                    len += c.SegLength((runStart + runLen) % n);
                    runLen++; k++;
                } while (k < n && Joined((start + k) % n));
                if (len > bestLength) { bestLength = len; bestStart = runStart; bestLen = runLen; }
            }
            if (bestLen == 0) return null;
            // review, owner 2026-12-08: a long steep tail is the side, not this edge (a rounded corner has no corner to stop at,
            // so a Top run on a tapered-in or convex tablet with round top corners went round them and down the sides). A tail
            // of edges facing less than 60 degrees the band's way that drops more than a quarter of the stone's size is cut off;
            // a serp shoulder's steep end is short and stays.
            double lo = double.MaxValue, hi = double.MinValue;
            foreach (var p in c.P) { double pr = p.X * dx + p.Y * dy; if (pr < lo) lo = pr; if (pr > hi) hi = pr; }
            double span = hi - lo, tailDot = 0.5;
            double Proj(int idx) { var p = c.P[((idx % n) + n) % n]; return p.X * dx + p.Y * dy; }
            int t0 = 0;
            while (t0 < bestLen - 1 && dot[(bestStart + t0) % n] < tailDot) t0++;
            if (t0 > 0 && Math.Abs(Proj(bestStart) - Proj(bestStart + t0)) > 0.25 * span) { bestStart = (bestStart + t0) % n; bestLen -= t0; }
            int t1 = 0;
            while (t1 < bestLen - 1 && dot[(bestStart + bestLen - 1 - t1) % n] < tailDot) t1++;
            if (t1 > 0 && Math.Abs(Proj(bestStart + bestLen) - Proj(bestStart + bestLen - t1)) > 0.25 * span) bestLen -= t1;
            var pts = new List<(double, double)>();
            for (int j = 0; j <= bestLen; j++) pts.Add(c.P[(bestStart + j) % n]);
            return new ShapesLine(pts, false);
        }

        /// <summary>The height of an open line at <paramref name="x"/> (its first segment that spans x), or null.</summary>
        public double? YAt(double x)
        {
            for (int i = 0; i + 1 < P.Count; i++)
            {
                var a = P[i]; var b = P[i + 1];
                double lo = Math.Min(a.X, b.X), hi = Math.Max(a.X, b.X);
                if (x < lo - 1e-9 || x > hi + 1e-9) continue;
                if (hi - lo < 1e-12) return (a.Y + b.Y) / 2;
                return a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X);
            }
            return null;
        }

        /// <summary>The line halfway between two lines that run left to right (sampled across the width both share), or
        /// null when they share none. The band builder's Middle (owner, 2026-12-08).</summary>
        public static ShapesLine Halfway(ShapesLine top, ShapesLine bottom, int samples = 200)
        {
            if (top == null || bottom == null || top.P.Count < 2 || bottom.P.Count < 2) return null;
            var bt = top.Box(); var bb = bottom.Box();
            double x0 = Math.Max(bt.L, bb.L), x1 = Math.Min(bt.R, bb.R);
            if (x1 - x0 < 1e-6) return null;
            var pts = new List<(double, double)>();
            for (int i = 0; i <= samples; i++)
            {
                double x = x0 + (x1 - x0) * i / samples;
                var a = top.YAt(x); var b = bottom.YAt(x);
                if (a.HasValue && b.HasValue) pts.Add((x, (a.Value + b.Value) / 2));
            }
            return pts.Count >= 2 ? new ShapesLine(pts, false) : null;
        }

        /// <summary>An open line carried on straight past both ends by <paramref name="ext"/>: before the start along
        /// (-<paramref name="ux"/>, -<paramref name="uy"/>), after the end along (<paramref name="ux"/>, <paramref name="uy"/>).</summary>
        public ShapesLine Extended(double ext, double ux, double uy)
        {
            if (P.Count < 2 || ext <= 0) return this;
            var pts = new List<(double, double)>();
            pts.Add((P[0].X - ux * ext, P[0].Y - uy * ext));
            pts.AddRange(P);
            pts.Add((P[P.Count - 1].X + ux * ext, P[P.Count - 1].Y + uy * ext));
            return new ShapesLine(pts, false);
        }

        /// <summary>The part of an open line between <paramref name="s0"/> and <paramref name="s1"/> along it.</summary>
        public ShapesLine Part(double s0, double s1)
        {
            if (s1 < s0) { var t = s0; s0 = s1; s1 = t; }
            var pts = new List<(double, double)>();
            var a = At(s0); pts.Add((a.X, a.Y));
            for (int i = 1; i < _cum.Length - 1; i++)
                if (_cum[i] > s0 && _cum[i] < s1) pts.Add(P[i % P.Count]);
            var b = At(s1); pts.Add((b.X, b.Y));
            return new ShapesLine(pts, false);
        }

        /// <summary>
        /// Maps a band along the line: u from 0 to 1 runs from <paramref name="s0"/> to <paramref name="s1"/> along it,
        /// v from 0 to 1 runs across it from <paramref name="height"/>/2 on the right to <paramref name="height"/>/2 on the
        /// left (the left is up for a line from left to right). The line is the band's middle.
        /// </summary>
        public Func<double, double, (double X, double Y)> Band(double s0, double s1, double height)
        {
            double span = Math.Max(1e-6, Math.Abs(s1 - s0));
            double smooth = Math.Min(span * 0.25, Math.Max(height * 0.5, 0.05));
            return (u, v) =>
            {
                double s = s0 + u * (s1 - s0);
                var p = At(s);
                var t = Direction(s, smooth);
                double off = (v - 0.5) * height;
                return (p.X - t.TY * off, p.Y + t.TX * off);
            };
        }

        /// <summary>
        /// The outline of a shape as a line through many points (inches: call inside ToolKit.Run or Look). The longest
        /// sub-path is used. Null for text, groups, pictures and shapes without an outline path.
        /// </summary>
        public static ShapesLine FromShape(Shape s)
        {
            Curve curve = null;
            try
            {
                var t = s.Type;
                if (t == cdrShapeType.cdrTextShape || t == cdrShapeType.cdrGroupShape || t == cdrShapeType.cdrBitmapShape
                    || t == cdrShapeType.cdrGuidelineShape) return null;
                curve = t == cdrShapeType.cdrCurveShape ? s.Curve : s.DisplayCurve;
            }
            catch { }
            if (curve == null) return null;
            SubPath best = null; double bestLen = 0;
            try
            {
                foreach (SubPath sp in curve.SubPaths)
                {
                    double l = 0;
                    try { l = sp.Length; } catch { }
                    if (l > bestLen) { bestLen = l; best = sp; }
                }
            }
            catch { return null; }
            if (best == null || bestLen <= 1e-6) return null;
            return FromSubPath(best, bestLen);
        }

        public static ShapesLine FromSubPath(SubPath sp, double length)
        {
            bool closed = false;
            try { closed = sp.Closed; } catch { }
            int n = (int)Math.Max(96, Math.Min(4000, Math.Ceiling(length / 0.03)));
            var pts = new List<(double, double)>(n + 1);
            for (int i = 0; i <= n; i++)
            {
                double x = 0, y = 0;
                try { sp.GetPointPositionAt(out x, out y, (double)i / n, cdrSegmentOffsetType.cdrRelativeSegmentOffset); }
                catch { continue; }
                pts.Add((x, y));
            }
            var line = new ShapesLine(pts, closed);
            return line.P.Count >= 2 ? line : null;
        }

        /// <summary>Checks the geometry on made-up lines. Returns the failures (empty when all is well).</summary>
        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            bool N(double a, double b, double eps = 1e-6) => Math.Abs(a - b) <= eps;

            var open = new ShapesLine(new[] { (0.0, 0.0), (10.0, 0.0) }, false);
            Check(N(open.Length, 10), "open line length 10");
            var m = open.At(4);
            Check(N(m.X, 4) && N(m.Y, 0) && N(m.TX, 1), "point 4 along");
            Check(N(open.Offset(1).P[0].Y, 1), "offset to the left is up for a line to the right");
            Check(N(open.Reversed().LeftToRight().P[0].X, 0), "left to right puts the left end first");

            // a 10 x 4 box drawn clockwise: counterclockwise afterwards, its top is the edge y = 4 from left to right
            var box = new ShapesLine(new[] { (0.0, 0.0), (0.0, 4.0), (10.0, 4.0), (10.0, 0.0) }, true);
            Check(box.SignedArea < 0 && box.Ccw().SignedArea > 0, "clockwise box turned counterclockwise");
            Check(N(box.Length, 28), "box goes 28 round");
            var top = box.TopRun();
            Check(top != null && N(top.P[0].X, 0) && N(top.P[0].Y, 4) && N(top.P[top.P.Count - 1].X, 10), "top of the box runs left to right at y 4");
            var inset = box.Ccw().Offset(1).TopRun();
            Check(inset != null && N(inset.P[0].Y, 3) && N(inset.P[0].X, 1) && N(inset.P[inset.P.Count - 1].X, 9), "inset 1: top at y 3 from x 1 to 9");
            var wrap = box.Ccw().At(-1);                     // 1 before the start of (10,0)->(10,4)->... is (9,0)
            Check(N(wrap.X, 9) && N(wrap.Y, 0), "a closed line wraps round");

            // a gable: the top run takes both slopes
            var gable = new ShapesLine(new[] { (0.0, 0.0), (10.0, 0.0), (10.0, 6.0), (5.0, 9.0), (0.0, 6.0) }, true);
            var gt = gable.TopRun();
            Check(gt != null && gt.P.Count == 3 && N(gt.P[1].Y, 9), "gable top runs over the peak");

            // band map: middle of the band on the line, v = 1 half the height to the left
            var band = open.Band(0, 10, 2);
            var c = band(0.5, 0.5); var up = band(0.5, 1);
            Check(N(c.X, 5) && N(c.Y, 0) && N(up.Y, 1), "band middle on the line, top 1 above");
            // molding paths: v = 1 faces the outer edge along the top, the same in top-only and all-around mode
            var topPath = ShapesMoldings.InsidePath(box, 1, false);
            Check(topPath != null && topPath.Band(0, topPath.Length, 0.5)(0.5, 1).Y > 3, "molding along the top: v = 1 faces the edge");
            var roundPath = ShapesMoldings.InsidePath(box, 1, true);
            double bestS = 0, bestD = double.MaxValue;
            for (double s = 0; s <= roundPath.Length; s += 0.05)
            {
                var q = roundPath.At(s); double dd = (q.X - 5) * (q.X - 5) + (q.Y - 3) * (q.Y - 3);
                if (dd < bestD) { bestD = dd; bestS = s; }
            }
            Check(roundPath.Band(0, roundPath.Length, 0.5)(bestS / roundPath.Length, 1).Y > 3, "molding all the way around: v = 1 faces the edge along the top");
            var part = open.Part(2, 5);
            Check(N(part.Length, 3) && N(part.P[0].X, 2), "part from 2 to 5");
            return fails;
        }
    }
}
