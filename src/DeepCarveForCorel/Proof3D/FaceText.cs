using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using El = DeepCarve.Corel.Proof3D.FaceVectorPure.El;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// Lettering for the 3D views without CorelDRAW's curves (owner test 2026-12-09 21:38-21:42: a plain Artistic text placed
    /// with the lettering tool gave no DisplayCurve, so its face was shown flat and said to have "a picture, a PowerClip or
    /// an effect"). Live text has no drawn curve in CorelDRAW (Tools\Lettering\TextGeometry.cs says so too), and the only
    /// calls that make one (ConvertToCurves, ConvertOutlineToObject) change the drawing, so the letters are built here from
    /// the text's own words, fonts, sizes, spacing and matrix (read by FaceVector), with the glyphs of the same font file
    /// (WPF GlyphTypeface, LetteringFonts.Face: only fonts in Windows' own font folders). Nothing here calls CorelDRAW.
    /// The built letters are only used when their box matches CorelDRAW's own box of the text (or of its linked copy on
    /// the page in front) within <see cref="Fit"/>'s tolerances; a pure translation (where CorelDRAW puts the text's origin)
    /// is fitted, and the line pitch of a text of several lines when that is all that differs. Kerning is not applied
    /// (each kerned pair can be off by up to about 0.1 em; the box check allows 3 % of the width).
    /// The pure part (Layout, Transform, Box, Fit, PitchScale, MainToFace, Shift, Inside) is checked by FaceVectorSelfTest,
    /// the glyph reading (<see cref="GlyphOf"/>) with Arial there too.
    /// </summary>
    internal static class FaceText
    {
        /// <summary>One glyph at an em of 1: its outline (y up, the pen at 0, 0 on the baseline) and its advance.</summary>
        internal sealed class Glyph
        {
            public readonly List<El> Path = new List<El>();
            public double Advance;
        }

        /// <summary>A run of one font and size: its text, its glyphs, its em in drawing units, and the extra advance after
        /// each character and after each space (drawing units).</summary>
        internal sealed class Run
        {
            public string Text;
            public Func<char, Glyph> GlyphOf;
            public double Size;
            public double CharExtra, WordExtra;
        }

        /// <summary>One line: its runs, its distance from the line above's baseline (drawing units), its alignment (0 left,
        /// 1 centre, 2 right, all round x = 0).</summary>
        internal sealed class Line
        {
            public readonly List<Run> Runs = new List<Run>();
            public double Pitch;
            public int Align;
        }

        /// <summary>
        /// The letters laid out (pure): the first line's baseline at y = 0, each next one <see cref="Line.Pitch"/> times
        /// <paramref name="pitchScale"/> lower; each line aligned round x = 0 by its advance width (the last character's
        /// extra spacing left out). missing: characters the font has no glyph for (control characters are skipped).
        /// </summary>
        public static List<El> Layout(IList<Line> lines, double pitchScale, out int missing)
        {
            missing = 0;
            var all = new List<El>();
            double baseY = 0;
            for (int li = 0; li < (lines?.Count ?? 0); li++)
            {
                var line = lines[li];
                if (li > 0) baseY -= line.Pitch * pitchScale;
                var pts = new List<El>();
                double x = 0, lastExtra = 0;
                bool any = false;
                foreach (var run in line.Runs)
                    foreach (var ch in run.Text ?? "")
                    {
                        if (char.IsControl(ch)) continue;
                        var g = run.GlyphOf?.Invoke(ch);
                        if (g == null) { missing++; continue; }
                        foreach (var e in g.Path) pts.Add(new El(x + e.X * run.Size, baseY + e.Y * run.Size, e.Kind, e.Closed));
                        lastExtra = run.CharExtra;
                        x += g.Advance * run.Size + run.CharExtra + (ch == ' ' ? run.WordExtra : 0);
                        any = true;
                    }
                double width = any ? x - lastExtra : 0;
                double shift = line.Align == 1 ? -width / 2 : line.Align == 2 ? -width : 0;
                foreach (var e in pts) all.Add(new El(e.X + shift, e.Y, e.Kind, e.Closed));
            }
            return all;
        }

        /// <summary>The points through CorelDRAW's matrix { d11, d12, d21, d22, tx, ty } (x' = d11 x + d12 y + tx,
        /// y' = d21 x + d22 y + ty; pure).</summary>
        public static List<El> Transform(IList<El> els, double[] m)
        {
            var o = new List<El>(els?.Count ?? 0);
            if (els == null) return o;
            foreach (var e in els) o.Add(new El(m[0] * e.X + m[1] * e.Y + m[4], m[2] * e.X + m[3] * e.Y + m[5], e.Kind, e.Closed));
            return o;
        }

        /// <summary>
        /// The matrices to try (pure): the text's own, and when it scales, the same without its scale (CorelDRAW may keep
        /// a stretched text's scale in its font size, or in its matrix: the box check decides).
        /// </summary>
        public static List<double[]> Variants(double[] m)
        {
            var list = new List<double[]>();
            if (m == null || m.Length < 6) { list.Add(new double[] { 1, 0, 0, 1, 0, 0 }); return list; }
            list.Add(m);
            double sx = Math.Sqrt(m[0] * m[0] + m[2] * m[2]), sy = Math.Sqrt(m[1] * m[1] + m[3] * m[3]);
            if (sx > 1e-9 && sy > 1e-9 && (Math.Abs(sx - 1) > 1e-3 || Math.Abs(sy - 1) > 1e-3))
                list.Add(new[] { m[0] / sx, m[1] / sy, m[2] / sx, m[3] / sy, m[4], m[5] });
            return list;
        }

        /// <summary>Whether a matrix turns or skews (the line pitch is only fitted without).</summary>
        public static bool Upright(double[] m) => m != null && m.Length >= 6 && Math.Abs(m[1]) < 1e-6 && Math.Abs(m[2]) < 1e-6 && m[0] > 0 && m[3] > 0;

        /// <summary>The tight box { left, bottom, right, top } of a path (curves sampled, not their control points; pure), or
        /// null.</summary>
        public static double[] Box(IList<El> els)
        {
            if (els == null || els.Count == 0) return null;
            double l = double.MaxValue, b = double.MaxValue, r = double.MinValue, t = double.MinValue;
            void Add(double x, double y)
            {
                if (double.IsNaN(x) || double.IsNaN(y)) return;
                l = Math.Min(l, x); b = Math.Min(b, y); r = Math.Max(r, x); t = Math.Max(t, y);
            }
            El? at = null;
            var ctl = new List<El>(2);
            foreach (var e in els)
            {
                switch (e.Kind)
                {
                    case FaceVectorPure.Control: if (ctl.Count < 2) ctl.Add(e); break;
                    case FaceVectorPure.Curve:
                        if (at != null && ctl.Count == 2)
                        {
                            var p0 = at.Value;
                            for (int i = 1; i < 24; i++)
                            {
                                double u = i / 24.0, v = 1 - u;
                                Add(v * v * v * p0.X + 3 * v * v * u * ctl[0].X + 3 * v * u * u * ctl[1].X + u * u * u * e.X,
                                    v * v * v * p0.Y + 3 * v * v * u * ctl[0].Y + 3 * v * u * u * ctl[1].Y + u * u * u * e.Y);
                            }
                        }
                        Add(e.X, e.Y); at = e; ctl.Clear(); break;
                    default: Add(e.X, e.Y); at = e; ctl.Clear(); break;
                }
            }
            return r < l ? null : new[] { l, b, r, t };
        }

        /// <summary>
        /// Whether the built letters (box { l, b, r, t }) are CorelDRAW's text (its box x, y, w, h) (pure; drawing units,
        /// k inches per unit): null when they are, with the move (dx, dy) that puts their middle on the measured middle,
        /// else why not. Sizes within 3 % of the width or 0.03 in, 2 % of the height or 0.02 in.
        /// </summary>
        public static string Fit(double[] built, double[] measured, double k, out double dx, out double dy)
        {
            dx = dy = 0;
            if (built == null) return "the letters gave no outline";
            if (measured == null || measured.Length < 4 || !(measured[2] > 1e-9) || !(measured[3] > 1e-9)) return "CorelDRAW gave no box for the text";
            if (!(k > 0)) k = 1;
            double bw = built[2] - built[0], bh = built[3] - built[1], mw = measured[2], mh = measured[3];
            double tolW = Math.Max(0.03 / k, 0.03 * mw), tolH = Math.Max(0.02 / k, 0.02 * mh);
            if (Math.Abs(bw - mw) > tolW || Math.Abs(bh - mh) > tolH)
                return "the letters built from the font measure " + Math.Round(bw * k, 3) + " x " + Math.Round(bh * k, 3) + " in, CorelDRAW says " + Math.Round(mw * k, 3) + " x " + Math.Round(mh * k, 3) + " in";
            dx = (measured[0] + mw / 2) - (built[0] + built[2]) / 2;
            dy = (measured[1] + mh / 2) - (built[1] + built[3]) / 2;
            return null;
        }

        /// <summary>How far the built letters may be from CorelDRAW's box and still be set onto it (<see cref="Stretch"/>).</summary>
        internal const double StretchMin = 0.75, StretchMax = 1.34;

        /// <summary>
        /// The built letters set onto CorelDRAW's box of the text (pure): scaled about their middle to its width and height
        /// and moved onto its middle, when each scale is within <see cref="StretchMin"/>..<see cref="StretchMax"/>; else null.
        /// For letters that are the text's but for their spacing (kerning, ligatures), after <see cref="Fit"/> said no.
        /// </summary>
        public static List<El> Stretch(IList<El> els, double[] built, double[] measured, out double sx, out double sy)
        {
            sx = sy = 1;
            if (els == null || built == null || measured == null || measured.Length < 4) return null;
            double bw = built[2] - built[0], bh = built[3] - built[1], mw = measured[2], mh = measured[3];
            if (!(bw > 1e-9) || !(bh > 1e-9) || !(mw > 1e-9) || !(mh > 1e-9)) return null;
            sx = mw / bw; sy = mh / bh;
            if (sx < StretchMin || sx > StretchMax || sy < StretchMin || sy > StretchMax) return null;
            double bx = (built[0] + built[2]) / 2, by = (built[1] + built[3]) / 2, cx = measured[0] + mw / 2, cy = measured[1] + mh / 2;
            var o = new List<El>(els.Count);
            foreach (var e in els) o.Add(new El(cx + (e.X - bx) * sx, cy + (e.Y - by) * sy, e.Kind, e.Closed));
            return o;
        }

        /// <summary>How much bigger or smaller than CorelDRAW's box letters may be and still be scaled onto it (<see cref="Place"/>).</summary>
        internal const double ScaleMin = 0.02, ScaleMax = 50;

        /// <summary>
        /// Letters (or a drawn curve) set onto CorelDRAW's box of the text (pure; drawing units, k inches per unit), or null
        /// when they are not its shape. Owner 2026-12-15 ("When I scale text up it is not showing on the monument face": made
        /// bigger by its corner handles or by its font size, still inside the face): where CorelDRAW keeps that scale (the
        /// matrix, the font size read, both or neither) cannot be known here, so the box decides the size. In order: the same
        /// size (<see cref="Fit"/>, only moved); near it (<see cref="Stretch"/>); else scaled evenly by CorelDRAW's height over
        /// theirs (between <see cref="ScaleMin"/> and <see cref="ScaleMax"/>; the height has no kerning in it), then the same
        /// size or near it across. Letters of another shape (far wider or narrower than the box once of its height) give null.
        /// note: what was done (the log), null when only moved.
        /// </summary>
        public static List<El> Place(IList<El> els, double[] measured, double k, out string note)
        {
            note = null;
            var b = Box(els);
            if (b == null || measured == null || measured.Length < 4 || !(measured[2] > 1e-9) || !(measured[3] > 1e-9)) return null;
            if (Fit(b, measured, k, out var dx, out var dy) == null)
            {
                if (Math.Abs(dx) * k > 0.01 || Math.Abs(dy) * k > 0.01) note = "moved onto CorelDRAW's box";
                return Shift(els, dx, dy);
            }
            var on = Stretch(els, b, measured, out var sx, out var sy);
            if (on != null) { note = "set onto CorelDRAW's box (x " + Math.Round(sx, 3) + ", y " + Math.Round(sy, 3) + ")"; return on; }
            double bh = b[3] - b[1];
            if (!(bh > 1e-9)) return null;
            double s = measured[3] / bh;
            if (s < ScaleMin || s > ScaleMax) return null;
            double mx = (b[0] + b[2]) / 2, my = (b[1] + b[3]) / 2;
            var scaled = new List<El>(els.Count);
            foreach (var e in els) scaled.Add(new El(mx + (e.X - mx) * s, my + (e.Y - my) * s, e.Kind, e.Closed));
            var sb = Box(scaled);
            if (Fit(sb, measured, k, out dx, out dy) == null) { note = "scaled x " + Math.Round(s, 3) + " onto CorelDRAW's box"; return Shift(scaled, dx, dy); }
            on = Stretch(scaled, sb, measured, out sx, out sy);
            if (on != null) { note = "scaled x " + Math.Round(s, 3) + " and set onto CorelDRAW's box (x " + Math.Round(sx, 3) + ", y " + Math.Round(sy, 3) + ")"; return on; }
            return null;
        }

        /// <summary>
        /// A text's drawn curve checked against CorelDRAW's box of the text (pure; owner 2026-12-15): used as it is when it is
        /// on the box (its middle in the box, its size within <see cref="StretchMin"/>..<see cref="StretchMax"/> of it); else
        /// set onto the box (<see cref="Place"/>: a curve CorelDRAW gives in another frame, before the text's scale); null when
        /// it is not the text's shape (the letters are then built from the font). With no box (its page not in front) it is
        /// used as before. note: what was done (the log).
        /// </summary>
        public static List<El> CurveOnBox(IList<El> els, double[] measured, double k, out string note)
        {
            note = null;
            if (els == null) return null;
            var b = Box(els);
            if (b == null || measured == null || measured.Length < 4 || !(measured[2] > 1e-9) || !(measured[3] > 1e-9)) return els.ToList();
            double bw = b[2] - b[0], bh = b[3] - b[1], cx = (b[0] + b[2]) / 2, cy = (b[1] + b[3]) / 2;
            bool inBox = cx >= measured[0] && cx <= measured[0] + measured[2] && cy >= measured[1] && cy <= measured[1] + measured[3];
            bool near = bw > 1e-9 && bh > 1e-9 && measured[2] / bw >= StretchMin && measured[2] / bw <= StretchMax && measured[3] / bh >= StretchMin && measured[3] / bh <= StretchMax;
            if (inBox && near) return els.ToList();
            var placed = Place(els, measured, k, out note);
            if (placed != null) note = "its drawn curve was off CorelDRAW's box: " + (note ?? "moved onto it");
            return placed;
        }

        /// <summary>
        /// A font's glyph lookup with its spares (pure): a character it does not have is looked for at its symbol place
        /// (U+F000 + the character, where symbol fonts such as Wingdings keep theirs), then in the spare font (asked for
        /// only when first needed; may give null).
        /// </summary>
        public static Func<char, Glyph> WithSpares(Func<char, Glyph> own, Func<Func<char, Glyph>> spare)
        {
            if (own == null) return null;
            Func<char, Glyph> sp = null; bool asked = false;
            return ch =>
            {
                var g = own(ch);
                if (g != null) return g;
                if (ch >= 0x20 && ch <= 0xFF) { g = own((char)(0xF000 + ch)); if (g != null) return g; }
                if (!asked) { asked = true; try { sp = spare?.Invoke(); } catch { sp = null; } }
                return sp?.Invoke(ch);
            };
        }

        /// <summary>
        /// The line pitch scale that makes a text of several lines as tall as CorelDRAW measures it (pure): the built
        /// height <paramref name="builtH"/> has <paramref name="sumPitch"/> of pitch in it; null when it is not between half
        /// and two and a half times the pitch read (something else differs).
        /// </summary>
        public static double? PitchScale(double builtH, double sumPitch, double measuredH)
        {
            if (!(sumPitch > 1e-9) || !(measuredH > 0)) return null;
            double f = (measuredH - (builtH - sumPitch)) / sumPitch;
            return f >= 0.5 && f <= 2.5 ? f : (double?)null;
        }

        /// <summary>A point of a linked copy on the stone's page in its face page's frame (pure; SbLinks.CopyOver moves a
        /// face design by (MX - FX, MY - FY) onto the stone): fx, fy the face page's corner, mx, my the face's corner in its
        /// partner on the stone's page.</summary>
        public static (double X, double Y) MainToFace(double x, double y, double fx, double fy, double mx, double my) => (x + fx - mx, y + fy - my);

        /// <summary>The points moved by (dx, dy) (pure).</summary>
        public static List<El> Shift(IList<El> els, double dx, double dy)
        {
            var o = new List<El>(els?.Count ?? 0);
            if (els == null) return o;
            foreach (var e in els) o.Add(new El(e.X + dx, e.Y + dy, e.Kind, e.Closed));
            return o;
        }

        /// <summary>Whether a box { l, b, r, t } (drawing units, k inches per unit) has its middle on the face (ox, oy, ow, oh in
        /// inches, a margin of a tenth of its size; pure): a linked copy mapped back that lands elsewhere is not used.</summary>
        public static bool Inside(double[] box, double k, double ox, double oy, double ow, double oh)
        {
            if (box == null) return false;
            double cx = (box[0] + box[2]) / 2 * k, cy = (box[1] + box[3]) / 2 * k, mx = Math.Max(0.1, ow * 0.1), my = Math.Max(0.1, oh * 0.1);
            return cx >= ox - mx && cx <= ox + ow + mx && cy >= oy - my && cy <= oy + oh + my;
        }

        /// <summary>
        /// Which linked copy on the stone's page each face page shape is (pure; correctness review 2026-12-09: pairing by a
        /// loose key in stacking order swapped two alike shapes on different layers). -> for each of mine the index into
        /// theirs, or -1. First by the pair mark both sides of one copy share (SbLinks.CopyOver writes the same "p" in the
        /// source's and the copy's link tag), only where that mark is on exactly one shape on each side. Then, for the rest
        /// (drawings linked before the mark), by the key (type, words, a group's makeup) only where it is on exactly one of the
        /// rest on each side; anything else stays unpaired (shown flat with a note rather than read from another's copy).
        /// </summary>
        public static int[] PairTwins(IList<string> myMark, IList<string> myKey, IList<string> theirMark, IList<string> theirKey)
        {
            int n = myKey?.Count ?? 0, m = theirKey?.Count ?? 0;
            var at = Enumerable.Repeat(-1, n).ToArray();
            var taken = new bool[m];
            string MarkOf(IList<string> l, int i) => l != null && i < l.Count && !string.IsNullOrEmpty(l[i]) ? l[i] : null;
            Dictionary<string, List<int>> Count(int len, Func<int, string> of, Func<int, bool> open)
            {
                var d = new Dictionary<string, List<int>>(StringComparer.Ordinal);
                for (int i = 0; i < len; i++)
                {
                    if (!open(i)) continue;
                    var v = of(i);
                    if (v == null) continue;
                    if (!d.TryGetValue(v, out var l)) d[v] = l = new List<int>();
                    l.Add(i);
                }
                return d;
            }
            var mineByMark = Count(n, i => MarkOf(myMark, i), i => true);
            var theirsByMark = Count(m, i => MarkOf(theirMark, i), i => true);
            foreach (var kv in mineByMark)
            {
                if (kv.Value.Count != 1 || !theirsByMark.TryGetValue(kv.Key, out var t) || t.Count != 1) continue;
                if (!string.Equals(myKey[kv.Value[0]], theirKey[t[0]], StringComparison.Ordinal)) continue;
                at[kv.Value[0]] = t[0]; taken[t[0]] = true;
            }
            var mineByKey = Count(n, i => myKey[i], i => at[i] < 0);
            var theirsByKey = Count(m, i => theirKey[i], i => !taken[i]);
            foreach (var kv in mineByKey)
            {
                if (kv.Value.Count != 1 || !theirsByKey.TryGetValue(kv.Key, out var t) || t.Count != 1) continue;
                at[kv.Value[0]] = t[0]; taken[t[0]] = true;
            }
            return at;
        }

        /// <summary>Whether two sides hold the same shapes by their keys, whatever their order (pure): the face page's design
        /// (read without measuring, its page not in front) against the stone's copies of it.</summary>
        public static bool SameKeys(IEnumerable<string> a, IEnumerable<string> b)
        {
            var x = (a ?? Enumerable.Empty<string>()).Select(s => s ?? "?").OrderBy(s => s, StringComparer.Ordinal).ToList();
            var y = (b ?? Enumerable.Empty<string>()).Select(s => s ?? "?").OrderBy(s => s, StringComparer.Ordinal).ToList();
            return x.SequenceEqual(y, StringComparer.Ordinal);
        }

        // ------------------------------------------------------------------ the glyphs (WPF, no CorelDRAW)

        /// <summary>
        /// A font's letters for the 3D view (owner, 2026-12-09): from its font file in Windows' own font folders
        /// (<see cref="OfFace"/>, WPF), or asked of Windows by its name (GdiGlyphs.Font) when no file could be matched to the
        /// name CorelDRAW gives. GlyphOf: a character's glyph at an em of 1 (null: not in the font); Space: a space's advance
        /// (em); Height: the font's line height (em); Name: for the log.
        /// </summary>
        internal sealed class Font
        {
            public Func<char, Glyph> GlyphOf;
            public double Space = 0.25, Height = 1.2;
            public string Name;
        }

        /// <summary>A font file's letters as a <see cref="Font"/>, or null.</summary>
        public static Font OfFace(GlyphTypeface face)
        {
            if (face == null) return null;
            double h = 1.2;
            try { h = face.Height > 0 ? face.Height : 1.2; } catch { }
            string name = null;
            try { name = System.IO.Path.GetFileName(face.FontUri.LocalPath); } catch { }
            return new Font { GlyphOf = GlyphOf(face), Space = SpaceAdvance(face), Height = h, Name = name };
        }

        private static readonly Dictionary<string, Glyph> Glyphs = new Dictionary<string, Glyph>(StringComparer.Ordinal);
        private static readonly object Gate = new object();

        /// <summary>The glyphs of a font as a lookup (cached; at most a few thousand kept). A character the font has no glyph
        /// for gives null.</summary>
        public static Func<char, Glyph> GlyphOf(GlyphTypeface face)
        {
            if (face == null) return _ => null;
            string uri;
            try { uri = face.FontUri.ToString() + "#" + face.StyleSimulations; } catch { uri = face.GetHashCode().ToString(); }
            return ch =>
            {
                var key = uri + "|" + (int)ch;
                lock (Gate) { if (Glyphs.TryGetValue(key, out var known)) return known; }
                var g = Read(face, ch);
                lock (Gate)
                {
                    if (Glyphs.Count > 4000) Glyphs.Clear();
                    Glyphs[key] = g;
                }
                return g;
            };
        }

        /// <summary>The advance of a space in this font (em), 0.25 when it has none.</summary>
        public static double SpaceAdvance(GlyphTypeface face)
        {
            try { if (face != null && face.CharacterToGlyphMap.TryGetValue(' ', out var i)) return face.AdvanceWidths[i]; } catch { }
            return 0.25;
        }

        // one glyph's outline at an em of 1, y up (WPF's glyph outlines have y down from the baseline)
        private static Glyph Read(GlyphTypeface face, char ch)
        {
            try
            {
                if (!face.CharacterToGlyphMap.TryGetValue(ch, out ushort idx)) return null;
                var g = new Glyph { Advance = face.AdvanceWidths[idx] };
                var geo = face.GetGlyphOutline(idx, 1.0, 1.0);
                if (geo == null || geo.IsEmpty()) return g;
                var pg = PathGeometry.CreateFromGeometry(geo);
                var tm = pg.Transform?.Value ?? Matrix.Identity;
                foreach (var f in pg.Figures)
                {
                    bool closed = f.IsClosed;
                    void Add(Point p, byte kind) { var q = tm.Transform(p); g.Path.Add(new El(q.X, -q.Y, kind, closed)); }
                    var cur = f.StartPoint;
                    Add(cur, FaceVectorPure.Start);
                    void Quad(Point q1, Point p2)
                    {
                        Add(new Point(cur.X + 2.0 / 3 * (q1.X - cur.X), cur.Y + 2.0 / 3 * (q1.Y - cur.Y)), FaceVectorPure.Control);
                        Add(new Point(p2.X + 2.0 / 3 * (q1.X - p2.X), p2.Y + 2.0 / 3 * (q1.Y - p2.Y)), FaceVectorPure.Control);
                        Add(p2, FaceVectorPure.Curve);
                        cur = p2;
                    }
                    foreach (var seg in f.Segments)
                    {
                        switch (seg)
                        {
                            case LineSegment ls: Add(ls.Point, FaceVectorPure.Line); cur = ls.Point; break;
                            case PolyLineSegment pl: foreach (var p in pl.Points) { Add(p, FaceVectorPure.Line); cur = p; } break;
                            case BezierSegment bz:
                                Add(bz.Point1, FaceVectorPure.Control); Add(bz.Point2, FaceVectorPure.Control); Add(bz.Point3, FaceVectorPure.Curve); cur = bz.Point3; break;
                            case PolyBezierSegment pb:
                                for (int i = 0; i + 2 < pb.Points.Count; i += 3)
                                { Add(pb.Points[i], FaceVectorPure.Control); Add(pb.Points[i + 1], FaceVectorPure.Control); Add(pb.Points[i + 2], FaceVectorPure.Curve); cur = pb.Points[i + 2]; }
                                break;
                            case QuadraticBezierSegment qb: Quad(qb.Point1, qb.Point2); break;
                            case PolyQuadraticBezierSegment pq:
                                for (int i = 0; i + 1 < pq.Points.Count; i += 2) Quad(pq.Points[i], pq.Points[i + 1]);
                                break;
                            case ArcSegment ar: Add(ar.Point, FaceVectorPure.Line); cur = ar.Point; break;
                        }
                    }
                }
                return g;
            }
            catch { return null; }
        }
    }
}
