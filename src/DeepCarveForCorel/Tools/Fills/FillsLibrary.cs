using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The finishes of a granite, worked out from a shape's gray (CMYK K). Lettering (K100: cut lettering and V-cuts, for
    /// plotting and stencils) and White (K0) are plain grays, never a granite picture. Until 2026-12-05 they were called
    /// "Stain 1" and "Stain 2"; old tags saying "Stain1" / "Stain2" are read as Lettering / White (<see cref="FillsFinish.Parse"/>).
    /// </summary>
    /// <remarks>Dusted (added 2026-12-06, owner: its own finish, separate from Steeled) is last so the older values keep
    /// their numbers. It has no library file of its own: on a granite it shows the Steeled picture (<see cref="FillsFinish.Picture"/>).</remarks>
    internal enum GraniteFinish { Lettering, White, Starburst, Rough, Polish, Pitched, Frost, Dusted }

    /// <summary>
    /// The shop's gray code: which K means which finish, the words for it and the library file it uses.
    /// K100 Lettering (cut, V-cut), K0 White, K50 Starburst, K40 Rough (shown Sawn), K30 Polish (Polished), K20 Pitched
    /// (Rock Pitch), K10 Frost (Steeled), K15 Dusted (since 2026-12-06). Since 2026-12-06 the number is the finish KEY (kept in
    /// tags and settings); the color a finish is drawn with comes from <see cref="FinishShades"/> (muted blue grays, or these
    /// grays: setting "Finish shades").
    /// </summary>
    internal static class FillsFinish
    {
        private static readonly Dictionary<int, GraniteFinish> ByK = new Dictionary<int, GraniteFinish>
        {
            { 100, GraniteFinish.Lettering }, { 0, GraniteFinish.White }, { 50, GraniteFinish.Starburst },
            { 40, GraniteFinish.Rough }, { 30, GraniteFinish.Polish }, { 20, GraniteFinish.Pitched }, { 10, GraniteFinish.Frost },
            { 15, GraniteFinish.Dusted }
        };

        /// <summary>The finish this gray stands for, or null for any other gray.</summary>
        public static GraniteFinish? FromK(int k) => ByK.TryGetValue(k, out var f) ? f : (GraniteFinish?)null;

        /// <summary>The finish key (the old gray K) of a finish. Its color: <see cref="ToolKit.Shade"/> / <see cref="FinishShades"/>.</summary>
        public static int K(GraniteFinish f) => ByK.First(p => p.Value == f).Key;

        /// <summary>Lettering (K100) or White (K0): a plain gray, never a granite picture.</summary>
        public static bool IsPlain(GraniteFinish f) => f == GraniteFinish.Lettering || f == GraniteFinish.White;

        /// <summary>One picture stretched over the whole shape (rather than repeated).</summary>
        public static bool Stretched(GraniteFinish f) => f == GraniteFinish.Starburst || f == GraniteFinish.Pitched;

        /// <summary>
        /// Owner, 2026-12-10: Rock Pitch on a TOP piece (anything but a base or sub-base) is the granite's rock face photo
        /// (Rough.fil), one picture over the face kept in its own proportion (sized to cover the face's box, never squashed):
        /// a square photo of a broken rock face stretched to a 6" x 24" side would look wrong. A base keeps its long strip
        /// (Horizontal.fil / Vertical.fil) stretched to the box as before.
        /// </summary>
        public static bool Covered(GraniteFinish f, bool basePiece) => Picture(f) == GraniteFinish.Pitched && !basePiece;

        /// <summary>
        /// The size one stretched picture is given on a box of <paramref name="w"/> × <paramref name="h"/>: the box itself,
        /// or for a covered picture (<see cref="Covered"/>; <paramref name="aspect"/> = its height ÷ width) the smallest size
        /// in the picture's own proportion that covers the box.
        /// </summary>
        public static (double W, double H) StretchSize(GraniteFinish f, bool basePiece, double aspect, double w, double h)
        {
            if (!Covered(f, basePiece)) return (w, h);
            if (!(aspect > 0.01 && aspect < 100)) aspect = 1;
            double cw = Math.Max(w, h / aspect);
            return (cw, cw * aspect);
        }

        /// <summary>
        /// The finish's words, the same as the Shape Builder's (owner, 2026-12-05): Polished, Steeled, Sawn, Rock Pitch,
        /// Starburst. Only the words shown: tags, settings and library files keep the enum names (Polish, Frost, Rough,
        /// Pitched; Polish.fil, Frost.fil, Rough.fil) and <see cref="Parse"/> reads both the old words and these.
        /// </summary>
        public static string Words(GraniteFinish f)
        {
            switch (f)
            {
                case GraniteFinish.Lettering: return "Lettering (cut)";
                case GraniteFinish.White: return "White";
                case GraniteFinish.Polish: return "Polished";
                case GraniteFinish.Frost: return "Steeled";
                case GraniteFinish.Dusted: return "Dusted";
                case GraniteFinish.Rough: return "Sawn";
                case GraniteFinish.Pitched: return "Rock Pitch";
                case GraniteFinish.Starburst: return "Starburst";
                default: return f.ToString();
            }
        }

        /// <summary>
        /// The granite finishes' words in finish-key order, darkest first: "Starburst, Sawn, Polished, Rock Pitch, Dusted,
        /// Steeled" (tool tips; Lettering and White are left out, they stay plain).
        /// </summary>
        public static string ShadeList() =>
            string.Join(", ", ByK.Where(p => !IsPlain(p.Value)).OrderByDescending(p => p.Key).Select(p => Words(p.Value)));

        /// <summary>The finishes the finish picker offers (Finishes &amp; colors tab and Granite drop-down), in the shop's order.</summary>
        public static readonly GraniteFinish[] Picker = { GraniteFinish.Polish, GraniteFinish.Frost, GraniteFinish.Dusted, GraniteFinish.Rough, GraniteFinish.Pitched, GraniteFinish.Starburst };

        /// <summary>
        /// The finish whose picture a finish shows on a granite: Dusted has no picture of its own and shows the Steeled
        /// picture (Steeled.fil since 2026-12-10, <see cref="FillsSteeled"/>; Frost.fil before), as dusted lettering always
        /// did; every other finish its own. A picture read back from a shape (<see cref="FromFileName"/>) is Steeled, so a
        /// granite tag saying Dusted on the Steeled picture is in step.
        /// </summary>
        public static GraniteFinish Picture(GraniteFinish f) => f == GraniteFinish.Dusted ? GraniteFinish.Frost : f;

        /// <summary>True when a shape showing the picture of <paramref name="shown"/> is in step with a tag naming <paramref name="tagged"/>.</summary>
        public static bool SamePicture(GraniteFinish? tagged, GraniteFinish shown) => tagged is GraniteFinish t && Picture(t) == shown;

        /// <summary>The finish picker's words: "Steeled", "Rock Pitch"... (the same as <see cref="Words"/>).</summary>
        public static string Label(GraniteFinish f) => Words(f);

        /// <summary>"Polished shade" (help and tooltips). Since 2026-12-06 the shades may be blue, so no "30% gray" here.</summary>
        public static string GrayWords(GraniteFinish f) => ShadeWords(f);

        /// <summary>
        /// What a finish's flat color is called when it is named to people: "Polished shade", "Lettering (cut) black",
        /// "White". The number (K) stays in code only: tags and settings keep it as the finish key.
        /// </summary>
        public static string ShadeWords(GraniteFinish f)
        {
            if (f == GraniteFinish.Lettering) return "Lettering (cut) black";
            if (f == GraniteFinish.White) return "White";
            return Label(f) + " shade";
        }

        /// <summary>
        /// The finish a picture file stands for now, or null. Owner, 2026-12-10 ("The rock pitch that you are using for the
        /// tablets and other top pieces is only for bases, the swatch you have for the sawn finish is the texture for rock
        /// pitch on top pieces. The sawn finish should be the steeled finish and the steeled finish should have a very fine
        /// texture to it that makes it a little brighter then the sawn"): Rough.fil is Rock Pitch (top pieces), Frost.fil
        /// is Sawn, Steeled.fil (made by DeepCarve, <see cref="FillsSteeled"/>) is Steeled, Horizontal.fil / Vertical.fil
        /// Rock Pitch (bases), Polish.fil Polished, Starburst.fil Starburst. A drawing filled before that change says what
        /// it meant then: <see cref="FromFileNameBefore"/>.
        /// </summary>
        public static GraniteFinish? FromFileName(string file)
        {
            string name;
            try { name = Path.GetFileName((file ?? "").Trim()).ToLowerInvariant(); } catch { return null; }
            switch (name)
            {
                case "starburst.fil": return GraniteFinish.Starburst;
                case "rough.fil": return GraniteFinish.Pitched;
                case "polish.fil": return GraniteFinish.Polish;
                case "frost.fil": return GraniteFinish.Rough;
                case "steeled.fil": return GraniteFinish.Frost;
                case "horizontal.fil":
                case "vertical.fil": return GraniteFinish.Pitched;
                // owner, 2026-12-12: the pictures DeepCarve makes from Polish.fil for a granite with none (FillsMade)
                case "sawn.fil": return GraniteFinish.Rough;
                case "rock.fil":
                case "rockacross.fil":
                case "rockdown.fil": return GraniteFinish.Pitched;
                default: return null;
            }
        }

        /// <summary>
        /// What a picture file stood for until 2026-12-10 (Rough.fil Sawn, Frost.fil Steeled), so a granite tag written then
        /// is still in step with the picture it put on (<see cref="Fits"/>); null for a file that means the same now.
        /// </summary>
        public static GraniteFinish? FromFileNameBefore(string file)
        {
            string name;
            try { name = Path.GetFileName((file ?? "").Trim()).ToLowerInvariant(); } catch { return null; }
            if (name == "rough.fil") return GraniteFinish.Rough;
            if (name == "frost.fil") return GraniteFinish.Frost;
            return null;
        }

        /// <summary>
        /// True when a shape showing the picture <paramref name="file"/> goes with a tag naming <paramref name="tagged"/>:
        /// the picture of that finish now, or the one it had before 2026-12-10 (an older drawing's Sawn on Rough.fil, its
        /// Steeled or Dusted on Frost.fil), or Frost.fil for Steeled when DeepCarve could not make the Steeled picture.
        /// </summary>
        public static bool Fits(GraniteFinish? tagged, string file)
        {
            if (!(tagged is GraniteFinish t)) return false;
            var p = Picture(t);
            var now = FromFileName(file);
            if (now == null) return false;
            return now == p || FromFileNameBefore(file) == p;
        }

        /// <summary>
        /// The library file of a finish (owner, 2026-12-10): Polished Polish.fil, Sawn Frost.fil, Starburst Starburst.fil,
        /// Rock Pitch Rough.fil on a top piece and on a base (<paramref name="basePiece"/>) Horizontal.fil on a wide shape,
        /// Vertical.fil otherwise. Steeled (and Dusted) has no library file: its picture is made from the granite's own
        /// pictures (<see cref="FillsSteeled"/>); "Frost.fil" is returned for it, the file it falls back to.
        /// </summary>
        public static string FileName(GraniteFinish f, bool wide, bool basePiece = false)
        {
            switch (Picture(f))
            {
                case GraniteFinish.Starburst: return "Starburst.fil";
                case GraniteFinish.Rough: return "Frost.fil";
                case GraniteFinish.Polish: return "Polish.fil";
                case GraniteFinish.Frost: return "Frost.fil";
                case GraniteFinish.Pitched: return basePiece ? (wide ? "Horizontal.fil" : "Vertical.fil") : "Rough.fil";
                default: return null;
            }
        }

        /// <summary>
        /// The pieces that count as BASES for the pictures (owner, 2026-12-10): a base (first, second, third), a sub-base, a
        /// columbarium's base part. Every other piece (tablet, slant, flat marker, cap, columbarium walls and doors, bench
        /// parts...) is a top piece. Takes a piece type key or name (Tools\Pieces: "base1", "Sub-base") or a Shape Builder
        /// role ("base", "sub-base", "subbase").
        /// </summary>
        public static bool IsBaseRole(string role)
        {
            if (string.IsNullOrWhiteSpace(role)) return false;
            var r = Regex.Replace(role.Trim().ToLowerInvariant(), @"[^a-z0-9]", "");
            switch (r)
            {
                case "base": case "base1": case "base2": case "base3": case "firstbase": case "secondbase": case "thirdbase":
                case "subbase": case "basemargin": return true;
                default: return false;
            }
        }

        /// <summary>
        /// A finish from words: our own tag ("Polish", "Lettering"; "Stain1" / "Stain2" in drawings made before 2026-12-05) or a
        /// finish named some other way (this is forgiving: "Litho2", "Rock pitch", "30"...). Takes the
        /// words shown since 2026-12-05 and the Shape Builder's too: Polished, Steeled, Sawn, Rock Pitch (and Frost, Rough,
        /// Pitched). "Dusted" is the Dusted finish since 2026-12-06 (it was read as Steeled before).
        /// </summary>
        public static GraniteFinish? Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (Enum.TryParse(text.Trim(), true, out GraniteFinish exact) && Enum.IsDefined(typeof(GraniteFinish), exact)) return exact;
            var t = Regex.Replace(text.ToLowerInvariant(), @"[^a-z0-9]", "");
            if (int.TryParse(t, out int k)) return FromK(k);
            if (t.Contains("litho2") || t.Contains("stain2")) return GraniteFinish.White;
            if (t.Contains("litho") || t.Contains("stain") || t.Contains("lettering")) return GraniteFinish.Lettering;
            // "starburst", or a plain "star" (never a word that only contains it: "mustard", "custard")
            if (t.Contains("starburst") || t == "star" || t.StartsWith("starb")) return GraniteFinish.Starburst;
            if (t.Contains("pitch")) return GraniteFinish.Pitched;
            if (t.Contains("rough")) return GraniteFinish.Rough;
            // a plain "rock" (the Shape Builder's id, shop talk) is Rock Pitch, as in SbDraw.MapFinish
            if (t.Contains("rock")) return GraniteFinish.Pitched;
            if (t.Contains("polish")) return GraniteFinish.Polish;
            if (t.Contains("dusted")) return GraniteFinish.Dusted;
            if (t.Contains("frost")) return GraniteFinish.Frost;
            if (t.Contains("steel")) return GraniteFinish.Frost;
            if (t.Contains("sawn")) return GraniteFinish.Rough;
            return null;
        }
    }

    /// <summary>
    /// THE finish shades: the flat color each finish gets on a drawing with no granite picture (gray design / grayscale
    /// view, proofs, printouts, the Shape Builder, the Tools docker's color dots). Owner, 2026-12-06 (docs\Later.md item
    /// 71): a muted blue grayscale in the brand's navy family, "a little dull", in place of the K-only grays; the gray table
    /// is kept beside it so the shop can go back (setting "Finish shades": Blue / Gray, <see cref="SettingKey"/>).
    /// <para>
    /// The finish KEY stays the old K number (10 Steeled .. 50 Starburst): it is what tags ("DeepCarveGranite" K, panel
    /// rings, paint "was"), the color table rules and <see cref="FillsFinish.FromK"/> keep. Only the color put on a shape
    /// changes. Every reader (<see cref="ToolKit.GrayK(Shape)"/>) knows BOTH tables, so drawings made with the grays, and
    /// drawings made with the blues and opened with the setting on Gray, read the same.
    /// </para>
    /// <para>
    /// The blues keep the grays' light-to-dark order and about the same lightness (hue 217 like the navy #173C79,
    /// saturation about 22%), so black lettering stands out the same and a design reads the same. CMYK with no yellow;
    /// the RGB is the plain CMYK-to-screen figure the docker uses (CorelDRAW's own color management may show it a touch off).
    /// Lettering (K100 black) and White (K0) are not shades and never change.
    /// </para>
    /// </summary>
    internal static class FinishShades
    {
        /// <summary>The shop setting that picks the table: "Blue" (since 2026-12-06) or "Gray".</summary>
        public const string SettingKey = "fills.finish-shades";
        public const string Blue = "Blue", Gray = "Gray";
        public static readonly string[] Options = { Blue, Gray };

        /// <summary>One finish's shade.</summary>
        public sealed class Shade
        {
            public GraniteFinish Finish;
            /// <summary>The finish key (old K): 10 Steeled, 15 Dusted, 20 Rock Pitch, 30 Polished, 40 Sawn, 50 Starburst.</summary>
            public int Key;
            public int C, M, Y, K;
            public int R, G, B;
            public string Hex => "#" + R.ToString("x2") + G.ToString("x2") + B.ToString("x2");
            /// <summary>"C25 M15 Y0 K31" (or "K30" for a plain gray), to show the color plainly.</summary>
            public string Cmyk => C == 0 && M == 0 && Y == 0 ? "K" + K : "C" + C + " M" + M + " Y" + Y + " K" + K;

            internal Shade(GraniteFinish f, int key, int c, int m, int y, int k)
            {
                Finish = f; Key = key; C = c; M = m; Y = y; K = k;
                R = Screen(c, k); G = Screen(m, k); B = Screen(y, k);
            }

            private static int Screen(int ink, int k) => (int)Math.Round(255.0 * (1 - ink / 100.0) * (1 - k / 100.0), MidpointRounding.AwayFromZero);
        }

        // ---- the two tables (light to dark). Change a color HERE only.
        /// <summary>The muted blue grays (owner, 2026-12-06).</summary>
        private static readonly Shade[] BlueTable =
        {
            new Shade(GraniteFinish.Frost, 10, 6, 3, 0, 8),        // Steeled     #dde4eb
            // Dusted (2026-12-06): between Steeled and Polished, told apart from Steeled and Rock Pitch by being a clearer
            // (still pale) blue rather than by lightness, so dusted letters read light as they always did
            new Shade(GraniteFinish.Dusted, 15, 20, 8, 0, 8),      // Dusted      #bcd8eb
            new Shade(GraniteFinish.Pitched, 20, 10, 6, 0, 16),    // Rock Pitch  #c1c9d6
            new Shade(GraniteFinish.Polish, 30, 17, 10, 0, 24),    // Polished    #a1aec2
            new Shade(GraniteFinish.Rough, 40, 25, 15, 0, 31),     // Sawn        #8496b0
            new Shade(GraniteFinish.Starburst, 50, 37, 22, 0, 39), // Starburst   #62799c
        };

        /// <summary>The plain K grays used until 2026-12-06 (kept so the shop can go back, and read in old drawings).</summary>
        private static readonly Shade[] GrayTable =
        {
            new Shade(GraniteFinish.Frost, 10, 0, 0, 0, 10),
            new Shade(GraniteFinish.Dusted, 15, 0, 0, 0, 15),      // only K15 between K10 and K20: close to both in grays
            new Shade(GraniteFinish.Pitched, 20, 0, 0, 0, 20),
            new Shade(GraniteFinish.Polish, 30, 0, 0, 0, 30),
            new Shade(GraniteFinish.Rough, 40, 0, 0, 0, 40),
            new Shade(GraniteFinish.Starburst, 50, 0, 0, 0, 50),
        };

        /// <summary>True when the blue table is in use (the setting, Blue unless the shop picked Gray).</summary>
        public static bool UseBlue
        {
            get
            {
                try { return !string.Equals((ToolSettings.Text(SettingKey, Blue) ?? Blue).Trim(), Gray, StringComparison.OrdinalIgnoreCase); }
                catch { return true; }
            }
        }

        /// <summary>The table in use, light to dark.</summary>
        public static IReadOnlyList<Shade> Table => UseBlue ? BlueTable : GrayTable;

        /// <summary>The blue or the gray table.</summary>
        public static IReadOnlyList<Shade> TableFor(bool blue) => blue ? BlueTable : GrayTable;

        /// <summary>The shade (in the table in use) of a finish key, or null for a key that is not a finish shade (0, 100, any other).</summary>
        public static Shade Of(int key) => Find(Table, key);

        /// <summary>The shade of a finish in the table in use, or null for Lettering and White.</summary>
        public static Shade Of(GraniteFinish f) => Table.FirstOrDefault(s => s.Finish == f);

        private static Shade Find(IReadOnlyList<Shade> table, int key) => table.FirstOrDefault(s => s.Key == key);

        /// <summary>The screen color of a finish key (or of any other K gray): "#a1aec2", "#000000", "#e6e6e6".</summary>
        public static string HexOf(int key)
        {
            var s = Of(key);
            if (s != null) return s.Hex;
            int v = (int)Math.Round(255.0 * (100 - Math.Max(0, Math.Min(100, key))) / 100.0, MidpointRounding.AwayFromZero);
            return "#" + v.ToString("x2") + v.ToString("x2") + v.ToString("x2");
        }

        /// <summary>The finish key of a CMYK color: K for a plain gray (C=M=Y=0), the key of a blue shade, or -1.</summary>
        public static int KeyOfCmyk(int c, int m, int y, int k)
        {
            if (c == 0 && m == 0 && y == 0) return k;
            foreach (var s in BlueTable) if (s.C == c && s.M == m && s.Y == y && s.K == k) return s.Key;
            return -1;
        }

        /// <summary>The finish key of an RGB color: 100 minus the lightness for a neutral gray, else -1. The blue shades are
        /// only read in CMYK, the way DeepCarve always writes them (<see cref="ToolKit.Shade"/>): an RGB color that only
        /// looks like one (imported artwork, an SVG face) is no stone part.</summary>
        public static int KeyOfRgb(int r, int g, int b)
        {
            if (r == g && g == b) return 100 - (int)Math.Round(r * 100.0 / 255.0);
            return -1;
        }

        /// <summary>Checks of the two tables (no CorelDRAW needed). Empty when all is well.</summary>
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            foreach (var blue in new[] { true, false })
            {
                var t = TableFor(blue);
                string name = blue ? "blue" : "gray";
                if (t.Count != FillsFinish.Picker.Length) fails.Add(name + ": " + t.Count + " shades");
                foreach (var f in FillsFinish.Picker) if (t.Count(s => s.Finish == f) != 1) fails.Add(name + ": " + f + " not once");
                // the light-to-dark ladder is the five older finishes; Dusted sits inside it (key 15) and is told apart by
                // its color instead (below)
                var ladder = t.Where(s => s.Finish != GraniteFinish.Dusted).ToList();
                for (int i = 0; i < t.Count; i++)
                {
                    var s = t[i];
                    if (FillsFinish.FromK(s.Key) != s.Finish) fails.Add(name + ": key " + s.Key + " is not " + s.Finish);
                    if (KeyOfCmyk(s.C, s.M, s.Y, s.K) != s.Key) fails.Add(name + ": CMYK of " + s.Finish + " reads " + KeyOfCmyk(s.C, s.M, s.Y, s.K));
                    if (!blue && KeyOfRgb(s.R, s.G, s.B) != s.Key) fails.Add(name + ": RGB of " + s.Finish + " reads " + KeyOfRgb(s.R, s.G, s.B));
                    if (blue && KeyOfRgb(s.R, s.G, s.B) != -1) fails.Add(name + ": the RGB look-alike of " + s.Finish + " reads as a finish");
                    if (i > 0 && t[i - 1].Key >= s.Key) fails.Add(name + ": " + s.Finish + " is not after " + t[i - 1].Finish + " in key order");
                    var g = GrayTable.First(x => x.Key == s.Key);
                    if (Math.Abs(Light(s) - Light(g)) > 12) fails.Add(name + ": " + s.Finish + " lightness " + Light(s) + " far from the gray's " + Light(g));
                }
                for (int i = 1; i < ladder.Count; i++)
                {
                    // light to dark, and far enough apart to tell on screen and on a print
                    double a = Light(ladder[i - 1]), b = Light(ladder[i]);
                    if (b >= a - 15) fails.Add(name + ": " + ladder[i].Finish + " not darker enough than " + ladder[i - 1].Finish + " (" + a + " / " + b + ")");
                }
            }
            // the blues never read as another finish, as black or as white
            foreach (var s in BlueTable) if (s.K >= 50 || s.C == 0) fails.Add("blue " + s.Finish + " too dark or not blue");
            // Dusted (2026-12-06): between Steeled and Polished in lightness, and clearly another color than every other shade
            var dusted = BlueTable.First(s => s.Finish == GraniteFinish.Dusted);
            double steeledL = Light(BlueTable.First(s => s.Finish == GraniteFinish.Frost)), polishL = Light(BlueTable.First(s => s.Finish == GraniteFinish.Polish));
            if (!(Light(dusted) < steeledL && Light(dusted) > polishL)) fails.Add("blue Dusted is not between Steeled and Polished in lightness");
            foreach (var s in BlueTable)
                if (s != dusted && Distance(s, dusted) < 25) fails.Add("blue Dusted too close to " + s.Finish + " (" + Math.Round(Distance(s, dusted)) + ")");
            if (dusted.B <= dusted.G || dusted.G <= dusted.R) fails.Add("blue Dusted is not a blue gray");
            return fails;
        }

        // 0..255 lightness as the eye sees it (Rec. 601 luma)
        private static double Light(Shade s) => Math.Round(0.299 * s.R + 0.587 * s.G + 0.114 * s.B);

        // how far apart two shades are on screen (plain RGB distance)
        private static double Distance(Shade a, Shade b) => Math.Sqrt((a.R - b.R) * (a.R - b.R) + (a.G - b.G) * (a.G - b.G) + (a.B - b.B) * (a.B - b.B));
    }

    /// <summary>One granite of a library: a folder with Fill.settings, Thumbnail.png and a .fil (JPEG) per finish.</summary>
    internal sealed class Granite
    {
        /// <summary>"gt/AmericanBlack" (the read-only Granite textures) or "dc/AmericanBlack" (a granite the shop added). Kept in tags and favorites.</summary>
        public string Key;
        public string Folder;
        public string Name;
        /// <summary>Tile size in inches (the width of one Polish tile).</summary>
        public double Size;
        public string Tags;
        public bool Own;
        /// <summary>The thumbnail's address for the docker page.</summary>
        public string Thumb;

        /// <summary>
        /// The finish's picture file, or null when this granite has none. <paramref name="basePiece"/>: the shape is a base
        /// or sub-base (only Rock Pitch differs: <see cref="FillsFinish.FileName"/>). Steeled (and Dusted) is the picture
        /// DeepCarve makes from the granite's own (<see cref="FillsSteeled.For"/>: made on first use, Frost.fil if it cannot be).
        /// </summary>
        public string File(GraniteFinish f, bool wide, bool basePiece = false)
        {
            if (FillsFinish.Picture(f) == GraniteFinish.Frost) return FillsSteeled.For(this);
            var real = LibraryFile(f, wide, basePiece);
            if (real != null) return real;
            // owner, 2026-12-12: no Sawn or Rock Pitch picture of its own (a Gemstone granite, a PC without the Granite
            // Textures): the one DeepCarve makes from its Polish.fil (FillsMade); a real picture always wins
            var made = FillsMade.KindFor(f, wide, basePiece);
            return made == null ? null : FillsMade.For(this, made.Value);
        }

        /// <summary>The finish's file in the granite's own folder (for Steeled: the Frost.fil it falls back to), or null.</summary>
        public string LibraryFile(GraniteFinish f, bool wide, bool basePiece = false)
        {
            var name = FillsFinish.FileName(f, wide, basePiece);
            if (name == null) return null;
            var p = Path.Combine(Folder, name);
            return System.IO.File.Exists(p) ? p : null;
        }

        /// <summary>
        /// True when the granite has a picture for the finish, without making one: for Steeled, when it has a picture the
        /// Steeled one is made from (<see cref="FillsSteeled.CanMake"/>). For lists and checks of many granites.
        /// </summary>
        public bool Has(GraniteFinish f, bool wide, bool basePiece = false)
        {
            if (FillsFinish.IsPlain(f)) return false;
            if (FillsFinish.Picture(f) == GraniteFinish.Frost) return FillsSteeled.CanMake(this);
            if (LibraryFile(f, wide, basePiece) != null) return true;
            // Sawn and Rock Pitch: made from Polish.fil when there is no real picture (FillsMade, 2026-12-12)
            return FillsMade.KindFor(f, wide, basePiece) != null && FillsMade.CanMake(this);
        }

        /// <summary>
        /// True when the granite has a REAL picture for the finish, not one DeepCarve would make (owner, 2026-12-12:
        /// SbGranites.Resolve tries a granite of the same name, then a twin, with a real picture before a made one): its own
        /// library file; for Steeled, the Frost.fil it is best made from.
        /// </summary>
        public bool HasReal(GraniteFinish f, bool wide, bool basePiece = false)
        {
            if (FillsFinish.IsPlain(f)) return false;
            if (FillsFinish.Picture(f) == GraniteFinish.Frost) return FillsSteeled.HasFrost(this);
            return LibraryFile(f, wide, basePiece) != null;
        }

        /// <summary>The finishes with no picture (e.g. "Sawn"; Rock Pitch is checked for top pieces and for bases).</summary>
        public IEnumerable<string> Missing()
        {
            foreach (GraniteFinish f in Enum.GetValues(typeof(GraniteFinish)))
            {
                if (FillsFinish.IsPlain(f) || FillsFinish.Picture(f) != f) continue;   // Dusted uses the Steeled picture
                if (f == GraniteFinish.Pitched)
                {
                    if (!Has(f, true)) yield return "Rock Pitch on top pieces";
                    if (!Has(f, true, true)) yield return "Rock Pitch across (bases)";
                    if (!Has(f, false, true)) yield return "Rock Pitch down (bases)";
                }
                else if (!Has(f, true)) yield return FillsFinish.Words(f);
            }
        }
    }

    /// <summary>
    /// The granite libraries: the Granite textures in Documents\DeepCarve\Granite Textures (read only) and the granites
    /// the shop added, in Documents\DeepCarve\Granite Fills\Fills. A folder without Fill.settings is listed with its
    /// folder name and the default tile size; it never stops the list.
    /// </summary>
    internal static class FillsLibrary
    {
        private static List<Granite> _all;
        private static readonly Dictionary<string, double> Aspects = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Key start of a granite in the Granite textures (read only).</summary>
        public const string TexturesPrefix = "gt/";
        /// <summary>Key start of a granite the shop added (DeepCarve's own Granite Fills\Fills).</summary>
        public const string OwnPrefix = "dc/";
        /// <summary>The DeepCarve sub-folder the Granite textures are read from (only read, never written).</summary>
        public const string TexturesFolder = "Granite Textures";

        /// <summary>
        /// The Granite textures folder: one folder per color, each with its .fil pictures, Thumbnail.png and Fill.settings.
        /// Never created here (it is only read), so a missing one shows as not found.
        /// </summary>
        public static string TexturesRoot => ToolPaths.OwnPath(TexturesFolder);

        /// <summary>True when the Granite textures folder holds at least one granite folder.</summary>
        public static bool TexturesFound
        {
            get { try { return Directory.EnumerateDirectories(TexturesRoot).Any(); } catch { return false; } }
        }

        /// <summary>DeepCarve's own Granite Fills\Fills folder (created), where new granites are saved.</summary>
        public static string OwnRoot => ToolPaths.Own(Path.Combine("Granite Fills", "Fills"));

        /// <summary>Every granite, the Granite textures first then the shop's own, by name. Read again with <paramref name="fresh"/>.</summary>
        public static IReadOnlyList<Granite> All(bool fresh = false)
        {
            if (_all != null && !fresh) return _all;
            var list = new List<Granite>();
            Scan(TexturesRoot, false, list);
            Scan(OwnRoot, true, list);
            _all = list.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Own).ToList();
            Log.Write("tools: granite library " + _all.Count + " granites");
            return _all;
        }

        /// <summary>
        /// The granite and finish a library file belongs to (e.g. ...\Fills\AmericanBlack\Frost.fil), so a shape's fill can
        /// say what it shows even when its tag went stale (CorelDRAW's undo puts the fill back, never our tag).
        /// Matched by the file's folder; a drawing made on another computer is matched by the folder's name.
        /// </summary>
        public static bool FromFile(string file, out Granite granite, out GraniteFinish finish) => FromFile(file, out granite, out finish, null);

        /// <summary>
        /// As <see cref="FromFile(string, out Granite, out GraniteFinish)"/>; <paramref name="preferKey"/> (the granite a tag
        /// already names) wins when a file from another computer matches more than one granite by folder name.
        /// </summary>
        public static bool FromFile(string file, out Granite granite, out GraniteFinish finish, string preferKey)
        {
            granite = null; finish = default(GraniteFinish);
            if (string.IsNullOrWhiteSpace(file)) return false;
            var f = FillsFinish.FromFileName(file);
            if (f == null) return false;
            // owner, 2026-12-10: a Steeled picture DeepCarve made (Granite Fills\Steeled\gt|dc\<folder>\Steeled.fil) belongs to
            // the granite its place names
            // and (2026-12-12) a Sawn or Rock Pitch picture DeepCarve made (Granite Fills\Made\gt|dc\<folder>\Sawn.fil ...)
            var made = FillsSteeled.KeyOf(file) ?? FillsMade.KeyOf(file);
            if (made != null)
            {
                var mg = Find(made);
                if (mg == null) return false;
                granite = mg; finish = f.Value;
                return true;
            }
            string dir, name;
            try { dir = Path.GetDirectoryName(file.Trim()); name = Path.GetFileName((dir ?? "").TrimEnd('\\', '/')); } catch { return false; }
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(name)) return false;
            var byName = All().Where(x => string.Equals(Path.GetFileName(x.Folder), name, StringComparison.OrdinalIgnoreCase)).ToList();
            var prefer = preferKey == null ? null : Find(preferKey);
            // a file inside the shop's own Granite Fills prefers the shop's granite of that name; any other path
            // (an older drawing that points at another library) prefers the Granite textures copy of that picture
            bool fromOwn = dir.TrimEnd('\\', '/').StartsWith(OwnRoot.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
            var g = All().FirstOrDefault(x => Same(x.Folder, dir))
                    ?? (prefer == null ? null : byName.FirstOrDefault(x => ReferenceEquals(x, prefer)))
                    ?? (fromOwn ? byName.Where(x => x.Own).Concat(byName.Where(x => !x.Own))
                                : byName.Where(x => !x.Own).Concat(byName.Where(x => x.Own))).FirstOrDefault();
            if (g == null) return false;
            granite = g; finish = f.Value;
            return true;
        }

        private static bool Same(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>
        /// A granite by its key. A key saved before 2026-12-05 for the read-only library (another start than gt/ or dc/)
        /// is matched to the Granite textures by its folder name, so older tags and favorites still find their granite.
        /// </summary>
        public static Granite Find(string key)
        {
            if (key == null) return null;
            var g = All().FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            // only an older key's shape (two letters, a slash, a folder name) falls back to a Granite textures folder
            if (g != null || IsCurrentKey(key) || !System.Text.RegularExpressions.Regex.IsMatch(key, @"^[A-Za-z]{2}/[^/]+$")) return g;
            var folder = KeyFolder(key);
            if (folder.Length == 0) return null;
            return All().FirstOrDefault(x => !x.Own && string.Equals(Path.GetFileName(x.Folder), folder, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>True for a key made now (gt/ or dc/); false for an older key or any other words.</summary>
        public static bool IsCurrentKey(string key) =>
            key != null && (key.StartsWith(TexturesPrefix, StringComparison.OrdinalIgnoreCase) || key.StartsWith(OwnPrefix, StringComparison.OrdinalIgnoreCase));

        /// <summary>The folder part of a key ("gt/BahamaBlue" -> "BahamaBlue"); "" when it has none.</summary>
        public static string KeyFolder(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            int at = key.IndexOf('/');
            return at < 0 || at == key.Length - 1 ? "" : key.Substring(at + 1);
        }

        /// <summary>A granite by its name or folder name ("Bahama Blue", "BahamaBlue"), ours first. For tags whose folder moved.</summary>
        public static Granite FindByName(string name)
        {
            var n = Simple(name);
            if (n.Length == 0) return null;
            return All().Where(g => g.Own).Concat(All().Where(g => !g.Own))
                        .FirstOrDefault(g => Simple(g.Name) == n || Simple(Path.GetFileName(g.Folder)) == n);
        }

        /// <summary>The library folder of a granite name: the name without spaces or characters a folder can't have.</summary>
        public static string FolderName(string name)
        {
            var s = Regex.Replace(name ?? "", @"\s+", "");
            foreach (var ch in Path.GetInvalidFileNameChars()) s = s.Replace(ch.ToString(), "");
            return s.Trim('.');
        }

        /// <summary>A name or search words made safe for Fill.settings: no | " or \ (they break its one settings line).</summary>
        public static string Clean(string text) => Regex.Replace((text ?? "").Replace('|', ' ').Replace('"', ' ').Replace('\\', ' '), @"\s+", " ").Trim();

        /// <summary>Height ÷ width of a .fil picture (1 when it can't be read), to keep tiles in proportion.</summary>
        public static double Aspect(string file)
        {
            if (Aspects.TryGetValue(file, out var a)) return a;
            a = 1;
            try
            {
                using (var fs = System.IO.File.OpenRead(file))
                {
                    var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
                    if (frame.PixelWidth > 0) a = (double)frame.PixelHeight / frame.PixelWidth;
                }
            }
            catch (Exception ex) { Log.Write("tools: granite picture unreadable " + Path.GetFileName(file) + ": " + ex.Message); }
            Aspects[file] = a;
            return a;
        }

        /// <summary>Reads Fill.settings (Name|Size|Tags). Missing parts come back null / 0.</summary>
        public static void ReadSettings(string folder, out string name, out double size, out string tags)
        {
            name = null; size = 0; tags = null;
            var p = Path.Combine(folder, "Fill.settings");
            if (!System.IO.File.Exists(p)) return;
            try
            {
                var line = System.IO.File.ReadAllLines(p, Encoding.UTF8).FirstOrDefault(l => l.Trim().Length > 0) ?? "";
                var parts = line.Split('|');
                name = parts[0].Trim();
                if (parts.Length > 1) double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out size);
                if (parts.Length > 2) tags = string.Join(" ", parts.Skip(2)).Trim();
            }
            catch (Exception ex) { Log.Write("tools: Fill.settings unreadable in " + Path.GetFileName(folder) + ": " + ex.Message); }
        }

        private static void Scan(string root, bool own, List<Granite> list)
        {
            if (root == null || !Directory.Exists(root)) return;
            string[] dirs;
            try { dirs = Directory.GetDirectories(root); } catch (Exception ex) { Log.Write("tools: granite folder unreadable: " + ex.Message); return; }
            foreach (var dir in dirs)
            {
                var folder = Path.GetFileName(dir);
                ReadSettings(dir, out var name, out var size, out var tags);
                if (string.IsNullOrWhiteSpace(name)) name = Words(folder);
                if (size <= 0) size = ToolSettings.Number("fills.tile-default");
                // both libraries are inside the DeepCarve folder, which the docker pages see as https://dclib.local/
                var sub = own ? "Granite%20Fills/Fills/" : Uri.EscapeDataString(TexturesFolder) + "/";
                list.Add(new Granite
                {
                    Key = (own ? OwnPrefix : TexturesPrefix) + folder, Folder = dir, Name = name, Size = size, Tags = tags ?? "", Own = own,
                    Thumb = "https://dclib.local/" + sub + Uri.EscapeDataString(folder) + "/Thumbnail.png"
                });
            }
        }

        // "BahamaBlue" -> "Bahama Blue", "AmericanBlackHD" -> "American Black HD"
        private static string Words(string folder) => Regex.Replace(folder, @"(?<=[a-z])(?=[A-Z0-9])|(?<=[A-Z])(?=[A-Z][a-z])", " ");

        private static string Simple(string s) => Regex.Replace((s ?? "").ToLowerInvariant(), @"[^a-z0-9]", "");
    }
}
