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
    }
}
