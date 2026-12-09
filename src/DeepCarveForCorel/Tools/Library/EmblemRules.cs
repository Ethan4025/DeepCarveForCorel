using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The pure rules of Compound emblems and Uncompound emblems (docs\Emblem-Editor-Plan.md sections 3, 4 and 11.3;
    /// round 2, 2026-12-09). No CorelDRAW here, so EmblemSelfTest runs all of it in the build check:
    ///   - <see cref="Sort"/>: the emblems bottom to top, in the drawing's own stacking order;
    ///   - <see cref="Clusters"/>: which emblems touch (owner Q4, 2026-12-08: compound the ones that touch, leave the rest);
    ///   - <see cref="WriteOrder"/> / <see cref="ReadOrder"/>: where each hidden original came from (layer and neighbour);
    ///   - the neighbour ("anchor") tag, which can name more than one original;
    ///   - the words of the DeepCarve window's Compound / Uncompound block.
    ///   - round 4 (2026-12-09): the size question, the server fault code, and the ONE question before Uncompound
    ///     (effects on the piece, edits inside it: <see cref="UncompoundQuestion"/>).
    /// Nothing here throws on bad input: it answers null, empty or a plain problem sentence.
    /// </summary>
    internal static class EmblemRules
    {
        // ------------------------------------------------------------------ order (bottom to top)

        /// <summary>
        /// The positions of <paramref name="items"/> from the bottom one to the top one: the lowest layer first (Layer = the
        /// rank from ArrangeShapes.LayersBottomUp, 0 = the bottom layer), and on one layer the back one first (CorelDRAW's
        /// ZOrder 1 is the front, so a bigger Z is further back). Ties keep the selection order (Pick). Same rule as
        /// SbDraw's part order. Null or empty: an empty list.
        /// </summary>
        internal static List<int> Sort(IList<(int Layer, int Z, int Pick)> items)
        {
            if (items == null || items.Count == 0) return new List<int>();
            return Enumerable.Range(0, items.Count)
                .OrderBy(i => items[i].Layer)
                .ThenByDescending(i => items[i].Z)
                .ThenBy(i => items[i].Pick)
                .ThenBy(i => i)
                .ToList();
        }

        // ------------------------------------------------------------------ which emblems touch

        /// <summary>
        /// Every group of emblems that touch each other (directly or through others), each sorted, the biggest first.
        /// <paramref name="n"/> emblems are numbered 0..n-1 (bottom to top); <paramref name="links"/> are the pairs that touch.
        /// Links naming a number outside 0..n-1, or an emblem with itself, are ignored. Equal sizes: the group holding the
        /// higher (top) emblem comes first, so a tie keeps the emblem the user put on top.
        /// </summary>
        internal static List<List<int>> AllClusters(int n, IList<(int, int)> links)
        {
            var result = new List<List<int>>();
            if (n <= 0) return result;
            var parent = Enumerable.Range(0, n).ToArray();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            foreach (var (a, b) in links ?? new List<(int, int)>())
            {
                if (a < 0 || b < 0 || a >= n || b >= n || a == b) continue;
                int ra = Find(a), rb = Find(b);
                if (ra != rb) parent[ra] = rb;
            }
            return Enumerable.Range(0, n).GroupBy(Find)
                .Select(g => g.OrderBy(i => i).ToList())
                .OrderByDescending(c => c.Count).ThenByDescending(c => c.Last())
                .ToList();
        }

        /// <summary>The biggest group of emblems that touch (see <see cref="AllClusters"/>); empty when n is 0.</summary>
        internal static List<int> Clusters(int n, IList<(int, int)> links)
        {
            var all = AllClusters(n, links);
            return all.Count == 0 ? new List<int>() : all[0];
        }

        /// <summary>True when two boxes (left, bottom, right, top) meet or touch, with <paramref name="slack"/> inches to spare.</summary>
        internal static bool BoxesMeet((double L, double B, double R, double T) a, (double L, double B, double R, double T) b, double slack = 0.0005)
            => a.L <= b.R + slack && b.L <= a.R + slack && a.B <= b.T + slack && b.B <= a.T + slack;

        // ------------------------------------------------------------------ the order tag

        /// <summary>One hidden original's record: the layer it came from and whether a neighbour in front of it carries
        /// its anchor tag (false = it was at the front of its layer).</summary>
        internal struct OrderEntry
        {
            public string Layer;
            public bool Anchor;
            public OrderEntry(string layer, bool anchor) { Layer = layer; Anchor = anchor; }
        }

        private static string Escape(string s)
        {
            var b = new StringBuilder();
            foreach (var c in s ?? "")
            {
                if (c == '\\' || c == '|' || c == ';') b.Append('\\');
                b.Append(c);
            }
            return b.ToString();
        }

        /// <summary>
        /// The "DeepCarveEmblemOrder" tag: one entry per original, bottom to top, written as "layer|anchor" (anchor "1" or
        /// "0") and joined by ";". A backslash, bar or semicolon in a layer name is written with a backslash before it.
        /// </summary>
        internal static string WriteOrder(IList<OrderEntry> list)
        {
            if (list == null) return "";
            return string.Join(";", list.Select(e => Escape(e.Layer) + "|" + (e.Anchor ? "1" : "0")));
        }

        /// <summary>
        /// Reads the order tag back. Null, with a plain sentence in <paramref name="problem"/>, when it is missing, damaged
        /// or does not list exactly <paramref name="childCount"/> originals. Never throws.
        /// </summary>
        internal static List<OrderEntry> ReadOrder(string text, int childCount, out string problem)
        {
            problem = null;
            if (string.IsNullOrEmpty(text))
            {
                problem = "the piece has no record of where its emblems came from";
                return null;
            }
            // split on the bars and semicolons that are not escaped
            var entries = new List<List<string>>();
            var fields = new List<string>();
            var cur = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\\')
                {
                    if (i + 1 >= text.Length) { problem = "the record of where its emblems came from is damaged"; return null; }
                    cur.Append(text[++i]);
                }
                else if (c == '|') { fields.Add(cur.ToString()); cur.Clear(); }
                else if (c == ';') { fields.Add(cur.ToString()); cur.Clear(); entries.Add(fields); fields = new List<string>(); }
                else cur.Append(c);
            }
            fields.Add(cur.ToString());
            entries.Add(fields);

            var list = new List<OrderEntry>();
            foreach (var f in entries)
            {
                if (f.Count != 2 || (f[1] != "0" && f[1] != "1"))
                {
                    problem = "the record of where its emblems came from is damaged";
                    return null;
                }
                list.Add(new OrderEntry(f[0], f[1] == "1"));
            }
            if (list.Count != childCount)
            {
                problem = "the record lists " + Count(list.Count, "emblem") + ", but the piece holds " + Count(childCount, "hidden original");
                return null;
            }
            return list;
        }

        /// <summary>The only "DeepCarveEmblemVersion" this DeepCarve reads.</summary>
        internal const string Version = "1";

        /// <summary>Null when this DeepCarve can take the piece apart; else a plain sentence (a newer format, or no version).</summary>
        internal static string VersionProblem(string version)
        {
            if (version == Version) return null;
            if (string.IsNullOrEmpty(version)) return "the piece does not say which DeepCarve made it";
            return "the piece was compounded by a newer DeepCarve (format " + version.Trim() + "). Update DeepCarve, then uncompound it";
        }

        // ------------------------------------------------------------------ the neighbour (anchor) tag

        /// <summary>One anchor token: "&lt;set id&gt;:&lt;n&gt;" (n = the original's position, bottom to top).</summary>
        internal static string AnchorToken(string setId, int n) => (setId ?? "") + ":" + n.ToString(CultureInfo.InvariantCulture);

        private static List<string> Tokens(string tag) =>
            (tag ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        /// <summary>
        /// The "DeepCarveEmblemAnchor" tag with one more token. One neighbour can be in front of several originals (two
        /// emblems stacked straight behind the same shape) or of originals of two pieces, so the tag holds tokens split by
        /// spaces; a single token is exactly "&lt;set id&gt;:&lt;n&gt;" as the build spec names it. A token already there is not added twice.
        /// </summary>
        internal static string AddAnchor(string tag, string setId, int n)
        {
            var list = Tokens(tag);
            var t = AnchorToken(setId, n);
            if (!list.Contains(t)) list.Add(t);
            return string.Join(" ", list);
        }

        /// <summary>True when the tag holds this piece's token for original <paramref name="n"/>.</summary>
        internal static bool HasAnchor(string tag, string setId, int n) => !string.IsNullOrEmpty(setId) && Tokens(tag).Contains(AnchorToken(setId, n));

        /// <summary>The tag without this token; null when nothing is left (so the tag is removed).</summary>
        internal static string RemoveAnchor(string tag, string setId, int n)
        {
            var t = AnchorToken(setId, n);
            var list = Tokens(tag).Where(x => x != t).ToList();
            return list.Count == 0 ? null : string.Join(" ", list);
        }

        /// <summary>The tag without ANY token of this piece (used when a piece's record is damaged, so its places can't be
        /// used: every neighbour of the piece is cleaned up). Null when nothing is left. Review fix, 2026-12-09.</summary>
        internal static string RemoveSet(string tag, string setId)
        {
            if (string.IsNullOrEmpty(setId)) return string.IsNullOrEmpty(tag) ? null : tag;
            var prefix = setId + ":";
            var list = Tokens(tag).Where(x => !x.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            return list.Count == 0 ? null : string.Join(" ", list);
        }

        // ------------------------------------------------------------------ the originals that were hidden

        /// <summary>
        /// The "DeepCarveEmblemHidden" tag: the positions (bottom to top) of the originals that were hidden before Compound,
        /// split by spaces, so Uncompound gives them back hidden (the originals come back exactly). Null when none were
        /// hidden. Review fix, 2026-12-09.
        /// </summary>
        internal static string WriteHidden(IEnumerable<int> positions)
        {
            var list = (positions ?? Enumerable.Empty<int>()).Where(n => n >= 0).Distinct().OrderBy(n => n)
                .Select(n => n.ToString(CultureInfo.InvariantCulture)).ToList();
            return list.Count == 0 ? null : string.Join(" ", list);
        }

        /// <summary>The positions in a "DeepCarveEmblemHidden" tag. Never throws; anything unreadable is skipped.</summary>
        internal static HashSet<int> ReadHidden(string tag)
        {
            var set = new HashSet<int>();
            foreach (var t in Tokens(tag))
                if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) set.Add(n);
            return set;
        }

        // ------------------------------------------------------------------ the DeepCarve window's block

        /// <summary>What the DeepCarve window's Emblems block shows for a selection (round 2; round 5 moves it into the
        /// Emblem tab).</summary>
        internal sealed class WindowWords
        {
            public int members, sets;
            public bool canCompound, canUncompound;
            /// <summary>True when a selected piece has a paint of its own: only then are the two paint choices shown
            /// (review, 2026-12-09: a piece has no paint until round 5, so the choice would only confuse).</summary>
            public bool paint;
            public string why;
        }

        /// <summary>
        /// The block for <paramref name="members"/> emblems (a built panel counts once) and <paramref name="sets"/>
        /// compounded pieces (or hidden originals left by a hand ungroup). Null when neither is selected: no block.
        /// Owner, 2026-12-08 (revision 4): Compound is offered for 2 or more emblems or panels; Uncompound on a compounded piece.
        /// Whether they touch is checked by Compound itself (too slow for every click).
        /// </summary>
        internal static WindowWords Window(int members, int sets, int paintedSets = 0)
        {
            if (members <= 0 && sets <= 0) return null;
            var w = new WindowWords { members = Math.Max(0, members), sets = Math.Max(0, sets) };
            w.paint = w.sets > 0 && paintedSets > 0;
            w.canUncompound = w.sets > 0;
            w.canCompound = w.members >= 2 && w.sets == 0;
            if (!w.canCompound)
                w.why = w.sets > 0 && w.members > 0 ? "Uncompound the compounded piece first, then compound all of them together."
                      : w.sets > 0 ? null
                      : "Select two or more emblems or panels to compound them.";
            return w;
        }

        // ------------------------------------------------------------------ cutting (round 3, 2-D twin of EmblemClip)

        /// <summary>Pieces shorter than this (inches) left over from cutting are dropped (plan section 7, seam accuracy).</summary>
        internal const double MinPiece = 0.01;

        /// <summary>
        /// What happens to a piece of an emblem's own outer edge (plan 3 step 12; round 3, 2026-12-09):
        /// Drop = under a higher emblem; Seam = it runs across a lower emblem, kept as a line of the piece (the seam the
        /// owner wants); Outer = outside every other emblem, so the joined outer line draws it once (owner, 2026-12-08:
        /// no gap and no line drawn twice).
        /// </summary>
        internal enum Edge { Drop, Seam, Outer }

        /// <summary>How close (inches, in x and in y) two crossings must be to count as the same place on a line.</summary>
        internal const double SamePlace = 1e-5;

        /// <summary>
        /// True when (x, y) is already in <paramref name="used"/> (within <see cref="SamePlace"/> in x and y). A line is split
        /// once at a place it crosses twice (where two edges meet). Review fix, 2026-12-09: crossings are told apart by
        /// their point, never by CorelDRAW's offset, which counts only within one segment of the line.
        /// </summary>
        internal static bool SamePoint(IEnumerable<(double X, double Y)> used, double x, double y) =>
            used != null && used.Any(p => Math.Abs(p.X - x) <= SamePlace && Math.Abs(p.Y - y) <= SamePlace);

        /// <summary>The edge rule on its two facts: under a higher emblem wins, then across a lower one, else outer.</summary>
        internal static Edge SortEdge(bool underHigher, bool acrossLower) =>
            underHigher ? Edge.Drop : acrossLower ? Edge.Seam : Edge.Outer;

        /// <summary>
        /// <see cref="SortEdge(bool, bool)"/> on plain polygons: the piece's midpoint (half way along it) inside any
        /// <paramref name="cover"/> polygon (the higher emblems) is Drop, else inside any <paramref name="below"/> polygon
        /// (the lower emblems) is Seam, else Outer. Null lists count as empty.
        /// </summary>
        internal static Edge SortEdge(IList<(double X, double Y)> piece, IList<IList<(double X, double Y)>> cover, IList<IList<(double X, double Y)>> below)
        {
            var m = PointAlong(piece, Length(piece) / 2);
            bool In(IList<IList<(double X, double Y)>> polys) => polys != null && polys.Any(p => Inside(p, m.X, m.Y));
            return SortEdge(In(cover), In(below));
        }

        /// <summary>
        /// Line cutting on plain numbers, the same rule the CorelDRAW side uses (plan 3 step 9): the polyline
        /// <paramref name="points"/> is split at every place it crosses the edge of <paramref name="polygon"/>, and the
        /// pieces whose midpoint (half way along the piece) is outside the polygon are kept. Pieces shorter than
        /// <paramref name="minLength"/> are dropped. A line that never crosses is kept whole when it is outside. Never
        /// throws; null or too-short input gives an empty list.
        /// </summary>
        internal static List<List<(double X, double Y)>> ClipPolyline(IList<(double X, double Y)> points, IList<(double X, double Y)> polygon, double minLength = MinPiece)
        {
            var result = new List<List<(double X, double Y)>>();
            if (points == null || points.Count < 2) return result;
            var poly = polygon ?? new List<(double X, double Y)>();
            // every vertex plus every crossing, in order along the line; a crossing starts a new piece
            var pieces = new List<List<(double X, double Y)>>();
            var cur = new List<(double X, double Y)> { points[0] };
            for (int i = 0; i + 1 < points.Count; i++)
            {
                var a = points[i];
                var b = points[i + 1];
                var hits = new List<double>();
                for (int k = 0; k < poly.Count && poly.Count >= 3; k++)
                {
                    var t = Cross(a, b, poly[k], poly[(k + 1) % poly.Count]);
                    if (t != null && t.Value > 1e-12 && t.Value < 1 - 1e-12) hits.Add(t.Value);
                }
                hits.Sort();
                double last = -1;
                foreach (var t in hits)
                {
                    if (t - last < 1e-12) continue;   // a crossing through a polygon corner is counted once
                    last = t;
                    var p = (a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
                    cur.Add(p);
                    pieces.Add(cur);
                    cur = new List<(double X, double Y)> { p };
                }
                cur.Add(b);
            }
            pieces.Add(cur);
            foreach (var piece in pieces)
            {
                double len = Length(piece);
                if (len < minLength && pieces.Count > 1) continue;
                var m = PointAlong(piece, len / 2);
                if (poly.Count >= 3 && Inside(poly, m.X, m.Y)) continue;
                result.Add(piece);
            }
            return result;
        }

        /// <summary>The length of a polyline (0 for null or one point).</summary>
        internal static double Length(IList<(double X, double Y)> pts)
        {
            double n = 0;
            if (pts == null) return 0;
            for (int i = 0; i + 1 < pts.Count; i++) n += Dist(pts[i], pts[i + 1]);
            return n;
        }

        private static double Dist((double X, double Y) a, (double X, double Y) b) =>
            Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        /// <summary>The point <paramref name="at"/> inches along a polyline (clamped to its ends).</summary>
        internal static (double X, double Y) PointAlong(IList<(double X, double Y)> pts, double at)
        {
            if (pts == null || pts.Count == 0) return (0, 0);
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                double d = Dist(pts[i], pts[i + 1]);
                if (at <= d && d > 0)
                {
                    double t = at / d;
                    return (pts[i].X + (pts[i + 1].X - pts[i].X) * t, pts[i].Y + (pts[i + 1].Y - pts[i].Y) * t);
                }
                at -= d;
            }
            return pts[pts.Count - 1];
        }

        /// <summary>Even-odd point in polygon (the polygon's last point joins its first).</summary>
        internal static bool Inside(IList<(double X, double Y)> poly, double x, double y)
        {
            if (poly == null || poly.Count < 3) return false;
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var a = poly[i];
                var b = poly[j];
                if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        /// <summary>Where segment a-b crosses segment c-d, as the fraction along a-b; null when they don't cross
        /// (parallel lines are taken as not crossing).</summary>
        private static double? Cross((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d)
        {
            double rx = b.X - a.X, ry = b.Y - a.Y, sx = d.X - c.X, sy = d.Y - c.Y;
            double den = rx * sy - ry * sx;
            if (Math.Abs(den) < 1e-15) return null;
            double t = ((c.X - a.X) * sy - (c.Y - a.Y) * sx) / den;
            double u = ((c.X - a.X) * ry - (c.Y - a.Y) * rx) / den;
            if (t < 0 || t > 1 || u < 0 || u > 1) return null;
            return t;
        }

        /// <summary>
        /// The warning for emblems whose lines could not be cut or joined (round 3; task 2026-12-09: say what could not be
        /// joined), or null. Each entry is one plain sentence; repeats are said once.
        /// </summary>
        internal static string Warnings(IEnumerable<string> lines)
        {
            var list = (lines ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            return list.Count == 0 ? null : string.Join("\n", list);
        }

        // ------------------------------------------------------------------ words

        internal static string Count(int n, string one, string many = null) =>
            n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many ?? one + "s");

        /// <summary>"the cross", "the cross and the rose", "the cross, the rose and Panel 2" for left-out emblems.</summary>
        internal static string Names(IList<string> names)
        {
            var list = (names ?? new List<string>()).Select(x => string.IsNullOrWhiteSpace(x) ? "one emblem" : "\"" + x.Trim() + "\"").ToList();
            if (list.Count == 0) return "";
            if (list.Count == 1) return list[0];
            return string.Join(", ", list.Take(list.Count - 1)) + " and " + list[list.Count - 1];
        }

        /// <summary>
        /// The message for emblems that do not touch the others and were left out (owner Q4, 2026-12-08), or null when none
        /// was. One: "\"Cross\" does not touch the others, so it was left out."
        /// </summary>
        internal static string LeftOutWords(IList<string> names)
        {
            if (names == null || names.Count == 0) return null;
            var who = Names(names);
            who = char.ToUpperInvariant(who[0]) + who.Substring(1);
            return who +(names.Count == 1 ? " does not touch the others, so it was left out." : " do not touch the others, so they were left out.");
        }

        // ------------------------------------------------------------------ round 4 (2026-12-09): size, faults, Uncompound checks

        /// <summary>Above this many lines (leaf shapes) Compound asks first (plan 3 step 19, 11.5).</summary>
        internal const int BigLeaves = 5000;
        /// <summary>Above this many points (nodes) Compound asks first (plan 3 step 19, 11.5).</summary>
        internal const long BigNodes = 200000;

        /// <summary>True when the emblems are so detailed that Compound asks before it starts (big traced art).</summary>
        internal static bool TooBig(int leaves, long nodes) => leaves > BigLeaves || nodes > BigNodes;

        /// <summary>The size question (plan 3 step 19, in the owner's plain words).</summary>
        internal static string BigWords(int leaves, long nodes) =>
            "These emblems are very detailed (" + Math.Max(0, leaves).ToString("#,0", CultureInfo.InvariantCulture) + " lines, " +
            Math.Max(0, nodes).ToString("#,0", CultureInfo.InvariantCulture) + " points). Compounding them may take a minute or two, " +
            "and CorelDRAW can't be used while it works. Go ahead?";

        /// <summary>CorelDRAW's RPC_E_SERVERFAULT: a boolean (WeldEx) that failed while Optimization was on. It is tried
        /// once more with Optimization off (plan 3 step 21, as TextGeometry does for CreateExtrude).</summary>
        internal const int ServerFault = unchecked((int)0x80010105);

        internal static bool IsServerFault(int hresult) => hresult == ServerFault;

        /// <summary>
        /// "an envelope" for CorelDRAW's effect type name (cdrEffectType as text, "cdrEnvelope"), or null for a type that
        /// does not matter here. Used by the Uncompound check (plan 4 step 3): an effect on the compounded piece also acts on
        /// the hidden emblems inside it.
        /// </summary>
        internal static string EffectWord(string type)
        {
            var t = (type ?? "").Trim();
            if (t.StartsWith("cdr", StringComparison.Ordinal)) t = t.Substring(3);
            switch (t.ToLowerInvariant())
            {
                case "envelope": return "an envelope";
                case "perspective": return "a perspective";
                case "distortion": return "a distortion";
                case "contour": return "a contour";
                case "blend": return "a blend";
                case "extrude": return "an extrude";
                case "customeffect": return "a bevel";
                case "dropshadow": return "a drop shadow";
                case "innershadow": return "an inner shadow";
                case "lens": return "a lens";
                case "powerclip": return "a PowerClip";
                default: return t.Length == 0 || t.ToLowerInvariant() == "none" ? null : "an effect";
            }
        }

        /// <summary>
        /// True for an effect (an <see cref="EffectWord"/>) that only sits on top of the compounded piece and is lost when it
        /// is taken apart, the emblems unchanged: a shadow, lens, contour, blend, extrude or bevel (review 2026-12-09). An
        /// envelope, perspective, distortion, PowerClip or unknown effect is false: it may change what comes back.
        /// </summary>
        internal static bool EffectLost(string word)
        {
            switch (word)
            {
                case "a drop shadow": case "an inner shadow": case "a lens": case "a contour":
                case "a blend": case "an extrude": case "a bevel":
                    return true;
                default: return false;
            }
        }

        /// <summary>
        /// True when the made parts were edited since Compound: the node counts now (<paramref name="now"/>, in the piece's
        /// child order, as <see cref="EmblemCompound.PartsCounts"/> writes them) differ from the DeepCarveEmblemParts tag. A
        /// part deleted or added counts too. A missing or unreadable tag can't tell, so it is false (no question). Moving,
        /// sizing and turning the whole piece never change node counts.
        /// </summary>
        internal static bool PartsEdited(string tag, IList<int> now)
        {
            if (string.IsNullOrWhiteSpace(tag)) return false;
            var was = new List<int>();
            foreach (var bit in tag.Split(';'))
            {
                if (!int.TryParse(bit.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n < 0) return false;
                was.Add(n);
            }
            now = now ?? new List<int>();
            if (was.Count != now.Count) return true;
            for (int i = 0; i < was.Count; i++) if (was[i] != now[i]) return true;
            return false;
        }

        /// <summary>
        /// True when a made part's line colour is not the piece's one paint any more (a colour put on by hand from
        /// CorelDRAW's palette; owner Q10, 2026-12-08: the whole piece has one paint). <paramref name="paintHex"/> null: the
        /// piece has no paint (round 5 writes it), nothing to compare. Line colours that can't be read (null) are skipped.
        /// </summary>
        internal static bool ColourEdited(string paintHex, IEnumerable<string> lineHexes)
        {
            var want = (paintHex ?? "").Trim().TrimStart('#').ToLowerInvariant();
            if (want.Length == 0 || lineHexes == null) return false;
            foreach (var h in lineHexes)
            {
                if (h == null) continue;
                if ((h.Trim().TrimStart('#').ToLowerInvariant()) != want) return true;
            }
            return false;
        }

        /// <summary>What one compounded piece showed before Uncompound (plan 4 step 3).</summary>
        internal sealed class PieceCheck
        {
            public string Name;                                  // the piece's name, or null
            public List<string> Effects = new List<string>();    // EffectWord of each effect on the piece
            public bool Edited;                                  // node counts or line colour changed
            public bool Damaged;                                 // the layer and place record can't be read
        }

        /// <summary>
        /// The ONE question Uncompound asks before anything is thrown away (plan 4 step 3, 11.5): effects on the piece,
        /// edits inside it, and a damaged record, for all the selected pieces together. Null when there is nothing to ask.
        /// No changes nothing.
        /// </summary>
        internal static string UncompoundQuestion(IList<PieceCheck> pieces)
        {
            if (pieces == null || pieces.Count == 0) return null;
            bool one = pieces.Count == 1;
            string Whose(PieceCheck p) => one ? "This piece" : (string.IsNullOrWhiteSpace(p.Name) ? "One of the pieces" : "The piece \"" + p.Name.Trim() + "\"");
            string Lower(PieceCheck p) { var w = Whose(p); return char.ToLowerInvariant(w[0]) + w.Substring(1); }
            var lines = new List<string>();
            foreach (var p in pieces)
            {
                if (p == null) continue;
                var fx = p.Effects.Where(e => !string.IsNullOrEmpty(e)).Distinct().ToList();
                // review 2026-12-09: a shadow, lens, contour and so on sits on top of the piece and is simply lost; only an
                // envelope, perspective or distortion (or an effect DeepCarve doesn't know) may reshape what is inside
                var change = fx.Where(e => !EffectLost(e)).ToList();
                var lost = fx.Where(EffectLost).ToList();
                if (change.Count > 0)
                    lines.Add(Whose(p) + " has " + (change.Count == 1 ? "an effect" : "effects") + " on it (" + Join(change) + "). " +
                              "The emblems inside it may come back changed by " + (change.Count == 1 ? "it" : "them") + ".");
                if (lost.Count > 0)
                    lines.Add(Whose(p) + " has " + Join(lost) + " on it. The emblems come back without " + (lost.Count == 1 ? "it" : "them") +
                              ": " + (lost.Count == 1 ? "it" : "they") + " will be lost.");
                if (p.Edited)
                    lines.Add(Whose(p) + " was edited after it was compounded. Uncompound brings back the emblems as they were, so those edits will be lost.");
                if (p.Damaged)
                    lines.Add("DeepCarve can't tell which layer and place each emblem came from in " + Lower(p) +
                              ". The emblems still come back, but they stay on the piece's layer, in front.");
            }
            if (lines.Count == 0) return null;
            return string.Join("\n\n", lines) + "\n\nGo ahead?";
        }

        private static string Join(IList<string> words)
        {
            if (words.Count == 1) return words[0];
            return string.Join(", ", words.Take(words.Count - 1)) + " and " + words[words.Count - 1];
        }

        // ------------------------------------------------------------------ round 5 (2026-12-09): plot weld key

        /// <summary>
        /// The Optimise ("weld same colour") key of a shape on the plot page (plan 9.7; round 5, 2026-12-09), so paint and
        /// the granite inside never change today's cut output. <paramref name="linePaintTag"/>: the shape's DeepCarveLinePaint
        /// tag, given only while the line still shows its paint; its line colour before the paint keys it ("c" + was).
        /// <paramref name="graniteTag"/>: the DeepCarveGranite tag of a granite frost panel piece (given only for those); it
        /// keys as its finish ("k" + K), as the frost shade did. Anything else, or a tag that can't be read: <paramref name="today"/>,
        /// the key PlotPage gives it today. Pure, never throws.
        /// </summary>
        internal static string PlotKey(string linePaintTag, string graniteTag, string today)
        {
            var lp = EmblemColours.ParseLinePaint(linePaintTag);
            if (lp?.Was != null) return "c" + lp.Was.ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(graniteTag))
            {
                try
                {
                    var o = Newtonsoft.Json.Linq.JObject.Parse(graniteTag);
                    var k = (int?)o["k"];
                    if (k != null && k.Value > 0 && k.Value < 100) return "k" + k.Value.ToString(CultureInfo.InvariantCulture);
                }
                catch { }
            }
            return today;
        }
    }
}
