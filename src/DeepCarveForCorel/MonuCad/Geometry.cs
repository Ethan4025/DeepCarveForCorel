// Copied from Documents\Monu-Cad Converted\Monu-Cad Converter App\src\MonuCad.Core (owner's own code). Keep the two copies the same,
// except for one addition made only here (2026-12-08, the converter was not to be changed): Prim.Item, the drawing item a
// primitive came from (an emblem placement or a lettering block; -1 for the stone's own lines), and Join joining per layer
// AND item, so each emblem and each lettering block comes out as its own outlines. Joined counts are the same as before.
// Turns a parsed Monu-Cad file into flat drawing primitives (lines, arcs, circles, hidden text) in inches,
// rebuilds lettering from the Monu-Cad font files, and joins the loose pieces into outlines.
using System;
using System.Collections.Generic;
using System.Linq;

namespace MonuCad
{
    public static class McdLayers
    {
        public const string Geometry = "GEOMETRY";      // the stone / drawing itself
        public const string Emblems = "EMBLEMS";        // placed emblems (components)
        public const string Lettering = "LETTERING";    // lettering outlines
        public const string Text = "LETTERING_TEXT";    // the inscription as plain text (hidden)
        public const string Letters = "LETTERS";        // font charts
        public const string Names = "NAMES";            // font chart labels (hidden)
    }

    public abstract class Prim { public string Layer; public bool Hidden; public int Item = -1; }
    public sealed class PolyPrim : Prim { public List<Pt> Pts; }
    /// <summary>Counter-clockwise arc from A0 to A1 (radians).</summary>
    public sealed class ArcPrim : Prim { public double Cx, Cy, R, A0, A1; }
    public sealed class CirclePrim : Prim { public double Cx, Cy, R; }
    public sealed class TextPrim : Prim { public double X, Y, H; public string Text; }

    public struct Vtx
    {
        /// <summary>Bulge of the segment from this vertex to the next: tan(sweep/4), positive = counter-clockwise (the DXF convention).</summary>
        public double X, Y, Bulge;
        public Vtx(double x, double y, double b) { X = x; Y = y; Bulge = b; }
    }

    /// <summary>A joined outline. When Closed, the last vertex connects back to the first (not repeated).</summary>
    public sealed class PathPrim : Prim { public List<Vtx> V; public bool Closed; }

    public struct Affine
    {
        public double A, B, C, D, E, F;
        public static readonly Affine Identity = new Affine { A = 1, D = 1 };
        public static Affine Tr(double x, double y) => new Affine { A = 1, D = 1, E = x, F = y };
        public static Affine Sc(double sx, double sy) => new Affine { A = sx, D = sy };
        public static Affine Ro(double t) => new Affine { A = Math.Cos(t), B = Math.Sin(t), C = -Math.Sin(t), D = Math.Cos(t) };
        public static Affine operator *(Affine p, Affine q) => new Affine
        {
            A = p.A * q.A + p.C * q.B, B = p.B * q.A + p.D * q.B,
            C = p.A * q.C + p.C * q.D, D = p.B * q.C + p.D * q.D,
            E = p.A * q.E + p.C * q.F + p.E, F = p.B * q.E + p.D * q.F + p.F
        };
        public Pt Apply(Pt p) => new Pt(A * p.X + C * p.Y + E, B * p.X + D * p.Y + F);
    }

    public sealed class ConvertOptions
    {
        /// <summary>Folder holding the Monu-Cad lettering fonts (*.fnt and Mcfonts.lst). Needed for lettering.</summary>
        public string FontsDir;
        public double LetterGap = 0.15;   // space between letters, as a fraction of the letter height
        public double WordGap = 0.5;      // width of a space, as a fraction of the letter height
        public bool Join = true;          // join loose pieces into outlines
        public double JoinTol = 0.002;    // inches: ends this close are the same point
        public double SnapTol = 0.025;    // inches: second pass that bridges Monu-Cad's small drafting gaps (0 = off)
    }

    public static class Geom
    {
        static double[] Circ3(Pt a, Pt b, Pt c)
        {
            double d = 2 * (a.X * (b.Y - c.Y) + b.X * (c.Y - a.Y) + c.X * (a.Y - b.Y));
            if (Math.Abs(d) < 1e-12) return null;
            double sa = a.X * a.X + a.Y * a.Y, sb = b.X * b.X + b.Y * b.Y, sc = c.X * c.X + c.Y * c.Y;
            double ux = (sa * (b.Y - c.Y) + sb * (c.Y - a.Y) + sc * (a.Y - b.Y)) / d;
            double uy = (sa * (c.X - b.X) + sb * (a.X - c.X) + sc * (b.X - a.X)) / d;
            return new[] { ux, uy, Math.Sqrt((a.X - ux) * (a.X - ux) + (a.Y - uy) * (a.Y - uy)) };
        }

        static double Norm(double v) { double t = 2 * Math.PI; return ((v % t) + t) % t; }

        /// <summary>Adds one Monu-Cad shape, transformed by T, to the output.</summary>
        public static void Emit(McdRecord it, Affine T, string layer, List<Prim> outp)
        {
            if (!(it is McdShape s)) return;
            var P = s.Pts.Select(T.Apply).ToList();
            if (s.Cls == "CLine") { outp.Add(new PolyPrim { Layer = layer, Pts = P }); return; }
            if (s.Cls == "CArc")
            {
                if (P.Count != 3) { outp.Add(new PolyPrim { Layer = layer, Pts = P }); return; }
                var c = Circ3(P[0], P[1], P[2]);
                if (c == null || c[2] > 1e4) { outp.Add(new PolyPrim { Layer = layer, Pts = new List<Pt> { P[0], P[2] } }); return; }
                Func<Pt, double> ang = p => Math.Atan2(p.Y - c[1], p.X - c[0]);
                double a0 = ang(P[0]), am = ang(P[1]), a1 = ang(P[2]);
                bool ccw = Norm(am - a0) < Norm(a1 - a0); // the middle point lies on the counter-clockwise sweep
                outp.Add(new ArcPrim { Layer = layer, Cx = c[0], Cy = c[1], R = c[2], A0 = ccw ? a0 : a1, A1 = ccw ? a1 : a0 });
                return;
            }
            if (s.Cls == "CCircle" && P.Count >= 2)
                outp.Add(new CirclePrim { Layer = layer, Cx = P[0].X, Cy = P[0].Y, R = Dist(P[0], P[1]) });
        }

        static double Dist(Pt a, Pt b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        // ---------- lettering ----------
        static readonly Dictionary<char, string> Pun = new Dictionary<char, string>
        {
            [','] = "COMMA", ['.'] = "PERID", [':'] = "COLN", [';'] = "SEMI", ['"'] = "QUOTE", ['\''] = "APOST",
            ['-'] = "-", ['&'] = "AND", ['/'] = "SLASH", ['#'] = "POUND", ['!'] = "EXCL", ['?'] = "QUES", ['('] = "LPAREN", [')'] = "RPAREN"
        };

        static McdComponentDef Glyph(MonuCadFont font, char ch)
        {
            string key = Pun.TryGetValue(ch, out var k) ? k : char.ToUpperInvariant(ch).ToString();
            return font.Glyphs.TryGetValue(font.Prefix + key, out var d) ? d
                 : font.Glyphs.TryGetValue("F" + font.Prefix + key, out d) ? d : null;
        }

        static double[] Extent(McdComponentDef d)
        {
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            foreach (var it in d.Items.OfType<McdShape>())
            {
                if (it.Cls == "CCircle" && it.Pts.Count >= 2)
                {
                    double r = Dist(it.Pts[0], it.Pts[1]);
                    lo = Math.Min(lo, it.Pts[0].X - r); hi = Math.Max(hi, it.Pts[0].X + r);
                }
                else foreach (var p in it.Pts) { lo = Math.Min(lo, p.X); hi = Math.Max(hi, p.X); }
            }
            return double.IsInfinity(lo) ? new[] { -0.25, 0.25 } : new[] { lo, hi };
        }

        sealed class Adv { public bool Sp; public double W, Lo, Hi; public McdComponentDef D; }

        static void Lettering(McdKernGroup g, List<Prim> outp, ISet<string> warn, ConvertOptions o, FontLibrary fonts)
        {
            var lines = g.Lines;
            double total = 0;
            for (int i = 0; i < lines.Count; i++) total += lines[i].Height + (i < lines.Count - 1 ? lines[i].Gap : 0);
            double vm = g.FrameOn ? g.P[3] : 0;
            double y = g.Y + vm + total; // the bottom of the block sits at the group's y; lines stack downward from the top
            double top = y, widest = 0;
            foreach (var L in lines)
            {
                y -= L.Height;
                double h = L.Height;
                var font = fonts?.Get(L.Font);
                outp.Add(new TextPrim { Layer = McdLayers.Text, X = g.X, Y = y, H = h, Text = L.Text, Hidden = true });
                if (font == null) { warn.Add("missing font " + L.Font); y -= L.Gap; continue; }
                var adv = new List<Adv>();
                double w = 0;
                foreach (char ch in L.Text)
                {
                    if (ch == ' ') { adv.Add(new Adv { Sp = true, W = o.WordGap * h }); w += o.WordGap * h; continue; }
                    var d = Glyph(font, ch);
                    if (d == null) { warn.Add("no letter \"" + ch + "\" in " + L.Font); adv.Add(new Adv { Sp = true, W = 0.5 * h }); w += 0.5 * h; continue; }
                    var e = Extent(d);
                    adv.Add(new Adv { D = d, Lo = e[0], Hi = e[1], W = (e[1] - e[0]) * h });
                    w += (e[1] - e[0]) * h;
                }
                for (int i = 1; i < adv.Count; i++) if (!adv[i].Sp && !adv[i - 1].Sp) w += o.LetterGap * h;
                widest = Math.Max(widest, w);

                var pos = new List<KeyValuePair<Adv, double>>(); // each letter and the x of its left edge
                Action<IEnumerable<Adv>, double, double> layout = (list, x0, gap) =>
                {
                    double x = x0; bool prevSp = true;
                    foreach (var a in list)
                    {
                        if (a.Sp) { x += a.W; prevSp = true; continue; }
                        if (!prevSp) x += gap;
                        prevSp = false;
                        pos.Add(new KeyValuePair<Adv, double>(a, x));
                        x += a.W;
                    }
                };
                Func<IEnumerable<Adv>, double, double> width = (list, gap) =>
                {
                    double ww = 0; bool prevSp = true;
                    foreach (var a in list)
                    {
                        if (a.Sp) { ww += a.W; prevSp = true; continue; }
                        if (!prevSp) ww += gap;
                        prevSp = false; ww += a.W;
                    }
                    return ww;
                };
                int dash = L.Text.LastIndexOf('-');
                if (L.Just == 'S' && dash >= 0 && L.Text.Substring(dash + 1).Trim().Length > 0)
                {
                    // split line, e.g. "1947-1997": dash centred, the two halves pushed apart to V[7]
                    var left = adv.Take(dash).ToList(); var mid = adv.Skip(dash).Take(1).ToList(); var right = adv.Skip(dash + 1).ToList();
                    double sep = L.V[7], gap = o.LetterGap * h;
                    layout(left, g.X - sep / 2 - width(left, gap), gap);
                    layout(mid, g.X - width(mid, gap) / 2, gap);
                    layout(right, g.X + sep / 2, gap);
                }
                else if (L.Just == 'A')
                {
                    double gap = o.LetterGap * h + (L.Pre[12] > 0 && L.Pre[12] < 5 ? L.Pre[12] : 0);
                    layout(adv, g.X - width(adv, gap) / 2, gap);
                }
                else
                {
                    layout(adv, L.Just == 'L' ? g.X : L.Just == 'R' ? g.X - w : g.X - w / 2, o.LetterGap * h);
                }
                double R = L.Just == 'A' ? L.Pre[13] : 0;
                foreach (var kv in pos)
                {
                    var a = kv.Key; double x = kv.Value;
                    Affine T = Affine.Tr(x - a.Lo * h, y) * Affine.Sc(h, h);
                    if (R > 0 && R < 1e4)
                    {
                        // bend onto an arc of radius R whose top passes through the baseline at the group centre
                        double cxl = x + a.W / 2, th = (cxl - g.X) / R;
                        T = Affine.Tr(g.X, y - R) * (Affine.Ro(-th) * (Affine.Tr(0, R) * (Affine.Sc(h, h) * Affine.Tr(-(a.Lo + a.Hi) / 2, 0))));
                    }
                    foreach (var it in a.D.Items) Emit(it, T, McdLayers.Lettering, outp);
                }
                y -= L.Gap;
            }
            if (g.FrameOn)
            {
                double fw = g.P[2] > 0 ? g.P[2] : widest + 2 * g.P[0];
                double x0 = g.X - fw / 2, x1 = g.X + fw / 2, y0 = top - total - vm, y1 = top + vm;
                outp.Add(new PolyPrim { Layer = McdLayers.Lettering, Pts = new List<Pt> { new Pt(x0, y0), new Pt(x1, y0), new Pt(x1, y1), new Pt(x0, y1), new Pt(x0, y0) } });
            }
        }

        /// <summary>All primitives of a drawing or component file, in inches.</summary>
        public static List<Prim> Flatten(McdFile f, ISet<string> warn, ConvertOptions o, FontLibrary fonts)
        {
            var outp = new List<Prim>();
            var defs = new Dictionary<string, McdComponentDef>();
            foreach (var d in f.Defs.OfType<McdComponentDef>()) defs[d.Name] = d;
            if (f.Kind != 7)
            {
                foreach (var d in f.Defs.OfType<McdComponentDef>()) foreach (var it in d.Items) Emit(it, Affine.Identity, McdLayers.Geometry, outp);
                return outp;
            }
            for (int i = 0; i < f.Items.Count; i++)
            {
                var it = f.Items[i];
                int start = outp.Count;
                if (it is McdShape) Emit(it, Affine.Identity, McdLayers.Geometry, outp); // the stone's own lines keep Item -1
                else if (it is McdComponentPlace cp)
                {
                    if (!defs.TryGetValue(cp.Name, out var d)) { warn.Add("missing emblem " + cp.Name); continue; }
                    var T = Affine.Tr(cp.X, cp.Y) * (Affine.Ro(cp.Rot * Math.PI / 180) * Affine.Sc(cp.Sx, cp.Sy));
                    foreach (var s in d.Items) Emit(s, T, McdLayers.Emblems, outp);
                    for (int k = start; k < outp.Count; k++) outp[k].Item = i;
                }
                else if (it is McdKernGroup g)
                {
                    Lettering(g, outp, warn, o, fonts);
                    for (int k = start; k < outp.Count; k++) outp[k].Item = i;
                }
            }
            return outp;
        }

        /// <summary>A font laid out as a chart: every character 1" high in rows of 10, with its name as hidden text.</summary>
        public static List<Prim> FontChart(McdFile f)
        {
            var P = new List<Prim>();
            const int cols = 10; const double cell = 1.6;
            int i = 0;
            foreach (var d in f.Defs.OfType<McdComponentDef>())
            {
                double cx = (i % cols) * cell, cy = -Math.Floor(i / (double)cols) * 2.0;
                foreach (var it in d.Items) Emit(it, Affine.Tr(cx, cy), McdLayers.Letters, P);
                P.Add(new TextPrim { Layer = McdLayers.Names, X = cx, Y = cy - 0.45, H = 0.14, Text = d.Name, Hidden = true });
                i++;
            }
            return P;
        }

        /// <summary>xmin, ymin, xmax, ymax of what is drawn (arcs: only the drawn part).</summary>
        public static double[] Bounds(IEnumerable<Prim> P)
        {
            var b = new[] { double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity };
            Action<double, double> add = (x, y) => { b[0] = Math.Min(b[0], x); b[1] = Math.Min(b[1], y); b[2] = Math.Max(b[2], x); b[3] = Math.Max(b[3], y); };
            foreach (var p in P)
            {
                if (p is PolyPrim pl) foreach (var q in pl.Pts) add(q.X, q.Y);
                else if (p is CirclePrim c) { add(c.Cx - c.R, c.Cy - c.R); add(c.Cx + c.R, c.Cy + c.R); }
                else if (p is ArcPrim a)
                {
                    double sw = a.A1 - a.A0; while (sw < 0) sw += 2 * Math.PI;
                    Action<double> at = t => add(a.Cx + a.R * Math.Cos(t), a.Cy + a.R * Math.Sin(t));
                    at(a.A0); at(a.A1);
                    for (int k = -4; k <= 8; k++)
                    {
                        double t = k * Math.PI / 2, d = t - a.A0;
                        while (d < 0) d += 2 * Math.PI; while (d >= 2 * Math.PI) d -= 2 * Math.PI;
                        if (d <= sw) at(t);
                    }
                }
                else if (p is PathPrim pp) foreach (var q in ArcSegments.Sample(pp)) add(q.X, q.Y);
            }
            if (double.IsInfinity(b[0])) return new double[] { 0, 0, 1, 1 };
            return b;
        }

        // ---------- joining loose pieces into outlines ----------
        static List<Vtx> Rev(List<Vtx> v)
        {
            int n = v.Count; var r = new List<Vtx>(n);
            for (int i = 0; i < n; i++) r.Add(new Vtx(v[n - 1 - i].X, v[n - 1 - i].Y, i < n - 1 ? -v[n - 2 - i].Bulge : 0));
            return r;
        }

        static double D(Vtx a, Vtx b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        /// <summary>Chains vertex lists whose ends lie within tol of each other.</summary>
        static List<PathPrim> Chain(List<List<Vtx>> pieces, double tol, string layer, int item = -1)
        {
            var res = new List<PathPrim>();
            Pt P(Vtx q) => new Pt(q.X, q.Y);
            foreach (var c in EndpointChainer.Run(pieces.Count, i => P(pieces[i][0]), i => P(pieces[i][pieces[i].Count - 1]), i => pieces[i].Count - 1, tol))
            {
                var v = new List<Vtx>();
                for (int k = 0; k < c.Items.Count; k++)
                {
                    var nv = c.Reversed[k] ? Rev(pieces[c.Items[k]]) : pieces[c.Items[k]];
                    if (v.Count == 0) { v.AddRange(nv); continue; }
                    // the joint keeps the earlier piece's end point and takes the next piece's bulge
                    var last = v[v.Count - 1]; last.Bulge = nv[0].Bulge; v[v.Count - 1] = last;
                    for (int j = 1; j < nv.Count; j++) v.Add(nv[j]);
                }
                if (c.Closed) v.RemoveAt(v.Count - 1); // the last vertex repeats the first
                res.Add(new PathPrim { Layer = layer, V = v, Closed = c.Closed, Item = item });
            }
            return res;
        }

        /// <summary>
        /// Monu-Cad stores every outline as many separate lines and arcs. Joins pieces whose ends meet (per layer)
        /// into PathPrims; circles become closed paths too. Text is passed through.
        /// </summary>
        public static List<Prim> Join(List<Prim> P, ConvertOptions o)
        {
            var outp = new List<Prim>();
            // keyed by layer and drawing item (Prim.Item), so an emblem or a lettering block never joins into another
            var byLayer = new Dictionary<string, List<List<Vtx>>>();
            var order = new List<string>();
            var keyLayer = new Dictionary<string, string>();
            var keyItem = new Dictionary<string, int>();
            foreach (var p in P)
            {
                List<Vtx> v;
                if (p is PolyPrim pl) v = pl.Pts.Select(q => new Vtx(q.X, q.Y, 0)).ToList();
                else if (p is ArcPrim a)
                {
                    double sw = a.A1 - a.A0; while (sw <= 0) sw += 2 * Math.PI;
                    v = new List<Vtx> {
                        new Vtx(a.Cx + a.R * Math.Cos(a.A0), a.Cy + a.R * Math.Sin(a.A0), Math.Tan(sw / 4)),
                        new Vtx(a.Cx + a.R * Math.Cos(a.A1), a.Cy + a.R * Math.Sin(a.A1), 0) };
                }
                else if (p is CirclePrim c)
                {
                    // four quarter arcs, counter-clockwise
                    double bq = Math.Tan(Math.PI / 8);
                    outp.Add(new PathPrim { Layer = c.Layer, Item = c.Item, Closed = true, V = new List<Vtx> {
                        new Vtx(c.Cx + c.R, c.Cy, bq), new Vtx(c.Cx, c.Cy + c.R, bq), new Vtx(c.Cx - c.R, c.Cy, bq), new Vtx(c.Cx, c.Cy - c.R, bq) } });
                    continue;
                }
                else { outp.Add(p); continue; }
                // drop zero-length steps
                var clean = new List<Vtx>();
                foreach (var q in v) if (clean.Count == 0 || D(q, clean[clean.Count - 1]) > 1e-7) clean.Add(q); else { var l = clean[clean.Count - 1]; l.Bulge = q.Bulge; clean[clean.Count - 1] = l; }
                if (clean.Count < 2) continue;
                var key = p.Layer + "\u0001" + p.Item;
                if (!byLayer.TryGetValue(key, out var list)) { byLayer[key] = list = new List<List<Vtx>>(); order.Add(key); keyLayer[key] = p.Layer; keyItem[key] = p.Item; }
                list.Add(clean);
            }
            foreach (var key in order)
            {
                string layer = keyLayer[key]; int item = keyItem[key];
                var first = Chain(byLayer[key], o.JoinTol, layer, item);
                var done = first.Where(c => c.Closed).ToList();
                var open = first.Where(c => !c.Closed).Select(c => c.V).ToList();
                // second pass: bridge the small gaps Monu-Cad leaves between pieces of one outline
                var second = o.SnapTol > o.JoinTol ? Chain(open, o.SnapTol, layer, item) : open.Select(v => new PathPrim { Layer = layer, V = v, Item = item }).ToList();
                foreach (var c in second)
                {
                    // long enough to be an outline and its two ends nearly meet: close it
                    if (!c.Closed && c.V.Count > 3 && D(c.V[0], c.V[c.V.Count - 1]) <= o.SnapTol) c.Closed = true;
                    done.Add(c);
                }
                outp.AddRange(done);
            }
            return outp;
        }
    }

    /// <summary>Helpers for path segments with bulges.</summary>
    public static class ArcSegments
    {
        public struct Bez { public Pt P1, P2, P3; }

        /// <summary>The segment from a to b (a's bulge) as 0 (straight) or more cubic Bezier pieces of at most 90 degrees.</summary>
        public static List<Bez> ToBeziers(Vtx a, Vtx b)
        {
            var res = new List<Bez>();
            if (Math.Abs(a.Bulge) < 1e-9) return res;
            double th = 4 * Math.Atan(a.Bulge); // signed sweep, positive = counter-clockwise
            double dx = b.X - a.X, dy = b.Y - a.Y, cl = Math.Sqrt(dx * dx + dy * dy);
            if (cl < 1e-12) return res;
            double r = cl / (2 * Math.Abs(Math.Sin(th / 2)));
            double off = cl / (2 * Math.Tan(th / 2));
            double cx = (a.X + b.X) / 2 - dy / cl * off, cy = (a.Y + b.Y) / 2 + dx / cl * off;
            double t0 = Math.Atan2(a.Y - cy, a.X - cx);
            int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(th) / (Math.PI / 2) - 1e-9));
            double st = th / n, k = 4.0 / 3.0 * Math.Tan(st / 4);
            for (int i = 0; i < n; i++)
            {
                double u0 = t0 + st * i, u1 = u0 + st;
                var p0 = new Pt(cx + r * Math.Cos(u0), cy + r * Math.Sin(u0));
                var p3 = i == n - 1 ? new Pt(b.X, b.Y) : new Pt(cx + r * Math.Cos(u1), cy + r * Math.Sin(u1));
                res.Add(new Bez
                {
                    P1 = new Pt(p0.X - k * r * Math.Sin(u0), p0.Y + k * r * Math.Cos(u0)),
                    P2 = new Pt(p3.X + k * r * Math.Sin(u1), p3.Y - k * r * Math.Cos(u1)),
                    P3 = p3
                });
            }
            return res;
        }

        /// <summary>Points along a path, dense enough for bounds and previews.</summary>
        public static IEnumerable<Pt> Sample(PathPrim p, int perArc = 16)
        {
            var v = p.V;
            int segs = p.Closed ? v.Count : v.Count - 1;
            if (v.Count > 0) yield return new Pt(v[0].X, v[0].Y);
            for (int i = 0; i < segs; i++)
            {
                var a = v[i]; var b = v[(i + 1) % v.Count];
                if (Math.Abs(a.Bulge) > 1e-9)
                {
                    double th = 4 * Math.Atan(a.Bulge), dx = b.X - a.X, dy = b.Y - a.Y, cl = Math.Sqrt(dx * dx + dy * dy);
                    if (cl > 1e-12)
                    {
                        double r = cl / (2 * Math.Abs(Math.Sin(th / 2))), off = cl / (2 * Math.Tan(th / 2));
                        double cx = (a.X + b.X) / 2 - dy / cl * off, cy = (a.Y + b.Y) / 2 + dx / cl * off, t0 = Math.Atan2(a.Y - cy, a.X - cx);
                        for (int k = 1; k < perArc; k++) yield return new Pt(cx + r * Math.Cos(t0 + th * k / perArc), cy + r * Math.Sin(t0 + th * k / perArc));
                    }
                }
                yield return new Pt(b.X, b.Y);
            }
        }
    }
}
