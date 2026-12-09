using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>A font group: fonts that share the smallest letter height (script, line fonts, outline fonts...).</summary>
    internal sealed class FontGroup
    {
        public string Name;
        /// <summary>Parts of the CorelDRAW font name (any case); * stands for any run of characters, ? for one.</summary>
        public List<string> Match = new List<string>();
        /// <summary>The group's starting smallest letter height (in), until the shop sets it in Settings.</summary>
        public double Smallest;
        /// <summary>The Settings key of the group's smallest letter height.</summary>
        public string Key;
        public string Why;
    }

    /// <summary>
    /// Font groups (owner's decision L2, 2026-12-04): fonts that share the smallest letter height. The groups and their
    /// name patterns are in font-groups.json (the shop's copy Documents\DeepCarve\Lettering\font-groups.json, else the
    /// starter ui\data\font-groups.json, else the built-in list below); each group's smallest height is a setting
    /// (Settings > Lettering). When a font matches several groups, the group with the larger smallest height wins (safer
    /// for a minimum: "MLC Old English SR Outlined" gets the outline size); on a tie the most specific pattern wins.
    /// </summary>
    internal static class LetteringGroups
    {
        public const string FileName = "font-groups.json";
        private const string KeyPrefix = "lettering.group-min.";

        private static readonly object Gate = new object();
        private static string _cachedFile;
        private static DateTime _cachedStamp;
        private static List<FontGroup> _cached;
        private static DateTime _checkedAt;

        /// <summary>The built-in groups (used when no file can be read).</summary>
        internal static List<FontGroup> Builtin()
        {
            return new List<FontGroup>
            {
                Make("Line fonts", 0.375, "Just lines: they hold up small.", "Vermarco", "Elbreco"),
                Make("Roman and gothic", 0.5, null, "Roman", "Gothic", "Sans"),
                Make("Script", 0.75, "Thin lines.", "Script"),
                Make("Old English and detailed", 0.75, "Dots and fine details.", "Old English", "Lombardic", "Uncial"),
                Make("Outline, shadow and art", 1.0, null, "Outline", "Shadow", "Art-Line", "Rose Deco", "Frosted Bar"),
                Make("Broad and triple outline", 1.5, null, "Broad*Outline", "Triple*Outline", "Broad", "Triple"),
            };
        }

        private static FontGroup Make(string name, double smallest, string why, params string[] match) =>
            new FontGroup { Name = name, Smallest = smallest, Why = why, Match = match.ToList(), Key = KeyFor(name) };

        /// <summary>The Settings key for a group's smallest height, e.g. "lettering.group-min.line-fonts".</summary>
        internal static string KeyFor(string name)
        {
            var slug = Regex.Replace((name ?? "").Trim().ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
            return KeyPrefix + (slug.Length == 0 ? "group" : slug);
        }

        // ------------------------------------------------------------ the file

        /// <summary>The groups in use: the shop's file, else the starter file, else the built-in list. Cached until the file changes.</summary>
        internal static List<FontGroup> All()
        {
            // a check of the file (perhaps on the shop's network folder) at most every few seconds
            lock (Gate) { if (_cached != null && (DateTime.UtcNow - _checkedAt).TotalSeconds < 5) return _cached; }
            string file = null;
            try { file = LetteringData.InUse(FileName); } catch { }
            DateTime stamp = DateTime.MinValue;
            try { if (file != null) stamp = File.GetLastWriteTimeUtc(file); } catch { }
            lock (Gate)
            {
                if (_cached != null && _cachedFile == file && _cachedStamp == stamp) { _checkedAt = DateTime.UtcNow; return _cached; }
            }
            var groups = file == null ? null : Read(file);
            if (groups == null || groups.Count == 0) groups = Builtin();
            lock (Gate)
            {
                _cached = groups;
                _cachedFile = file;
                _cachedStamp = stamp;
                _checkedAt = DateTime.UtcNow;
            }
            return groups;
        }

        private static List<FontGroup> Read(string file)
        {
            try
            {
                var o = JObject.Parse(File.ReadAllText(file));
                var list = new List<FontGroup>();
                var builtin = Builtin();
                foreach (var g in (o["groups"] as JArray) ?? new JArray())
                {
                    if (!(g is JObject go)) continue;
                    var name = ((string)go["name"] ?? "").Trim();
                    if (name.Length == 0) continue;
                    var match = (go["match"] as JArray)?.Select(x => ((string)x ?? "").Trim()).Where(x => x.Length > 0).ToList() ?? new List<string>();
                    if (match.Count == 0) continue;
                    double smallest = 0;
                    var s = go["smallest"];
                    if (s != null && (s.Type == JTokenType.Float || s.Type == JTokenType.Integer)) smallest = (double)s;
                    if (smallest <= 0) smallest = builtin.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Smallest ?? 0.5;
                    if (list.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                    list.Add(new FontGroup { Name = name, Match = match, Smallest = smallest, Why = (string)go["why"], Key = KeyFor(name) });
                }
                return list;
            }
            catch (Exception ex)
            {
                Log.Write("lettering: font groups file unreadable (" + file + "): " + ex.Message);
                return null;
            }
        }

        /// <summary>The built-in groups as the file's text (for a shop copy made with no starter file).</summary>
        internal static string BuiltinJson()
        {
            var o = new JObject
            {
                ["version"] = 1,
                ["about"] = "Font groups share the smallest letter height. Each group's smallest height is set in Settings > Lettering.",
                ["groups"] = new JArray(Builtin().Select(g => new JObject
                {
                    ["name"] = g.Name,
                    ["smallest"] = g.Smallest,
                    ["match"] = new JArray(g.Match)
                }))
            };
            return o.ToString(Formatting.Indented);
        }

        /// <summary>The shop's font groups file, made from the starter file when it is not there yet. For "Edit font groups".</summary>
        internal static string ShopFile() => LetteringData.OwnFile(FileName, true);

        // ------------------------------------------------------------ matching

        private static readonly Dictionary<string, Regex> Patterns = new Dictionary<string, Regex>(StringComparer.OrdinalIgnoreCase);

        private static Regex PatternOf(string p)
        {
            lock (Gate)
            {
                if (Patterns.TryGetValue(p, out var r)) return r;
                var rx = Regex.Escape(p.Trim()).Replace(@"\*", ".*").Replace(@"\?", ".").Replace(@"\ ", @"\s*");
                r = new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                Patterns[p] = r;
                return r;
            }
        }

        private static int Letters(string p) => (p ?? "").Count(c => c != '*' && c != '?' && !char.IsWhiteSpace(c));

        /// <summary>The group a font belongs to (of several, the one with the larger smallest height), or null.</summary>
        internal static FontGroup GroupOf(string font, List<FontGroup> groups = null)
        {
            if (string.IsNullOrWhiteSpace(font)) return null;
            groups = groups ?? All();
            FontGroup best = null;
            int bestLetters = -1;
            double bestSize = 0;
            foreach (var g in groups)
            {
                foreach (var p in g.Match)
                {
                    bool hit;
                    try { hit = PatternOf(p).IsMatch(font); } catch { hit = false; }
                    if (!hit) continue;
                    int n = Letters(p);
                    double size = SmallestOf(g);
                    // the larger smallest height wins (safer for a minimum: an outlined Old English font gets the
                    // outline group's size); on a tie, the most specific pattern
                    if (best == null || size > bestSize || (size == bestSize && n > bestLetters))
                    {
                        best = g;
                        bestLetters = n;
                        bestSize = size;
                    }
                }
            }
            return best;
        }

        /// <summary>A group's smallest letter height: the shop's setting, else the group's starting value.</summary>
        internal static double SmallestOf(FontGroup g) => g == null ? 0 : ToolSettings.Number(g.Key, g.Smallest);

        /// <summary>The smallest letter height a font's group gives, or null when it is in no group.</summary>
        internal static double? MinimumFor(string font)
        {
            var g = GroupOf(font);
            if (g == null) return null;
            var v = SmallestOf(g);
            return v > 0 ? v : (double?)null;
        }

        /// <summary>Settings > Lettering: one smallest height per group (read when the tools are listed).</summary>
        internal static IEnumerable<SettingDef> Settings(string group)
        {
            List<FontGroup> groups;
            try { groups = All(); } catch { groups = Builtin(); }
            foreach (var g in groups)
                yield return new SettingDef
                {
                    Key = g.Key, Group = group, Label = "Smallest lettering: " + g.Name.ToLowerInvariant(),
                    Help = "The smallest letter height for fonts named " + string.Join(", ", g.Match.Select(m => m.Replace("*", " … "))) +
                           ". A font's own smallest size, or the size in its name, comes first.",
                    Default = g.Smallest, Min = 0.05, Max = 6
                };
        }

        internal static string Describe(FontGroup g) =>
            g.Name + ": " + ToolDialogs.Num(SmallestOf(g)) + " in (" + string.Join(", ", g.Match) + ")";
    }
}
