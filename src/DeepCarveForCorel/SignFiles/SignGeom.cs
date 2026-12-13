// Ported from the owner's sign-file converter (Documents\Sign Files Converted\Converter, sgeom.js), 2026-12-12.
// Keep the two the same in what they read; this copy only reads (no DXF/SVG writing).
// A drawing is outlines in inches, y up: each a start point and straight or cubic Bezier sides, open or closed.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SignFiles
{
    public struct P
    {
        public double X, Y;
        public P(double x, double y) { X = x; Y = y; }
        public static double Dist(P a, P b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    /// <summary>One side: a straight line to <see cref="To"/>, or a cubic Bezier through C1, C2 to <see cref="To"/>.</summary>
    public sealed class Seg
    {
        public bool Curve;
        public P C1, C2, To;
        public static Seg Line(P to) => new Seg { To = to };
        public static Seg Cubic(P c1, P c2, P to) => new Seg { Curve = true, C1 = c1, C2 = c2, To = to };
    }

    /// <summary>One outline. When Closed, the last side ends on (or next to) the start.</summary>
    public sealed class Sub
    {
        public P Start;
        public List<Seg> Segs = new List<Seg>();
        public bool Closed;
        public P End => Segs.Count > 0 ? Segs[Segs.Count - 1].To : Start;
    }

    /// <summary>What a reader gives back: outlines grouped by the file's layer (or pen) name.</summary>
    public sealed class SignShape
    {
        public string Layer;
        public List<Sub> Subs = new List<Sub>();
        public SignShape(string layer, params Sub[] subs) { Layer = layer; Subs.AddRange(subs); }
    }

    public sealed class Outline
    {
        public string Layer;
        public Sub Sub;
    }

    /// <summary>A sign file read and joined: its outlines in inches, the reader's notes, its box.</summary>
    public sealed class SignDrawing
    {
        /// <summary>"Flexi", "EPS", "Plot file" or "CASmate".</summary>
        public string Kind;
        public List<Outline> Outlines = new List<Outline>();
        public List<string> Notes = new List<string>();
        /// <summary>xmin, ymin, xmax, ymax (inches); null when there are no outlines.</summary>
        public double[] Bounds;
        public int OpenCount => Outlines.Count(o => !o.Sub.Closed);
    }

    public static class SignGeom
    {
        /// <summary>Ends this close are the same point (inches).</summary>
        public const double JoinTol = 0.002;

        static Sub Reverse(Sub sp)
        {
            var pts = new List<P> { sp.Start };
            pts.AddRange(sp.Segs.Select(s => s.To));
            var r = new Sub { Start = pts[pts.Count - 1], Closed = sp.Closed };
            for (int i = sp.Segs.Count - 1; i >= 0; i--)
            {
                var s = sp.Segs[i];
                r.Segs.Add(s.Curve ? Seg.Cubic(s.C2, s.C1, pts[i]) : Seg.Line(pts[i]));
            }
            return r;
        }

        /// <summary>
        /// Joins open pieces end to end, per layer, into longer outlines; a piece whose ends meet is closed.
        /// Closed outlines are kept as they are.
        /// </summary>
        public static List<Outline> Join(IEnumerable<SignShape> shapes)
        {
            var output = new List<Outline>();
            var open = new Dictionary<string, List<Sub>>();
            var order = new List<string>();
            foreach (var sh in shapes)
                foreach (var sp in sh.Subs)
                {
                    if (sp.Segs.Count == 0) continue;
                    if (sp.Closed) { output.Add(new Outline { Layer = sh.Layer, Sub = sp }); continue; }
                    if (P.Dist(sp.Start, sp.End) <= JoinTol && sp.Segs.Count > 1)
                    {
                        output.Add(new Outline { Layer = sh.Layer, Sub = new Sub { Start = sp.Start, Segs = sp.Segs, Closed = true } });
                        continue;
                    }
                    if (!open.TryGetValue(sh.Layer ?? "", out var list)) { open[sh.Layer ?? ""] = list = new List<Sub>(); order.Add(sh.Layer ?? ""); }
                    list.Add(sp);
                }

            const double tol = JoinTol;
            foreach (var layer in order)
            {
                var pieces = open[layer];
                var grid = new Dictionary<(long, long), List<(int I, bool End)>>();
                (long, long) Key(P q) => ((long)Math.Round(q.X / tol), (long)Math.Round(q.Y / tol));
                void Put(int i, bool end)
                {
                    var k = Key(end ? pieces[i].End : pieces[i].Start);
                    if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<(int, bool)>();
                    l.Add((i, end));
                }
                for (int i = 0; i < pieces.Count; i++) { Put(i, false); Put(i, true); }
                var used = new bool[pieces.Count];
                (int I, bool End)? Near(P q)
                {
                    var (gx, gy) = Key(q);
                    (int, bool)? best = null;
                    double bd = tol;
                    for (long dx = -1; dx <= 1; dx++)
                        for (long dy = -1; dy <= 1; dy++)
                        {
                            if (!grid.TryGetValue((gx + dx, gy + dy), out var l)) continue;
                            foreach (var (i, end) in l)
                            {
                                if (used[i]) continue;
                                double d = P.Dist(end ? pieces[i].End : pieces[i].Start, q);
                                if (d <= bd) { bd = d; best = (i, end); }
                            }
                        }
                    return best;
                }
                for (int s = 0; s < pieces.Count; s++)
                {
                    if (used[s]) continue;
                    used[s] = true;
                    var cur = new Sub { Start = pieces[s].Start, Segs = new List<Seg>(pieces[s].Segs) };
                    for (int dir = 0; dir < 2; dir++)
                    {
                        for (; ; )
                        {
                            if (cur.Segs.Count > 1 && P.Dist(cur.End, cur.Start) <= tol) break;
                            var m = Near(cur.End);
                            if (m == null) break;
                            used[m.Value.I] = true;
                            var nx = m.Value.End ? Reverse(pieces[m.Value.I]) : pieces[m.Value.I];
                            cur.Segs.AddRange(nx.Segs);
                        }
                        cur = Reverse(cur);
                    }
                    if (cur.Segs.Count > 1 && P.Dist(cur.End, cur.Start) <= tol) cur.Closed = true;
                    output.Add(new Outline { Layer = layer, Sub = cur });
                }
            }
            return output;
        }

        public static P Bez(P p0, P c1, P c2, P p3, double t)
        {
            double u = 1 - t;
            return new P(u * u * u * p0.X + 3 * u * u * t * c1.X + 3 * u * t * t * c2.X + t * t * t * p3.X,
                         u * u * u * p0.Y + 3 * u * u * t * c1.Y + 3 * u * t * t * c2.Y + t * t * t * p3.Y);
        }

        /// <summary>xmin, ymin, xmax, ymax of the outlines (curves sampled); null when there are none.</summary>
        public static double[] Bounds(IEnumerable<Outline> outlines)
        {
            var b = new[] { double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity };
            bool any = false;
            void Add(P p) { any = true; b[0] = Math.Min(b[0], p.X); b[1] = Math.Min(b[1], p.Y); b[2] = Math.Max(b[2], p.X); b[3] = Math.Max(b[3], p.Y); }
            foreach (var o in outlines)
            {
                var cur = o.Sub.Start;
                Add(cur);
                foreach (var s in o.Sub.Segs)
                {
                    if (s.Curve) for (int i = 1; i < 8; i++) Add(Bez(cur, s.C1, s.C2, s.To, i / 8.0));
                    Add(s.To);
                    cur = s.To;
                }
            }
            return any ? b : null;
        }

        /// <summary>
        /// An arc from p0 to p1 given as a DXF-style bulge (tan(sweep/4), positive = counter-clockwise) as cubic
        /// sides of at most 90 degrees; a straight side when the bulge is 0.
        /// </summary>
        public static IEnumerable<Seg> BulgeSegs(P p0, P p1, double b)
        {
            if (Math.Abs(b) < 1e-9) { yield return Seg.Line(p1); yield break; }
            double th = 4 * Math.Atan(b), dx = p1.X - p0.X, dy = p1.Y - p0.Y, c = Math.Sqrt(dx * dx + dy * dy);
            if (c < 1e-12) yield break;
            double r = c / (2 * Math.Sin(Math.Abs(th) / 2));
            double mx = (p0.X + p1.X) / 2, my = (p0.Y + p1.Y) / 2, h = r * Math.Cos(th / 2) * Math.Sign(th);
            double cx = mx - dy / c * h, cy = my + dx / c * h;
            double a0 = Math.Atan2(p0.Y - cy, p0.X - cx);
            int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(th) / (Math.PI / 2)));
            double step = th / n, k = 4.0 / 3 * Math.Tan(step / 4);
            for (int i = 0; i < n; i++)
            {
                double a = a0 + step * i, e = a + step;
                var s = new P(cx + r * Math.Cos(a), cy + r * Math.Sin(a));
                var t = i == n - 1 ? p1 : new P(cx + r * Math.Cos(e), cy + r * Math.Sin(e));
                yield return Seg.Cubic(new P(s.X - k * r * Math.Sin(a), s.Y + k * r * Math.Cos(a)),
                                       new P(t.X + k * r * Math.Sin(e), t.Y - k * r * Math.Cos(e)), t);
            }
        }
    }
}
