using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// What DeepCarve keeps on a granite shape (tag "DeepCarveGranite", as JSON): the granite, the finish,
    /// the gray it is shown with in a grayscale copy, and where the tiles were (so a tile the user moved comes
    /// back where it was). Drawings made before 2026-12-05 may also carry a stain colour (read only, see
    /// <see cref="FillsOldStains"/>).
    /// </summary>
    internal sealed class GraniteTag
    {
        /// <summary>
        /// The granite's library key ("gt/BahamaBlue"); null on a shape that only carries a finish: old drawings' stains, a
        /// finish the finish picker gave while no granite was picked or the granite had no picture for it (granite pending),
        /// and grayed painted lettering that never had granite.
        /// </summary>
        [JsonProperty("granite")] public string Key;
        [JsonProperty("name")] public string Name;
        [JsonProperty("finish")] public string Finish;
        [JsonProperty("k")] public int K;
        /// <summary>Old drawings only: the stain colour of a Lettering (K100) or White (K0) shape. Never written any more (cleared when the shape is next changed).</summary>
        [JsonProperty("stain", NullValueHandling = NullValueHandling.Ignore)] public string Stain;
        /// <summary>
        /// A Lettering or White shape grayed by "Set Grayscale" (once "Granite to grayscale") while painted: its paint color (FillsPaints name), put
        /// back with the granite. Since 2026-12-05 painted lettering with no granite is grayed too: its tag then names no
        /// granite (finish Lettering, K100, this paint).
        /// </summary>
        [JsonProperty("paint", NullValueHandling = NullValueHandling.Ignore)] public string Paint;
        [JsonProperty("tile", NullValueHandling = NullValueHandling.Ignore)] public TilePlace Tile;

        [JsonIgnore] public GraniteFinish? FinishValue => FillsFinish.Parse(Finish);
    }

    /// <summary>A bitmap pattern's tile size and placement, as CorelDRAW had it.</summary>
    internal sealed class TilePlace
    {
        public double W, H, X, Y, Rot, Skew;
        public bool WithShape, Mirror;
    }

    /// <summary>What a granite tool did, for its closing note.</summary>
    internal sealed class FillsResult
    {
        public int Done, Skipped, Failed;
        /// <summary>The finish picker: locked shapes left as they were, and cut letters (K100) kept because the user said No.</summary>
        public int Locked, Kept;
        /// <summary>A granite click on shapes that were not granite: how many were turned into granite pieces (also counted in Done).</summary>
        public int Converted;
        /// <summary>"No Sawn finish for Absolute Black" → shapes left as they were.</summary>
        public readonly Dictionary<string, int> Missing = new Dictionary<string, int>();

        public void Miss(string what) { Missing.TryGetValue(what, out int n); Missing[what] = n + 1; }

        /// <summary>One line per missing finish: "No Sawn finish for Absolute Black: 3 shapes left gray."</summary>
        public string MissingText(string left = "left gray")
        {
            return string.Join("\n", Missing.Select(m => m.Key + ": " + m.Value + (m.Value == 1 ? " shape " : " shapes ") + left + "."));
        }
    }

    /// <summary>
    /// The granite work itself: finding the shapes a granite belongs on, putting granite on them,
    /// graying them and bringing the granite back. Works only on the document it is given.
    /// Skips (as the shop expects): shapes with any C, M or Y, bevel and drop-shadow parts (never broken apart),
    /// black or white shapes with transparency, and anything on a layer named "Notes".
    /// This file: the tags and the shape's picture file. The rest is in parts: FillsGranite.Text.cs (text with letters
    /// of several fills), .Find.cs (finding shapes, the finish a shape gets), .Apply.cs (putting granite on, the finish
    /// picker), .Gray.cs (grayscale and bringing the granite back), .Drawing.cs (the whole drawing, one undo step).
    /// </summary>
    internal static partial class FillsGranite
    {
        public const string TagName = "DeepCarveGranite";
        /// <summary>CorelDRAW's tiles are kept under this size; a stretched finish on a bigger shape is applied shrunk.</summary>
        private const double MaxTile = 59;
        /// <summary>Pages made by "Black-and-white copy": granite never comes back on them.</summary>
        public const string CopyPageName = "Black and white";

        // ------------------------------------------------------------------ tags

        /// <summary>
        /// The shape's granite tag, checked against what the shape shows. Tags are not covered by CorelDRAW's undo, so
        /// after Ctrl+Z a tag can name the finish (or granite) the shape had before the undo: when the shape's picture is
        /// a library file, the picture wins (the tag is repaired the next time it is written). A shape whose granite tag
        /// was moved into a finish swatch's tag (Finish swatch…) and that no longer shows the swatch gets it back the same way.
        /// </summary>
        public static GraniteTag ReadTag(Shape s)
        {
            var json = ToolKit.GetTag(s, TagName);
            if (string.IsNullOrEmpty(json)) json = FillsFinishes.StaleGranite(s);
            if (string.IsNullOrEmpty(json)) return null;
            GraniteTag tag;
            try { tag = JsonConvert.DeserializeObject<GraniteTag>(json); } catch { return null; }
            return Trust(s, tag);
        }

        /// <summary>The granite and finish the shape's picture shows (a library file), or false (no picture, not a library file, or unreadable).</summary>
        public static bool Shows(Shape s, out Granite granite, out GraniteFinish finish)
        {
            granite = null; finish = default(GraniteFinish);
            return IsPattern(s) && FillsLibrary.FromFile(PatternFile(s), out granite, out finish);
        }

        // the fill over a stale tag: a picture of a library granite says which granite and finish the shape has now
        private static GraniteTag Trust(Shape s, GraniteTag tag)
        {
            if (tag == null) return null;
            try
            {
                if (!IsPattern(s))
                {
                    // a granite shape showing another shop gray than its tag (an undone finish change, lettering K100 the
                    // finish picker had changed, or a gray changed by hand): the gray chooses the finish, the granite stays.
                    // An old drawing's plain-gray stain (Gray K50 on lettering...) showing its own gray is not a finish.
                    int k = ShapeK(s);
                    var gray = FillsFinish.FromK(k);
                    if (gray is GraniteFinish gf && tag.FinishValue is GraniteFinish tf && gf != tf && k != tag.K && !ShowsOldStainGray(s, tag))
                    {
                        tag.Finish = gf.ToString();
                        tag.K = FillsFinish.K(gf);
                        tag.Tile = null;
                        if (FillsFinish.IsPlain(gf) != FillsFinish.IsPlain(tf)) { tag.Stain = null; tag.Paint = null; }
                    }
                    return tag;
                }
                var file = PatternFile(s);
                // a picture that is no granite file at all (a finish swatch, a pattern put on by hand) on a shape that is
                // not a text with letters of several fills: the tag is left over (Ctrl+Z of the finish picker or of an
                // Apply): the picture wins, the shape is no granite piece now (grayscale and Bring back leave it alone)
                if (file != null && FillsFinish.FromFileName(file) == null && MixedRuns(s) == null)
                {
                    Log.Write("tools: granite tag on a picture that is no granite (after undo?): " + (tag.Key ?? tag.Name) + " " + tag.Finish + " not used");
                    return null;
                }
                if (!FillsLibrary.FromFile(file, out var g, out var f, tag.Key)) return tag;
                if (FillsFinish.IsPlain(f)) return tag;
                // the same granite also when the tag has a key saved before 2026-12-05 (Find matches it by folder)
                bool sameGranite = string.Equals(tag.Key, g.Key, StringComparison.OrdinalIgnoreCase) || ReferenceEquals(FillsLibrary.Find(tag.Key), g);
                // (a Dusted tag on the Steeled picture is in step: Dusted shows the Steeled picture, FillsFinish.Picture; and
                // since 2026-12-10 a tag written before the pictures changed meaning, Sawn on Rough.fil or Steeled on
                // Frost.fil, is in step with the picture it put on: FillsFinish.Fits)
                if (sameGranite && (tag.FinishValue == f || FillsFinish.Fits(tag.FinishValue, file))) return tag;
                Log.Write("tools: granite tag out of step with the fill (after undo?): " + (tag.Key ?? tag.Name) + " " + tag.Finish + " -> " + g.Key + " " + f);
                tag.Key = g.Key;
                tag.Name = g.Name;
                tag.Finish = f.ToString();
                tag.K = FillsFinish.K(f);
                tag.Stain = null; tag.Paint = null;
                tag.Tile = null;
            }
            catch { }
            return tag;
        }

        /// <summary>The library file a shape's bitmap pattern was made from (for a text, its first letters with a picture), or null.</summary>
        public static string PatternFile(Shape s)
        {
            try
            {
                var runs = MixedRuns(s);
                if (runs != null)
                {
                    // granite letters first (an old drawing's leaf picture on a cross is not the text's granite)
                    string other = null;
                    foreach (var r in runs)
                    {
                        if (r.Fill.Type != cdrFillType.cdrPatternFill) continue;
                        var file = FileOfFill(r.Fill);
                        if (FillsFinish.FromFileName(file) != null) return file;
                        if (other == null) other = file;
                    }
                    return other;
                }
                return s.Fill.Type == cdrFillType.cdrPatternFill ? FileOfFill(s.Fill) : null;
            }
            catch { return null; }
        }

        private static string FileOfFill(Fill fill)
        {
            try
            {
                var p = fill.Pattern;
                if (p.Type != cdrPatternFillType.cdrBitmapPattern) return null;
                var file = p.FilePath;
                return string.IsNullOrWhiteSpace(file) ? null : file.Trim();
            }
            catch { return null; }
        }

        public static void WriteTag(Shape s, GraniteTag t) => ToolKit.SetTag(s, TagName, t == null ? null : JsonConvert.SerializeObject(t));

        /// <summary>
        /// Forgets the paint (and an old drawing's stain) the granite tags in a shape remember for "Bring back granite",
        /// after the user painted it, took the paint off or gave it a finish: what they did wins.
        /// </summary>
        public static bool ForgetPaint(Shape s)
        {
            bool any = false;
            foreach (var part in Parts(new[] { s }))
            {
                try
                {
                    var tag = ReadTag(part);
                    if (tag == null || (tag.Paint == null && tag.Stain == null)) continue;
                    tag.Paint = null; tag.Stain = null;
                    WriteTag(part, tag);
                    any = true;
                }
                catch (Exception ex) { Log.Write("tools: granite: kept paint not cleared: " + ex.Message); }
            }
            return any;
        }
    }
}
