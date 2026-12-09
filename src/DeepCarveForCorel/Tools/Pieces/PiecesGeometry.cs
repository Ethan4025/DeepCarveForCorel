using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>A shape's bounding box in inches (left, bottom, right, top; y grows upwards as in CorelDRAW).</summary>
    public struct PieceBox
    {
        public double L, B, R, T;
        public PieceBox(double l, double b, double r, double t) { L = l; B = b; R = r; T = t; }
        public static PieceBox FromXYWH(double x, double y, double w, double h) => new PieceBox(x, y, x + w, y + h);
        public double W => R - L;
        public double H => T - B;
        public double Area => Math.Max(0, W) * Math.Max(0, H);
        public double CX => (L + R) / 2;
        public double CY => (B + T) / 2;
        public PieceBox Moved(double dx, double dy) => new PieceBox(L + dx, B + dy, R + dx, T + dy);
        public bool SameAs(PieceBox o, double eps = 1e-5) =>
            Math.Abs(L - o.L) <= eps && Math.Abs(B - o.B) <= eps && Math.Abs(R - o.R) <= eps && Math.Abs(T - o.T) <= eps;
        public bool SameSize(PieceBox o, double eps = 1e-4) => Math.Abs(W - o.W) <= eps && Math.Abs(H - o.H) <= eps;
        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "[{0:0.###},{1:0.###} .. {2:0.###},{3:0.###}]", L, B, R, T);
    }

    /// <summary>What a shape is, for granite pieces.</summary>
    public enum PieceKind
    {
        /// <summary>Anything else (lettering, art, a background...): never a piece, may ride on one.</summary>
        Other,
        /// <summary>A part made by the stone shape builder.</summary>
        Builder,
        /// <summary>A shape with granite on it (DeepCarve's granite tag).</summary>
        Granite,
        /// <summary>Marked "granite piece" by hand: always a piece.</summary>
        Marked,
        /// <summary>Marked "not a piece" by hand: never a piece, may ride on one.</summary>
        NotPiece
    }

    /// <summary>One top-level shape as the piece logic sees it.</summary>
    public sealed class PieceItem
    {
        public int Id;
        public PieceBox Box;
        public PieceKind Kind;
        /// <summary>Stacking: larger is further in front.</summary>
        public int Z;
        /// <summary>Stacking level of the piece's type (<see cref="PieceRoles"/>): a piece only snaps onto a lower level.
        /// -1 = no type (snaps onto any piece, as before piece types).</summary>
        public int Level = -1;
        public PieceItem(int id, PieceBox box, PieceKind kind, int z = 0) { Id = id; Box = box; Kind = kind; Z = z; }
        public PieceItem(int id, PieceBox box, PieceKind kind, int z, int level) : this(id, box, kind, z) { Level = level; }
    }

    /// <summary>A joint line: from (X1,Y1) to (X2,Y2), between piece A and piece B.</summary>
    public struct PieceJoint
    {
        public double X1, Y1, X2, Y2;
        public int A, B;
        public bool SameAs(PieceJoint o, double eps = 1e-4) =>
            Math.Abs(X1 - o.X1) <= eps && Math.Abs(Y1 - o.Y1) <= eps && Math.Abs(X2 - o.X2) <= eps && Math.Abs(Y2 - o.Y2) <= eps;
    }

    /// <summary>The result of snapping: move the whole moved set by (DX, DY) so piece <see cref="Moved"/> sits on <see cref="Target"/>.</summary>
    public struct PieceSnap
    {
        public double DX, DY;
        public int Moved, Target;
    }

    /// <summary>
    /// The geometry of granite pieces (no CorelDRAW in here, so it can be checked on its own: <see cref="SelfTest"/>).
    /// A piece is a part of the stone shape builder, a shape marked as a piece, or a granite shape that is not
    /// half or more on top of a larger piece (those are riders, e.g. a polished face inset). Everything else that
    /// is half or more on a piece (by bounding box) rides on it; a piece resting on top of another piece rides on
    /// the one below. When a piece is moved its riders go with it, recursively.
    /// </summary>
    public static class PiecesGeometry
    {
        /// <summary>How close two edges must be to count as touching (in).</summary>
        public const double Touch = 0.005;

        /// <summary>The part of <paramref name="a"/>'s box that lies on <paramref name="b"/>'s box, 0..1. A line (no width or no
        /// height) counts by its length.</summary>
        public static double Fraction(PieceBox a, PieceBox b)
        {
            const double eps = 1e-6;
            double ox = Math.Min(a.R, b.R) - Math.Max(a.L, b.L);
            double oy = Math.Min(a.T, b.T) - Math.Max(a.B, b.B);
            bool thinX = a.W < eps, thinY = a.H < eps;
            if (thinX && thinY) return a.L >= b.L - eps && a.L <= b.R + eps && a.B >= b.B - eps && a.B <= b.T + eps ? 1 : 0;
            if (thinX) return a.L >= b.L - eps && a.L <= b.R + eps && oy > 0 ? oy / a.H : 0;
            if (thinY) return a.B >= b.B - eps && a.B <= b.T + eps && ox > 0 ? ox / a.W : 0;
            if (ox <= 0 || oy <= 0) return 0;
            return ox * oy / a.Area;
        }

        private static bool Candidate(PieceKind k) => k == PieceKind.Builder || k == PieceKind.Granite || k == PieceKind.Marked;

        /// <summary>The ids of the items that are pieces.</summary>
        public static HashSet<int> Classify(IList<PieceItem> items)
        {
            var pieces = new HashSet<int>();
            var cands = items.Where(i => Candidate(i.Kind)).ToList();
            foreach (var it in cands)
            {
                if (it.Kind == PieceKind.Marked) { pieces.Add(it.Id); continue; }
                bool rider = cands.Any(c => c.Id != it.Id && c.Box.Area > it.Box.Area * 1.0001 && Fraction(it.Box, c.Box) >= 0.5);
                if (!rider) pieces.Add(it.Id);
            }
            return pieces;
        }

        private static double HOverlap(PieceBox a, PieceBox b) => Math.Min(a.R, b.R) - Math.Max(a.L, b.L);
        private static double VOverlap(PieceBox a, PieceBox b) => Math.Min(a.T, b.T) - Math.Max(a.B, b.B);

        /// <summary>True when piece <paramref name="a"/> rests on top of piece <paramref name="below"/>.</summary>
        public static bool RestsOn(PieceBox a, PieceBox below, double tol = Touch) =>
            Math.Abs(a.B - below.T) <= tol && HOverlap(a, below) > tol && a.CY > below.T;

        /// <summary>
        /// Who rides on whom: item id -> the piece it moves with. A non-piece goes with the smallest piece that holds
        /// half or more of it (in front first when two are the same size); a piece goes with the piece it rests on
        /// (the one it shares most edge with).
        /// </summary>
        public static Dictionary<int, int> Owners(IList<PieceItem> items, HashSet<int> pieces, double tol = Touch)
        {
            var owner = new Dictionary<int, int>();
            var ps = items.Where(i => pieces.Contains(i.Id)).ToList();
            foreach (var it in items)
            {
                if (pieces.Contains(it.Id))
                {
                    PieceItem best = null; double bestO = 0;
                    foreach (var q in ps)
                    {
                        if (q.Id == it.Id || !RestsOn(it.Box, q.Box, tol)) continue;
                        var o = HOverlap(it.Box, q.Box);
                        if (o > bestO) { best = q; bestO = o; }
                    }
                    if (best != null) owner[it.Id] = best.Id;
                }
                else
                {
                    PieceItem best = null;
                    foreach (var p in ps)
                    {
                        if (Fraction(it.Box, p.Box) < 0.5) continue;
                        if (best == null || p.Box.Area < best.Box.Area - 1e-9 || (Math.Abs(p.Box.Area - best.Box.Area) <= 1e-9 && p.Z > best.Z)) best = p;
                    }
                    if (best != null) owner[it.Id] = best.Id;
                }
            }
            return owner;
        }

        /// <summary>Everything that moves with the selected items and was not itself selected (riders of riders too).</summary>
        public static HashSet<int> Riders(IEnumerable<int> selected, Dictionary<int, int> owner)
        {
            var sel = new HashSet<int>(selected);
            var children = new Dictionary<int, List<int>>();
            foreach (var kv in owner)
            {
                if (!children.TryGetValue(kv.Value, out var l)) children[kv.Value] = l = new List<int>();
                l.Add(kv.Key);
            }
            var result = new HashSet<int>();
            var seen = new HashSet<int>(sel);
            var queue = new Queue<int>(sel);
            while (queue.Count > 0)
            {
                var id = queue.Dequeue();
                if (!children.TryGetValue(id, out var kids)) continue;
                foreach (var k in kids)
                {
                    if (!seen.Add(k)) continue;   // also stops any loop
                    result.Add(k);
                    queue.Enqueue(k);
                }
            }
            return result;
        }

        /// <summary>
        /// Where the moved set should go so a moved piece sits on a piece below: the moved piece whose bottom is
        /// nearest (within <paramref name="distance"/>, above or a little into it) to the top of a piece under it
        /// that it overlaps sideways. With <paramref name="center"/>, it is also centered on that piece when its
        /// middle is already in the middle third of it. <paramref name="restedBefore"/> (moved id, target id) = true
        /// keeps that piece off that target (the caller uses it for a deliberate lift off the piece it was resting on;
        /// a sideways slide along it still snaps back down). Null: nothing to do.
        /// </summary>
        public static PieceSnap? Snap(IList<PieceItem> moved, IList<PieceItem> targets, double distance, bool center,
                                      Func<int, int, bool> restedBefore = null)
        {
            PieceSnap? best = null; double bestGap = double.MaxValue;
            if (distance <= 0) return null;
            foreach (var m in moved)
            {
                foreach (var t in targets)
                {
                    if (t.Id == m.Id) continue;
                    if (!PieceRoles.MaySitOn(m.Level, t.Level)) continue;   // stacking order: a die on its base, a cap on a die
                    if (HOverlap(m.Box, t.Box) <= 1e-6) continue;
                    double gap = t.Box.T - m.Box.B;              // > 0: the piece is sunk into the one below
                    if (Math.Abs(gap) > distance) continue;
                    if (m.Box.CY <= t.Box.T) continue;           // it must be mostly above
                    if (restedBefore != null && restedBefore(m.Id, t.Id)) continue;
                    if (Math.Abs(gap) >= bestGap) continue;
                    double dx = 0;
                    if (center)
                    {
                        var off = t.Box.CX - m.Box.CX;
                        if (Math.Abs(off) <= t.Box.W / 6 + 1e-9) dx = off;
                    }
                    bestGap = Math.Abs(gap);
                    best = new PieceSnap { DX = dx, DY = gap, Moved = m.Id, Target = t.Id };
                }
            }
            if (best.HasValue && Math.Abs(best.Value.DX) < 1e-7 && Math.Abs(best.Value.DY) < 1e-7) return null;
            return best;
        }

        /// <summary>The joint lines between touching pieces: only the part of the edges that touch.</summary>
        public static List<PieceJoint> Joints(IList<PieceItem> pieces, double tol = Touch)
        {
            var list = new List<PieceJoint>();
            for (int i = 0; i < pieces.Count; i++)
                for (int j = 0; j < pieces.Count; j++)
                {
                    if (i == j) continue;
                    var a = pieces[i].Box; var b = pieces[j].Box;
                    // a on top of b
                    if (Math.Abs(a.B - b.T) <= tol && a.CY > b.T)
                    {
                        double x1 = Math.Max(a.L, b.L), x2 = Math.Min(a.R, b.R);
                        if (x2 - x1 > tol) list.Add(new PieceJoint { X1 = x1, Y1 = b.T, X2 = x2, Y2 = b.T, A = pieces[i].Id, B = pieces[j].Id });
                    }
                    // a to the left of b
                    if (Math.Abs(a.R - b.L) <= tol && a.CX < b.L)
                    {
                        double y1 = Math.Max(a.B, b.B), y2 = Math.Min(a.T, b.T);
                        if (y2 - y1 > tol) list.Add(new PieceJoint { X1 = b.L, Y1 = y1, X2 = b.L, Y2 = y2, A = pieces[i].Id, B = pieces[j].Id });
                    }
                }
            return list;
        }

        /// <summary>True when both lists hold the same lines (in any order).</summary>
        public static bool SameJoints(IList<PieceJoint> a, IList<PieceJoint> b)
        {
            if (a.Count != b.Count) return false;
            var left = b.ToList();
            foreach (var j in a)
            {
                int k = left.FindIndex(x => x.SameAs(j) || x.SameAs(new PieceJoint { X1 = j.X2, Y1 = j.Y2, X2 = j.X1, Y2 = j.Y1 }));
                if (k < 0) return false;
                left.RemoveAt(k);
            }
            return true;
        }

        /// <summary>
        /// Checks the rules above on small made-up drawings. Returns the failures (empty when all is well).
        /// From PowerShell: Add-Type -Path DeepCarve.dll; [DeepCarve.Corel.Tools.PiecesGeometry]::SelfTest()
        /// </summary>
        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;

            // base 0..40 x 0..8, die 6..34 x 8..32 (on the base), lettering on the die, polish inset on the die,
            // vase on the base at the left end, a background picture (not granite) behind everything
            var baseP = new PieceItem(1, new PieceBox(0, 0, 40, 8), PieceKind.Builder, 1);
            var die = new PieceItem(2, new PieceBox(6, 8, 34, 32), PieceKind.Builder, 2);
            var text = new PieceItem(3, new PieceBox(10, 15, 30, 25), PieceKind.Other, 5);
            var inset = new PieceItem(4, new PieceBox(8, 10, 32, 30), PieceKind.Granite, 3);
            var vase = new PieceItem(5, new PieceBox(1, 8, 5, 18), PieceKind.Granite, 4);
            var scene = new PieceItem(6, new PieceBox(-20, -10, 60, 50), PieceKind.Other, 0);
            var notP = new PieceItem(7, new PieceBox(50, 0, 55, 3), PieceKind.NotPiece, 0);
            var name = new PieceItem(8, new PieceBox(30, 6, 39, 10), PieceKind.Other, 6);   // straddles base/die: mostly on base
            var items = new List<PieceItem> { baseP, die, text, inset, vase, scene, notP, name };

            Check(Near(Fraction(text.Box, die.Box), 1), "lettering is fully on the die");
            Check(Near(Fraction(new PieceBox(0, 0, 10, 10), new PieceBox(5, 0, 20, 10)), 0.5), "half overlap is 0.5");
            Check(Near(Fraction(new PieceBox(2, 5, 12, 5), new PieceBox(0, 0, 6, 10)), 0.4), "a flat line counts by length");

            var pieces = Classify(items);
            Check(pieces.SetEquals(new[] { 1, 2, 5 }), "pieces are base, die, vase (got " + string.Join(",", pieces) + ")");

            var owner = Owners(items, pieces);
            Check(owner.TryGetValue(2, out var o2) && o2 == 1, "die rides on the base");
            Check(owner.TryGetValue(5, out var o5) && o5 == 1, "vase rides on the base");
            Check(owner.TryGetValue(3, out var o3) && o3 == 2, "lettering rides on the die");
            Check(owner.TryGetValue(4, out var o4) && o4 == 2, "polish inset rides on the die");
            Check(!owner.ContainsKey(6), "the background picture rides on nothing");
            Check(!owner.ContainsKey(1), "the base rides on nothing");
            Check(owner.TryGetValue(8, out var o8) && o8 == 1, "a name over the base edge rides on the base");

            var withBase = Riders(new[] { 1 }, owner);
            Check(withBase.SetEquals(new[] { 2, 3, 4, 5, 8 }), "moving the base takes die, lettering, inset, vase, name (got " + string.Join(",", withBase) + ")");
            var withDie = Riders(new[] { 2 }, owner);
            Check(withDie.SetEquals(new[] { 3, 4 }), "moving the die takes lettering and inset only");
            var dieAndText = Riders(new[] { 2, 3 }, owner);
            Check(dieAndText.SetEquals(new[] { 4 }), "a selected rider is not moved twice");
            var loop = Riders(new[] { 10 }, new Dictionary<int, int> { { 10, 11 }, { 11, 10 } });
            Check(loop.SetEquals(new[] { 11 }), "a loop of riders stops");

            var joints = Joints(new List<PieceItem> { baseP, die, vase });
            Check(joints.Count == 2, "two joint lines (die/base, vase/base), got " + joints.Count);
            Check(joints.Any(j => Near(j.X1, 6) && Near(j.X2, 34) && Near(j.Y1, 8) && Near(j.Y2, 8)), "die joint covers only the die's width");
            Check(joints.Any(j => Near(j.X1, 1) && Near(j.X2, 5) && Near(j.Y1, 8)), "vase joint covers only the vase's width");
            var side = Joints(new List<PieceItem> { new PieceItem(1, new PieceBox(0, 0, 10, 20), PieceKind.Marked), new PieceItem(2, new PieceBox(10, 5, 20, 30), PieceKind.Marked) });
            Check(side.Count == 1 && Near(side[0].X1, 10) && Near(side[0].Y1, 5) && Near(side[0].Y2, 20), "side by side: upright joint on the shared part");
            var apart = Joints(new List<PieceItem> { baseP, new PieceItem(9, die.Box.Moved(0, 0.5), PieceKind.Builder) });
            Check(apart.Count == 0, "no joint when not touching");
            Check(SameJoints(joints, new List<PieceJoint>(joints.AsEnumerable().Reverse())), "same joints in another order");
            // the one piece-mark rule (PieceKinds): "1" and a JSON piece tag mark a piece, "0" marks "not a piece"
            Check(PieceKinds.IsMarked("1") && PieceKinds.IsMarked(" {\"role\":\"Tablet\"}"), "\"1\" and a JSON piece tag mark a piece");
            Check(!PieceKinds.IsMarked("0") && !PieceKinds.IsMarked((string)null) && !PieceKinds.IsMarked(""), "\"0\", none and empty are not marked");
            Check(PieceKinds.IsNotPiece("0") && !PieceKinds.IsNotPiece("1") && !PieceKinds.IsNotPiece((string)null), "only \"0\" marks not a piece");

            // die dropped 0.6 in above the base and a little off centre: snaps down and centres
            var lifted = new PieceItem(2, new PieceBox(7, 8.6, 35, 32.6), PieceKind.Builder);
            var s1 = Snap(new[] { lifted }, new[] { baseP }, 1.0, true);
            Check(s1.HasValue && Near(s1.Value.DY, -0.6) && Near(s1.Value.DX, -1), "snaps down 0.6 and centres by -1");
            var s2 = Snap(new[] { lifted }, new[] { baseP }, 1.0, false);
            Check(s2.HasValue && Near(s2.Value.DX, 0), "no centering when off");
            var s3 = Snap(new[] { new PieceItem(2, die.Box.Moved(0, 1.5), PieceKind.Builder) }, new[] { baseP }, 1.0, true);
            Check(!s3.HasValue, "too far: no snap");
            var sunk = Snap(new[] { new PieceItem(2, die.Box.Moved(0, -0.3), PieceKind.Builder) }, new[] { baseP }, 1.0, false);
            Check(sunk.HasValue && Near(sunk.Value.DY, 0.3), "sunk a little into the base: lifted onto it");
            var vaseNear = Snap(new[] { new PieceItem(5, new PieceBox(1, 8.4, 5, 18.4), PieceKind.Granite) }, new[] { baseP }, 1.0, true);
            Check(vaseNear.HasValue && Near(vaseNear.Value.DX, 0) && Near(vaseNear.Value.DY, -0.4), "a vase at the end of the base is not pulled to the middle");
            var slid = Snap(new[] { new PieceItem(2, die.Box.Moved(2, 0.2), PieceKind.Builder) }, new[] { baseP }, 1.0, true, (m, t) => m == 2 && t == 1);
            Check(!slid.HasValue, "lifted a little off the piece it rested on: left where it is");
            var aside = Snap(new[] { new PieceItem(2, new PieceBox(50, 8.5, 70, 20), PieceKind.Builder) }, new[] { baseP }, 1.0, true);
            Check(!aside.HasValue, "no sideways overlap: no snap");
            var below = Snap(new[] { new PieceItem(2, new PieceBox(6, -5, 34, 7.5), PieceKind.Builder) }, new[] { baseP }, 1.0, true);
            Check(!below.HasValue, "a piece mostly below the top is not snapped");
            var two = Snap(new[] { lifted }, new[] { baseP, new PieceItem(9, new PieceBox(0, 0, 40, 8.5), PieceKind.Marked) }, 1.0, false);
            Check(two.HasValue && two.Value.Target == 9, "the nearest top wins");

            // piece types: a base let go on a tablet does not snap onto it; a cap does; a tablet skips a nearer cap
            var tab = new PieceItem(20, new PieceBox(6, 8, 34, 32), PieceKind.Marked, 0, 5);
            var baseOver = new PieceItem(21, new PieceBox(0, 32.4, 40, 40), PieceKind.Marked, 0, 1);
            Check(!Snap(new[] { baseOver }, new[] { tab }, 1.0, false).HasValue, "a base never snaps onto a tablet");
            var capOver = new PieceItem(22, new PieceBox(5, 32.4, 35, 36), PieceKind.Marked, 0, 6);
            var capSnap = Snap(new[] { capOver }, new[] { tab }, 1.0, false);
            Check(capSnap.HasValue && Near(capSnap.Value.DY, -0.4), "a cap snaps onto a tablet");
            var capLow = new PieceItem(23, new PieceBox(0, 0, 40, 8.3), PieceKind.Marked, 0, 6);
            var dieTwo = Snap(new[] { new PieceItem(24, new PieceBox(6, 8.5, 34, 30), PieceKind.Marked, 0, 5) },
                              new[] { capLow, new PieceItem(25, new PieceBox(0, 0, 40, 8), PieceKind.Marked, 0, 1) }, 1.0, false);
            Check(dieTwo.HasValue && dieTwo.Value.Target == 25, "a tablet goes onto the base, not a nearer cap");
            var noRole = Snap(new[] { new PieceItem(26, baseOver.Box, PieceKind.Marked) }, new[] { tab }, 1.0, false);
            Check(noRole.HasValue, "a piece without a type snaps as before");

            return fails;
        }
    }
}
