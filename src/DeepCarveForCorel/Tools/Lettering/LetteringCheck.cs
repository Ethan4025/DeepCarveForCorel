using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The lettering checks, without changing the drawing:
    ///   minimum letter size: the letter height (cap height of the glyphs actually used, read from the font's glyph
    ///     curves, at the text's size and scaling) against the font's smallest size and the cut type's shop minimum;
    ///   font mix: more font families on one stone than the shop allows;
    ///   cut-type advisor: a cut type that does not suit the granite or where the letter sits.
    /// <see cref="Check"/> is the entry point for the proof and plot pre-check (ProofPreflight).
    /// </summary>
    public static class LetteringCheck
    {
        internal const string FontMixKey = "lettering.font-mix";
        internal const string AdvisorKey = "lettering.advisor";
        internal const string SizeCheckKey = "lettering.size-check";
        internal const string MinAnyKey = "lettering.min-any";

        /// <summary>The shop's smallest letter height per cut type (settings), in the order the Settings page lists them.</summary>
        internal static readonly CutMin[] CutMins =
        {
            // the type names come from EngravingTypes (shown words only); the setting keys never change, so a shop's saved
            // sizes stay (lettering.min-frost-edge is the Dusted edge size: the type was called Frost edge until 2026-12-06)
            new CutMin(EngravingTypes.SkinCut, "lettering.min-skin-cut", 0.675),
            new CutMin(EngravingTypes.USunk, "lettering.min-u-sunk", 0.675),
            new CutMin(EngravingTypes.VSunk, "lettering.min-v-sunk", 0.75),
            new CutMin(EngravingTypes.DustedInPolish, "lettering.min-dusted", 0.375),
            new CutMin(EngravingTypes.PolishInPanel, "lettering.min-polish-panel", 0.5),
            new CutMin(EngravingTypes.DustedOutline, "lettering.min-dusted-outline", 1.0),
            new CutMin(EngravingTypes.PolishOutline, "lettering.min-polish-outline", 1.0),
            new CutMin(EngravingTypes.DoubleOutline, "lettering.min-double-outline", 1.5),
            new CutMin(EngravingTypes.PolishedEdge, "lettering.min-polished-edge", 1.0),
            new CutMin(EngravingTypes.DustedEdge, "lettering.min-frost-edge", 1.0),
            new CutMin(EngravingTypes.PolishedInlaid, "lettering.min-polished-inlaid", 1.0),
        };

        internal sealed class CutMin
        {
            public readonly string Type, Key;
            public readonly double Default;
            public CutMin(string type, string key, double dflt) { Type = type; Key = key; Default = dflt; }
        }

        /// <summary>The shop's smallest letter height for a cut type (the "any other lettering" one for others and for none).</summary>
        internal static double CutMinimum(string cut, out string label)
        {
            var now = (EngravingTypes.Current(cut) ?? "").Trim();
            var m = CutMins.FirstOrDefault(c => c.Type.Equals(now, StringComparison.OrdinalIgnoreCase));
            if (m != null) { label = m.Type; return ToolSettings.Number(m.Key, m.Default); }
            label = null;
            return ToolSettings.Number(MinAnyKey, 0.375);
        }

        // ------------------------------------------------------------ measuring

        /// <summary>One run of a text with one font and size.</summary>
        internal sealed class Run
        {
            public string Font;
            public string Words;
            /// <summary>Letter height in inches.</summary>
            public double Height;
            /// <summary>The font could not be read: the height is a guess (0.7 of the font size).</summary>
            public bool Estimated;
        }

        /// <summary>How much a text is stretched up and down (1 when it is not, or cannot be read).</summary>
        internal static double ScaleY(Shape text)
        {
            try
            {
                double d11, d12, d21, d22, tx, ty;
                text.GetMatrix(out d11, out d12, out d21, out d22, out tx, out ty);
                var s = Math.Sqrt(d12 * d12 + d22 * d22);
                return s > 1e-9 ? s : 1;
            }
            catch { return 1; }
        }

        /// <summary>The runs of a text (font, words, letter height in inches). Runs with no letters or digits are left out.</summary>
        internal static List<Run> Runs(Shape text)
        {
            var list = new List<Run>();
            double scaleY = ScaleY(text);
            TextRange story;
            try { story = text.Text.Story; } catch { return list; }
            var ranges = new List<TextRange>();
            try { foreach (TextRange r in story.EnumRanges(cdrTextPropertySet.cdrTextPropertyAll)) ranges.Add(r); } catch { }
            if (ranges.Count == 0) ranges.Add(story);
            foreach (var r in ranges)
            {
                try
                {
                    var words = r.Text ?? "";
                    if (!words.Any(char.IsLetterOrDigit)) continue;
                    string font = r.Font;
                    double pt = r.Size;
                    if (string.IsNullOrWhiteSpace(font) || pt <= 0) continue;
                    bool bold = false, italic = false;
                    try { bold = r.Bold; italic = r.Italic; } catch { }
                    double em = pt / 72.0 * scaleY;
                    var per = LetteringFonts.CapHeightPerEm(font, bold, italic, words);
                    list.Add(new Run { Font = font.Trim(), Words = words, Height = (per ?? 0.7) * em, Estimated = per == null });
                }
                catch (Exception ex) { Log.Write("lettering: a text run was not measured: " + ex.Message); }
            }
            return list;
        }

        /// <summary>The fonts a text uses (every run, letters or not).</summary>
        internal static List<string> FontsOf(Shape text)
        {
            var fonts = new List<string>();
            try
            {
                foreach (TextRange r in text.Text.Story.EnumRanges(cdrTextPropertySet.cdrTextPropertyFont))
                {
                    var f = r.Font;
                    if (!string.IsNullOrWhiteSpace(f) && (r.Text ?? "").Any(char.IsLetterOrDigit)) fonts.Add(f.Trim());
                }
            }
            catch
            {
                try { var f = text.Text.Story.Font; if (!string.IsNullOrWhiteSpace(f)) fonts.Add(f.Trim()); } catch { }
            }
            return fonts.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ------------------------------------------------------------ the checks

        /// <summary>One thing the checks found.</summary>
        internal sealed class Finding
        {
            /// <summary>"size", "fonts" or "cut".</summary>
            public string Kind;
            public string Text;
            public List<Shape> Shapes = new List<Shape>();
            /// <summary>For the font mix: the families used.</summary>
            public List<string> Families;
        }

        /// <summary>Quotes a text's first words for a message.</summary>
        internal static string Quote(string words)
        {
            var w = System.Text.RegularExpressions.Regex.Replace(words ?? "", @"\s+", " ").Trim();
            if (w.Length > 28) w = w.Substring(0, 26).TrimEnd() + "…";
            return "“" + w + "”";
        }

        /// <summary>Runs every lettering check on these texts of the page (inches).</summary>
        internal static List<Finding> Find(StonePage sp, List<LetterText> texts)
        {
            var found = new List<Finding>();
            if (texts == null || texts.Count == 0) return found;
            // with granite pieces on the page only the lettering on a piece is checked: labels, notes and title lines
            // beside the stone are not lettering
            if (sp.Pieces.Count > 0) texts = texts.Where(t => sp.PieceOf(t.Box) != null).ToList();
            if (texts.Count == 0) return found;
            var table = LetteringData.FontMinimums();

            // minimum letter size
            if (ToolSettings.Switch(SizeCheckKey, true))
            {
                foreach (var t in texts)
                {
                    List<Run> runs;
                    try { runs = Runs(t.Shape); } catch { continue; }
                    string worst = null;
                    double worstShort = 0;
                    foreach (var r in runs)
                    {
                        double cutMin = CutMinimum(t.Cut, out var cutLabel);
                        double? fontMin = LetteringData.MinimumFor(r.Font, table, out var src);
                        double need = Math.Max(cutMin, fontMin ?? 0);
                        // warn only below the smallest size (for a size-range font, below the low end of its range)
                        if (r.Height + 0.005 >= need) continue;
                        double shortBy = need - r.Height;
                        if (shortBy <= worstShort) continue;
                        worstShort = shortBy;
                        string group = src != null && src.StartsWith("group: ", StringComparison.Ordinal) ? src.Substring(7).ToLowerInvariant() : null;
                        string why = fontMin != null && fontMin.Value >= cutMin
                            ? r.Font + " needs at least " + ToolDialogs.Num(fontMin.Value) + " in" + (group != null ? " (" + group + " fonts)" : "")
                            : (cutLabel != null ? cutLabel + " needs at least " : "the shop's smallest lettering is ") + ToolDialogs.Num(cutMin) + " in";
                        worst = Quote(t.Words) + ": letters " + (r.Estimated ? "about " : "") + ToolDialogs.Num(Math.Round(r.Height, 3)) + " in tall; " + why + ".";
                    }
                    if (worst != null) found.Add(new Finding { Kind = "size", Text = worst, Shapes = { t.Owner ?? t.Shape } });
                }
            }

            // font mix
            int limit = (int)Math.Round(ToolSettings.Number(FontMixKey, 3));
            if (limit >= 1)
            {
                var stones = Stones(sp);
                bool manyStones = stones.Count > 1;
                foreach (var stone in texts.GroupBy(t => StoneOf(sp, stones, t)))
                {
                    var families = new Dictionary<string, List<Shape>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var t in stone)
                        foreach (var f in FontsOf(t.Shape))
                        {
                            var fam = LetteringFonts.Family(f);
                            if (fam.Length == 0) continue;
                            if (!families.TryGetValue(fam, out var l)) families[fam] = l = new List<Shape>();
                            l.Add(t.Owner ?? t.Shape);
                        }
                    if (families.Count <= limit) continue;
                    var names = families.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
                    string which = "This stone";
                    if (manyStones && stone.Key >= 0)
                        which = "The stone with " + string.Join(", ", stones[stone.Key].Select(p => LetteringCount.Short(p.Name)));
                    found.Add(new Finding
                    {
                        Kind = "fonts",
                        Text = which + " uses " + families.Count + " font families (" + string.Join(", ", names) + "); the shop keeps to " + limit +
                               ". Lettering > Apply font set puts a proven set on it.",
                        Shapes = families.Values.SelectMany(x => x).Distinct().ToList(),
                        Families = names
                    });
                }
            }

            // cut-type advisor
            if (ToolSettings.Switch(AdvisorKey, true))
            {
                foreach (var t in texts.Where(x => x.Cut != null))
                {
                    var piece = sp.PieceOf(t.Box);
                    var light = StonePage.LightnessOf(piece, out var granite);
                    var panel = sp.PanelOf(t.Box, t.Owner);
                    var advice = Advice(t.Cut, light, granite, panel, piece != null);
                    if (advice != null) found.Add(new Finding { Kind = "cut", Text = Quote(t.Words) + ": " + advice, Shapes = { t.Owner ?? t.Shape } });
                }
            }
            return found;
        }

        /// <summary>
        /// The stones of a page: its pieces joined where they touch or nearly touch (a die on its base, a vase beside
        /// it), so one monument counts as one stone and two layouts on one page count apart.
        /// </summary>
        internal static List<List<StonePiece>> Stones(StonePage sp)
        {
            const double gap = 0.5;
            var n = sp.Pieces.Count;
            var root = Enumerable.Range(0, n).ToArray();
            int Top(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    var a = sp.Pieces[i].Box;
                    var b = sp.Pieces[j].Box;
                    if (a.L - gap <= b.R && b.L - gap <= a.R && a.B - gap <= b.T && b.B - gap <= a.T) root[Top(i)] = Top(j);
                }
            return Enumerable.Range(0, n).GroupBy(Top).Select(g => g.Select(i => sp.Pieces[i]).ToList()).ToList();
        }

        /// <summary>The index of the stone a text sits on in <see cref="Stones"/>, or -1 (no pieces on the page).</summary>
        private static int StoneOf(StonePage sp, List<List<StonePiece>> stones, LetterText t)
        {
            var p = sp.PieceOf(t.Box);
            if (p == null) return -1;
            for (int i = 0; i < stones.Count; i++) if (stones[i].Contains(p)) return i;
            return -1;
        }

        /// <summary>
        /// Whether a cut type suits the granite and the spot, as one plain sentence with a suggestion; null when it does.
        /// </summary>
        internal static string Advice(string cut, Lightness light, string granite, PanelSpot panel, bool onPiece)
        {
            // compared with the EngravingTypes names in any case (old names, e.g. Frost edge, read as the new ones first)
            var now = (EngravingTypes.Current(cut) ?? "").Trim();
            if (now.Length == 0) return null;
            bool Is(params string[] types) => types.Any(t => t.Equals(now, StringComparison.OrdinalIgnoreCase));
            var stone = granite != null ? granite : light == Lightness.Light ? "light granite" : light == Lightness.Dark ? "dark granite" : "this granite";
            bool inPanel = panel != null;
            bool frostedPanel = inPanel && panel.K != FillsFinish.K(GraniteFinish.Polish);

            // V-cut letters are read by light and shade on polish ("V tooled" without the dash too)
            if (Is(EngravingTypes.VSunk, EngravingTypes.VTooled, "V tooled") && frostedPanel)
                return "V-cut letters belong on the polished face, where light and shade show the V. Here they sit in a panel: move them onto the polished face, or use U sunk.";

            // letters that read light (dusted / sunk) need a dark stone
            bool readsLight = Is(EngravingTypes.USunk, EngravingTypes.Dusted, EngravingTypes.DustedInPolish, EngravingTypes.SkinCut,
                                 EngravingTypes.DustedOutline, EngravingTypes.DustedEdge, EngravingTypes.OutlineDusted);
            if (readsLight && light == Lightness.Light && !inPanel)
                return now[0].ToString().ToUpperInvariant() + now.Substring(1) + " reads light, so on " + stone + " it will hardly show. " +
                       "Paint the letters, or cut a steeled panel and leave the letters polished (Polish letter in panel) for dark letters on a light background.";

            if (Is(EngravingTypes.DustedInPolish) && frostedPanel)
                return "Dusted letters inside a steeled panel will not show. Use Polish letter in panel, or take away the panel.";

            if (Is(EngravingTypes.PolishInPanel, EngravingTypes.PolishOutline, EngravingTypes.PolishedInlaid) && onPiece && !inPanel)
                return "Polished letters need a steeled panel around them to show, and none was found. Add a panel, or use a sunk or dusted letter.";

            if (Is(EngravingTypes.PolishInPanel, EngravingTypes.PolishedEdge) && light == Lightness.Light && frostedPanel)
                return "On " + stone + " a steeled panel and polished letters look much the same. Paint the panel or the letters, or use a sunk letter.";
            return null;
        }

        /// <summary>
        /// The lettering problems in <paramref name="shapes"/> (and the text inside groups of them), each one plain
        /// sentence for the person; empty when all is well. For the proof and plot pre-check: never throws, never
        /// changes the drawing. Checks the letter size against each font's smallest size and the cut type's shop
        /// minimum, the number of font families (Settings > Lettering), and whether each cut type suits the granite.
        /// The proof info bar and lot numbers are never checked.
        /// </summary>
        public static List<string> Check(ShapeRange shapes, bool forPlot = false)
        {
            var problems = new List<string>();
            try
            {
                if (shapes == null || shapes.Count == 0) return problems;
                Document doc = null;
                Page page = null;
                try { page = shapes[1].Page; doc = page.Parent.Parent; } catch { }
                if (doc == null || page == null) return problems;
                var unit = doc.Unit;
                try
                {
                    doc.Unit = cdrUnit.cdrInch;
                    var sp = StonePage.Read(page);
                    var texts = Within(sp, shapes);
                    var found = Find(sp, texts);
                    var sizes = found.Where(f => f.Kind == "size").ToList();
                    if (sizes.Count == 1) problems.Add("Lettering too small: " + sizes[0].Text);
                    else if (sizes.Count > 1)
                        problems.Add(sizes.Count + " lines of lettering are smaller than their font or cut type allows, for example " + sizes[0].Text +
                                     " Lettering > Check lettering shows them all.");
                    problems.AddRange(found.Where(f => f.Kind == "fonts").Select(f => f.Text));
                    var cuts = found.Where(f => f.Kind == "cut").ToList();
                    problems.AddRange(cuts.Take(3).Select(f => f.Text));
                    if (cuts.Count > 3) problems.Add((cuts.Count - 3) + " more cut-type notes: Lettering > Cut-type advisor lists them.");
                }
                finally { try { doc.Unit = unit; } catch { } }
            }
            catch (Exception ex) { Log.Write("lettering: check failed: " + ex.Message); }
            return problems;
        }

        /// <summary>The page's lettering that lies in these shapes (a selected group counts for the text in it).</summary>
        internal static List<LetterText> Within(StonePage sp, ShapeRange shapes)
        {
            var ids = new HashSet<int>();
            foreach (Shape s in shapes)
            {
                try { ids.Add(s.StaticID); foreach (var l in ToolKit.Leaves(s)) ids.Add(l.StaticID); } catch { }
            }
            return sp.Texts.Where(t =>
            {
                try { return ids.Contains(t.Shape.StaticID) || (t.Owner != null && ids.Contains(t.Owner.StaticID)); } catch { return false; }
            }).ToList();
        }
    }
}
