using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The color group of each granite, for the Granite tab's library (one open/close section per color, 2026-12-05).
    ///
    /// A granite's color, first that applies:
    /// 1. the shop's choice ("Color group…" on a tile), kept shop-wide in Granite Fills\granite-colors.json (under the
    ///    shop settings folder when one is set, else Documents\DeepCarve\Granite Fills; read each time it is used).
    ///    The shop can also make its own color groups there ("New color group…", 2026-12-05): see <see cref="Group"/>;
    /// 2. the Gemstone granite list (ui\shapebuilder\granites\index.json, its "family"), matched by folder or name
    ///    ("AmericanBlackHD" and "FMPink" match too: HD, UHD, New, FM and metalcraft are left out when matching);
    /// 3. a color word in the name ("Missouri Red", "Desert Rose", "Jet Black");
    /// 4. its picture (Thumbnail.png, else Polish.fil): average lightness and color, see <see cref="Guess"/>. Worked out
    ///    once per picture and kept in Documents\DeepCarve\Granite Fills\granite-colors-cache.json (never in the
    ///    Granite textures folder, which is only read).
    /// </summary>
    internal static class FillsColors
    {
        /// <summary>The color groups, in the order the library shows them.</summary>
        public static readonly (string Id, string Label)[] Families =
        {
            ("black", "Black"), ("gray", "Gray"), ("white", "White"), ("pink", "Pink"), ("red", "Red"), ("brown", "Brown"),
            ("gold", "Gold & tan"), ("blue", "Blue"), ("green", "Green"), ("multi", "Multi & other")
        };

        /// <summary>The dot (a CSS background) the DeepCarve window shows for each built-in color group; the shop's own
        /// groups carry their own dot. ui\tools\fills.js DOTS has the same colors.</summary>
        public static readonly Dictionary<string, string> FamilyDots = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["black"] = "#1d1d1f", ["gray"] = "#8b8f94", ["white"] = "#f4f3ef", ["pink"] = "#d9a3a8", ["red"] = "#a3342e", ["brown"] = "#6b4a35",
            ["gold"] = "#c8a24f", ["blue"] = "#3e5c86", ["green"] = "#3f6b4b",
            ["multi"] = "conic-gradient(#a3342e, #c8a24f, #3f6b4b, #3e5c86, #8b8f94, #a3342e)",
        };

        public const string ShopFileName = "granite-colors.json";
        private const string CacheFileName = "granite-colors-cache.json";
        /// <summary>Bump when <see cref="Guess"/> changes, so every picture is looked at again.</summary>
        private const int GuessVersion = 2;

        private static readonly object Gate = new object();
        private static readonly object ShopGate = new object();
        private static Dictionary<string, CacheEntry> _cache;
        private static List<(string Simple, string Family)> _index;

        /// <summary>Reads the Gemstone list and the picture cache again (Reload library).</summary>
        public static void Reset() { lock (Gate) { _cache = null; _index = null; } }

        /// <summary>One of the built-in colors (Black … Multi &amp; other).</summary>
        public static bool IsFamily(string id) => id != null && Families.Any(f => f.Id == id);

        /// <summary>A built-in color or one of the shop's own color groups.</summary>
        public static bool IsGroup(string id) => IsFamily(id) || (id != null && Custom().Any(c => c.Id == id));

        public static string Label(string id)
        {
            var f = Families.FirstOrDefault(x => x.Id == id).Label;
            return f ?? Custom().FirstOrDefault(c => c.Id == id)?.Label ?? id;
        }

        /// <summary>Longest name of a shop color group.</summary>
        public const int MaxName = 30;

        /// <summary>
        /// A color group the shop made ("New color group…"). In granite-colors.json under "groups", in the order made:
        /// <c>{ "id": "g3f9a1c2e", "label": "Blue Pearl", "dot": "#3e5c86" }</c>. Granites in it are listed by its id under
        /// "colors", so renaming it keeps them in it. Other keys (in the file or in a group) are kept as they are; a
        /// DeepCarve from before groups simply works the color of those granites out again.
        /// </summary>
        public sealed class Group
        {
            public string Id, Label, Dot;
        }

        /// <summary>The shop's own color groups, in the order they were made (read from the shop's file).</summary>
        public static List<Group> Custom() => ReadShop().Groups;

        /// <summary>
        /// Like <see cref="Custom"/>, but false when the shop's file is there and could not be read just now (being saved
        /// on another PC, or damaged), so a caller does not take "no groups" for an answer.
        /// </summary>
        public static bool TryCustom(out List<Group> groups)
        {
            var data = ReadShop();
            groups = data.Groups;
            return !data.Failed;
        }

        /// <summary>One granite's color group and where it came from: "shop", "list", "name" or "picture".</summary>
        public struct Pick
        {
            public string Color, By, Auto;
        }

        /// <summary>The color of every granite (key → pick). Reads the shop's file once for the whole list.</summary>
        public static Dictionary<string, Pick> For(IEnumerable<Granite> granites) => For(granites, out _);

        /// <summary>
        /// The color of every granite, and the shop's own color groups from the same read of the file, so the two always
        /// agree (a granite never names a group the list does not have).
        /// </summary>
        public static Dictionary<string, Pick> For(IEnumerable<Granite> granites, out List<Group> groups)
        {
            var data = ReadShop();
            groups = data.Groups;
            var shop = data.Colors;
            var ok = new HashSet<string>(Families.Select(f => f.Id).Concat(data.Groups.Select(c => c.Id)));
            var map = new Dictionary<string, Pick>(StringComparer.OrdinalIgnoreCase);
            bool dirty = false;
            lock (Gate)
            {
                LoadCache();
                foreach (var g in granites)
                {
                    var auto = Automatic(g, ref dirty, out var by);
                    map[g.Key] = ShopPick(shop, g, out var c) && ok.Contains(c)
                        ? new Pick { Color = c, By = "shop", Auto = auto }
                        : new Pick { Color = auto, By = by, Auto = auto };
                }
                if (dirty) SaveCache();
            }
            return map;
        }

        /// <summary>Sets (or with null / "auto", clears) the shop's color group for one granite. Returns its pick.</summary>
        public static Pick Set(Granite g, string color)
        {
            if (g == null) throw new ToolStop("That granite is not in the library any more. Reload the library.");
            if (color == "auto" || color == "") color = null;
            if (color != null) color = color.Trim().ToLowerInvariant();
            EditShop(o =>
            {
                if (color != null && !IsFamily(color) && ToGroupOrNull(FindGroup(o, color)) == null)
                    throw new ToolStop("That color group is not there any more (removed on another PC?). Reload the library.");
                SetColor(o, g.Key, color);
            });
            Log.Write("tools: granite color " + g.Key + " = " + (color ?? "automatic"));
            return For(new[] { g })[g.Key];
        }

        /// <summary>
        /// Makes a new shop color group (name required, trimmed, at most <see cref="MaxName"/> letters, not the name of
        /// another group, big and small letters alike) with a dot color (#rrggbb), and moves <paramref name="g"/> into it
        /// when one is given. Returns the new group.
        /// </summary>
        public static Group AddGroup(string name, string dot, Granite g)
        {
            name = CleanName(name);
            dot = CleanDot(dot);
            Group made = null;
            EditShop(o =>
            {
                CheckName(o, name, null);
                var groups = o["groups"] as JArray ?? new JArray();
                var ids = new HashSet<string>(groups.OfType<JObject>().Select(x => ((string)(x["id"] as JValue))?.Trim().ToLowerInvariant()).Where(x => x != null));
                string id;
                do id = "g" + Guid.NewGuid().ToString("N").Substring(0, 8); while (ids.Contains(id) || IsFamily(id));
                groups.Add(new JObject { ["id"] = id, ["label"] = name, ["dot"] = dot });
                o["groups"] = groups;
                if (g != null) SetColor(o, g.Key, id);
                made = new Group { Id = id, Label = name, Dot = dot };
            });
            Log.Write("tools: granite color group made: " + made.Id + " \"" + name + "\"" + (g != null ? " with " + g.Key : ""));
            return made;
        }

        /// <summary>Renames a shop color group and/or changes its dot color (null: leave as it is). Its granites stay in it.</summary>
        public static Group EditGroup(string id, string name, string dot)
        {
            id = (id ?? "").Trim().ToLowerInvariant();
            if (IsFamily(id)) throw new ToolStop("The built-in colors can't be renamed or removed. Make a new color group instead.");
            if (name != null) name = CleanName(name);
            if (dot != null) dot = CleanDot(dot);
            Group done = null;
            EditShop(o =>
            {
                var grp = FindGroup(o, id);
                if (ToGroupOrNull(grp) == null) throw new ToolStop("That color group is not there any more (removed on another PC?). Reload the library.");
                if (name != null) { CheckName(o, name, id); grp["label"] = name; }
                if (dot != null) grp["dot"] = dot;
                done = ToGroupOrNull(grp);
            });
            Log.Write("tools: granite color group changed: " + id + " \"" + done.Label + "\" " + done.Dot);
            return done;
        }

        /// <summary>
        /// Removes a shop color group. Its granites go back to the color worked out for them. Returns how many granites
        /// were in it (0 when it was already gone).
        /// </summary>
        public static int RemoveGroup(string id)
        {
            id = (id ?? "").Trim().ToLowerInvariant();
            if (IsFamily(id)) throw new ToolStop("The built-in colors can't be renamed or removed.");
            int moved = 0;
            EditShop(o =>
            {
                FindGroup(o, id)?.Remove();
                if (o["colors"] is JObject colors)
                    foreach (var p in colors.Properties().Where(p => p.Value.Type == JTokenType.String && string.Equals(((string)p.Value).Trim(), id, StringComparison.OrdinalIgnoreCase)).ToList())
                    { p.Remove(); moved++; }
            });
            Log.Write("tools: granite color group removed: " + id + " (" + moved + " granites back to their worked-out color)");
            return moved;
        }

        private static string CleanName(string name)
        {
            var t = Regex.Replace(name ?? "", @"\p{C}", " ");
            t = Regex.Replace(t, @"\s+", " ").Trim();
            if (t.Length == 0) throw new ToolStop("Type a name for the color group.");
            if (t.Length > MaxName) throw new ToolStop("Keep the color group name to " + MaxName + " letters or fewer.");
            return t;
        }

        private static string CleanDot(string dot)
        {
            var t = (dot ?? "").Trim();
            if (t.Length == 0) return DefaultDot;
            if (!Regex.IsMatch(t, "^#[0-9a-fA-F]{6}$")) throw new ToolStop("Pick a dot color for the color group.");
            return t.ToLowerInvariant();
        }

        private const string DefaultDot = "#8b8f94";

        // the name may not be a built-in color's or another shop group's (big and small letters alike)
        private static void CheckName(JObject o, string name, string exceptId)
        {
            bool taken = Families.Any(f => string.Equals(f.Label, name, StringComparison.OrdinalIgnoreCase) || string.Equals(f.Id, name, StringComparison.OrdinalIgnoreCase))
                || Groups(o).Any(x => x.Id != exceptId && string.Equals(x.Label, name, StringComparison.OrdinalIgnoreCase));
            if (taken) throw new ToolStop("There is already a color group called " + name + ". Pick another name.");
        }

        // the shop's choice for a granite: by its key, else (Granite textures) by a key saved before 2026-12-05 for the
        // read-only library with the same folder name
        private static bool ShopPick(Dictionary<string, string> shop, Granite g, out string color)
        {
            if (shop.TryGetValue(g.Key, out color)) return true;
            color = null;
            if (g.Own) return false;
            var folder = FillsLibrary.KeyFolder(g.Key);
            foreach (var kv in shop)
                if (!FillsLibrary.IsCurrentKey(kv.Key) && string.Equals(FillsLibrary.KeyFolder(kv.Key), folder, StringComparison.OrdinalIgnoreCase))
                { color = kv.Value; return true; }
            return false;
        }

        private static void SetColor(JObject o, string key, string color)
        {
            var colors = o["colors"] as JObject ?? new JObject();
            var had = colors.Properties().FirstOrDefault(p => p.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
            had?.Remove();
            // an older key for the same Granite textures folder goes too, so it can't come back in place of this choice
            if (key != null && key.StartsWith(FillsLibrary.TexturesPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var folder = FillsLibrary.KeyFolder(key);
                foreach (var p in colors.Properties().Where(p => !FillsLibrary.IsCurrentKey(p.Name)
                             && string.Equals(FillsLibrary.KeyFolder(p.Name), folder, StringComparison.OrdinalIgnoreCase)).ToList())
                    p.Remove();
            }
            if (color != null) colors[key] = color;
            o["colors"] = colors;
        }

        private static JObject FindGroup(JObject o, string id) =>
            string.IsNullOrEmpty(id) ? null : (o["groups"] as JArray)?.OfType<JObject>()
                .FirstOrDefault(x => string.Equals(((string)(x["id"] as JValue))?.Trim(), id, StringComparison.OrdinalIgnoreCase));

        // the usable groups of a file: an id that is not a built-in color, a name; the first of two with the same id wins
        private static List<Group> Groups(JObject o)
        {
            var list = new List<Group>();
            if (!(o["groups"] is JArray a)) return list;
            foreach (var x in a.OfType<JObject>())
            {
                var grp = ToGroupOrNull(x);
                if (grp != null && list.All(y => y.Id != grp.Id)) list.Add(grp);
            }
            return list;
        }

        private static Group ToGroupOrNull(JObject x)
        {
            if (x == null) return null;
            string Str(string k) { var v = x[k] as JValue; return v != null && v.Type == JTokenType.String ? ((string)v).Trim() : null; }
            var id = Str("id")?.ToLowerInvariant();
            var label = Str("label");
            if (string.IsNullOrEmpty(id) || IsFamily(id) || string.IsNullOrEmpty(label)) return null;
            var dot = Str("dot");
            if (dot == null || !Regex.IsMatch(dot, "^#[0-9a-fA-F]{6}$")) dot = DefaultDot;
            return new Group { Id = id, Label = label.Length > MaxName * 2 ? label.Substring(0, MaxName * 2) : label, Dot = dot.ToLowerInvariant() };
        }

        /// <summary>
        /// Reads, changes and writes the shop's file while this PC holds it alone, so two PCs choosing at the same moment
        /// can't lose each other's change (the other one waits; ReadShop retries too). Before the file is written over, its
        /// last good text is copied to granite-colors.json.bak, so a save that stops partway (network drop, crash, sleep)
        /// can't lose the shop's groups: ReadShop and EditShop fall back to that copy when the file can't be read, and the
        /// next save writes a good file again. No .tmp file is left behind. Keys this version does not know are kept. <paramref name="change"/> may throw a ToolStop: nothing is written then.
        /// </summary>
        private static void EditShop(Action<JObject> change)
        {
            var file = ShopPath(true);
            lock (ShopGate)
            {
                FileStream fs = null;
                try
                {
                    for (int tries = 0; ; tries++)
                    {
                        try { fs = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); break; }
                        catch (IOException) when (tries < 20) { System.Threading.Thread.Sleep(100); }   // open on another PC
                    }
                    JObject o;
                    string text;
                    bool good = false;
                    using (var rd = new StreamReader(fs, Encoding.UTF8, true, 4096, true)) text = rd.ReadToEnd();
                    try
                    {
                        o = string.IsNullOrWhiteSpace(text) ? new JObject() : JObject.Parse(text);
                        good = !string.IsNullOrWhiteSpace(text);
                    }
                    catch (JsonException ex)
                    {
                        // a save that stopped partway: start again from the last good copy (only the change being saved then is lost)
                        o = ReadBackup(file);
                        if (o == null)
                        {
                            Log.Write("tools: granite colors file unreadable (" + file + "): " + ex.Message);
                            throw new ToolStop("The granite colors file could not be read, so it was not changed: " + ex.Message + "\n\n" + file);
                        }
                        Log.Write("tools: granite colors file unreadable (" + ex.Message + "), using the last good copy " + file + BackupExt);
                    }
                    change(o);
                    if (o["about"] == null) o["about"] = "DeepCarve: the color group the shop chose for each granite (Granite tab, right-click a granite, Color group), and the shop's own color groups.";
                    var bytes = new UTF8Encoding(false).GetBytes(o.ToString(Formatting.Indented));
                    // the last good text first, so the file can always be put back (if this copy is cut off, the file itself is still whole)
                    if (good)
                    {
                        try { File.WriteAllText(file + BackupExt, text, new UTF8Encoding(false)); }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                        { Log.Write("tools: granite colors backup not written (" + file + BackupExt + "): " + ex.Message); }
                    }
                    fs.Position = 0;
                    fs.Write(bytes, 0, bytes.Length);
                    fs.SetLength(bytes.Length);
                    fs.Flush(true);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Log.Write("tools: granite colors file not saved (" + file + "): " + ex.Message);
                    throw new ToolStop("The color group was not saved: the granite colors file is in use or can't be changed (" +
                                       ex.Message + "). Try again in a moment.\n\n" + file);
                }
                finally { fs?.Dispose(); }
            }
        }

        // ------------------------------------------------------------------ files

        private static string LocalFolder => ToolPaths.Own("Granite Fills");

        /// <summary>The shop's file (under the shop settings folder when one is set).</summary>
        private static string ShopPath(bool forEdit)
        {
            var local = Path.Combine(LocalFolder, ShopFileName);
            try { return ToolSettings.ShopFile(Path.Combine("Granite Fills", ShopFileName), local, forEdit) ?? local; }
            catch (ToolStop) { throw; }
            catch (Exception ex) { Log.Write("tools: shop folder not used for granite colors: " + ex.Message); return local; }
        }

        private const string BackupExt = ".bak";

        /// <summary>The last good copy of the shop's file (written by EditShop before each save), or null.</summary>
        private static JObject ReadBackup(string file)
        {
            try
            {
                var bak = file + BackupExt;
                if (!File.Exists(bak)) return null;
                var text = File.ReadAllText(bak, Encoding.UTF8);
                return string.IsNullOrWhiteSpace(text) ? null : JObject.Parse(text);
            }
            catch (Exception ex) { Log.Write("tools: granite colors backup unreadable (" + file + BackupExt + "): " + ex.Message); return null; }
        }

        private sealed class ShopData
        {
            /// <summary>The file is there but could not be read just now (so Colors and Groups are empty, not the shop's).</summary>
            public bool Failed;
            public readonly Dictionary<string, string> Colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public List<Group> Groups = new List<Group>();
        }

        private static ShopData ReadShop()
        {
            var data = new ShopData();
            string file = null;
            try
            {
                file = ShopPath(false);
                if (!File.Exists(file)) return data;
                string text = null;
                for (int tries = 0; text == null; tries++)
                {
                    // being saved (EditShop holds it alone, and itself waits up to 2 s for another PC): wait about as long
                    try { text = File.ReadAllText(file, Encoding.UTF8); }
                    catch (IOException) when (tries < 50) { System.Threading.Thread.Sleep(50); }
                }
                if (string.IsNullOrWhiteSpace(text)) return data;
                JObject o;
                try { o = JObject.Parse(text); }
                catch (JsonException ex)
                {
                    // a save that stopped partway: show the last good copy until the next save mends the file
                    o = ReadBackup(file);
                    if (o == null) throw;
                    Log.Write("tools: granite colors file unreadable (" + ex.Message + "), using the last good copy " + file + BackupExt);
                }
                if (o["colors"] is JObject colors)
                    foreach (var p in colors.Properties())
                        if (p.Value.Type == JTokenType.String) data.Colors[p.Name] = ((string)p.Value).Trim().ToLowerInvariant();
                data.Groups = Groups(o);
            }
            catch (Exception ex) { data = new ShopData { Failed = true }; Log.Write("tools: granite colors file unreadable (" + file + "): " + ex.Message); }
            return data;
        }

        private sealed class CacheEntry
        {
            public string Stamp;
            public string Color;
            public double L, C, H;
        }

        private static string CachePath => Path.Combine(LocalFolder, CacheFileName);

        private static void LoadCache()
        {
            if (_cache != null) return;
            _cache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var p = CachePath;
                if (!File.Exists(p)) return;
                var o = JObject.Parse(File.ReadAllText(p, Encoding.UTF8));
                if ((int?)o["version"] != GuessVersion || !(o["granites"] is JObject gs)) return;
                foreach (var e in gs.Properties())
                {
                    var v = e.Value.ToObject<CacheEntry>();
                    if (v != null && IsFamily(v.Color) && !string.IsNullOrEmpty(v.Stamp)) _cache[e.Name] = v;
                }
            }
            catch (Exception ex) { Log.Write("tools: granite color cache unreadable, worked out again: " + ex.Message); }
        }

        private static void SaveCache()
        {
            try
            {
                var o = new JObject { ["version"] = GuessVersion, ["about"] = "DeepCarve: the color each granite's picture looks like (worked out once; safe to delete).",
                                      ["granites"] = JObject.FromObject(_cache) };
                var p = CachePath;
                File.WriteAllText(p + ".tmp", o.ToString(Formatting.Indented), new UTF8Encoding(false));
                if (File.Exists(p)) File.Replace(p + ".tmp", p, null); else File.Move(p + ".tmp", p);
            }
            catch (Exception ex) { Log.Write("tools: granite color cache not saved: " + ex.Message); }
        }

        // ------------------------------------------------------------------ automatic color

        private static string Automatic(Granite g, ref bool dirty, out string by)
        {
            var f = FromIndex(g);
            if (f != null) { by = "list"; return f; }
            f = FromName(g.Name);
            if (f != null) { by = "name"; return f; }
            by = "picture";
            return FromPicture(g, ref dirty);
        }

        private static string FromIndex(Granite g)
        {
            if (_index == null) _index = ReadIndex();
            var names = new[] { Path.GetFileName(g.Folder), g.Name }.Select(Simple).Where(s => s.Length > 0).Distinct().ToList();
            foreach (var n in names)
                foreach (var e in _index)
                    if (e.Simple == n) return e.Family;
            return null;
        }

        private static List<(string, string)> ReadIndex()
        {
            var list = new List<(string, string)>();
            try
            {
                var p = Path.Combine(SbGranites.SourceFolder, "index.json");
                if (!File.Exists(p)) return list;
                var t = JToken.Parse(File.ReadAllText(p, Encoding.UTF8));
                IEnumerable<JObject> items = t is JArray a ? a.OfType<JObject>() : t is JObject o ? o.Properties().Select(x => x.Value).OfType<JObject>() : Enumerable.Empty<JObject>();
                foreach (var it in items)
                {
                    var fam = Family((string)it["family"]);
                    if (fam == null) continue;
                    foreach (var n in new[] { (string)it["folder"], (string)it["name"], (string)it["id"] }.Select(Simple).Where(s => s.Length > 0).Distinct())
                        list.Add((n, fam));
                }
            }
            catch (Exception ex) { Log.Write("tools: Gemstone granite colors could not be read: " + ex.Message); }
            return list;
        }

        /// <summary>A color word from a list or a name ("Grey", "Multi") → our color group id, or null.</summary>
        public static string Family(string word)
        {
            switch (Regex.Replace((word ?? "").ToLowerInvariant(), @"[^a-z]", ""))
            {
                case "black": return "black";
                case "grey": case "gray": return "gray";
                case "white": return "white";
                case "pink": case "rose": return "pink";
                case "red": return "red";
                case "brown": return "brown";
                case "gold": case "yellow": case "tan": case "beige": return "gold";
                case "blue": return "blue";
                case "green": return "green";
                case "multi": case "multicolor": case "other": return "multi";
                default: return null;
            }
        }

        // color words in names, strongest first ("Silver Bronze" is Brown, "Silver Cloud" Gray)
        private static readonly (string Word, string Family)[] NameWords =
        {
            ("multi", "multi"), ("rainbow", "multi"),
            ("black", "black"), ("ebony", "black"), ("jet", "black"),
            ("white", "white"),
            ("pink", "pink"), ("rose", "pink"), ("lilac", "pink"),
            ("red", "red"), ("ruby", "red"),
            ("brown", "brown"), ("brownstone", "brown"), ("mahogany", "brown"), ("bronze", "brown"), ("mocha", "brown"), ("coffee", "brown"),
            ("gold", "gold"), ("yellow", "gold"), ("beige", "gold"),
            ("blue", "blue"), ("sapphire", "blue"),
            ("green", "green"), ("emerald", "green"), ("evergreen", "green"),
            ("grey", "gray"), ("gray", "gray"), ("silver", "gray")
        };

        /// <summary>The color a granite's name says ("Desert Rose" → pink), or null.</summary>
        public static string FromName(string name)
        {
            // "RainbowUHD" -> rainbow, uhd; "Jet Black" -> jet, black
            var split = Regex.Replace(name ?? "", @"(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
            var words = new HashSet<string>(Regex.Split(split.ToLowerInvariant(), @"[^a-z]+").Where(w => w.Length > 0));
            foreach (var (w, f) in NameWords) if (words.Contains(w)) return f;
            return null;
        }

        private static string FromPicture(Granite g, ref bool dirty)
        {
            var file = Picture(g);
            if (file == null) return "multi";
            string stamp;
            try { var fi = new FileInfo(file); stamp = fi.Name + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks; }
            catch { return "multi"; }
            if (_cache.TryGetValue(g.Key, out var e) && e.Stamp == stamp) return e.Color;
            e = new CacheEntry { Stamp = stamp, Color = "multi" };
            try
            {
                Measure(file, out e.L, out e.C, out e.H, out double warm, out double cool);
                e.Color = Guess(e.L, e.C, e.H, warm, cool);
            }
            catch (Exception ex) { Log.Write("tools: granite picture unreadable for its color (" + g.Key + "): " + ex.Message); }
            _cache[g.Key] = e;
            dirty = true;
            return e.Color;
        }

        private static string Picture(Granite g)
        {
            foreach (var n in new[] { "Thumbnail.png", "Polish.fil" })
            {
                var p = Path.Combine(g.Folder, n);
                try { if (File.Exists(p)) return p; } catch { }
            }
            return null;
        }

        /// <summary>
        /// Looks at a picture made small (64 px): <paramref name="l"/> the lightness of its average color (0..1),
        /// <paramref name="c"/> that color's strength (max − min of R, G, B, 0..1), <paramref name="h"/> its hue (0..360),
        /// and the share of clearly colored speckles that are warm (red, pink, brown, gold) and cool (blue, green).
        /// </summary>
        public static void Measure(string file, out double l, out double c, out double h, out double warm, out double cool)
        {
            BitmapSource f;
            using (var fs = File.OpenRead(file))
                f = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
            double k = Math.Min(1.0, 64.0 / Math.Max(1, Math.Max(f.PixelWidth, f.PixelHeight)));
            BitmapSource s = k < 1 ? new TransformedBitmap(f, new ScaleTransform(k, k)) : f;
            s = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            int w = s.PixelWidth, ht = s.PixelHeight;
            var px = new byte[w * ht * 4];
            s.CopyPixels(px, w * 4, 0);
            double R = 0, G = 0, B = 0; int n = 0, nw = 0, nc = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 3] < 128) continue;
                double b = px[i] / 255.0, gg = px[i + 1] / 255.0, r = px[i + 2] / 255.0;
                B += b; G += gg; R += r; n++;
                double mx = Math.Max(r, Math.Max(gg, b)), mn = Math.Min(r, Math.Min(gg, b));
                if (mx - mn < 0.16 || mx < 0.2) continue;               // gray or dark speckle
                var hue = Hue(r, gg, b, mx, mx - mn);
                if (hue < 70 || hue >= 290) nw++; else nc++;
            }
            if (n == 0) throw new InvalidDataException("the picture is empty");
            R /= n; G /= n; B /= n;
            double MX = Math.Max(R, Math.Max(G, B)), MN = Math.Min(R, Math.Min(G, B));
            l = (MX + MN) / 2; c = MX - MN; h = Hue(R, G, B, MX, c);
            warm = (double)nw / n; cool = (double)nc / n;
        }

        private static double Hue(double r, double g, double b, double mx, double c)
        {
            if (c <= 0) return 0;
            double h = mx == r ? 60 * (((g - b) / c) % 6) : mx == g ? 60 * ((b - r) / c + 2) : 60 * ((r - g) / c + 4);
            return h < 0 ? h + 360 : h;
        }

        /// <summary>
        /// The color group a picture looks like. Many clearly warm and clearly cool speckles together: Multi. Very dark:
        /// Black. Little color (also a light gray with a slight warm cast): Black, Gray or White by lightness. Red side
        /// (hue under 28, or purple-red): Pink when light, Red when strong, else Brown. Orange side (hue 28 to 45):
        /// Gold &amp; tan when light, else Brown (a strong brown stays Brown). Then Gold (yellowish), Green, Blue, and
        /// Pink for purple.
        /// </summary>
        public static string Guess(double l, double c, double h, double warm, double cool)
        {
            if (warm >= 0.12 && cool >= 0.12) return "multi";
            if (l < 0.12 || (l < 0.22 && c < 0.06)) return "black";
            // little color: strength under 0.045, or for a light picture a saturation (strength / (2 - 2 l)) under 0.08
            if (c < 0.045 || (l >= 0.5 && c / Math.Max(0.01, 2 - 2 * l) < 0.08))
                return l >= 0.70 ? "white" : l < 0.23 ? "black" : "gray";
            if (h < 28 || h >= 330)
            {
                if (l >= 0.52) return "pink";
                return c >= 0.12 ? "red" : "brown";
            }
            if (h < 45) return l >= 0.52 && c >= 0.08 ? "gold" : "brown";
            if (h < 70) return c >= 0.08 && l >= 0.3 ? "gold" : "brown";
            if (h < 170) return "green";
            if (h < 260) return "blue";
            return "pink";
        }

        // "AmericanBlackHD", "FM Pink", "metalcraft Ruby", "Bahama Blue New" -> "americanblack", "pink", "ruby", "bahamablue"
        private static string Simple(string s)
        {
            var t = Regex.Replace((s ?? "").ToLowerInvariant(), @"[^a-z0-9]", "");
            t = Regex.Replace(t, @"^(metalcraft|fm)(?=[a-z]{3})", "");
            t = Regex.Replace(t, @"(?<=[a-z]{3})(uhd|hd|new)$", "");
            return t;
        }
    }
}
