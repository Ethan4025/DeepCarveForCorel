using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// A saved lettering style (owner answer 6, round 11, 2026-12-08): what "Save lettering style" read from a sample the
    /// owner built in CorelDRAW, and what "Apply lettering style" puts on other lettering. One JSON file per style in
    /// Documents\DeepCarve\Lettering styles. Plain data: no CorelDRAW here (LetteringStyleTools reads and draws).
    ///   fill    the letters' own fill (granite, a finish shade, a plain color, no fill, or "keep": not changed);
    ///   pen     the letters' outline (pen), or none;
    ///   layers  outlines around (offset above 0: grown outward, behind the letters) or inside (below 0: shrunk, on top);
    ///   shadow  a solid shadow down and to the right, behind everything;
    ///   bevel   the chisel bevel (a bevel-only extrude, as Chisel bevel makes it);
    ///   notRead what the sample had that the style could not read or keep, in plain words (shown when saved).
    /// </summary>
    internal sealed class LetterStyle
    {
        /// <summary>The file format this add-on writes and reads.</summary>
        internal const int CurrentVersion = 1;

        [JsonProperty("version")] public int Version = CurrentVersion;
        [JsonProperty("name")] public string Name;
        /// <summary>When it was saved (local time, yyyy-MM-dd HH:mm).</summary>
        [JsonProperty("saved")] public string Saved;
        /// <summary>What the sample was, e.g. "SMITH (Times New Roman, 72 pt)" or "letters in curves".</summary>
        [JsonProperty("sample")] public string Sample;
        [JsonProperty("fill")] public StyleFill Fill = new StyleFill();
        [JsonProperty("pen", NullValueHandling = NullValueHandling.Ignore)] public StylePen Pen;
        [JsonProperty("layers")] public List<StyleLayer> Layers = new List<StyleLayer>();
        [JsonProperty("shadow", NullValueHandling = NullValueHandling.Ignore)] public StyleShadow Shadow;
        [JsonProperty("bevel", NullValueHandling = NullValueHandling.Ignore)] public StyleBevel Bevel;
        [JsonProperty("notRead")] public List<string> NotRead = new List<string>();

        /// <summary>The largest outward layer's offset (how far the outline reaches past the letters), or 0.</summary>
        [JsonIgnore] public double Reach => Layers.Where(l => l.Offset > 0).Select(l => l.Offset).DefaultIfEmpty(0).Max();
    }

    /// <summary>A fill: kind "granite" (a library granite and finish), "finish" (the finish's shade; a granite may be named
    /// so Bring back granite knows it), "color" (one plain color), "none" (no fill) or "keep" (left as it is).</summary>
    internal sealed class StyleFill
    {
        [JsonProperty("kind")] public string Kind = "keep";
        [JsonProperty("granite", NullValueHandling = NullValueHandling.Ignore)] public string Granite;
        [JsonProperty("graniteName", NullValueHandling = NullValueHandling.Ignore)] public string GraniteName;
        /// <summary>The finish's name as the granite tags keep it (Polish, Frost, Dusted, Rough, Pitched, Starburst, Lettering, White).</summary>
        [JsonProperty("finish", NullValueHandling = NullValueHandling.Ignore)] public string Finish;
        /// <summary>"CMYK c,m,y,k" or "RGB r,g,b" (<see cref="StyleColor"/>).</summary>
        [JsonProperty("color", NullValueHandling = NullValueHandling.Ignore)] public string Color;
    }

    /// <summary>An outline pen: width in inches, color, behind the fill or not, corners "Round", "Square" or "Bevel".</summary>
    internal sealed class StylePen
    {
        [JsonProperty("width")] public double Width;
        [JsonProperty("color")] public string Color;
        [JsonProperty("behindFill")] public bool BehindFill;
        [JsonProperty("corners")] public string Corners = "Round";
    }

    /// <summary>One outline layer made from the letters' shape: grown (offset above 0, behind) or shrunk (below 0, on top).</summary>
    internal sealed class StyleLayer
    {
        [JsonProperty("offset")] public double Offset;
        [JsonProperty("corners")] public string Corners = "Round";
        [JsonProperty("fill")] public StyleFill Fill = new StyleFill { Kind = "color", Color = "CMYK 0,0,0,100" };
        [JsonProperty("pen", NullValueHandling = NullValueHandling.Ignore)] public StylePen Pen;
        /// <summary>Where it was read from ("shape behind", "CorelDRAW contour", "shape on top").</summary>
        [JsonProperty("from", NullValueHandling = NullValueHandling.Ignore)] public string From;
    }

    /// <summary>A solid shadow reaching <see cref="Depth"/> inches down and to the right.</summary>
    internal sealed class StyleShadow
    {
        [JsonProperty("depth")] public double Depth;
        [JsonProperty("fill")] public StyleFill Fill = new StyleFill { Kind = "color", Color = "CMYK 0,0,0,100" };
    }

    /// <summary>The chisel bevel: depth (inches) and angle of a bevel-only extrude, its light and shading color.</summary>
    internal sealed class StyleBevel
    {
        [JsonProperty("depth")] public double Depth = 0.03;
        [JsonProperty("angle")] public double Angle = 45;
        /// <summary>CorelDRAW's light position name (cdrLightFrontTopLeft ...), or null for the top left.</summary>
        [JsonProperty("light", NullValueHandling = NullValueHandling.Ignore)] public string Light;
        [JsonProperty("lightIntensity")] public int LightIntensity = 100;
        [JsonProperty("shading", NullValueHandling = NullValueHandling.Ignore)] public string Shading;
        /// <summary>Where it was read from ("chisel bevel", "CorelDRAW extrude", "CorelDRAW Bevel effect (not readable)").</summary>
        [JsonProperty("from", NullValueHandling = NullValueHandling.Ignore)] public string From;
    }

    /// <summary>Colors kept as text: "CMYK c,m,y,k" (0..100) or "RGB r,g,b" (0..255).</summary>
    internal static class StyleColor
    {
        internal static string Cmyk(int c, int m, int y, int k) => "CMYK " + c + "," + m + "," + y + "," + k;
        internal static string Rgb(int r, int g, int b) => "RGB " + r + "," + g + "," + b;

        /// <summary>Reads a color text. False (and nothing) when it is not one of the two forms or a value is out of range.</summary>
        internal static bool Parse(string text, out bool cmyk, out int[] values)
        {
            cmyk = false; values = null;
            var t = (text ?? "").Trim();
            int sp = t.IndexOf(' ');
            if (sp < 0) return false;
            var kind = t.Substring(0, sp).ToUpperInvariant();
            var parts = t.Substring(sp + 1).Split(',').Select(p => p.Trim()).ToArray();
            int max;
            if (kind == "CMYK" && parts.Length == 4) { cmyk = true; max = 100; }
            else if (kind == "RGB" && parts.Length == 3) max = 255;
            else return false;
            var v = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i]) || v[i] < 0 || v[i] > max) return false;
            values = v;
            return true;
        }
    }

    /// <summary>
    /// The lettering styles on disk: one JSON file each, named after the style, in a folder (Documents\DeepCarve\Lettering
    /// styles for the add-on; a temp folder for the self-test). A file is never replaced without being asked: Save refuses a
    /// name already used unless told to replace, and then the old file is moved to the Deleted folder first. Delete moves
    /// the file to the Deleted folder too (nothing is lost).
    /// </summary>
    internal static class LetteringStyleStore
    {
        internal const string FolderName = "Lettering styles";
        internal const string DeletedFolder = "Deleted";
        internal const int MaxName = 60, MaxLayers = 8;
        /// <summary>The largest outline offset a style may keep, in inches (either way).</summary>
        internal const double MaxOffset = 2;

        // round 11 review: CorelDRAW's own Bevel effect cannot be read (or made) by the add-on. Save marks it with this
        // From, then asks: leave the bevel out (the first choice), or use the shop's Chisel bevel in its place. Nothing
        // made up goes into a style without the user saying so.
        internal const string UnreadableBevel = "CorelDRAW Bevel effect (not readable)";
        internal const string ChiselInPlace = "the shop's Chisel bevel, in place of CorelDRAW's Bevel effect";
        internal const string BevelNotRead = "CorelDRAW's Bevel effect on the sample cannot be read by the add-on.";
        internal static readonly string[] BevelChoices = { "Leave the bevel out", "Use the shop's Chisel bevel (0.03 in, 45 degrees)" };

        /// <summary>True when the read sample had CorelDRAW's Bevel effect (a bevel that was not read).</summary>
        internal static bool HasUnreadableBevel(LetterStyle s) => s?.Bevel != null && s.Bevel.From == UnreadableBevel;

        /// <summary>
        /// Round 11 review: the answer to the bevel question at Save. Choice 0 leaves the bevel out; choice 1 keeps the
        /// shop's Chisel bevel (0.03 in, 45 degrees) in its place. The note in NotRead says which. Pure (LetteringStyleSelfTest).
        /// </summary>
        internal static void ChooseBevel(LetterStyle s, int choice)
        {
            if (!HasUnreadableBevel(s)) return;
            s.NotRead.Remove(BevelNotRead);
            if (choice == 1)
            {
                s.Bevel = new StyleBevel { From = ChiselInPlace };
                s.NotRead.Add("CorelDRAW's Bevel effect cannot be read; the shop's Chisel bevel (0.03 in, 45 degrees) is used in its place, as chosen.");
            }
            else
            {
                s.Bevel = null;
                s.NotRead.Add("CorelDRAW's Bevel effect cannot be read, so this style has no bevel, as chosen. To keep a bevel, put Chisel bevel (Effects) on the sample and save it again.");
            }
        }

        /// <summary>Thrown by Save and Rename when the name is taken.</summary>
        internal sealed class NameTaken : Exception { public NameTaken(string m) : base(m) { } }

        /// <summary>The add-on's folder (created): &lt;DeepCarve folder&gt;\Lettering styles.</summary>
        internal static string Folder() => ToolPaths.Own(FolderName);

        /// <summary>A style name as kept: trimmed, spaces made single, no characters a file name cannot hold, at most 60
        /// characters. Null when nothing is left.</summary>
        internal static string CleanName(string name)
        {
            var bad = new HashSet<char>(Path.GetInvalidFileNameChars()) { '.' };
            var sb = new StringBuilder();
            foreach (var ch in name ?? "") sb.Append(bad.Contains(ch) || char.IsControl(ch) ? ' ' : ch);
            var t = string.Join(" ", sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            if (t.Length > MaxName) t = t.Substring(0, MaxName).TrimEnd();
            if (t.Length == 0) return null;
            // names Windows keeps for devices (CON, NUL, COM1 ...) cannot be file names: a "_" is added
            if (Reserved.Contains(t)) t += "_";
            return t;
        }

        private static readonly HashSet<string> Reserved = new HashSet<string>(
            new[] { "CON", "PRN", "AUX", "NUL" }.Concat(Enumerable.Range(1, 9).SelectMany(i => new[] { "COM" + i, "LPT" + i })),
            StringComparer.OrdinalIgnoreCase);

        internal static string FileFor(string folder, string name)
        {
            var clean = CleanName(name) ?? throw new ToolStop("Type a name for the style.");
            return Path.Combine(folder, clean + ".json");
        }

        internal static string ToJson(LetterStyle s) => JsonConvert.SerializeObject(s, Formatting.Indented);

        /// <summary>
        /// Reads a style file's text and tidies it: a name is needed; a newer file version is refused; fills of an unknown
        /// kind become "keep"; layers with no usable offset (0, not a number, beyond 2 in) are dropped, at most 8 kept;
        /// a shadow or bevel with no usable size is dropped. Throws FormatException with plain words.
        /// </summary>
        internal static LetterStyle Parse(string json)
        {
            LetterStyle s;
            try { s = JsonConvert.DeserializeObject<LetterStyle>(json ?? ""); }
            catch (Exception ex) { throw new FormatException("The style file cannot be read: " + ex.Message); }
            if (s == null) throw new FormatException("The style file is empty.");
            if (s.Version > LetterStyle.CurrentVersion) throw new FormatException("The style was saved by a newer DeepCarve add-on.");
            s.Name = CleanName(s.Name) ?? throw new FormatException("The style file has no name.");
            s.Fill = TidyFill(s.Fill);
            s.Pen = TidyPen(s.Pen);
            s.Layers = (s.Layers ?? new List<StyleLayer>())
                .Where(l => l != null && Usable(l.Offset) && Math.Abs(l.Offset) <= MaxOffset)
                .Take(MaxLayers).ToList();
            foreach (var l in s.Layers) { l.Fill = TidyFill(l.Fill); l.Pen = TidyPen(l.Pen); l.Corners = Corners(l.Corners); }
            if (s.Shadow != null && !(Usable(s.Shadow.Depth) && s.Shadow.Depth > 0 && s.Shadow.Depth <= MaxOffset)) s.Shadow = null;
            if (s.Shadow != null) s.Shadow.Fill = TidyFill(s.Shadow.Fill);
            if (s.Bevel != null && !(Usable(s.Bevel.Depth) && s.Bevel.Depth > 0 && s.Bevel.Depth <= 1 && Usable(s.Bevel.Angle) && s.Bevel.Angle > 0 && s.Bevel.Angle < 90)) s.Bevel = null;
            if (s.Bevel != null) s.Bevel.LightIntensity = Math.Max(0, Math.Min(100, s.Bevel.LightIntensity));
            s.NotRead = (s.NotRead ?? new List<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            return s;
        }

        private static bool Usable(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && Math.Abs(v) >= 0.0005;

        private static readonly string[] Kinds = { "granite", "finish", "color", "none", "keep" };

        private static StyleFill TidyFill(StyleFill f)
        {
            if (f == null) return new StyleFill();
            f.Kind = (f.Kind ?? "").Trim().ToLowerInvariant();
            if (!Kinds.Contains(f.Kind)) f.Kind = "keep";
            if (f.Kind == "color" && !StyleColor.Parse(f.Color, out _, out _)) f.Kind = "keep";
            if (f.Kind == "granite" && string.IsNullOrWhiteSpace(f.Granite) && string.IsNullOrWhiteSpace(f.GraniteName)) f.Kind = f.Finish != null ? "finish" : "keep";
            if (f.Kind == "finish" && FillsFinish.Parse(f.Finish) == null) f.Kind = "keep";
            return f;
        }

        private static StylePen TidyPen(StylePen p)
        {
            if (p == null || !Usable(p.Width) || p.Width <= 0 || p.Width > 1) return null;
            if (!StyleColor.Parse(p.Color, out _, out _)) p.Color = StyleColor.Cmyk(0, 0, 0, 100);
            p.Corners = Corners(p.Corners);
            return p;
        }

        /// <summary>"Round", "Square" or "Bevel" (anything else is Round).</summary>
        internal static string Corners(string c)
        {
            var t = (c ?? "").Trim();
            if (t.Equals("Square", StringComparison.OrdinalIgnoreCase)) return "Square";
            if (t.Equals("Bevel", StringComparison.OrdinalIgnoreCase)) return "Bevel";
            return "Round";
        }

        /// <summary>Every style in the folder, by name. Files that cannot be read are listed in <paramref name="bad"/> (file names).</summary>
        internal static List<LetterStyle> List(string folder, out List<string> bad)
        {
            bad = new List<string>();
            var list = new List<LetterStyle>();
            if (!Directory.Exists(folder)) return list;
            foreach (var f in Directory.GetFiles(folder, "*.json").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var s = Parse(File.ReadAllText(f, Encoding.UTF8));
                    // the file's own name wins (a file renamed by hand still lists under its file name)
                    s.Name = CleanName(Path.GetFileNameWithoutExtension(f)) ?? s.Name;
                    list.Add(s);
                }
                catch (Exception ex) { bad.Add(Path.GetFileName(f)); Log.Write("lettering styles: " + Path.GetFileName(f) + " not read: " + ex.Message); }
            }
            return list.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>One style by name, or null when there is none.</summary>
        internal static LetterStyle Load(string folder, string name)
        {
            var file = FileFor(folder, name);
            if (!File.Exists(file)) return null;
            var s = Parse(File.ReadAllText(file, Encoding.UTF8));
            s.Name = CleanName(Path.GetFileNameWithoutExtension(file)) ?? s.Name;
            return s;
        }

        internal static bool Exists(string folder, string name) => File.Exists(FileFor(folder, name));

        /// <summary>
        /// Writes the style under its (cleaned) name. A name already used throws <see cref="NameTaken"/> unless
        /// <paramref name="replace"/>; with replace, the old file goes to the Deleted folder first. Returns the file.
        /// </summary>
        internal static string Save(string folder, LetterStyle s, bool replace)
        {
            s.Name = CleanName(s.Name) ?? throw new ToolStop("Type a name for the style.");
            Directory.CreateDirectory(folder);
            var file = FileFor(folder, s.Name);
            if (File.Exists(file))
            {
                if (!replace) throw new NameTaken("A style named " + s.Name + " is already saved.");
                MoveToDeleted(folder, file, s.Name + " (replaced)");
            }
            var tmp = file + ".tmp";
            File.WriteAllText(tmp, ToJson(s), new UTF8Encoding(false));
            File.Move(tmp, file);
            return file;
        }

        /// <summary>Gives a style another name (the file is renamed and the name inside it changed). Throws <see cref="NameTaken"/>
        /// when another style has the new name; a change of capitals only is allowed.</summary>
        internal static string Rename(string folder, string from, string to)
        {
            var clean = CleanName(to) ?? throw new ToolStop("Type the new name.");
            var oldFile = FileFor(folder, from);
            if (!File.Exists(oldFile)) throw new ToolStop("There is no style named " + CleanName(from) + ".");
            var newFile = FileFor(folder, clean);
            bool sameFile = string.Equals(oldFile, newFile, StringComparison.OrdinalIgnoreCase);
            if (!sameFile && File.Exists(newFile)) throw new NameTaken("A style named " + clean + " is already saved.");
            var s = Parse(File.ReadAllText(oldFile, Encoding.UTF8));
            s.Name = clean;
            // the file is renamed first (one step: if it fails, the style is still under its old name); the name inside is
            // then written through a temp file. The file's name is what the list shows, so a failed second step loses nothing.
            File.Move(oldFile, newFile);
            var tmp = newFile + ".tmp";
            try
            {
                File.WriteAllText(tmp, ToJson(s), new UTF8Encoding(false));
                File.Replace(tmp, newFile, null);
            }
            catch (Exception ex)
            {
                Log.Write("lettering styles: name inside " + Path.GetFileName(newFile) + " not changed: " + ex.Message);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
            return newFile;
        }

        /// <summary>Moves a style's file to the Deleted folder (never removed). Returns where it went.</summary>
        internal static string Delete(string folder, string name)
        {
            var file = FileFor(folder, name);
            if (!File.Exists(file)) throw new ToolStop("There is no style named " + CleanName(name) + ".");
            return MoveToDeleted(folder, file, CleanName(name));
        }

        private static string MoveToDeleted(string folder, string file, string name)
        {
            var bin = Path.Combine(folder, DeletedFolder);
            Directory.CreateDirectory(bin);
            var to = ToolPaths.Free(bin, name, ".json");
            File.Move(file, to);
            return to;
        }

        /// <summary>The style in plain words, one line each (the Save note and the list's tooltip).</summary>
        internal static List<string> Describe(LetterStyle s)
        {
            var lines = new List<string> { "Letters: " + FillWords(s.Fill) + (s.Pen != null ? ", with a " + Num(s.Pen.Width) + " in outline pen" : "") };
            foreach (var l in s.Layers.Where(l => l.Offset > 0).OrderBy(l => l.Offset))
                lines.Add("Outline " + Num(l.Offset) + " in outside the letters (" + l.Corners.ToLowerInvariant() + " corners): " + FillWords(l.Fill));
            foreach (var l in s.Layers.Where(l => l.Offset < 0).OrderBy(l => -l.Offset))
                lines.Add("Inside " + Num(-l.Offset) + " in in from the edge: " + FillWords(l.Fill));
            if (s.Shadow != null) lines.Add("Shadow " + Num(s.Shadow.Depth) + " in down and right: " + FillWords(s.Shadow.Fill));
            if (s.Bevel != null) lines.Add("Chisel bevel " + Num(s.Bevel.Depth) + " in at " + Num(s.Bevel.Angle) + " degrees");
            return lines;
        }

        internal static string FillWords(StyleFill f)
        {
            switch (f?.Kind)
            {
                case "granite":
                    var fin = FillsFinish.Parse(f.Finish);
                    return (f.GraniteName ?? f.Granite) + (fin != null ? ", " + FillsFinish.Words(fin.Value) : "");
                case "finish":
                    var ff = FillsFinish.Parse(f.Finish);
                    return (ff != null ? FillsFinish.Words(ff.Value) + " shade" : "a finish shade") + (f.GraniteName != null ? " (" + f.GraniteName + ")" : "");
                case "color": return "color " + f.Color;
                case "none": return "no fill";
                default: return "fill left as it is";
            }
        }

        private static string Num(double v) => Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The merge check's geometry (no CorelDRAW): did the outline make neighboring letters run together? The letters'
    /// outlines and the outline layer's outlines come as closed polygons (points along each path). Each letter island (an
    /// outer outline, not a hole) lies in one island of the outline layer; islands that sit over each other (the dot of an
    /// i over its stem) are one letter. An outline island holding two letters on the same line is one place where letters
    /// merged; two letters from different lines is a place where lines ran together (more letter spacing does not help).
    /// </summary>
    internal static class LetterMerge
    {
        /// <summary>One closed outline as points, with its box.</summary>
        internal sealed class Poly
        {
            public readonly double[] X, Y;
            public readonly double L, B, R, T;
            public Poly(IList<double> xs, IList<double> ys)
            {
                X = xs.ToArray(); Y = ys.ToArray();
                L = X.Length > 0 ? X.Min() : 0; R = X.Length > 0 ? X.Max() : 0;
                B = Y.Length > 0 ? Y.Min() : 0; T = Y.Length > 0 ? Y.Max() : 0;
            }
            /// <summary>A rectangle (for tests and boxes).</summary>
            public static Poly Rect(double l, double b, double r, double t) => new Poly(new[] { l, r, r, l }, new[] { b, b, t, t });
        }

        /// <summary>What the check found.</summary>
        internal sealed class Result
        {
            /// <summary>Places where neighboring letters on one line ran together.</summary>
            public int Places;
            /// <summary>Places where letters of different lines ran together.</summary>
            public int LinePlaces;
            /// <summary>Letters (islands over each other counted once) found.</summary>
            public int Letters;
        }

        /// <summary>True when the point is inside the polygon (even-odd).</summary>
        internal static bool Inside(Poly p, double x, double y)
        {
            if (p.X.Length < 3 || x < p.L || x > p.R || y < p.B || y > p.T) return false;
            bool inside = false;
            for (int i = 0, j = p.X.Length - 1; i < p.X.Length; j = i++)
            {
                if ((p.Y[i] > y) != (p.Y[j] > y) && x < (p.X[j] - p.X[i]) * (y - p.Y[i]) / (p.Y[j] - p.Y[i]) + p.X[i]) inside = !inside;
            }
            return inside;
        }

        /// <summary>The outer outlines (islands): those inside an even number of the others (0: a letter; 2: an island in a hole).</summary>
        internal static List<Poly> Outers(IList<Poly> all)
        {
            var list = new List<Poly>();
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p.X.Length < 3) continue;
                int n = 0;
                for (int j = 0; j < all.Count; j++)
                    if (j != i && all[j].X.Length >= 3 && Holds(all[j], p) && Inside(all[j], p.X[0], p.Y[0])) n++;
                if (n % 2 == 0) list.Add(p);
            }
            return list;
        }

        private static bool Holds(Poly a, Poly b) => a.L <= b.L + 1e-9 && a.R >= b.R - 1e-9 && a.B <= b.B + 1e-9 && a.T >= b.T - 1e-9;

        private static double Overlap(double a0, double a1, double b0, double b1) => Math.Min(a1, b1) - Math.Max(a0, b0);

        /// <summary>
        /// Two islands are one letter (the dot of an i or j, the dots of an umlaut, a colon) when one sits just above the
        /// other without overlapping it up and down, they overlap across by half the narrower one, and the upper one is
        /// small: under half the lower one's height, or both under half the usual letter height <paramref name="usual"/>.
        /// Kerned pairs (a T over an o) overlap up and down and two lines of letters are of equal height, so neither joins.
        /// </summary>
        internal static bool SameLetter(Poly a, Poly b, double usual = 0)
        {
            double across = Overlap(a.L, a.R, b.L, b.R);
            double narrow = Math.Min(a.R - a.L, b.R - b.L);
            if (narrow <= 0 || across < narrow * 0.5) return false;
            var up = a.B >= b.B ? a : b;
            var low = ReferenceEquals(up, a) ? b : a;
            double hu = up.T - up.B, hl = low.T - low.B;
            if (hu <= 0 || hl <= 0) return false;
            double gap = up.B - low.T;                    // above 0: space between them; below 0: they overlap up and down
            if (gap < -0.05 * Math.Min(hu, hl)) return false;
            bool bothSmall = usual > 0 && hu < 0.5 * usual && hl < 0.5 * usual;
            if (bothSmall) return gap <= 0.5 * usual;            // a colon, the two dots of a stacked mark
            return hu < 0.5 * hl && gap <= hl * 0.35;            // a dot over its letter
        }

        /// <summary>Two letters are on one line when they share half the shorter one's height.</summary>
        internal static bool SameLine(Poly a, Poly b)
        {
            double up = Overlap(a.B, a.T, b.B, b.T);
            double low = Math.Min(a.T - a.B, b.T - b.B);
            return low > 0 && up >= low * 0.5;
        }

        /// <summary>The letter number of each island (islands that are one letter share it), numbered left to right.</summary>
        internal static int[] LetterIds(IList<Poly> islands)
        {
            int n = islands.Count;
            var parent = Enumerable.Range(0, n).ToArray();
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            // the usual letter height: the middle height of all islands
            var heights = islands.Select(p => p.T - p.B).OrderBy(h => h).ToList();
            double usual = n == 0 ? 0 : heights[n / 2];
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    if (SameLetter(islands[i], islands[j], usual)) parent[Find(i)] = Find(j);
            var roots = Enumerable.Range(0, n).Select(Find).ToArray();
            var order = roots.Distinct().OrderBy(r => Enumerable.Range(0, n).Where(i => roots[i] == r).Min(i => islands[i].L)).ToList();
            return roots.Select(r => order.IndexOf(r)).ToArray();
        }

        /// <summary>
        /// The check. <paramref name="letters"/>: every outline of the letters (holes too); <paramref name="outline"/>: every
        /// outline of the outline layer made around them (grown outward).
        /// </summary>
        internal static Result Find(IList<Poly> letters, IList<Poly> outline)
        {
            var r = new Result();
            var islands = Outers(letters ?? new List<Poly>());
            var bands = Outers(outline ?? new List<Poly>());
            if (islands.Count == 0 || bands.Count == 0) return r;
            var ids = LetterIds(islands);
            r.Letters = ids.Length == 0 ? 0 : ids.Max() + 1;
            // the box of each letter (all its islands)
            var boxes = new Poly[r.Letters];
            for (int id = 0; id < r.Letters; id++)
            {
                var mine = Enumerable.Range(0, islands.Count).Where(i => ids[i] == id).Select(i => islands[i]).ToList();
                boxes[id] = Poly.Rect(mine.Min(p => p.L), mine.Min(p => p.B), mine.Max(p => p.R), mine.Max(p => p.T));
            }
            foreach (var band in bands)
            {
                var held = new SortedSet<int>();
                for (int i = 0; i < islands.Count; i++)
                    if (Inside(band, islands[i].X[0], islands[i].Y[0]) || Inside(band, (islands[i].L + islands[i].R) / 2, (islands[i].B + islands[i].T) / 2) && Holds(band, islands[i]))
                        held.Add(ids[i]);
                if (held.Count < 2) continue;
                // the letters it holds, by line: letters on one line that ran together, and lines that ran together
                var list = held.ToList();
                var line = Enumerable.Range(0, list.Count).ToArray();
                int FindL(int i) { while (line[i] != i) i = line[i] = line[line[i]]; return i; }
                for (int i = 0; i < list.Count; i++)
                    for (int j = i + 1; j < list.Count; j++)
                        if (SameLine(boxes[list[i]], boxes[list[j]])) line[FindL(i)] = FindL(j);
                int lines = Enumerable.Range(0, list.Count).Select(FindL).Distinct().Count();
                r.Places += list.Count - lines;
                r.LinePlaces += lines - 1;
            }
            return r;
        }

        /// <summary>How much letter spacing (CorelDRAW's character spacing, percent of a space) to add each try so the gap
        /// between letters grows by about the outline's reach: at least 2, at most 50.</summary>
        internal static double SpacingStep(double reachIn, double sizePt)
        {
            if (!(reachIn > 0) || !(sizePt > 0)) return 10;
            double space = 0.25 * sizePt / 72.0;   // a space is about a quarter of the font size wide
            double step = 100.0 * reachIn / space;
            return Math.Max(2, Math.Min(50, Math.Round(step, 1)));
        }

        /// <summary>How many times Space the letters out tries before it stops.</summary>
        internal const int MaxTries = 4;

        /// <summary>The most character spacing the add-on gives (CorelDRAW takes up to 2000 percent).</summary>
        internal const double MaxSpacing = 500;
    }
}
