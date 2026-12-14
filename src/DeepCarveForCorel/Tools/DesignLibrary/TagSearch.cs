using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// One tag of the design library's taxonomy (library-contract.md, "Tags"): <c>{ id, name, parents: [id...], words: [...] }</c>.
    /// A tag may have several parents (crosses: religious); the taxonomy has no cycles, but a cycle in the data is never
    /// followed twice.
    /// </summary>
    internal sealed class LibraryTag
    {
        public string Id = "";
        public string Name = "";
        public List<string> Parents = new List<string>();
        public List<string> Words = new List<string>();
    }

    /// <summary>The tags of the kept catalogue by id, with their ancestors and children.</summary>
    internal sealed class TagSet
    {
        private readonly Dictionary<string, LibraryTag> _byId = new Dictionary<string, LibraryTag>(StringComparer.Ordinal);

        internal IEnumerable<LibraryTag> All => _byId.Values;

        internal LibraryTag this[string id] => id != null && _byId.TryGetValue(id, out var t) ? t : null;

        internal TagSet(IEnumerable<LibraryTag> tags)
        {
            foreach (var t in tags ?? Enumerable.Empty<LibraryTag>())
                if (t != null && !string.IsNullOrWhiteSpace(t.Id) && !_byId.ContainsKey(t.Id)) _byId[t.Id] = t;
        }

        /// <summary>The catalogue's <c>tags</c> array (missing or odd entries left out; an empty set when there is none).</summary>
        internal static TagSet From(JArray tags)
        {
            var list = new List<LibraryTag>();
            foreach (var o in (tags ?? new JArray()).OfType<JObject>())
            {
                var id = ((string)o["id"] ?? "").Trim();
                if (id.Length == 0) continue;
                list.Add(new LibraryTag
                {
                    Id = id,
                    Name = ((string)o["name"] ?? "").Trim() is var n && n.Length > 0 ? n : id,
                    Parents = Strings(o["parents"]),
                    Words = Strings(o["words"]),
                });
            }
            return new TagSet(list);
        }

        private static List<string> Strings(JToken t) =>
            (t as JArray ?? new JArray()).Where(x => x.Type == JTokenType.String).Select(x => ((string)x).Trim()).Where(x => x.Length > 0).ToList();

        /// <summary>The tag itself and every ancestor (ids, each once). Unknown ids are kept as they are (no ancestors).</summary>
        internal List<string> WithAncestors(string id)
        {
            var seen = new List<string>();
            var todo = new Stack<string>();
            todo.Push(id);
            while (todo.Count > 0)
            {
                var x = todo.Pop();
                if (string.IsNullOrEmpty(x) || seen.Contains(x)) continue;
                seen.Add(x);
                var t = this[x];
                if (t != null) foreach (var p in t.Parents) todo.Push(p);
            }
            return seen;
        }

        /// <summary>The tags whose parents include <paramref name="id"/>.</summary>
        internal IEnumerable<LibraryTag> Children(string id) => _byId.Values.Where(t => t.Parents.Contains(id));

        /// <summary>A tag with no known parent (a top folder).</summary>
        internal bool IsTop(LibraryTag t) => t.Parents.All(p => this[p] == null);

        /// <summary>
        /// Every folder path of a tag, top first, as ids ("flowers/roses"): one path per way up to a top tag. A tag with two
        /// parents has two paths (religious/crosses and, say, symbols/crosses).
        /// </summary>
        internal List<List<string>> Paths(string id)
        {
            var result = new List<List<string>>();
            void Walk(string at, List<string> below)
            {
                if (below.Contains(at)) return;                  // a cycle in the data
                var path = new List<string> { at };
                path.AddRange(below);
                var t = this[at];
                var parents = t == null ? new List<string>() : t.Parents.Where(p => this[p] != null).ToList();
                if (parents.Count == 0) { result.Add(path); return; }
                foreach (var p in parents) Walk(p, path);
            }
            Walk(id, new List<string>());
            return result;
        }
    }

    /// <summary>
    /// The design library's search and folder rules (library-contract.md, "Search"; the same rules as the website's
    /// lib/assets/search.js):
    /// 1. lowercase, split on anything not a letter or digit, drop the stop words (a an and the with of in on for to &amp;);
    /// 2. singularize each word (ies-&gt;y, sses-&gt;ss, xes-&gt;x, ches-&gt;ch, shes-&gt;sh, else a trailing s dropped when the word is
    ///    longer than 3 and does not end in ss, us or is);
    /// 3. an item's words: its name's words, plus for every tag on it and every ancestor of that tag the tag's id, name and
    ///    words (all singularized);
    /// 4. it matches when EVERY query word equals one of its words or is a prefix (3 letters or more) of one;
    /// 5. ranked: all words matched in the name first, then by name.
    /// Folders: an item is under every tag it has, at each of that tag's folder paths (Flowers / Roses).
    /// </summary>
    internal static class TagSearch
    {
        internal static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.Ordinal)
            { "a", "an", "and", "the", "with", "of", "in", "on", "for", "to", "&" };

        /// <summary>The searchable words of a text, rules 1 and 2.</summary>
        internal static List<string> Words(string text)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            void Flush()
            {
                if (sb.Length == 0) return;
                var w = sb.ToString();
                sb.Clear();
                if (StopWords.Contains(w)) return;
                list.Add(Singular(w));
            }
            foreach (var ch in (text ?? "").ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(ch);
                else Flush();
            }
            Flush();
            return list;
        }

        /// <summary>Rule 2: one lowercase word made singular.</summary>
        internal static string Singular(string w)
        {
            w = w ?? "";
            if (w.EndsWith("ies", StringComparison.Ordinal)) return w.Substring(0, w.Length - 3) + "y";
            if (w.EndsWith("sses", StringComparison.Ordinal)) return w.Substring(0, w.Length - 2);
            if (w.EndsWith("xes", StringComparison.Ordinal) || w.EndsWith("ches", StringComparison.Ordinal) || w.EndsWith("shes", StringComparison.Ordinal))
                return w.Substring(0, w.Length - 2);
            if (w.Length > 3 && w.EndsWith("s", StringComparison.Ordinal)
                && !w.EndsWith("ss", StringComparison.Ordinal) && !w.EndsWith("us", StringComparison.Ordinal) && !w.EndsWith("is", StringComparison.Ordinal))
                return w.Substring(0, w.Length - 1);
            return w;
        }

        /// <summary>Rule 3: the words an item is found by.</summary>
        internal static HashSet<string> ItemWords(string name, IEnumerable<string> tagIds, TagSet tags)
        {
            var words = new HashSet<string>(Words(name), StringComparer.Ordinal);
            foreach (var id in tagIds ?? Enumerable.Empty<string>())
            {
                foreach (var x in tags.WithAncestors(id))
                {
                    words.UnionWith(Words(x));
                    var t = tags[x];
                    if (t == null) continue;
                    words.UnionWith(Words(t.Name));
                    foreach (var s in t.Words) words.UnionWith(Words(s));
                }
            }
            return words;
        }

        /// <summary>Rule 4 for one query word.</summary>
        internal static bool WordMatches(string q, IEnumerable<string> words) =>
            words.Any(w => w == q || (q.Length >= 3 && w.StartsWith(q, StringComparison.Ordinal)));

        /// <summary>Rule 4: every query word found (an empty query matches everything).</summary>
        internal static bool Matches(IList<string> query, ICollection<string> words) => query.All(q => WordMatches(q, words));

        /// <summary>
        /// The items that match <paramref name="query"/>, ranked (rule 5): every word found in the name first, then by name.
        /// An empty query gives every item, by name.
        /// </summary>
        internal static List<T> Search<T>(IEnumerable<T> items, string query, Func<T, string> nameOf, Func<T, IEnumerable<string>> tagsOf, TagSet tags)
        {
            var q = Words(query);
            var hits = new List<(T Item, bool InName, string Name)>();
            foreach (var it in items ?? Enumerable.Empty<T>())
            {
                var name = nameOf(it) ?? "";
                if (!Matches(q, ItemWords(name, tagsOf(it), tags))) continue;
                var nameWords = Words(name);
                hits.Add((it, q.Count > 0 && Matches(q, nameWords), name));
            }
            return hits.OrderBy(h => h.InName ? 0 : 1).ThenBy(h => h.Name, StringComparer.OrdinalIgnoreCase).Select(h => h.Item).ToList();
        }

        /// <summary>
        /// The folder paths ("religious/crosses") an item is filed under: every path of every tag it has, and every
        /// path's ancestors ("religious"), each once.
        /// </summary>
        internal static HashSet<string> FolderKeys(IEnumerable<string> tagIds, TagSet tags)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in tagIds ?? Enumerable.Empty<string>())
                foreach (var path in tags.Paths(id))
                    for (int n = 1; n <= path.Count; n++) keys.Add(string.Join("/", path.Take(n)));
            return keys;
        }

        /// <summary>One folder of the tree: its path of ids, its tag's name, how deep it is, how many items are under it.</summary>
        internal sealed class Folder
        {
            public string Path;
            public string Name;
            public int Depth;
            public int Count;
        }

        /// <summary>
        /// The folder tree, depth first, top folders and children by name: every path of every tag (a tag with two parents
        /// shows under both), with how many of <paramref name="itemTags"/> are under each. Folders with nothing under them
        /// are left out when <paramref name="hideEmpty"/>.
        /// </summary>
        internal static List<Folder> Folders(TagSet tags, IEnumerable<IEnumerable<string>> itemTags, bool hideEmpty)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var t in itemTags ?? Enumerable.Empty<IEnumerable<string>>())
                foreach (var k in FolderKeys(t, tags)) counts[k] = counts.TryGetValue(k, out var c) ? c + 1 : 1;
            var list = new List<Folder>();
            void Walk(LibraryTag t, string prefix, int depth, HashSet<string> up)
            {
                if (up.Contains(t.Id)) return;
                var path = prefix.Length == 0 ? t.Id : prefix + "/" + t.Id;
                counts.TryGetValue(path, out var n);
                if (hideEmpty && n == 0) return;
                list.Add(new Folder { Path = path, Name = t.Name, Depth = depth, Count = n });
                var next = new HashSet<string>(up) { t.Id };
                foreach (var c in tags.Children(t.Id).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)) Walk(c, path, depth + 1, next);
            }
            foreach (var top in tags.All.Where(tags.IsTop).OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)) Walk(top, "", 0, new HashSet<string>());
            return list;
        }

        /// <summary>True when an item with these tags is in the folder <paramref name="path"/> ("" = all).</summary>
        internal static bool InFolder(string path, IEnumerable<string> tagIds, TagSet tags) =>
            string.IsNullOrEmpty(path) || FolderKeys(tagIds, tags).Contains(path);

        /// <summary>A folder path's names ("Flowers / Roses").</summary>
        internal static string PathName(string path, TagSet tags) =>
            string.Join(" / ", (path ?? "").Split('/').Where(x => x.Length > 0).Select(x => tags[x]?.Name ?? x));
    }
}
