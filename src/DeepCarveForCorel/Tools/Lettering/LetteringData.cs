using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>One font set: the fonts for the family name, the names, the dates and the epitaph of a stone.</summary>
    public sealed class FontSet
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("familyName")] public string FamilyName;
        [JsonProperty("names")] public string Names;
        [JsonProperty("dates")] public string Dates;
        [JsonProperty("epitaph")] public string Epitaph;
        /// <summary>Why the set works (one line, shown in the list).</summary>
        [JsonProperty("why", NullValueHandling = NullValueHandling.Ignore)] public string Why;

        /// <summary>The font for a role, or null when the set leaves that role alone.</summary>
        public string FontFor(LetterRole role)
        {
            string f;
            switch (role)
            {
                case LetterRole.FamilyName: f = FamilyName; break;
                case LetterRole.Names: f = Names; break;
                case LetterRole.Dates: f = Dates; break;
                case LetterRole.Epitaph: f = Epitaph; break;
                default: f = null; break;
            }
            return string.IsNullOrWhiteSpace(f) ? null : f.Trim();
        }

        public IEnumerable<string> Fonts() => new[] { FamilyName, Names, Dates, Epitaph }.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim());
    }

    /// <summary>
    /// The lettering data the shop can edit, kept as files:
    ///   font sets           Documents\DeepCarve\Lettering\font-sets.json      { "sets": [ FontSet ... ] }
    ///   smallest size/font  Documents\DeepCarve\Lettering\font-minimums.json  { "fonts": { "font name": inches } }
    ///   font groups         Documents\DeepCarve\Lettering\font-groups.json     { "groups": [ { name, smallest, match } ] } (LetteringGroups)
    /// Until the shop has its own copy, the add-on's starter files (ui\data\font-sets.json, ui\data\font-minimums.json)
    /// are read; the first edit (or "Edit font sets") makes the shop's copy from them.
    /// </summary>
    public static class LetteringData
    {
        public const string SetsFileName = "font-sets.json";
        public const string MinimumsFileName = "font-minimums.json";

        /// <summary>The add-on's starter files (ui\data).</summary>
        internal static string ShippedFolder
        {
            get
            {
                try { return Path.Combine(DockerUI.Folder, "ui", "data"); } catch { return null; }
            }
        }

        /// <summary>The shop's own lettering folder (Documents\DeepCarve\Lettering, created).</summary>
        internal static string OwnFolder => ToolPaths.Own("Lettering");

        private static string Shipped(string name)
        {
            var dir = ShippedFolder;
            var p = dir == null ? null : Path.Combine(dir, name);
            return p != null && File.Exists(p) ? p : null;
        }

        /// <summary>The shop's copy of a lettering file (made from the starter file, or an empty one, when <paramref name="create"/> is set).</summary>
        internal static string OwnFile(string name, bool create) => Own(name, create);

        /// <summary>
        /// The shop's copy of a lettering file: under the shop settings folder (Lettering\name) when one is set, so every
        /// PC of the shop shares it (this PC's copy is copied there once), else Documents\DeepCarve\Lettering\name.
        /// </summary>
        private static string OwnPath(string name, bool forEdit = false)
        {
            var local = Path.Combine(OwnFolder, name);
            try { return ToolSettings.ShopFile(Path.Combine("Lettering", name), local, forEdit) ?? local; }
            catch (ToolStop) { throw; }                 // being changed while the shop folder can't be reached
            catch (Exception ex) { Log.Write("lettering: shop folder not used for " + name + ": " + ex.Message); return local; }
        }

        private static string Own(string name, bool create)
        {
            var p = OwnPath(name, create);           // create = the file is about to be changed
            if (create && !File.Exists(p))
            {
                var s = Shipped(name);
                if (s != null) File.Copy(s, p, false);
                else File.WriteAllText(p, name == SetsFileName ? "{ \"sets\": [] }" : name == LetteringGroups.FileName ? LetteringGroups.BuiltinJson() : "{ \"fonts\": {} }");
                Log.Write("lettering: made the shop's copy of " + name);
            }
            return p;
        }

        /// <summary>The file in use for a name: the shop's copy, else the starter file (null when neither is there).</summary>
        internal static string InUse(string name)
        {
            try
            {
                var own = OwnPath(name);
                if (File.Exists(own)) return own;
            }
            catch (Exception ex) { Log.Write("lettering: DeepCarve folder not reached: " + ex.Message); }
            return Shipped(name);
        }

        // ------------------------------------------------------------ font sets

        /// <summary>The font sets (the shop's file, else the starters). Empty when no file can be read.</summary>
        public static List<FontSet> FontSets()
        {
            var file = InUse(SetsFileName);
            if (file == null) return new List<FontSet>();
            try
            {
                var o = JObject.Parse(File.ReadAllText(file));
                var sets = (o["sets"] as JArray)?.ToObject<List<FontSet>>() ?? new List<FontSet>();
                return sets.Where(s => s != null && !string.IsNullOrWhiteSpace(s.Name) && s.Fonts().Any()).ToList();
            }
            catch (Exception ex)
            {
                Log.Write("lettering: font sets file unreadable (" + file + "): " + ex.Message);
                throw new ToolStop("The font sets file could not be read: " + ex.Message + "\n\n" + file);
            }
        }

        /// <summary>The shop's font sets file, made from the starter file when it is not there yet. For "Edit font sets".</summary>
        public static string FontSetsFile() => Own(SetsFileName, true);

        // ------------------------------------------------------------ smallest size per font

        /// <summary>The smallest letter height per font (inches), as the shop set it (else the starter table).</summary>
        public static Dictionary<string, double> FontMinimums()
        {
            var map = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var file = InUse(MinimumsFileName);
            if (file == null) return map;
            try
            {
                var o = JObject.Parse(File.ReadAllText(file));
                if (o["fonts"] is JObject fonts)
                    foreach (var p in fonts.Properties())
                        if ((p.Value.Type == JTokenType.Float || p.Value.Type == JTokenType.Integer) && (double)p.Value > 0)
                            map[p.Name.Trim()] = (double)p.Value;
            }
            catch (Exception ex) { Log.Write("lettering: font minimums unreadable (" + file + "): " + ex.Message); }
            return map;
        }

        /// <summary>Saves one font's smallest letter height (null or 0 removes it) in the shop's file.</summary>
        public static void SetFontMinimum(string font, double? inches)
        {
            font = (font ?? "").Trim();
            if (font.Length == 0) throw new ToolStop("Type the font's name.");
            var file = Own(MinimumsFileName, true);
            JObject o;
            try { o = JObject.Parse(File.ReadAllText(file)); }
            catch { o = new JObject(); }
            var fonts = o["fonts"] as JObject ?? new JObject();
            foreach (var p in fonts.Properties().Where(p => p.Name.Equals(font, StringComparison.OrdinalIgnoreCase)).ToList()) p.Remove();
            if (inches != null && inches.Value > 0) fonts[font] = Math.Round(inches.Value, 4);
            o["fonts"] = new JObject(fonts.Properties().OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase));
            var tmp = file + ".tmp";
            File.WriteAllText(tmp, o.ToString(Formatting.Indented));
            if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
            Log.Write("lettering: smallest size for " + font + " " + (inches == null ? "removed" : ToolDialogs.Num(inches.Value) + " in"));
        }

        /// <summary>
        /// The smallest letter height allowed for a font, first found wins: the shop's table for that font, the low end
        /// of the size its name gives (MLC "… .75in-1in" fonts), the table's entry for its design family, its font
        /// group (Settings > Lettering). Null when the font has no minimum. The size in a version's name comes before a
        /// design entry on purpose: each version keeps its own range; an exact font name entry overrides it.
        /// </summary>
        public static double? MinimumFor(string font, Dictionary<string, double> table = null) => MinimumFor(font, table, out _);

        /// <summary>Like <see cref="MinimumFor(string, Dictionary{string, double})"/>, saying where the value came from
        /// ("font", "name", "group: Script"...) in <paramref name="from"/>.</summary>
        public static double? MinimumFor(string font, Dictionary<string, double> table, out string from)
        {
            from = null;
            if (string.IsNullOrWhiteSpace(font)) return null;
            table = table ?? FontMinimums();
            if (table.TryGetValue(font.Trim(), out var v)) { from = "font"; return v; }
            var named = LetteringFonts.SizeFromName(font);
            if (named != null) { from = "name"; return named; }
            var fam = LetteringFonts.Family(font);
            if (fam.Length > 0 && table.TryGetValue(fam, out v)) { from = "font"; return v; }
            FontGroup g = null;
            try { g = LetteringGroups.GroupOf(font); } catch (Exception ex) { Log.Write("lettering: font groups not read: " + ex.Message); }
            if (g != null)
            {
                var gv = LetteringGroups.SmallestOf(g);
                if (gv > 0) { from = "group: " + g.Name; return gv; }
            }
            return null;
        }
    }
}
