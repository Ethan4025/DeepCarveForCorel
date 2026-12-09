// Copied from Documents\Monu-Cad Converted\Monu-Cad Converter App\src\MonuCad.Core (owner's own code). Keep the two copies the same.
// The "join the pieces" logic on its own, so it can join anything with two ends: Monu-Cad lines and arcs,
// or subpaths of CorelDRAW curves (the Fix DXF button).
using System;
using System.Collections.Generic;

namespace MonuCad
{
    public static class EndpointChainer
    {
        public sealed class Chain
        {
            /// <summary>Piece indexes in drawing order.</summary>
            public List<int> Items = new List<int>();
            /// <summary>Per item: true = walk that piece from its end to its start.</summary>
            public List<bool> Reversed = new List<bool>();
            /// <summary>The chain ends where it starts (within tolerance).</summary>
            public bool Closed;
        }

        /// <summary>
        /// Greedy chaining: start from the first unused piece, keep attaching the nearest unused piece whose start or end
        /// lies within tol of the chain's end, then do the same from the chain's other end. A chain with more than two
        /// vertices whose ends meet is closed. segments(i) = number of segments in piece i (vertices - 1).
        /// </summary>
        public static List<Chain> Run(int n, Func<int, Pt> start, Func<int, Pt> end, Func<int, int> segments, double tol)
        {
            var res = new List<Chain>();
            var grid = new Dictionary<long, List<int>>(); // value: piece * 2 + (0 = start, 1 = end)
            long Key(long gx, long gy) => (gx << 32) ^ (gy & 0xFFFFFFFFL);
            long G(double v) => (long)Math.Round(v / tol);
            Pt EndOf(int i, int which) => which == 1 ? end(i) : start(i);
            for (int i = 0; i < n; i++)
                for (int w = 0; w < 2; w++)
                {
                    var q = EndOf(i, w);
                    long k = Key(G(q.X), G(q.Y));
                    if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                    l.Add(i * 2 + w);
                }
            var used = new bool[n];
            double Dist(Pt a, Pt b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
            int Near(Pt q)
            {
                long gx = G(q.X), gy = G(q.Y); int best = -1; double bd = tol;
                for (long dx = -1; dx <= 1; dx++)
                    for (long dy = -1; dy <= 1; dy++)
                    {
                        if (!grid.TryGetValue(Key(gx + dx, gy + dy), out var l)) continue;
                        foreach (int e in l)
                        {
                            if (used[e >> 1]) continue;
                            double d = Dist(EndOf(e >> 1, e & 1), q);
                            if (d <= bd) { bd = d; best = e; }
                        }
                    }
                return best;
            }
            for (int s = 0; s < n; s++)
            {
                if (used[s]) continue;
                used[s] = true;
                var c = new Chain();
                c.Items.Add(s); c.Reversed.Add(false);
                Pt S = start(s), E = end(s);
                int verts = 1 + segments(s);
                bool IsClosed() => verts > 2 && Dist(E, S) <= tol;
                for (int dir = 0; dir < 2; dir++)
                {
                    // grow from the end, then turn the chain around and grow from the other end
                    while (!IsClosed())
                    {
                        int m = Near(E);
                        if (m < 0) break;
                        int i = m >> 1;
                        bool rev = (m & 1) == 1; // we touched its end, so walk it backwards
                        used[i] = true;
                        c.Items.Add(i); c.Reversed.Add(rev);
                        E = rev ? start(i) : end(i);
                        verts += segments(i);
                    }
                    if (IsClosed()) break;
                    c.Items.Reverse(); c.Reversed.Reverse();
                    for (int k = 0; k < c.Reversed.Count; k++) c.Reversed[k] = !c.Reversed[k];
                    var t = S; S = E; E = t;
                }
                c.Closed = IsClosed();
                res.Add(c);
            }
            return res;
        }
    }
}
