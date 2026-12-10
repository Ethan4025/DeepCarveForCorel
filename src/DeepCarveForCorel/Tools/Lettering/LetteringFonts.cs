using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Fonts as the lettering checks see them: which installed font file a CorelDRAW font name is, the true height of
    /// its glyphs (read from the glyph curves in the font file, without touching the drawing), and a font's family for
    /// the font mix count (the MLC size versions of one design, e.g. "MLC Modified Roman SKS .75in-1in" and
    /// "... 1.25in-3.5in", are one family).
    /// </summary>
    internal static class LetteringFonts
    {
        private static readonly object Gate = new object();
        private static Dictionary<string, string> _files;                       // font name (lower case) -> font file
        private static readonly Dictionary<string, GlyphTypeface> Faces = new Dictionary<string, GlyphTypeface>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, double> Heights = new Dictionary<string, double>(StringComparer.Ordinal);
        private static HashSet<string> _wpfFamilies;
        // owner, 2026-12-08 ("it is saying that I do not have the font installed"): fonts installed for this Windows user
        // only (%LOCALAPPDATA%\Microsoft\Windows\Fonts) are not in WPF's system list, and their registry names are often
        // the file's own ("MLCRomanBoldSS-Regular") while CorelDRAW lists "MLC Roman Bold SS". These are looked at too.
        private static List<FontFamily> _userFamilies;
        private static Dictionary<string, string> _compactFiles;                // Compact(name) -> font file
        private static HashSet<string> _compactNames;                           // Compact(name) of every name known

        // ------------------------------------------------------------ names

        private static readonly Regex SizeRange = new Regex(@"\s+(\d*\.?\d+)\s*in(\s*-\s*(\d*\.?\d+)\s*in)?\b", RegexOptions.IgnoreCase);
        private static readonly Regex StyleTail = new Regex(@"\s+(Outlined|Outline\s*\d*|Shadow|Regular|Bold|Italic|Bold Italic)$", RegexOptions.IgnoreCase);

        /// <summary>
        /// The design a font name belongs to, for counting font families on a stone: the size range and the
        /// Outlined / Shadow / Bold versions of one MLC design count once ("MLC Double Outline SKS 2in-3.5in Outlined"
        /// is "MLC Double Outline SKS").
        /// </summary>
        internal static string Family(string font)
        {
            var f = (font ?? "").Trim();
            if (f.Length == 0) return "";
            f = SizeRange.Replace(f, "");
            for (int i = 0; i < 3; i++)
            {
                var g = StyleTail.Replace(f, "");
                if (g == f || g.Length == 0) break;
                f = g;
            }
            return Regex.Replace(f, @"\s+", " ").Trim();
        }

        /// <summary>The smallest letter height a font's name gives, e.g. 0.75 for "MLC Modified Roman SKS .75in-1in"; null when the name has no size.</summary>
        internal static double? SizeFromName(string font)
        {
            var m = SizeRange.Match(font ?? "");
            if (!m.Success) return null;
            if (double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 && v < 20)
                return v;
            return null;
        }

        // ------------------------------------------------------------ installed fonts

        /// <summary>The installed fonts by name (machine and this Windows user), read once from the registry.</summary>
        private static Dictionary<string, string> Files
        {
            get
            {
                lock (Gate)
                {
                    if (_files != null) return _files;
                    var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    var winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                    var userFonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts");
                    Read(Registry.LocalMachine, winFonts, map);
                    Read(Registry.CurrentUser, userFonts, map);
                    _files = map;
                    Log.Write("lettering: " + map.Count + " installed font names read");
                    return _files;
                }
            }
        }

        private static void Read(RegistryKey root, string folder, Dictionary<string, string> map)
        {
            try
            {
                using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts"))
                {
                    if (k == null) return;
                    foreach (var name in k.GetValueNames())
                    {
                        var file = Convert.ToString(k.GetValue(name));
                        if (string.IsNullOrWhiteSpace(file)) continue;
                        if (!Path.IsPathRooted(file)) file = Path.Combine(folder, file);
                        var ext = Path.GetExtension(file).ToLowerInvariant();
                        if (ext != ".ttf" && ext != ".otf") continue;            // collections (.ttc) are left to WPF
                        var clean = Regex.Replace(name, @"\s*\((TrueType|OpenType|All res)\)\s*$", "", RegexOptions.IgnoreCase).Trim();
                        foreach (var one in clean.Split('&').Select(x => x.Trim()).Where(x => x.Length > 0))
                        {
                            if (!map.ContainsKey(one)) map[one] = file;
                            var bare = Regex.Replace(one, @"\s+Regular$", "", RegexOptions.IgnoreCase);
                            if (!map.ContainsKey(bare)) map[bare] = file;
                            // owner, 2026-12-08: "MLCRomanBoldSS-Regular" is the font "MLCRomanBoldSS" too
                            var dash = RegularTail.Replace(one, "");
                            if (dash.Length > 0 && !map.ContainsKey(dash)) map[dash] = file;
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("lettering: font list not read: " + ex.Message); }
        }

        private static readonly Regex RegularTail = new Regex(@"[\s-]+(Regular)$", RegexOptions.IgnoreCase);

        /// <summary>
        /// A font name's compare key (owner, 2026-12-08): no "-Regular" / " Regular" at the end, then only its letters and
        /// digits, lower case. "MLCRomanBoldSS-Regular" and "MLC Roman Bold SS" are both "mlcromanboldss". Pure.
        /// </summary>
        internal static string Compact(string name)
        {
            var s = RegularTail.Replace((name ?? "").Trim(), "");
            return new string(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        }

        /// <summary>
        /// True when a font of this name is installed: the registry's fonts (machine and this Windows user), WPF's families
        /// (also this user's own fonts folder) or CorelDRAW's own font list (owner, 2026-12-08: the Family name tool said an
        /// installed MLC font was not installed). Names are matched without case, then by their compare key
        /// (<see cref="Compact"/>). Call on CorelDRAW's thread (the tools do), so CorelDRAW's list can be read.
        /// </summary>
        internal static bool Installed(string font)
        {
            if (string.IsNullOrWhiteSpace(font)) return false;
            var f = font.Trim();
            if (Files.ContainsKey(f)) return true;
            if (WpfFamilies().Contains(f)) return true;
            List<string> corel = null;
            try { corel = WindowFonts.All(); } catch { }
            if (corel != null && corel.Contains(f, StringComparer.OrdinalIgnoreCase)) return true;
            var key = Compact(f);
            if (key.Length == 0) return false;
            // review, owner 2026-12-08: a name written differently ("MLCRomanBoldSS-Regular") counts only when CorelDRAW lists
            // the font under its own spelling (CorelName gives that spelling to the tools), since CorelDRAW quietly shows another
            // font for a name it does not list; the registry and WPF keys decide only when CorelDRAW's list could not be read
            if (corel != null && corel.Count > 0) return corel.Any(c => Compact(c) == key);
            return CompactNames().Contains(key);
        }

        /// <summary>
        /// The font's name as CorelDRAW lists it (review, owner 2026-12-08): the same name ignoring case, else the one with the
        /// same compare key ("MLCRomanBoldSS-Regular" gives "MLC Roman Bold SS"). The name as given when CorelDRAW's list has
        /// no such font or could not be read. Call on CorelDRAW's thread.
        /// </summary>
        internal static string CorelName(string font)
        {
            if (string.IsNullOrWhiteSpace(font)) return font;
            var f = font.Trim();
            List<string> corel = null;
            try { corel = WindowFonts.All(); } catch { }
            return CorelNameIn(f, corel) ?? f;
        }

        /// <summary>CorelDRAW's spelling of a font in the given list, or null (pure; the self-test checks it).</summary>
        internal static string CorelNameIn(string font, IEnumerable<string> corel)
        {
            if (string.IsNullOrWhiteSpace(font) || corel == null) return null;
            var f = font.Trim();
            var list = corel.Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
            var exact = list.FirstOrDefault(c => string.Equals(c.Trim(), f, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
            var key = Compact(f);
            return key.Length == 0 ? null : list.FirstOrDefault(c => Compact(c) == key);
        }

        /// <summary>The same decision on given lists (pure; the self-test checks it).</summary>
        internal static bool InstalledIn(string font, IEnumerable<string> registry, IEnumerable<string> wpf, IEnumerable<string> corel)
        {
            if (string.IsNullOrWhiteSpace(font)) return false;
            var f = font.Trim();
            var all = (registry ?? new string[0]).Concat(wpf ?? new string[0]).Concat(corel ?? new string[0]).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            if (all.Any(n => string.Equals(n.Trim(), f, StringComparison.OrdinalIgnoreCase))) return true;
            var key = Compact(f);
            if (key.Length == 0) return false;
            // review, owner 2026-12-08: by compare key only through CorelDRAW's list when it was read (see Installed)
            var cl = (corel ?? new string[0]).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            if (cl.Count > 0) return cl.Any(n => Compact(n) == key);
            return all.Any(n => Compact(n) == key);
        }

        /// <summary>The compare keys of every installed name the registry and WPF give (read once).</summary>
        private static HashSet<string> CompactNames()
        {
            var files = Files;
            var wpf = WpfFamilies();
            lock (Gate)
            {
                if (_compactNames != null) return _compactNames;
                var set = new HashSet<string>(StringComparer.Ordinal);
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var kv in files) { var k = Compact(kv.Key); if (k.Length == 0) continue; set.Add(k); if (!map.ContainsKey(k)) map[k] = kv.Value; }
                foreach (var n in wpf) { var k = Compact(n); if (k.Length > 0) set.Add(k); }
                _compactFiles = map;
                _compactNames = set;
                return set;
            }
        }

        /// <summary>The fonts installed for this Windows user only, as WPF families (read once; owner, 2026-12-08).</summary>
        private static List<FontFamily> UserFamilies()
        {
            lock (Gate)
            {
                if (_userFamilies != null) return _userFamilies;
                var list = new List<FontFamily>();
                try
                {
                    var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts");
                    if (Directory.Exists(dir)) list.AddRange(Fonts.GetFontFamilies(dir.TrimEnd('\\') + "\\"));
                }
                catch (Exception ex) { Log.Write("lettering: this user's fonts not read: " + ex.Message); }
                _userFamilies = list;
                return list;
            }
        }

        /// <summary>The family of this name among this Windows user's own fonts (by name, then by compare key), or null.</summary>
        internal static FontFamily UserFamily(string font)
        {
            if (string.IsNullOrWhiteSpace(font)) return null;
            var f = font.Trim();
            var key = Compact(f);
            FontFamily hit = null;
            foreach (var fam in UserFamilies())
            {
                IEnumerable<string> names;
                try { names = fam.FamilyNames.Values.ToList(); } catch { continue; }
                if (names.Any(n => string.Equals(n, f, StringComparison.OrdinalIgnoreCase))) return fam;
                if (hit == null && key.Length > 0 && names.Any(n => Compact(n) == key)) hit = fam;
            }
            return hit;
        }

        /// <summary>Round 17 checks (owner, 2026-12-08): names matched by their compare key.</summary>
        internal static List<string> SelfTest17()
        {
            var bad = new List<string>();
            if (Compact("MLCRomanBoldSS-Regular") != Compact("MLC Roman Bold SS")) bad.Add("fonts: MLCRomanBoldSS-Regular is not MLC Roman Bold SS (" + Compact("MLCRomanBoldSS-Regular") + ")");
            if (!InstalledIn("MLCRomanBoldSS-Regular", null, null, new[] { "Arial", "MLC Roman Bold SS" })) bad.Add("fonts: a registry-style name not found through CorelDRAW's list");
            if (!InstalledIn("MLC Roman Bold SS", new[] { "MLCRomanBoldSS-Regular" }, null, null)) bad.Add("fonts: CorelDRAW's name not found in the registry's");
            if (!InstalledIn("arial", null, new[] { "Arial" }, null)) bad.Add("fonts: case should not matter");
            if (InstalledIn("No Such Font 123", new[] { "Arial" }, new[] { "Times New Roman" }, new[] { "MLC Roman Bold SS" })) bad.Add("fonts: an unknown font counted as installed");
            if (InstalledIn("  ", new[] { "Arial" }, null, null)) bad.Add("fonts: an empty name counted as installed");
            // review, owner 2026-12-08: a differently written name counts only when CorelDRAW lists it, and its spelling is used
            if (InstalledIn("MLCRomanBoldSS-Regular", new[] { "MLC Roman Bold SS" }, null, new[] { "Arial" })) bad.Add("fonts: a name CorelDRAW does not list counted as installed");
            if (CorelNameIn("MLCRomanBoldSS-Regular", new[] { "Arial", "MLC Roman Bold SS" }) != "MLC Roman Bold SS") bad.Add("fonts: CorelDRAW's spelling not given for MLCRomanBoldSS-Regular");
            if (CorelNameIn("arial", new[] { "Arial" }) != "Arial") bad.Add("fonts: CorelDRAW's spelling not given for arial");
            if (CorelNameIn("No Such Font 123", new[] { "Arial" }) != null) bad.Add("fonts: an unknown font was given a CorelDRAW name");
            return bad;
        }

        private static HashSet<string> WpfFamilies()
        {
            lock (Gate)
            {
                if (_wpfFamilies != null) return _wpfFamilies;
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach (var f in Fonts.SystemFontFamilies)
                        foreach (var n in f.FamilyNames.Values.Concat(new[] { f.Source })) names.Add(n);
                }
                catch (Exception ex) { Log.Write("lettering: WPF font list not read: " + ex.Message); }
                // owner, 2026-12-08: and this Windows user's own fonts
                foreach (var f in UserFamilies())
                {
                    try { foreach (var n in f.FamilyNames.Values) names.Add(n); } catch { }
                }
                _wpfFamilies = names;
                return names;
            }
        }

        // the font files the registry lists for a font, in the order Face tries them (none opened here). Owner, 2026-12-09
        // ("MLC Broad Double Outline CR Outlined" shown flat): when no listed name is the font, a name cut to 31 characters
        // by Windows ("MLC Broad Double Outline CR Out") is the start of an installed name, and the font files' own names
        // (FontNames: family, full, PostScript, typographic family and style) are matched too. prefer: the name Windows
        // itself gives the font (GdiGlyphs.Describe), whose files go first when several match a cut name.
        private static List<string> FilesFor(string font, bool bold, bool italic, string prefer = null)
        {
            var found = new List<string>();
            void Add(string file) { if (!string.IsNullOrEmpty(file) && File.Exists(file) && !found.Contains(file, StringComparer.OrdinalIgnoreCase)) found.Add(file); }
            var tries = new List<string>();
            if (bold && italic) tries.Add(font + " Bold Italic");
            if (bold) tries.Add(font + " Bold");
            if (italic) tries.Add(font + " Italic");
            tries.Add(font);
            // owner, 2026-12-09: "Regular" only when the name names no other style ("... Outlined" has no "... Outlined Regular")
            if (!NamesStyle(font)) tries.Add(font + " Regular");
            foreach (var t in tries)
            {
                // owner, 2026-12-08: by the compare key too ("MLC Roman Bold SS" is the file of "MLCRomanBoldSS-Regular")
                string file;
                if (!Files.TryGetValue(t, out file))
                {
                    CompactNames();
                    Dictionary<string, string> cf;
                    lock (Gate) cf = _compactFiles;
                    if (cf == null || !cf.TryGetValue(Compact(t), out file)) continue;
                }
                Add(file);
            }
            if (found.Count > 0) return found;
            // a cut name (or one the registry does not list): the registry's names that start with it, then the files' own names
            var hits = new List<(string File, int Rank, bool Preferred)>();
            bool Prefers(string n) { if (prefer == null) return false; int pr = NameMatch(prefer, n); return pr >= 0 && pr <= 1; }
            foreach (var kv in Files)
            {
                int r = NameMatch(font, kv.Key);
                if (r >= 0) hits.Add((kv.Value, r * 10, Prefers(kv.Key)));
            }
            // review 2026-12-09: the font files' own names are read only when the registry has no name for it
            if (hits.Count == 0)
            foreach (var e in FontNames())
            {
                int r = e.Names.Select(n => NameMatch(font, n)).Where(x => x >= 0).DefaultIfEmpty(-1).Min();
                if (r < 0) continue;
                // the style asked: a bold or italic text takes the file whose style says so first
                int style = (StyleHas(e.Style, "bold") == bold ? 0 : 1) + (StyleHas(e.Style, "italic", "oblique") == italic ? 0 : 1);
                hits.Add((e.File, r * 10 + style, e.Names.Any(Prefers)));
            }
            foreach (var h in hits.OrderBy(x => x.Preferred ? 0 : 1).ThenBy(x => x.Rank).ThenBy(x => x.File, StringComparer.OrdinalIgnoreCase)) Add(h.File);
            return found;
        }

        private static bool StyleHas(string style, params string[] words) => words.Any(w => (style ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);

        // ------------------------------------------------------------ names cut by Windows (owner, 2026-12-09)

        /// <summary>The most characters Windows keeps of a font's name (LOGFONT's face name: 32 with its end), and so CorelDRAW's
        /// text font name: "MLC Broad Double Outline CR Outlined" comes as "MLC Broad Double Outline CR Out".</summary>
        internal const int CutAt = 31;

        /// <summary>Whether a font name may have been cut by Windows (pure): 31 characters, or 30 when the cut fell on a
        /// space (trimmed).</summary>
        internal static bool MaybeCut(string name)
        {
            var n = (name ?? "").Trim();
            return n.Length >= CutAt - 1 && n.Length <= CutAt;
        }

        private static readonly Regex OtherStyle = new Regex(@"(^|[\s-])(Outlined|Outline|Shadow|Inline|Bold|Italic|Oblique|Light|Medium|Black|Heavy|Thin|Condensed|Narrow|Semibold|Demi)$", RegexOptions.IgnoreCase);

        /// <summary>Whether a font name ends in a style other than Regular ("... Outlined", "... Bold"; pure): such a name is
        /// never matched to the font's Regular file.</summary>
        internal static bool NamesStyle(string name) => OtherStyle.IsMatch((name ?? "").Trim());

        /// <summary>
        /// How well an installed name (registry, or a font file's own) names CorelDRAW's font (pure): 0 the same name, 1 the
        /// same compare key (<see cref="Compact"/>), 2 CorelDRAW's name was cut by Windows (<see cref="MaybeCut"/>) and is the
        /// start of this one, 3 the same with only their letters and digits; -1 not this font.
        /// </summary>
        internal static int NameMatch(string corel, string installed)
        {
            if (string.IsNullOrWhiteSpace(corel) || string.IsNullOrWhiteSpace(installed)) return -1;
            var c = corel.Trim();
            var n = installed.Trim();
            if (string.Equals(c, n, StringComparison.OrdinalIgnoreCase)) return 0;
            var kc = Compact(c);
            if (kc.Length > 0 && kc == Compact(n)) return 1;
            if (!MaybeCut(c) || n.Length <= c.Length) return -1;
            if (n.StartsWith(c, StringComparison.OrdinalIgnoreCase)) return 2;
            // only letters and digits ("MLCBroadDoubleOutlineCR-Outlined"), "-Regular" kept so a cut name still lines up
            var rc = new string(c.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
            var rn = new string(n.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
            if (rc.Length >= 8 && rn.Length > rc.Length && rn.StartsWith(rc, StringComparison.Ordinal)) return 3;
            return -1;
        }

        /// <summary>The names of a list that are CorelDRAW's font, best first (<see cref="NameMatch"/>; pure).</summary>
        internal static List<string> Matching(string corel, IEnumerable<string> names)
            => (names ?? Enumerable.Empty<string>()).Select(n => (N: n, R: NameMatch(corel, n))).Where(x => x.R >= 0)
                .OrderBy(x => x.R).ThenBy(x => x.N, StringComparer.OrdinalIgnoreCase).Select(x => x.N).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>
        /// Whether the font Windows gives for a name is that font (pure; GdiGlyphs.Describe): Windows quietly gives another
        /// font (Arial) for a name it does not know, so its family, face or full name must be the name asked, or start with
        /// it when the name was cut.
        /// </summary>
        internal static bool SameFont(string asked, params string[] given)
            => (given ?? new string[0]).Any(g => NameMatch(asked, g) >= 0);

        /// <summary>Whether a name is an installed font's, by the registry's names and the font files' own (Windows' own
        /// folders only; <see cref="NameMatch"/>). For the 3D view's last way (GdiGlyphs): only installed fonts.</summary>
        internal static bool InstalledInWindows(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            foreach (var kv in Files) if (NameMatch(name, kv.Key) >= 0 && InWindowsFonts(kv.Value)) return true;
            return FontNames().Any(e => e.Names.Any(n => NameMatch(name, n) >= 0));
        }

        private static List<(string File, List<string> Names, string Style)> _fontNames;

        /// <summary>
        /// Every font file in Windows' own font folders (the machine's and this Windows user's, top level only, as
        /// <see cref="InWindowsFonts"/>) with its own names (<see cref="FontNameTable"/>): family, full, PostScript, typographic
        /// family, and those with their style ("MLC Broad Double Outline CR" + "Outlined"). Read once, only when a font name
        /// is not found otherwise. No other folder is ever read.
        /// </summary>
        internal static List<(string File, List<string> Names, string Style)> FontNames()
        {
            // review 2026-12-09: a shop with thousands of fonts must not hold CorelDRAW up: they are read on a background
            // thread, waited for at most FontNamesWaitMs; until they are read none is given (the 3D view tries the font
            // again later, FaceVector.FontRetryMs)
            System.Threading.Tasks.Task<List<(string File, List<string> Names, string Style)>> t;
            lock (Gate)
            {
                if (_fontNames != null) return _fontNames;
                if (_fontNamesTask == null) _fontNamesTask = System.Threading.Tasks.Task.Run(() => ReadFontNames());
                t = _fontNamesTask;
            }
            try
            {
                if (t.Wait(FontNamesWaitMs)) return t.Result;
            }
            catch (Exception ex)
            {
                Log.Write("lettering: the installed fonts' names were not read: " + (ex.InnerException ?? ex).Message);
                lock (Gate) { if (_fontNamesTask == t) _fontNamesTask = null; }
                return new List<(string, List<string>, string)>();
            }
            Log.Write("lettering: the installed fonts' names are still being read (in the background); a font found only by them is tried again later");
            return new List<(string, List<string>, string)>();
        }

        private static System.Threading.Tasks.Task<List<(string File, List<string> Names, string Style)>> _fontNamesTask;

        /// <summary>How long a lookup waits for the installed fonts' names to be read (ms; they go on in the background).</summary>
        internal const int FontNamesWaitMs = 1500;

        private static List<(string File, List<string> Names, string Style)> ReadFontNames()
        {
            var list = new List<(string, List<string>, string)>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts") })
            {
                try
                {
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                    foreach (var file in Directory.EnumerateFiles(dir))
                    {
                        var ext = Path.GetExtension(file).ToLowerInvariant();
                        if (ext != ".ttf" && ext != ".otf" && ext != ".ttc") continue;
                        if (!InWindowsFonts(file)) continue;
                        var names = FontNameTable.ReadFile(file);
                        if (names.Count == 0) continue;
                        list.Add((file, NamesOf(names, out var style), style));
                    }
                }
                catch (Exception ex) { Log.Write("lettering: font names not read in " + dir + ": " + ex.Message); }
            }
            Log.Write("lettering: the names of " + list.Count + " font files read in " + sw.ElapsedMilliseconds + " ms");
            lock (Gate) { _fontNames = list; }
            return list;
        }

        /// <summary>The names a font file answers to (pure): ids 1, 4, 6, 16, and 16 + 17 and 1 + 2 joined by a space; style:
        /// its subfamily (17, else 2).</summary>
        internal static List<string> NamesOf(IList<(int Id, string Text)> table, out string style)
        {
            string Get(int id) => table?.Where(x => x.Id == id).Select(x => x.Text).FirstOrDefault();
            var names = new List<string>();
            void Add(string n) { n = (n ?? "").Trim(); if (n.Length > 0 && !names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n); }
            string fam = Get(1), sub = Get(2), full = Get(4), ps = Get(6), tfam = Get(16), tsub = Get(17);
            Add(fam); Add(full); Add(ps); Add(tfam);
            if (tfam != null && tsub != null) Add(tfam + " " + tsub);
            if (fam != null && sub != null && !string.Equals(sub, "Regular", StringComparison.OrdinalIgnoreCase)) Add(fam + " " + sub);
            style = tsub ?? sub ?? "";
            return names;
        }

        /// <summary>Owner, 2026-12-09: font names cut by Windows and a font's own names (pure but for Arial's file).</summary>
        internal static List<string> SelfTestCut()
        {
            var bad = new List<string>();
            const string cut = "MLC Broad Double Outline CR Out";
            if (cut.Length != CutAt || !MaybeCut(cut)) bad.Add("fonts: the owner's cut name is not taken for a cut name");
            if (MaybeCut("MLC Roman Bold SS")) bad.Add("fonts: a short name is taken for a cut one");
            // the registry of the owner's PC (2026-12-09): the exact name, and the file-style name
            var reg = new[] { "MLC Broad Double Outline CR Outlined", "MLCBroadDoubleOutlineCR-Outlined", "MLC Broad Double Outline CR", "MLCBroadDoubleOutlineCR-Regular", "MLC Roman Bold SS", "Arial" };
            var m = Matching(cut, reg);
            if (m.Count != 2 || m[0] != "MLC Broad Double Outline CR Outlined" || m[1] != "MLCBroadDoubleOutlineCR-Outlined")
                bad.Add("fonts: the cut name does not find the Outlined font first, and only it: " + string.Join(" | ", m));
            if (Matching(cut, new[] { "MLCBroadDoubleOutlineCR-Outlined" }).Count != 1) bad.Add("fonts: the cut name does not find the file-style name");
            if (NameMatch("MLC Broad Double Outline CR", "MLC Broad Double Outline CR Outlined") >= 0) bad.Add("fonts: an uncut name matched a longer one");
            if (NameMatch("MLC Roman Bold SS", "MLCRomanBoldSS-Regular") != 1) bad.Add("fonts: MLC Roman Bold SS no longer finds its file-style name");
            if (NameMatch("MLC Broad Double Outline CR Outlined", "MLCBroadDoubleOutlineCR-Outlined") != 1) bad.Add("fonts: the full name does not find the file-style name");
            // two fonts whose names are the same for 31 characters: both found (Windows then says which, GdiGlyphs.Describe)
            var two = Matching("MLC Double Outline SKS 2in-3.5i", new[] { "MLC Double Outline SKS 2in-3.5in Outlined", "MLC Double Outline SKS 2in-3.5in Regular", "MLC Double Outline SKS 1.25in-1.75in Outlined" });
            if (two.Count != 2) bad.Add("fonts: a cut name shared by two fonts gives " + two.Count);
            if (!NamesStyle("MLC Broad Double Outline CR Outlined") || NamesStyle("MLC Roman Bold SS") || !NamesStyle("Helvetica Bold")) bad.Add("fonts: a style at the end of a name");
            // the font file's own name table, as read from the owner's font on 2026-12-09
            var table = FontNameTable.Parse(FontNameTable.Build(new[] { (1, "MLC Broad Double Outline CR Outlined"), (2, "Regular"), (4, "MLC Broad Double Outline CR Outlined"),
                (6, "MLCBroadDoubleOutlineCR-Outlined"), (16, "MLC Broad Double Outline CR"), (17, "Outlined"), (5, "Version 1.0") }));
            var names = NamesOf(table, out var style);
            if (table.Count != 6 || style != "Outlined") bad.Add("fonts: the name table read back: " + table.Count + " names, style " + style);
            if (!names.Contains("MLC Broad Double Outline CR Outlined") || !names.Contains("MLCBroadDoubleOutlineCR-Outlined") || !names.Contains("MLC Broad Double Outline CR"))
                bad.Add("fonts: a font's own names: " + string.Join(" | ", names));
            if (Matching(cut, names).Count == 0) bad.Add("fonts: the cut name does not find the font by its own names");
            if (!SameFont(cut, "Arial", "MLC Broad Double Outline CR Outlined") || SameFont(cut, "Arial", "Arial Regular") || SameFont("MLC Roman Bold SS", "Arial"))
                bad.Add("fonts: Windows' answer for a name is not checked against it");
            if (FontNameTable.Parse(new byte[] { 0, 0, 0 }).Count != 0 || FontNameTable.Parse(null).Count != 0) bad.Add("fonts: a broken name table gives names");
            // a real font in Windows' own folder: Arial names itself Arial
            var arial = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
            if (File.Exists(arial))
            {
                var an = NamesOf(FontNameTable.ReadFile(arial), out _);
                if (!an.Contains("Arial") || !an.Contains("ArialMT")) bad.Add("fonts: Arial's own names: " + string.Join(" | ", an));
            }
            return bad;
        }

        /// <summary>
        /// The listed font files that may be opened for the 3D views (pure but for <paramref name="allowed"/>): only those in
        /// Windows' own font folders, in the order given; <paramref name="elsewhere"/>: some file was left out. Correctness
        /// review 2026-12-09: the files are filtered BEFORE any is opened (Face tries every listed file in turn, so a broken
        /// file in Windows' folders let it open the next one, which could be a vendor's).
        /// </summary>
        internal static List<string> WindowsFiles(IEnumerable<string> listed, Func<string, bool> allowed, out bool elsewhere)
        {
            elsewhere = false;
            var list = new List<string>();
            foreach (var f in listed ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(f)) continue;
                if (allowed != null && allowed(f)) list.Add(f); else elsewhere = true;
            }
            return list;
        }

        private static readonly Dictionary<string, GlyphTypeface> WinFaces = new Dictionary<string, GlyphTypeface>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The glyphs of a font for the 3D views (owner rule 2026-12-09: never another vendor's font file): only a file the
        /// registry lists for it in Windows' own font folders (<see cref="InWindowsFonts"/>) is ever opened; no WPF family
        /// lookup (that opens a file of unknown place). Null when none: <paramref name="elsewhere"/> says whether the font is
        /// installed only outside Windows' folders. The lettering tool's own <see cref="Face"/> is unchanged.
        /// </summary>
        internal static GlyphTypeface WindowsFace(string font, bool bold, bool italic, out bool elsewhere) => WindowsFace(font, bold, italic, out elsewhere, out _);

        /// <summary>As <see cref="WindowsFace(string, bool, bool, out bool)"/>; file: the font file used (for the log).
        /// Owner, 2026-12-09: a name Windows cut to 31 characters may start two installed names; Windows itself is asked
        /// which font it gives for it (GdiGlyphs.Describe: its full family name, no file opened), and that font's files go
        /// first.</summary>
        internal static GlyphTypeface WindowsFace(string font, bool bold, bool italic, out bool elsewhere, out string file)
        {
            elsewhere = false; file = null;
            if (string.IsNullOrWhiteSpace(font)) return null;
            font = font.Trim();
            var key = font + "|" + bold + "|" + italic;
            lock (Gate)
            {
                if (WinFaces.TryGetValue(key, out var known))
                {
                    WinElsewhere.TryGetValue(key, out elsewhere);
                    try { file = known?.FontUri.LocalPath; } catch { }
                    return known;
                }
            }
            string prefer = null;
            if (MaybeCut(font))
            {
                try
                {
                    var info = DeepCarve.Corel.Proof3D.GdiGlyphs.Describe(font, bold, italic);
                    if (info != null && SameFont(font, info.Family, info.Face, info.Full)) prefer = info.Family;
                }
                catch (Exception ex) { Log.Write("lettering: Windows was not asked which font " + font + " is: " + ex.Message); }
            }
            var files = WindowsFiles(FilesFor(font, bold, italic, prefer), InWindowsFonts, out elsewhere);
            GlyphTypeface face = null;
            foreach (var f in files)
            {
                try { face = new GlyphTypeface(new Uri(f)); file = f; break; }
                catch (Exception ex) { Log.Write("lettering: font file not read " + Path.GetFileName(f) + ": " + ex.Message); }
            }
            lock (Gate) { WinFaces[key] = face; WinElsewhere[key] = elsewhere; }
            return face;
        }

        private static readonly Dictionary<string, bool> WinElsewhere = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Whether a font file is in one of Windows' own font folders (the machine's, or this Windows user's). Owner rule
        /// (2026-12-09, 3D views): the 3D view builds lettering only from fonts installed there, never from a font file kept
        /// in another program's or vendor's own folders; such a text is refused (shown flat) rather than its file opened.
        /// </summary>
        internal static bool InWindowsFonts(string file)
        {
            if (string.IsNullOrWhiteSpace(file)) return false;
            try
            {
                var full = Path.GetFullPath(file);
                foreach (var dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts") })
                {
                    if (string.IsNullOrEmpty(dir)) continue;
                    var d = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
                    if (full.StartsWith(d, StringComparison.OrdinalIgnoreCase) && full.IndexOf('\\', d.Length) < 0) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>The glyphs of a font, or null when it cannot be read.</summary>
        internal static GlyphTypeface Face(string font, bool bold, bool italic)
        {
            if (string.IsNullOrWhiteSpace(font)) return null;
            font = font.Trim();
            var key = font + "|" + bold + "|" + italic;
            lock (Gate) { if (Faces.TryGetValue(key, out var known)) return known; }
            GlyphTypeface face = null;
            foreach (var file in FilesFor(font, bold, italic))
            {
                try { face = new GlyphTypeface(new Uri(file)); break; }
                catch (Exception ex) { Log.Write("lettering: font file not read " + Path.GetFileName(file) + ": " + ex.Message); }
            }
            // owner, 2026-12-08: a font installed for this Windows user only is read from its own folder's families
            var userFam = face == null ? UserFamily(font) : null;
            if (face == null && (userFam != null || WpfFamilies().Contains(font)))
            {
                try
                {
                    var tf = new Typeface(userFam ?? new FontFamily(font), italic ? FontStyles.Italic : FontStyles.Normal,
                        bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
                    if (!tf.TryGetGlyphTypeface(out face)) face = null;
                }
                catch { face = null; }
            }
            lock (Gate) { Faces[key] = face; }
            return face;
        }

        /// <summary>
        /// How far one character's glyph curve rises above the baseline at a font size of 1 inch (em), or null when
        /// the font has no such character. Anything below the baseline (a Q's tail, a J, old-style digits) is not
        /// counted. Cached.
        /// </summary>
        internal static double? GlyphHeight(GlyphTypeface face, char ch)
        {
            if (face == null) return null;
            var key = face.FontUri + "|" + face.FaceNames.Values.FirstOrDefault() + "|" + (int)ch;
            lock (Gate) { if (Heights.TryGetValue(key, out var h)) return h > 0 ? h : (double?)null; }
            double height = 0;
            try
            {
                if (face.CharacterToGlyphMap.TryGetValue(ch, out ushort index))
                {
                    // WPF glyph outlines have the baseline at y = 0 with y pointing down: the top above the baseline is -Top
                    var outline = face.GetGlyphOutline(index, 1.0, 1.0);
                    if (outline != null && !outline.Bounds.IsEmpty) height = Math.Max(0, -outline.Bounds.Top);
                }
            }
            catch { height = 0; }
            lock (Gate) { Heights[key] = height; }
            return height > 0 ? height : (double?)null;
        }

        /// <summary>
        /// The letter height in this font, at a font size of 1 inch: the height of its capital H above the baseline
        /// (what the shop calls letter height). A font with no H uses the middle height of the capitals and digits in
        /// the words (so one swash capital does not set it). Null when the font cannot be read.
        /// </summary>
        internal static double? CapHeightPerEm(string font, bool bold, bool italic, string words)
        {
            var face = Face(font, bold, italic);
            if (face == null) return null;
            var h = GlyphHeight(face, 'H');
            if (h != null) return h;
            var heights = new List<double>();
            foreach (var ch in (words ?? "").Distinct())
            {
                if (!(char.IsUpper(ch) || char.IsDigit(ch))) continue;
                var g = GlyphHeight(face, ch);
                if (g != null) heights.Add(g.Value);
            }
            if (heights.Count == 0) return null;
            heights.Sort();
            return heights[heights.Count / 2];
        }
    }
}
