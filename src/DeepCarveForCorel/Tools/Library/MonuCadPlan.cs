using System;
using System.Collections.Generic;
using System.Linq;
using Mc = MonuCad;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// What a Monu-Cad file becomes in the drawing, worked out before CorelDRAW is touched (pure C#, no CorelDRAW types,
    /// so the self-test can check it). A drawing (.mcd): the outermost closed outlines of the stone's own lines are the
    /// granite pieces; long open outlines that reach outside every piece are candidates (a base or a wing drawn as an open
    /// line ending on the die, closed along the shared edge in CorelDRAW); the rest of the stone's lines is art; each
    /// lettering block and each emblem is its own set of outlines (by <see cref="Mc.Prim.Item"/>). An emblem file (.mcc):
    /// everything is one emblem, no piece. Thresholds as tested on the 14 demo drawings (plan, 2026-12-08).
    /// </summary>
    internal sealed class MonuCadPlan
    {
        /// <summary>One lettering block or one emblem: its outlines and (lettering) its lines of words, top line first.</summary>
        internal sealed class Block
        {
            public int Item;
            public readonly List<Mc.PathPrim> Paths = new List<Mc.PathPrim>();
            public readonly List<Mc.TextPrim> Texts = new List<Mc.TextPrim>();
            /// <summary>The lines of <see cref="Texts"/> that have letters drawn (set when the plan is made):
            /// a line whose font is missing is not drawn, so it is not counted (review, 2026-12-08).</summary>
            public readonly List<Mc.TextPrim> Drawn = new List<Mc.TextPrim>();

            /// <summary>The words of the drawn lines, one line each ("\n" between lines), empty lines left out. In capitals,
            /// as they are cut: Monu-Cad keeps the text in lowercase but always draws the capital letter, and the family-name
            /// and names-and-dates choices in Letter count read capitals as names.</summary>
            public string Words => string.Join("\n", Drawn.Select(t => (t.Text ?? "").Trim().ToUpperInvariant()).Where(w => w.Length > 0));

            /// <summary>The letter height of each line of <see cref="Words"/> (inches, invariant culture, ";" between).</summary>
            public string Heights => string.Join(";", Drawn.Where(t => (t.Text ?? "").Trim().Length > 0)
                .Select(t => t.H.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));

            /// <summary>The letter heights of all the block's lines added up (inches): its frame is at least this tall.</summary>
            public double LinesHeight => Texts.Sum(t => Math.Max(0, t.H));
        }

        public bool Emblem;
        public readonly List<Mc.PathPrim> Pieces = new List<Mc.PathPrim>();
        public readonly List<Mc.PathPrim> Candidates = new List<Mc.PathPrim>();
        public readonly List<Mc.PathPrim> Art = new List<Mc.PathPrim>();
        public readonly List<Block> Lettering = new List<Block>();
        public readonly List<Block> Emblems = new List<Block>();
        /// <summary>The words of every lettering line (the hidden LETTERING_TEXT layer).</summary>
        public readonly List<Mc.TextPrim> Texts = new List<Mc.TextPrim>();
        /// <summary>xmin, ymin, xmax, ymax of the whole drawing (inches).</summary>
        public double[] Bounds = { 0, 0, 1, 1 };
        /// <summary>The point put on the middle of the page: the middle of the pieces, else of the whole drawing.</summary>
        public double Cx, Cy;

        public bool IsEmpty => Pieces.Count == 0 && Candidates.Count == 0 && Art.Count == 0 && Lettering.Count == 0 && Emblems.Count == 0;

        // the plan's thresholds (inches)
        internal const double MinPieceArea = 1.0;        // and at least 1 % of the drawing's box
        internal const double InsideShare = 0.9;         // a path is inside another when 90 % of its points are
        internal const double Near = 0.05;               // a point this close to an outline counts as on it
        internal const double CandidateSpan = 0.25;      // an open outline spanning a quarter of the drawing's width or height
        internal const double OuterReach = 0.5;          // no closed piece: an outline to close comes this near the drawing's edge (or 2 % of its size)
        internal static MonuCadPlan Make(Mc.ConvertedDrawing dr, bool emblem) => Make(dr.Shapes, dr.Bounds, emblem);

        internal static MonuCadPlan Make(IList<Mc.Prim> shapes, double[] bounds, bool emblem)
        {
            var plan = new MonuCadPlan { Emblem = emblem };
            if (bounds != null && bounds.Length == 4) plan.Bounds = bounds;
            var paths = shapes.OfType<Mc.PathPrim>().Where(p => p.V != null && p.V.Count >= 2).ToList();

            if (emblem)
            {
                var all = new Block { Item = -1 };
                all.Paths.AddRange(paths);
                if (all.Paths.Count > 0) plan.Emblems.Add(all);
                plan.Center();
                return plan;
            }

            var geometry = paths.Where(p => p.Layer == Mc.McdLayers.Geometry).ToList();
            Blocks(paths.Where(p => p.Layer == Mc.McdLayers.Emblems), null, plan.Emblems);
            var texts = shapes.OfType<Mc.TextPrim>().Where(t => t.Layer == Mc.McdLayers.Text).ToList();
            Blocks(paths.Where(p => p.Layer == Mc.McdLayers.Lettering), texts, plan.Lettering);
            plan.Texts.AddRange(texts.Where(t => (t.Text ?? "").Trim().Length > 0));
            foreach (var b in plan.Lettering) MarkDrawn(b);
            // anything on another layer (none in a drawing today) is drawn as art
            plan.Art.AddRange(paths.Where(p => p.Layer != Mc.McdLayers.Geometry && p.Layer != Mc.McdLayers.Emblems && p.Layer != Mc.McdLayers.Lettering));

            double boxArea = Math.Max(0, plan.Bounds[2] - plan.Bounds[0]) * Math.Max(0, plan.Bounds[3] - plan.Bounds[1]);
            double minArea = Math.Max(MinPieceArea, 0.01 * boxArea);
            var polys = geometry.ToDictionary(p => p, p => Poly(p));
            var closed = geometry.Where(p => p.Closed).Select(p => new { P = p, A = Area(polys[p]) }).OrderByDescending(x => x.A).ToList();
            foreach (var c in closed)
            {
                if (c.A < minArea) { plan.Art.Add(c.P); continue; }
                bool inside = closed.Any(o => o.P != c.P && o.A > c.A && Inside(polys[c.P], polys[o.P]));
                if (inside) plan.Art.Add(c.P); else plan.Pieces.Add(c.P);
            }

            double w = plan.Bounds[2] - plan.Bounds[0], h = plan.Bounds[3] - plan.Bounds[1];
            foreach (var p in geometry.Where(p => !p.Closed))
            {
                var b = BoxOf(polys[p]);
                bool long_ = (w > 0 && (b[2] - b[0]) >= CandidateSpan * w) || (h > 0 && (b[3] - b[1]) >= CandidateSpan * h);
                bool reachesOut = long_ && polys[p].Any(pt => plan.Pieces.All(pc => !InOrOn(pt, polys[pc])));
                if (reachesOut && plan.Pieces.Count == 0)
                {
                    // with no closed piece every long open line "reaches out", so a panel line or a double arc inside the
                    // die would be closed into strips of its own (review, Demo_DD02): only outlines that come near the
                    // drawing's own edge are taken for the stone's outline
                    double reach = Math.Max(OuterReach, 0.02 * Math.Max(w, h));
                    reachesOut = b[0] - plan.Bounds[0] <= reach || b[1] - plan.Bounds[1] <= reach
                        || plan.Bounds[2] - b[2] <= reach || plan.Bounds[3] - b[3] <= reach;
                }
                if (reachesOut) plan.Candidates.Add(p); else plan.Art.Add(p);
            }
            plan.Center(plan.Pieces.Count > 0 ? plan.Pieces.Select(p => polys[p]) : null);
            return plan;
        }

        /// <summary>
        /// Where to center one line's words on the hidden LETTERING_TEXT layer: the middle of that line's drawn letters
        /// (the outlines of its block whose middle lies on the line, frames left out). The reader gives every line the
        /// block's x, which is the left or right end of a left- or right-justified line, so centering there would put the
        /// words off to one side. The block's x when no letter is found (a missing font).
        /// </summary>
        internal double WordsX(Mc.TextPrim t)
        {
            if (t == null) return 0;
            var block = Lettering.FirstOrDefault(b => b.Texts.Contains(t));
            if (block == null || t.H <= 0) return t.X;
            double lo = t.Y - 0.3 * t.H, hi = t.Y + 1.2 * t.H;
            var paths = block.Paths;
            var boxes = paths.Select(p => BoxOf(Poly(p))).ToList();
            double x0 = double.MaxValue, x1 = double.MinValue;
            for (int i = 0; i < paths.Count; i++)
            {
                if (Frame(paths[i], boxes[i], paths, boxes, block.LinesHeight)) continue;
                var b = boxes[i];
                double my = (b[1] + b[3]) / 2;
                if (my < lo || my > hi) continue;
                x0 = Math.Min(x0, b[0]);
                x1 = Math.Max(x1, b[2]);
            }
            return x0 <= x1 ? (x0 + x1) / 2 : t.X;
        }

        /// <summary>
        /// A lettering block's frame (Monu-Cad's box round a block of lettering): a closed outline of four straight sides
        /// whose box holds every other outline of the block. When it is the block's only outline (the block's font is
        /// missing: the reader still draws the frame), it must be taller than the block's lines together
        /// (<paramref name="linesHeight"/>; the demo frames are 1.5 in or more taller than their lines), so a lone
        /// letter is not taken for a frame. <paramref name="boxes"/>: the
        /// boxes of <paramref name="block"/>, in the same order.
        /// </summary>
        internal static bool Frame(Mc.PathPrim p, double[] box, IList<Mc.PathPrim> block, IList<double[]> boxes, double linesHeight)
        {
            if (p == null || !p.Closed || p.V == null || p.V.Count != 4 || p.V.Any(v => Math.Abs(v.Bulge) >= 1e-9)) return false;
            const double tol = 0.01;
            if (block.Count < 2) return linesHeight > 0 && box[3] - box[1] >= linesHeight + Near;
            for (int j = 0; j < block.Count; j++)
            {
                if (ReferenceEquals(block[j], p)) continue;
                var b = boxes[j];
                if (b[0] < box[0] - tol || b[1] < box[1] - tol || b[2] > box[2] + tol || b[3] > box[3] + tol) return false;
            }
            return true;
        }

        /// <summary>A lettering block's frames (<see cref="Frame"/>).</summary>
        internal static List<Mc.PathPrim> Frames(IList<Mc.PathPrim> block, double linesHeight)
        {
            var boxes = block.Select(p => BoxOf(Poly(p))).ToList();
            return block.Where((p, i) => Frame(p, boxes[i], block, boxes, linesHeight)).ToList();
        }

        /// <summary>
        /// Which lines of a block have letters drawn: each outline of the block (frames left out) goes to the line whose
        /// middle is nearest its own; a line that gets none (its font is missing, or none of its letters is in the font)
        /// is not drawn and not counted.
        /// </summary>
        private static void MarkDrawn(Block b)
        {
            b.Drawn.Clear();
            var lines = b.Texts.Where(t => (t.Text ?? "").Trim().Length > 0).ToList();
            if (lines.Count == 0 || b.Paths.Count == 0) return;
            var boxes = b.Paths.Select(p => BoxOf(Poly(p))).ToList();
            var hit = new HashSet<Mc.TextPrim>();
            for (int i = 0; i < b.Paths.Count; i++)
            {
                if (Frame(b.Paths[i], boxes[i], b.Paths, boxes, b.LinesHeight)) continue;
                double my = (boxes[i][1] + boxes[i][3]) / 2;
                hit.Add(lines.OrderBy(t => Math.Abs(t.Y + 0.5 * Math.Max(0, t.H) - my)).First());
            }
            b.Drawn.AddRange(lines.Where(hit.Contains));
        }

        // one block per drawing item; texts go with the block of their item (a block of words only, when its font is
        // missing, is kept for its words)
        private static void Blocks(IEnumerable<Mc.PathPrim> paths, List<Mc.TextPrim> texts, List<Block> into)
        {
            var byItem = new Dictionary<int, Block>();
            Block Get(int item)
            {
                if (!byItem.TryGetValue(item, out var b)) { byItem[item] = b = new Block { Item = item }; into.Add(b); }
                return b;
            }
            foreach (var p in paths) Get(p.Item).Paths.Add(p);
            if (texts != null) foreach (var t in texts) Get(t.Item).Texts.Add(t);
        }

        private void Center(IEnumerable<List<Mc.Pt>> pieces = null)
        {
            double[] b = Bounds;
            if (pieces != null)
            {
                var pts = pieces.SelectMany(x => x).ToList();
                if (pts.Count > 0) b = BoxOf(pts);
            }
            Cx = (b[0] + b[2]) / 2;
            Cy = (b[1] + b[3]) / 2;
        }

        // ------------------------------------------------------------------ geometry (pure)

        /// <summary>The outline as points (arcs sampled 16 per arc).</summary>
        internal static List<Mc.Pt> Poly(Mc.PathPrim p) => Mc.ArcSegments.Sample(p, 16).ToList();

        /// <summary>The area a closed outline holds (sq in).</summary>
        internal static double Area(IList<Mc.Pt> pts)
        {
            double a = 0;
            for (int i = 0, n = pts.Count; i < n; i++)
            {
                var p = pts[i];
                var q = pts[(i + 1) % n];
                a += p.X * q.Y - q.X * p.Y;
            }
            return Math.Abs(a) / 2;
        }

        /// <summary>True when 90 % or more of <paramref name="inner"/>'s points are inside <paramref name="outer"/> or on it.</summary>
        internal static bool Inside(IList<Mc.Pt> inner, IList<Mc.Pt> outer)
        {
            if (inner.Count == 0 || outer.Count < 3) return false;
            var bi = BoxOf(inner);
            var bo = BoxOf(outer);
            if (bi[0] < bo[0] - Near || bi[1] < bo[1] - Near || bi[2] > bo[2] + Near || bi[3] > bo[3] + Near) return false;
            int hits = inner.Count(pt => InOrOn(pt, outer));
            return hits >= InsideShare * inner.Count;
        }

        /// <summary>Inside the closed outline, or within <see cref="Near"/> of it.</summary>
        internal static bool InOrOn(Mc.Pt pt, IList<Mc.Pt> poly) => PointIn(pt, poly) || Distance(pt, poly) <= Near;

        internal static bool PointIn(Mc.Pt pt, IList<Mc.Pt> poly)
        {
            bool c = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var a = poly[i];
                var b = poly[j];
                if ((a.Y > pt.Y) != (b.Y > pt.Y) && pt.X < (b.X - a.X) * (pt.Y - a.Y) / (b.Y - a.Y) + a.X) c = !c;
            }
            return c;
        }

        /// <summary>The shortest distance from a point to the closed outline's sides.</summary>
        internal static double Distance(Mc.Pt pt, IList<Mc.Pt> poly)
        {
            double best = double.MaxValue;
            for (int i = 0, n = poly.Count; i < n; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % n];
                double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
                double t = l2 < 1e-18 ? 0 : Math.Max(0, Math.Min(1, ((pt.X - a.X) * dx + (pt.Y - a.Y) * dy) / l2));
                double ex = a.X + t * dx - pt.X, ey = a.Y + t * dy - pt.Y;
                best = Math.Min(best, Math.Sqrt(ex * ex + ey * ey));
            }
            return best;
        }

        /// <summary>xmin, ymin, xmax, ymax of points.</summary>
        internal static double[] BoxOf(IEnumerable<Mc.Pt> pts)
        {
            var b = new[] { double.MaxValue, double.MaxValue, double.MinValue, double.MinValue };
            foreach (var p in pts)
            {
                b[0] = Math.Min(b[0], p.X); b[1] = Math.Min(b[1], p.Y);
                b[2] = Math.Max(b[2], p.X); b[3] = Math.Max(b[3], p.Y);
            }
            return b[0] > b[2] ? new double[] { 0, 0, 0, 0 } : b;
        }

        /// <summary>
        /// The piece a box rides on: of the piece boxes (xmin, ymin, xmax, ymax) holding the box's middle and at least half
        /// of its area, the smallest; -1 when none does (the same idea as the granite pieces' riders).
        /// </summary>
        internal static int OwnerOf(double[] box, IList<double[]> pieces)
        {
            double cx = (box[0] + box[2]) / 2, cy = (box[1] + box[3]) / 2;
            double area = Math.Max(1e-12, (box[2] - box[0]) * (box[3] - box[1]));
            int best = -1;
            double bestArea = double.MaxValue;
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                if (cx < p[0] || cx > p[2] || cy < p[1] || cy > p[3]) continue;
                double ix = Math.Max(0, Math.Min(box[2], p[2]) - Math.Max(box[0], p[0]));
                double iy = Math.Max(0, Math.Min(box[3], p[3]) - Math.Max(box[1], p[1]));
                bool flat = box[2] - box[0] < 1e-9 || box[3] - box[1] < 1e-9;   // a straight line: its middle is enough
                if (!flat && ix * iy < 0.5 * area) continue;
                double pa = (p[2] - p[0]) * (p[3] - p[1]);
                if (pa < bestArea) { best = i; bestArea = pa; }
            }
            return best;
        }
    }
}
