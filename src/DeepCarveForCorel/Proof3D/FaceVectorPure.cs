using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// The face designs read as vectors for the 3D views (crash 2026-12-09 21:02, marker "after-copy-outline|main.front|sb-auto":
    /// CorelDRAW closed right after the automatic refresh made a temporary document of the design). The pure part, no COM:
    /// a path's points as SVG path data in face inches, colours as #rrggbb, the time and size budget, the answer and its hash.
    /// The page draws the picture and the carving mask from it (ui\proof3d\p3-vec.js). Checked by FaceVectorSelfTest.
    /// </summary>
    internal static class FaceVectorPure
    {
        /// <summary>One point of a CorelDRAW path (Curve.GetCurveInfo, copied): Kind 0 start, 1 line, 2 curve end, 3 control.</summary>
        internal struct El
        {
            public double X, Y;
            public byte Kind;
            public bool Closed;
            public El(double x, double y, byte kind, bool closed = false) { X = x; Y = y; Kind = kind; Closed = closed; }
        }

        public const byte Start = 0, Line = 1, Curve = 2, Control = 3;

        private static string N(double v)
        {
            var r = Math.Round(v, 4);
            if (r == 0) r = 0;   // never "-0"
            return r.ToString("0.####", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The path as absolute SVG path data (M, L, C, Z) in inches, y up, from the face's bottom-left: x = X * k - ox (k: inches
        /// per document unit; ox, oy: the face outline's bottom-left in inches), 4 decimals. A curve is control, control, then its
        /// end; a closed sub-path ends in Z. A curve with fewer than two controls (never from CorelDRAW) is drawn as a line.
        /// </summary>
        public static string PathData(IList<El> els, double ox, double oy, double k)
        {
            if (els == null || els.Count == 0) return "";
            var sb = new StringBuilder();
            var ctl = new List<El>(2);
            bool open = false, closed = false;
            string P(El e) => N(e.X * k - ox) + " " + N(e.Y * k - oy);
            void End()
            {
                if (open && closed) sb.Append(" Z");
                open = false; closed = false;
            }
            foreach (var e in els)
            {
                if (double.IsNaN(e.X) || double.IsNaN(e.Y) || double.IsInfinity(e.X) || double.IsInfinity(e.Y)) continue;
                switch (e.Kind)
                {
                    case Start:
                        End();
                        if (sb.Length > 0) sb.Append(' ');
                        sb.Append("M ").Append(P(e));
                        open = true; closed = e.Closed; ctl.Clear();
                        break;
                    case Control:
                        if (ctl.Count < 2) ctl.Add(e);
                        break;
                    case Curve:
                    case Line:
                        if (!open) { if (sb.Length > 0) sb.Append(' '); sb.Append("M ").Append(P(e)); open = true; closed = e.Closed; ctl.Clear(); break; }
                        if (e.Kind == Curve && ctl.Count == 2) sb.Append(" C ").Append(P(ctl[0])).Append(' ').Append(P(ctl[1])).Append(' ').Append(P(e));
                        else sb.Append(" L ").Append(P(e));
                        closed = closed || e.Closed;
                        ctl.Clear();
                        break;
                }
            }
            End();
            return sb.ToString();
        }

        /// <summary>The box { left, bottom, right, top } of the path's points in document units (controls too), or null.</summary>
        public static double[] Box(IList<El> els)
        {
            if (els == null || els.Count == 0) return null;
            double l = double.MaxValue, b = double.MaxValue, r = double.MinValue, t = double.MinValue;
            foreach (var e in els)
            {
                if (double.IsNaN(e.X) || double.IsNaN(e.Y)) continue;
                l = Math.Min(l, e.X); b = Math.Min(b, e.Y); r = Math.Max(r, e.X); t = Math.Max(t, e.Y);
            }
            return r < l ? null : new[] { l, b, r, t };
        }

        /// <summary>
        /// A colour as #rrggbb (pure): type 5 RGB (0..255), 2 CMYK (0..100, the simple formula), 9 gray (0..255); any other
        /// colour model gives null (the caller turns a COPY of the colour into RGB and asks again).
        /// </summary>
        public static string Hex(int type, int r, int g, int b, int c, int m, int y, int k, int gray)
        {
            int C(int v) => Math.Max(0, Math.Min(255, v));
            switch (type)
            {
                case 5: return "#" + C(r).ToString("x2") + C(g).ToString("x2") + C(b).ToString("x2");
                case 2:
                    {
                        double kk = 1 - Math.Max(0, Math.Min(100, k)) / 100.0;
                        int R(int v) => C((int)Math.Round(255 * (1 - Math.Max(0, Math.Min(100, v)) / 100.0) * kk));
                        return "#" + R(c).ToString("x2") + R(m).ToString("x2") + R(y).ToString("x2");
                    }
                case 9: return "#" + C(gray).ToString("x2") + C(gray).ToString("x2") + C(gray).ToString("x2");
                default: return null;
            }
        }

        /// <summary>The average of two #rrggbb colours (a fountain fill), or the one given when the other is null.</summary>
        public static string Mix(string a, string b)
        {
            int[] P(string h) => h != null && h.Length == 7 && h[0] == '#'
                ? new[] { Convert.ToInt32(h.Substring(1, 2), 16), Convert.ToInt32(h.Substring(3, 2), 16), Convert.ToInt32(h.Substring(5, 2), 16) } : null;
            var x = P(a); var y = P(b);
            if (x == null) return y == null ? null : b;
            if (y == null) return a;
            return "#" + string.Concat(Enumerable.Range(0, 3).Select(i => ((x[i] + y[i] + 1) / 2).ToString("x2")));
        }

        /// <summary>
        /// A linear fountain fill for the page (leaf shine, owner 2026-12-15: "The leaf is also not shiny any more on the 3D
        /// proof"): { angle (degrees, counter-clockwise, CorelDRAW's), stops: [[#rrggbb, position 0..100] ...] } sorted by
        /// position, at most <see cref="MaxStops"/>; p3-vec.js draws it across the shape's box. Null when fewer than two
        /// stops are read. From 2026-12-09 to this fix a fountain was sent as one averaged colour, so leaf showed as flat paint.
        /// </summary>
        public static JObject GradOf(double angle, IEnumerable<(string Hex, double Pos)> stops)
        {
            var list = Stops(stops);
            if (list.Count < 2) return null;
            double a = double.IsNaN(angle) || double.IsInfinity(angle) ? 0 : angle % 360;
            if (a < 0) a += 360;
            var arr = new JArray();
            foreach (var st in list) arr.Add(new JArray(st.Hex, Math.Round(st.Pos, 2)));
            return new JObject { ["angle"] = Math.Round(a, 2), ["stops"] = arr };
        }

        public const int MaxStops = 32;

        // the stops kept: #rrggbb only, positions clamped to 0..100, sorted (stable), the same stop met twice kept once
        private static List<(string Hex, double Pos)> Stops(IEnumerable<(string Hex, double Pos)> stops)
        {
            var list = new List<(string Hex, double Pos)>();
            int i = 0;
            foreach (var st in (stops ?? Enumerable.Empty<(string, double)>())
                .Select(x => (Hex: x.Item1, Pos: double.IsNaN(x.Item2) ? 0 : Math.Max(0, Math.Min(100, x.Item2)), I: i++))
                .OrderBy(x => x.Pos).ThenBy(x => x.I).ToList())
            {
                if (st.Hex == null || st.Hex.Length != 7 || st.Hex[0] != '#') continue;
                var hex = st.Hex.ToLowerInvariant();
                if (list.Count > 0 && list[list.Count - 1].Hex == hex && Math.Abs(list[list.Count - 1].Pos - st.Pos) < 1e-9) continue;
                list.Add((hex, st.Pos));
            }
            if (list.Count > MaxStops)
            {
                // evenly thinned, the ends kept
                var thin = new List<(string Hex, double Pos)>();
                for (int k = 0; k < MaxStops; k++) thin.Add(list[(int)Math.Round(k * (list.Count - 1) / (double)(MaxStops - 1))]);
                list = thin;
            }
            return list;
        }

        /// <summary>The average colour of a fountain's stops over its length (each stretch between two stops counts by its
        /// length), or null when none is read: the shape's colour where its gradient is not drawn.</summary>
        public static string MixStops(IEnumerable<(string Hex, double Pos)> stops)
        {
            var list = Stops(stops);
            if (list.Count == 0) return null;
            if (list.Count == 1) return list[0].Hex;
            int[] P(string h) => new[] { Convert.ToInt32(h.Substring(1, 2), 16), Convert.ToInt32(h.Substring(3, 2), 16), Convert.ToInt32(h.Substring(5, 2), 16) };
            var sum = new double[3];
            double len = 0;
            // the end colours carry on flat to 0 and 100
            var all = new List<(string Hex, double Pos)>();
            if (list[0].Pos > 0) all.Add((list[0].Hex, 0));
            all.AddRange(list);
            if (list[list.Count - 1].Pos < 100) all.Add((list[list.Count - 1].Hex, 100));
            for (int i = 0; i + 1 < all.Count; i++)
            {
                double w = all[i + 1].Pos - all[i].Pos;
                if (w <= 0) continue;
                var a = P(all[i].Hex); var b = P(all[i + 1].Hex);
                for (int c = 0; c < 3; c++) sum[c] += (a[c] + b[c]) / 2.0 * w;
                len += w;
            }
            if (len <= 0) return list[list.Count - 1].Hex;
            return "#" + string.Concat(sum.Select(v => Math.Max(0, Math.Min(255, (int)Math.Round(v / len))).ToString("x2")));
        }

        /// <summary>True for a paint or engraving type that is metal leaf (Gold leaf, Silver leaf, Copper leaf, or a shop's
        /// own leaf from the design library).</summary>
        public static bool IsLeafName(string name) => !string.IsNullOrEmpty(name) && name.IndexOf("leaf", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>
        /// The reading's limits: at most <see cref="MaxShapes"/> shapes and <see cref="MaxNodes"/> path points in one call, and
        /// <see cref="FaceMs"/> per face, <see cref="CallMs"/> per call. Past one, <see cref="Spend"/> says false and the face is
        /// "partial" (drawn flat, "design too detailed for the live view"). The clock is given in the self-test.
        /// </summary>
        internal sealed class Budget
        {
            public int MaxShapes = 400, MaxNodes = 60000, FaceMs = 400, CallMs = 1200;
            public int Shapes, Nodes;
            private readonly Func<long> _now;
            private readonly long _callStart;
            private long _faceStart;
            private bool _callOut;
            /// <summary>This face is over a limit (its own time, or the call's shapes, points or time).</summary>
            public bool Out { get; private set; }
            public Budget(Func<long> nowMs = null)
            {
                var sw = Stopwatch.StartNew();
                _now = nowMs ?? (() => sw.ElapsedMilliseconds);
                _callStart = _now();
                _faceStart = _callStart;
            }
            /// <summary>A new face: its own time starts (the shape and point counts and the call's time go on).</summary>
            public void StartFace() { _faceStart = _now(); Out = _callOut; }
            /// <summary>Whether the call is used up (its shapes, points or time): no more faces are read.</summary>
            public bool CallOut => _callOut || _now() - _callStart > CallMs;
            /// <summary>One more shape of <paramref name="nodes"/> points; false once a limit is passed (and from then on, for
            /// this face; for every face once a limit of the call is). Owner 2026-12-15 ("When I scale text up it is not showing
            /// on the monument face"): a shape already read when only the time runs out is kept (true; its read is done, and a
            /// text's letters built from its font are the slowest read); the shapes after it are not read.</summary>
            public bool Spend(int nodes)
            {
                if (Out) return false;
                Shapes++; Nodes += Math.Max(0, nodes);
                long t = _now();
                bool over = Shapes > MaxShapes || Nodes > MaxNodes;
                if (over || t - _callStart > CallMs) _callOut = true;
                if (_callOut || t - _faceStart > FaceMs) Out = true;
                return !over;
            }
        }

        /// <summary>One shape of a face's design for the page (lower-case: sent as it is).</summary>
        internal sealed class VShape
        {
            public string d;
            public string rule = "evenodd";
            public string fill;
            public JObject granite;
            public double a = 1;
            public JObject line;
            public int id;
            public int src;
            /// <summary>A sunk panel's drawn shadow: drawn only while the design is shown flat (carving draws real shadows).</summary>
            public bool shadow;
            /// <summary>Live CorelDRAW text (lettering). Add to Display (2026-12-12) leaves it out when the lettering is not wanted.</summary>
            public bool text;
            /// <summary>A linear fountain fill (<see cref="GradOf"/>), drawn by the page; fill is then its average.</summary>
            public JObject grad;
            /// <summary>Metal leaf (its paint tag, a leaf engraving type, or a leaf gradient): the 3D views make it shine.</summary>
            public bool metal;
        }

        /// <summary>The outline of a shape as the page reads it: { color, w (inches), behind }.</summary>
        public static JObject LineOf(string color, double wInches, bool behind)
            => color == null || !(wInches > 0) ? null : new JObject { ["color"] = color, ["w"] = Math.Round(wInches, 4), ["behind"] = behind };

        /// <summary>The names of the kinds a face may have left unread (the page says them, p3-vec.js flatNote; zero ones are
        /// left out). Owner test 2026-12-09: a text names its own reason (textpath fitted to a path, texteffect an envelope or
        /// other text effect, textframe paragraph text, textfont its font, textfit its letters not matched to its font, textpage only readable while its page or its linked
        /// copy's page is in front, text anything else), never "a picture, a PowerClip or an effect".</summary>
        public static readonly string[] SkipKinds = { "bitmap", "powerclip", "effect", "texture", "text", "textfit", "textpath", "texteffect", "textframe", "textfont", "textpage", "shape", "back" };

        /// <summary>
        /// One face's vector answer (pure): { v: 1, box: [0, 0, w, h], hash, partial, shapes (back to front), classes, skipped }.
        /// skipped only has the kinds met (an empty one: every shape was read). open: the face borders a band wrapped round the
        /// tablet carries on across ("left", ...: carved with no wall; docs\BandBuilder-Plan.md B5 step 9, 2026-12-14), only
        /// when there are some; it is in the hash.
        /// </summary>
        public static JObject Payload(double w, double h, IList<VShape> shapes, IList<object> classes, IDictionary<string, int> skipped, bool partial, IList<string> open = null, IList<object> heat = null)
        {
            var op = (open ?? new List<string>()).Where(x => !string.IsNullOrEmpty(x)).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            var sk = new JObject();
            foreach (var kv in (skipped ?? new Dictionary<string, int>()).Where(x => x.Value > 0).OrderBy(x => x.Key, StringComparer.Ordinal)) sk[kv.Key] = kv.Value;
            var list = new JArray();
            foreach (var s in shapes ?? new List<VShape>())
            {
                var o = new JObject { ["d"] = s.d, ["rule"] = s.rule, ["fill"] = s.fill, ["granite"] = s.granite, ["a"] = Math.Round(s.a, 3), ["line"] = s.line, ["id"] = s.id, ["src"] = s.src };
                if (s.shadow) o["shadow"] = true;
                if (s.text) o["text"] = true;
                if (s.grad != null) o["grad"] = s.grad;
                if (s.metal) o["metal"] = true;
                list.Add(o);
            }
            var cls = classes == null ? new JArray() : JArray.FromObject(classes);
            // shape carving (owner 2026-12-15): the heatmaps on the face ({ url, depth, at }; their file names change with them)
            var ht = heat != null && heat.Count > 0 ? JArray.FromObject(heat) : null;
            var o2 = new JObject
            {
                ["v"] = 1,
                ["box"] = new JArray(0, 0, Math.Round(w, 4), Math.Round(h, 4)),
                // correctness review 2026-12-09: with the face's size, so a resized face never reuses the page's old carving maps
                ["hash"] = Hash(shapes, cls.ToString(Newtonsoft.Json.Formatting.None), sk.ToString(Newtonsoft.Json.Formatting.None) + (partial ? "|partial" : "")
                    + "|" + Math.Round(w, 4).ToString("R", CultureInfo.InvariantCulture) + "x" + Math.Round(h, 4).ToString("R", CultureInfo.InvariantCulture)
                    + (op.Count > 0 ? "|open:" + string.Join(",", op) : "") + (ht != null ? "|heat:" + ht.ToString(Newtonsoft.Json.Formatting.None) : "")),
                ["partial"] = partial,
                ["shapes"] = list,
                ["classes"] = cls,
                ["skipped"] = sk
            };
            if (op.Count > 0) o2["open"] = new JArray(op);
            if (ht != null) o2["heat"] = ht;
            return o2;
        }

        /// <summary>An FNV-1a hash (16 hex digits) of the shapes' paths, fills, outlines and classes (pure; the page keys its
        /// carving maps by it).</summary>
        public static string Hash(IEnumerable<VShape> shapes, string classes, string more = null)
        {
            ulong h = 14695981039346656037UL;
            void Add(string s)
            {
                foreach (var ch in s ?? "") { h ^= ch; h *= 1099511628211UL; }
                h ^= 0x1f; h *= 1099511628211UL;
            }
            foreach (var s in shapes ?? Enumerable.Empty<VShape>())
            {
                Add(s.d); Add(s.fill); Add(s.granite?.ToString(Newtonsoft.Json.Formatting.None)); Add(s.a.ToString("R", CultureInfo.InvariantCulture));
                Add(s.line?.ToString(Newtonsoft.Json.Formatting.None)); Add(s.id.ToString(CultureInfo.InvariantCulture)); Add(s.shadow ? "s" : "");
                Add(s.grad?.ToString(Newtonsoft.Json.Formatting.None)); Add(s.metal ? "m" : "");
            }
            Add(classes); Add(more);
            return h.ToString("x16");
        }
    }
}
