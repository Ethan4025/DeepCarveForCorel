// Copied from Documents\Monu-Cad Converted\Monu-Cad Converter App\src\MonuCad.Core (owner's own code). Keep the two copies the same.
// Monu-Cad lettering fonts. Mcfonts.lst (an INI file) maps each font title to its file:
//   [Press Modified Roman]
//   fontfile = mcalf010
//   dtafile  = ...        (95 x 95 kerning table, not used)
// Each mcalfNNN.fnt is an MCD2 file whose component definitions are the letters, named prefix + character
// (e.g. SKMA = "A", SKMCOMMA = ","). Letters are 1 unit tall (cap height), centred on x = 0, sitting on y = 0.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MonuCad
{
    public sealed class MonuCadFont
    {
        public string File, Title;
        public string Prefix = "";
        public Dictionary<string, McdComponentDef> Glyphs = new Dictionary<string, McdComponentDef>();
    }

    public sealed class FontLibrary
    {
        public string Dir { get; }
        readonly Dictionary<string, Dictionary<string, string>> index = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, MonuCadFont> cache = new Dictionary<string, MonuCadFont>(StringComparer.OrdinalIgnoreCase);
        /// <summary>font file name without extension (lower case) -> title</summary>
        public Dictionary<string, string> Titles { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public FontLibrary(string dir)
        {
            Dir = dir;
            if (dir == null || !Directory.Exists(dir)) return;
            foreach (var name in new[] { "Mcfonts.lst-full", "Mcfonts.lst" })
            {
                var f = Path.Combine(dir, name);
                if (!System.IO.File.Exists(f)) continue;
                string cur = null;
                foreach (var l in System.IO.File.ReadAllLines(f, System.Text.Encoding.GetEncoding(28591)))
                {
                    var m = Regex.Match(l, @"^\[(.+)\]");
                    if (m.Success) { cur = m.Groups[1].Value; if (!index.ContainsKey(cur)) index[cur] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); continue; }
                    var k = cur == null ? Match.Empty : Regex.Match(l, @"^(\w+)\s*=\s*([^\s;]+)");
                    if (k.Success && !index[cur].ContainsKey(k.Groups[1].Value)) index[cur][k.Groups[1].Value] = k.Groups[2].Value;
                    if (k.Success && k.Groups[1].Value.Equals("fontfile", StringComparison.OrdinalIgnoreCase) && !Titles.ContainsKey(k.Groups[2].Value)) Titles[k.Groups[2].Value] = cur;
                }
            }
        }

        public bool HasIndex => index.Count > 0;

        /// <summary>Looks for a Monu-Cad Fonts folder: next to the files, in the usual install folders, or returns null.</summary>
        public static string Find(string nearFolder)
        {
            var tries = new List<string>();
            for (var d = nearFolder; !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
            {
                tries.Add(Path.Combine(d, "Fonts"));
                if (tries.Count > 4) break;
            }
            foreach (var root in new[] { @"C:\", @"C:\Program Files", @"C:\Program Files (x86)" })
            {
                try { tries.AddRange(Directory.GetDirectories(root, "MONU-CAD*").Select(d => Path.Combine(d, "Fonts"))); } catch { }
            }
            return tries.FirstOrDefault(d => Directory.Exists(d) && (System.IO.File.Exists(Path.Combine(d, "Mcfonts.lst")) || System.IO.File.Exists(Path.Combine(d, "Mcfonts.lst-full"))));
        }

        public MonuCadFont Get(string title)
        {
            if (string.IsNullOrEmpty(title) || !index.TryGetValue(title, out var e) || !e.TryGetValue("fontfile", out var ff)) return null;
            string file;
            try { file = Directory.GetFiles(Dir).FirstOrDefault(x => Path.GetFileName(x).Equals(ff + ".fnt", StringComparison.OrdinalIgnoreCase)); }
            catch { return null; }
            if (file == null) return null;
            if (cache.TryGetValue(file, out var font)) return font;
            var mf = McdFile.Load(file);
            font = new MonuCadFont { File = file, Title = title };
            foreach (var d in mf.Defs.OfType<McdComponentDef>()) font.Glyphs[d.Name] = d;
            // the glyph name prefix is the shortest prefix of the letters ending in "A", e.g. "SKM" in "SKMA"
            var prefixes = new List<string>();
            foreach (var n in font.Glyphs.Keys)
                if (Regex.IsMatch(n, "^[A-Z]+[A-Z]$") && n.EndsWith("A") && !prefixes.Contains(n.Substring(0, n.Length - 1))) prefixes.Add(n.Substring(0, n.Length - 1));
            font.Prefix = prefixes.OrderBy(p => p.Length).FirstOrDefault() ?? "";
            cache[file] = font;
            return font;
        }
    }
}
