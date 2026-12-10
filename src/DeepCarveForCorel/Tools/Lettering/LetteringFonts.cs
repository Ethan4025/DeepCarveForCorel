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

        // the font files the registry lists for a font, in the order Face tries them (none opened here)
        private static IEnumerable<string> FilesFor(string font, bool bold, bool italic)
        {
            var tries = new List<string>();
            if (bold && italic) tries.Add(font + " Bold Italic");
            if (bold) tries.Add(font + " Bold");
            if (italic) tries.Add(font + " Italic");
            tries.Add(font);
            tries.Add(font + " Regular");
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
                if (!File.Exists(file)) continue;
                yield return file;
            }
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
        internal static GlyphTypeface WindowsFace(string font, bool bold, bool italic, out bool elsewhere)
        {
            elsewhere = false;
            if (string.IsNullOrWhiteSpace(font)) return null;
            font = font.Trim();
            var files = WindowsFiles(FilesFor(font, bold, italic), InWindowsFonts, out elsewhere);
            var key = font + "|" + bold + "|" + italic;
            lock (Gate) { if (WinFaces.TryGetValue(key, out var known)) return known; }
            GlyphTypeface face = null;
            foreach (var file in files)
            {
                try { face = new GlyphTypeface(new Uri(file)); break; }
                catch (Exception ex) { Log.Write("lettering: font file not read " + Path.GetFileName(file) + ": " + ex.Message); }
            }
            lock (Gate) { WinFaces[key] = face; }
            return face;
        }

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
