using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Shape carving, the pure part (owner, 2026-12-15: "we need to take the picture of the emblem that will be shape carved
    /// and create a heatmap to sink down the areas that will be shaped"). No CorelDRAW here: ShapeCarve.cs does the drawing,
    /// ShapeCarveSelfTest checks this (tools\check-build.ps1 runs it).
    /// The owner's answers (2026-12-15):
    ///   the source is a black-and-white line-art emblem (vector or a B/W picture); the WHITE areas inside the black lines are
    ///   carved, the black lines stay at the face, and white outside the emblem is the face;
    ///   the heatmap is a gray picture, dark = deep, white = the face; the deepest is 3/8 in (a setting);
    ///   each area has its own form: radial (deepest in the middle, rising round to the face at the black line), reverse
    ///   radial (deepest at the black line, rising round to the face in the middle) and wave in three kinds: slope (deep along
    ///   one side, rising to the face at the other), ripples (deep, shallow, deep across) and along its length (deep at one end,
    ///   following the area's own middle, rising to the face at the other end);
    ///   the heatmap is split into 4 blast stages (a setting) for the stencil.
    /// Pixels: row 0 is the top. A fraction f is the share of the deepest depth (0 = the face, 1 = the deepest).
    /// </summary>
    internal static class ShapeCarvePure
    {
        // ------------------------------------------------------------------ names (tags, layers, settings)

        /// <summary>On each carve area (a vector shape): the area's form (<see cref="Form"/> as JSON).</summary>
        public const string AreaTag = "DeepCarveCarveArea";
        /// <summary>On the heatmap picture: { id, depth, file } (<see cref="MapInfo"/>).</summary>
        public const string MapTag = "DeepCarveCarveMap";
        /// <summary>On each blast stage outline: { id, stage, of }.</summary>
        public const string StageTag = "DeepCarveCarveStage";
        /// <summary>On the emblem carved: the carve's id.</summary>
        public const string EmblemTag = "DeepCarveCarve";

        public const string AreaLayer = "Shape carve areas";
        public const string MapLayer = "Shape carve heatmap";
        public const string StageLayerPrefix = "Shape carve stage ";
        public static string StageLayer(int k) => StageLayerPrefix + k.ToString(CultureInfo.InvariantCulture);

        public const string DepthKey = "emblems.carve-depth";
        public const string StagesKey = "emblems.carve-stages";
        /// <summary>Owner, 2026-12-15: the deepest part sinks 3/8 in.</summary>
        public const double DefaultDepth = 0.375;
        /// <summary>Owner, 2026-12-15: 4 blast stages.</summary>
        public const int DefaultStages = 4;
        public const int MaxStages = 12;

        /// <summary>The longest side of the pictures made (pixels): about 1000, so an 8 in emblem is read at 125 ppi.</summary>
        public const int TargetPx = 1000;
        public const int MinPpi = 40, MaxPpi = 400;
        /// <summary>A white area smaller than this (square inches) is a speck, not an area to carve.</summary>
        public const double MinAreaSqIn = 0.005;

        /// <summary>The picture's resolution for an emblem of w x h inches: its long side about <see cref="TargetPx"/>.</summary>
        public static int PpiFor(double w, double h)
        {
            double m = Math.Max(w, h);
            if (!(m > 1e-6)) return MaxPpi;
            return Math.Max(MinPpi, Math.Min(MaxPpi, (int)Math.Round(TargetPx / m)));
        }

        public static double ClampDepth(double v) => double.IsNaN(v) || double.IsInfinity(v) || v <= 0 ? DefaultDepth : Math.Min(2, v);
        public static int ClampStages(double v) => double.IsNaN(v) || double.IsInfinity(v) ? DefaultStages : Math.Max(1, Math.Min(MaxStages, (int)Math.Round(v)));

        // ------------------------------------------------------------------ an area's form

        public const string Radial = "radial", Reverse = "reverse", Slope = "slope", Ripples = "ripples", Length = "length";
        public static readonly string[] Forms = { Radial, Reverse, Slope, Ripples, Length };

        /// <summary>The words of a form, as the buttons and the help say them.</summary>
        public static string Words(string form)
        {
            switch (form)
            {
                case Radial: return "Radial";
                case Reverse: return "Reverse radial";
                case Slope: return "Wave: slope";
                case Ripples: return "Wave: ripples";
                case Length: return "Wave: along its length";
                default: return form ?? "";
            }
        }

        /// <summary>One area's form. Angle: the direction (degrees, 0 = right, 90 = up the drawing) the deep side faces (slope)
        /// or the ripples run (ripples). Count: the ripples. Flip: the other end is deep (along its length) or the ripples start
        /// shallow (ripples).</summary>
        internal sealed class Form
        {
            public string Kind = Radial;
            public double Angle;
            public int Count = 2;
            public bool Flip;

            public string ToJson(string id)
            {
                var o = new JObject { ["id"] = id ?? "", ["form"] = Kind };
                if (Kind == Slope || Kind == Ripples) o["angle"] = Math.Round(NormAngle(Angle), 2);
                if (Kind == Ripples) o["count"] = Count;
                if (Kind == Length || Kind == Ripples) o["flip"] = Flip;
                return o.ToString(Newtonsoft.Json.Formatting.None);
            }

            /// <summary>The form of a tag value, or null when it is not one (an unknown form reads as radial).</summary>
            public static Form Parse(string tag, out string id)
            {
                id = null;
                if (string.IsNullOrWhiteSpace(tag)) return null;
                try
                {
                    var o = JObject.Parse(tag);
                    id = (string)o["id"];
                    if (!IsId(id)) { id = null; return null; }
                    var f = new Form { Kind = (string)o["form"] ?? Radial };
                    if (!Forms.Contains(f.Kind)) f.Kind = Radial;
                    f.Angle = NormAngle(o["angle"] != null ? (double)o["angle"] : 0);
                    f.Count = Math.Max(1, Math.Min(12, o["count"] != null ? (int)o["count"] : 2));
                    f.Flip = o["flip"] != null && (bool)o["flip"];
                    return f;
                }
                catch { id = null; return null; }
            }

            /// <summary>Flip deep side: radial and reverse radial swap, a slope turns round, the other end is deep, ripples start
            /// the other way.</summary>
            public void Flipped()
            {
                switch (Kind)
                {
                    case Radial: Kind = Reverse; break;
                    case Reverse: Kind = Radial; break;
                    case Slope: Angle = NormAngle(Angle + 180); break;
                    default: Flip = !Flip; break;
                }
            }
        }

        public static double NormAngle(double a)
        {
            if (double.IsNaN(a) || double.IsInfinity(a)) return 0;
            a %= 360;
            if (a < 0) a += 360;
            return a;
        }

        private static readonly Regex IdRx = new Regex("^[0-9a-f]{8}$", RegexOptions.CultureInvariant);
        public static bool IsId(string id) => id != null && IdRx.IsMatch(id);
        public static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 8);

        /// <summary>The heatmap picture's tag: the carve's id, its depth (inches) and the PNG file DeepCarve wrote for it
        /// (the 3D views read that file).</summary>
        internal sealed class MapInfo
        {
            public string Id, File;
            public double Depth;
            /// <summary>Where the picture was put (x, y, w, h; inches, the drawing's lower left origin), or null: used by a 3D view
            /// when CorelDRAW measures the picture 0 x 0 (its page not in front).</summary>
            public double[] Box;
            public string ToJson()
            {
                var o = new JObject { ["id"] = Id, ["depth"] = Math.Round(Depth, 5), ["file"] = File };
                if (Box != null && Box.Length == 4) o["box"] = new JArray(Box.Select(v => Math.Round(v, 5)));
                return o.ToString(Newtonsoft.Json.Formatting.None);
            }
            public static MapInfo Parse(string tag)
            {
                if (string.IsNullOrWhiteSpace(tag)) return null;
                try
                {
                    var o = JObject.Parse(tag);
                    var m = new MapInfo { Id = (string)o["id"], File = (string)o["file"], Depth = o["depth"] != null ? (double)o["depth"] : DefaultDepth };
                    if (!IsId(m.Id) || !IsFileName(m.File)) return null;
                    m.Depth = ClampDepth(m.Depth);
                    if (o["box"] is JArray b && b.Count == 4)
                    {
                        var v = b.Select(x => (double)x).ToArray();
                        if (v.All(x => !double.IsNaN(x) && !double.IsInfinity(x)) && v[2] > 0 && v[3] > 0) m.Box = v;
                    }
                    return m;
                }
                catch { return null; }
            }
        }

        public static string StageJson(string id, int stage, int of)
            => new JObject { ["id"] = id, ["stage"] = stage, ["of"] = of }.ToString(Newtonsoft.Json.Formatting.None);

        /// <summary>The carve id of a stage tag, or null.</summary>
        public static string StageId(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            try { var id = (string)JObject.Parse(tag)["id"]; return IsId(id) ? id : null; } catch { return null; }
        }

        // ------------------------------------------------------------------ the heatmap files (served to the 3D views)

        private static readonly Regex FileRx = new Regex("^[0-9a-f]{8}-[0-9a-f]{12}\\.png$", RegexOptions.CultureInvariant);
        public static bool IsFileName(string f) => f != null && FileRx.IsMatch(f);

        /// <summary>The heatmap file's name: the carve's id and the start of the picture's SHA-256 (a changed heatmap is a new
        /// name, so a 3D view never shows an old one).</summary>
        public static string FileName(string id, byte[] png)
        {
            using (var sha = SHA256.Create())
            {
                var h = sha.ComputeHash(png ?? new byte[0]);
                var sb = new StringBuilder();
                for (int i = 0; i < 6; i++) sb.Append(h[i].ToString("x2", CultureInfo.InvariantCulture));
                return id + "-" + sb;
            }
        }

        /// <summary>The address part after the 3D views' prefix for a heatmap file ("heat/&lt;name&gt;").</summary>
        public const string UrlPart = "heat/";

        /// <summary>The file a heatmap address names (prefix + "heat/" + a heatmap file name) in <paramref name="root"/>, or
        /// null (any other address, a bad name, a path outside the folder).</summary>
        public static string FileIn(string uri, string prefix, string root)
        {
            if (string.IsNullOrEmpty(uri) || string.IsNullOrEmpty(prefix) || string.IsNullOrEmpty(root)) return null;
            if (!uri.StartsWith(prefix + UrlPart, StringComparison.OrdinalIgnoreCase)) return null;
            var rest = uri.Substring(prefix.Length + UrlPart.Length);
            int q = rest.IndexOfAny(new[] { '?', '#' });
            if (q >= 0) rest = rest.Substring(0, q);
            return IsFileName(rest) ? System.IO.Path.Combine(root, rest) : null;
        }

        // ------------------------------------------------------------------ the areas

        /// <summary>
        /// The white areas inside the black lines: each 4-connected white region that does not touch the picture's border
        /// (white touching the border is outside the emblem: the face) and has at least <paramref name="minPx"/> pixels.
        /// black[i]: the pixel is a line. -> labels (0 = not an area, 1..count), and count.
        /// </summary>
        public static int[] Areas(bool[] black, int w, int h, int minPx, out int count)
        {
            int n = w * h;
            var lab = new int[n];
            count = 0;
            if (black == null || black.Length < n || w <= 0 || h <= 0) return lab;
            var stack = new Stack<int>();
            var px = new List<int>();
            int next = 0;
            var seen = new bool[n];
            for (int s = 0; s < n; s++)
            {
                if (black[s] || seen[s]) continue;
                px.Clear();
                bool border = false;
                stack.Push(s); seen[s] = true;
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    px.Add(i);
                    int x = i % w, y = i / w;
                    if (x == 0 || y == 0 || x == w - 1 || y == h - 1) border = true;
                    if (x > 0) Push(i - 1); if (x < w - 1) Push(i + 1); if (y > 0) Push(i - w); if (y < h - 1) Push(i + w);
                }
                if (border || px.Count < Math.Max(1, minPx)) continue;
                next++;
                foreach (var i in px) lab[i] = next;
            }
            count = next;
            return lab;

            void Push(int j) { if (!black[j] && !seen[j]) { seen[j] = true; stack.Push(j); } }
        }

        /// <summary>The smallest area in pixels at <paramref name="ppi"/>.</summary>
        public static int MinPx(int ppi) => Math.Max(4, (int)Math.Round(MinAreaSqIn * ppi * ppi));

        // ------------------------------------------------------------------ the depth of each pixel

        private const double Inf = 1e20;

        /// <summary>The exact squared distance of each pixel to the nearest feature pixel (Felzenszwalb and Huttenlocher; as
        /// ui\proof3d\p3-carve.js edt). No feature: every distance is <see cref="Inf"/>.</summary>
        public static double[] Edt(bool[] feature, int w, int h)
        {
            int n = w * h, m = Math.Max(w, h);
            var f = new double[m]; var d = new double[m]; var v = new int[m]; var z = new double[m + 1];
            var col = new double[n];
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++) f[y] = feature[y * w + x] ? 0 : Inf;
                Edt1(f, h, d, v, z);
                for (int y = 0; y < h; y++) col[y * w + x] = d[y];
            }
            var outD = new double[n];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++) f[x] = col[y * w + x];
                Edt1(f, w, d, v, z);
                for (int x = 0; x < w; x++) outD[y * w + x] = d[x] >= Inf ? Inf : d[x];
            }
            return outD;
        }

        private static void Edt1(double[] f, int n, double[] d, int[] v, double[] z)
        {
            int k = -1;
            for (int q = 0; q < n; q++)
            {
                if (f[q] >= Inf) continue;
                double s = 0;
                while (k >= 0)
                {
                    int p = v[k];
                    s = ((f[q] + (double)q * q) - (f[p] + (double)p * p)) / (2.0 * q - 2.0 * p);
                    if (s <= z[k]) k--; else break;
                }
                if (k < 0) { k = 0; v[0] = q; z[0] = double.NegativeInfinity; z[1] = double.PositiveInfinity; continue; }
                k++; v[k] = q; z[k] = s; z[k + 1] = double.PositiveInfinity;
            }
            if (k < 0) { for (int q = 0; q < n; q++) d[q] = Inf; return; }
            int j = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[j + 1] < q) j++;
                int p = v[j];
                d[q] = (double)(q - p) * (q - p) + f[p];
            }
        }

        /// <summary>A quarter circle: 0 at t = 0, 1 at t = 1, steep at 0 and flat at 1 (as p3-carve.js dome).</summary>
        public static double Dome(double t)
        {
            double x = Math.Min(1, Math.Max(0, t));
            return Math.Sqrt(1 - (1 - x) * (1 - x));
        }

        /// <summary>Ripples never come all the way up to the face: their shallowest is this share of the deepest.</summary>
        public const double RippleFloor = 0.25;

        /// <summary>
        /// The depth of every pixel (fractions of the deepest, 0..1): each area (labels 1..count) by its form
        /// (<paramref name="formOf"/>(label), null = radial); 0 off the areas.
        /// </summary>
        public static float[] Depths(int[] labels, int w, int h, int count, Func<int, Form> formOf)
        {
            int n = w * h;
            var f = new float[n];
            if (labels == null || count <= 0) return f;
            // the distance of each area pixel to its area's edge (any pixel of another label or none)
            var edge = new bool[n];
            for (int i = 0; i < n; i++) edge[i] = labels[i] == 0;
            var d2 = Edt(edge, w, h);
            // each area's pixels
            var members = new List<int>[count + 1];
            for (int i = 0; i < n; i++) { int l = labels[i]; if (l > 0 && l <= count) (members[l] ?? (members[l] = new List<int>())).Add(i); }
            for (int l = 1; l <= count; l++)
            {
                var px = members[l];
                if (px == null || px.Count == 0) continue;
                var form = formOf?.Invoke(l) ?? new Form();
                switch (form.Kind)
                {
                    case Reverse:
                    case Radial:
                        {
                            double max = 0;
                            foreach (var i in px) max = Math.Max(max, Math.Sqrt(d2[i]));
                            if (max <= 0) max = 1;
                            foreach (var i in px)
                            {
                                double t = Math.Sqrt(d2[i]) / max;            // 0 at the black line .. 1 in the middle
                                f[i] = (float)(form.Kind == Radial ? Dome(t) : 1 - Dome(t));
                            }
                            break;
                        }
                    case Slope:
                    case Ripples:
                        {
                            // the direction: x right, y UP the drawing (row 0 is the top)
                            double a = form.Angle * Math.PI / 180, ux = Math.Cos(a), uy = Math.Sin(a);
                            double lo = double.MaxValue, hi = double.MinValue;
                            foreach (var i in px) { double s = (i % w) * ux - (i / w) * uy; lo = Math.Min(lo, s); hi = Math.Max(hi, s); }
                            double span = Math.Max(1e-9, hi - lo);
                            foreach (var i in px)
                            {
                                double t = ((i % w) * ux - (i / w) * uy - lo) / span;   // 0 .. 1 along the direction
                                if (form.Kind == Slope) f[i] = (float)t;              // the deep side faces the direction
                                else
                                {
                                    double c = 0.5 + 0.5 * Math.Cos(2 * Math.PI * Math.Max(1, form.Count) * t + (form.Flip ? Math.PI : 0));
                                    f[i] = (float)(RippleFloor + (1 - RippleFloor) * c);
                                }
                            }
                            break;
                        }
                    case Length:
                        {
                            var g = AlongLength(labels, w, h, l, px, out var gmax);
                            if (gmax <= 0) { foreach (var i in px) f[i] = 1; break; }
                            foreach (var i in px)
                            {
                                double t = (double)g[i] / gmax;                                   // 0 at one end .. 1 at the other
                                f[i] = (float)(form.Flip ? t : 1 - t);
                            }
                            break;
                        }
                }
            }
            return f;
        }

        /// <summary>
        /// The distance inside the area from one end, following its shape (a curved stem is followed round): the end is the
        /// pixel farthest from any pixel of the area (two sweeps), distances in steps of 2 (straight) and 3 (diagonal), so
        /// about twice the pixels. -> by pixel index (only the area's are set), and the largest.
        /// </summary>
        public static Dictionary<int, int> AlongLength(int[] labels, int w, int h, int label, List<int> px, out int max)
        {
            max = 0;
            if (px == null || px.Count == 0) return new Dictionary<int, int>();
            Sweep(labels, w, h, label, px[0], out int far1, out _);
            var b = Sweep(labels, w, h, label, far1, out _, out max);
            return b;
        }

        // Dial's buckets: the distance in the area from start (steps 2 straight, 3 diagonal); far: the farthest pixel
        private static Dictionary<int, int> Sweep(int[] labels, int w, int h, int label, int start, out int far, out int farD)
        {
            var dist = new Dictionary<int, int> { [start] = 0 };
            var buckets = new List<List<int>> { new List<int> { start } };
            far = start; farD = 0;
            for (int d = 0; d < buckets.Count; d++)
            {
                var list = buckets[d];
                if (list == null) continue;
                for (int k = 0; k < list.Count; k++)
                {
                    int i = list[k];
                    if (dist[i] != d) continue;
                    if (d > farD) { farD = d; far = i; }
                    int x = i % w, y = i / w;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                            int j = ny * w + nx;
                            if (labels[j] != label) continue;
                            int nd = d + (dx != 0 && dy != 0 ? 3 : 2);
                            if (dist.TryGetValue(j, out var old) && old <= nd) continue;
                            dist[j] = nd;
                            while (buckets.Count <= nd) buckets.Add(null);
                            (buckets[nd] ?? (buckets[nd] = new List<int>())).Add(j);
                        }
                }
                buckets[d] = null;
            }
            return dist;
        }

        /// <summary>The heatmap's gray of a fraction: dark = deep (0 at the deepest), 255 = the face (owner, 2026-12-15).</summary>
        public static byte Gray(double f) => (byte)Math.Round(255 * (1 - Math.Min(1, Math.Max(0, f))));

        /// <summary>The fraction of a heatmap gray (as <see cref="Gray"/> reads back).</summary>
        public static double FractionOf(int gray) => 1 - Math.Min(255, Math.Max(0, gray)) / 255.0;

        /// <summary>
        /// Blast stage k (1..n) of the depths: where a pass of the stencil is open. Stage 1 is every area; stage k the parts
        /// deeper than (k - 1) / n of the deepest. Each pass sinks what is open one n-th more, so a pixel ends at the depth of
        /// the stages it is in (its depth rounded up to the next n-th).
        /// </summary>
        public static bool[] Stage(float[] f, int[] labels, int k, int n)
        {
            var o = new bool[f.Length];
            double cut = (double)(k - 1) / Math.Max(1, n);
            for (int i = 0; i < f.Length; i++)
            {
                bool inArea = labels == null ? f[i] > 1e-6 : labels[i] > 0;
                o[i] = inArea && (k <= 1 || f[i] > cut + 1e-6);
            }
            return o;
        }

        /// <summary>How deep a pixel of fraction f ends after the stages (the stages it is in times one n-th).</summary>
        public static double Staged(double f, int n)
        {
            n = Math.Max(1, n);
            int m = 0;
            for (int k = 1; k <= n; k++) if (k == 1 ? f > 1e-6 : f > (double)(k - 1) / n + 1e-6) m++;
            return (double)m / n;
        }

        // ------------------------------------------------------------------ outlines of a pixel mask

        /// <summary>
        /// The outlines of the pixels set in <paramref name="inside"/>: closed loops along the pixel edges (corner points,
        /// x right, y down, in pixels), each loop once with no point repeated at its end, simplified to within
        /// <paramref name="tolerance"/> pixels (Douglas-Peucker). A hole is a loop of its own (the shape is filled by
        /// alternate rule). A pixel touching another only at a corner is apart from it.
        /// </summary>
        public static List<List<double[]>> Outlines(bool[] inside, int w, int h, double tolerance = 0.75)
        {
            // each boundary edge, directed with the inside on its right (y down): from corner to corner
            var next = new Dictionary<long, List<long>>();
            long C(int x, int y) => (long)y * (w + 1) + x;
            bool In(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && inside[y * w + x];
            void Add(long a, long b) { if (!next.TryGetValue(a, out var l)) next[a] = l = new List<long>(1); l.Add(b); }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!inside[y * w + x]) continue;
                    if (!In(x, y - 1)) Add(C(x, y), C(x + 1, y));              // top: left to right
                    if (!In(x + 1, y)) Add(C(x + 1, y), C(x + 1, y + 1));      // right: down
                    if (!In(x, y + 1)) Add(C(x + 1, y + 1), C(x, y + 1));      // bottom: right to left
                    if (!In(x - 1, y)) Add(C(x, y + 1), C(x, y));              // left: up
                }
            var loops = new List<List<double[]>>();
            long W1 = w + 1;
            while (next.Count > 0)
            {
                var start = next.Keys.First();
                var pts = new List<long>();
                long cur = start, prev = -1;
                int guard = 0;
                while (guard++ < 4 * (w + 1) * (h + 1) + 8)
                {
                    pts.Add(cur);
                    if (!next.TryGetValue(cur, out var outs) || outs.Count == 0) break;
                    long go = outs[0];
                    if (outs.Count > 1 && prev >= 0)
                    {
                        // a corner where two pixels meet only at a point: turn right (keep the pixels apart)
                        go = Pick(prev, cur, outs, W1);
                    }
                    outs.Remove(go);
                    if (outs.Count == 0) next.Remove(cur);
                    prev = cur; cur = go;
                    if (cur == start) break;
                }
                if (pts.Count >= 3)
                {
                    var loop = pts.Select(p => new double[] { p % W1, p / W1 }).ToList();
                    loops.Add(Simplify(Straight(loop), tolerance));
                }
            }
            return loops.Where(l => l.Count >= 3).ToList();
        }

        // of the edges leaving cur, the one turning right of the way in (prev -> cur), y down
        private static long Pick(long prev, long cur, List<long> outs, long W1)
        {
            double ix = cur % W1 - prev % W1, iy = cur / W1 - prev / W1;
            long best = outs[0]; double bestTurn = double.MinValue;
            foreach (var o in outs)
            {
                double ox = o % W1 - cur % W1, oy = o / W1 - cur / W1;
                double cross = ix * oy - iy * ox;          // > 0: a right turn on a y-down picture
                if (cross > bestTurn) { bestTurn = cross; best = o; }
            }
            return best;
        }

        // the corner points where the outline turns (points along a straight run taken out)
        private static List<double[]> Straight(List<double[]> p)
        {
            var o = new List<double[]>();
            int n = p.Count;
            for (int i = 0; i < n; i++)
            {
                var a = p[(i - 1 + n) % n]; var b = p[i]; var c = p[(i + 1) % n];
                double cross = (b[0] - a[0]) * (c[1] - b[1]) - (b[1] - a[1]) * (c[0] - b[0]);
                if (Math.Abs(cross) > 1e-9) o.Add(b);
            }
            return o.Count >= 3 ? o : p;
        }

        /// <summary>A closed loop simplified (Douglas-Peucker, split at its two farthest points).</summary>
        public static List<double[]> Simplify(List<double[]> loop, double tol)
        {
            if (loop == null || loop.Count < 4 || tol <= 0) return loop;
            int far = 0; double best = -1;
            for (int i = 1; i < loop.Count; i++) { double d = D2(loop[0], loop[i]); if (d > best) { best = d; far = i; } }
            var a = loop.GetRange(0, far + 1);
            var b = loop.GetRange(far, loop.Count - far); b.Add(loop[0]);
            var ra = Dp(a, tol); var rb = Dp(b, tol);
            var o = new List<double[]>(ra);
            o.AddRange(rb.Skip(1).Take(rb.Count - 2));
            return o.Count >= 3 ? o : loop;
        }

        private static List<double[]> Dp(List<double[]> p, double tol)
        {
            if (p.Count < 3) return new List<double[]>(p);
            var keep = new bool[p.Count]; keep[0] = keep[p.Count - 1] = true;
            var st = new Stack<(int, int)>(); st.Push((0, p.Count - 1));
            while (st.Count > 0)
            {
                var (s, e) = st.Pop();
                double md = -1; int mi = -1;
                for (int i = s + 1; i < e; i++) { double d = SegDist(p[i], p[s], p[e]); if (d > md) { md = d; mi = i; } }
                if (mi >= 0 && md > tol) { keep[mi] = true; st.Push((s, mi)); st.Push((mi, e)); }
            }
            return p.Where((_, i) => keep[i]).ToList();
        }

        private static double D2(double[] a, double[] b) => (a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]);
        private static double SegDist(double[] p, double[] a, double[] b)
        {
            double dx = b[0] - a[0], dy = b[1] - a[1], l2 = dx * dx + dy * dy;
            if (l2 < 1e-12) return Math.Sqrt(D2(p, a));
            double t = Math.Max(0, Math.Min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / l2));
            double x = a[0] + t * dx, y = a[1] + t * dy;
            return Math.Sqrt((p[0] - x) * (p[0] - x) + (p[1] - y) * (p[1] - y));
        }

        /// <summary>The area a loop encloses (pixels; the sign says its turn).</summary>
        public static double Area(List<double[]> loop)
        {
            double s = 0;
            for (int i = 0; i < loop.Count; i++) { var a = loop[i]; var b = loop[(i + 1) % loop.Count]; s += a[0] * b[1] - b[0] * a[1]; }
            return s / 2;
        }

        // ------------------------------------------------------------------ the colour code of an area in its picture

        /// <summary>The fill an area is given in the picture its areas are read from (area index 1..3375): red, green and blue
        /// in steps of 16 from 16, so a colour a little off still reads as the same area.</summary>
        public static int[] CodeColor(int index)
        {
            int i = Math.Max(1, index) - 1;
            return new[] { (i % 15 + 1) * 16, ((i / 15) % 15 + 1) * 16, ((i / 225) % 15 + 1) * 16 };
        }

        public const int MaxCodes = 15 * 15 * 15;

        /// <summary>The area index of a picture's colour (0: none, also any colour with a channel under 8).</summary>
        public static int CodeOf(int r, int g, int b)
        {
            int R = (int)Math.Round(r / 16.0), G = (int)Math.Round(g / 16.0), B = (int)Math.Round(b / 16.0);
            if (R < 1 || G < 1 || B < 1 || R > 15 || G > 15 || B > 15) return 0;
            return (R - 1) + (G - 1) * 15 + (B - 1) * 225 + 1;
        }
    }
}
