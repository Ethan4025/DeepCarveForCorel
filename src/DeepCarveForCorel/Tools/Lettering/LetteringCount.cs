using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Counting the letters on each granite piece, for the Letter count tool and the proof info bar. Only lettering
    /// that sits on the piece counts: never the proof info bar, lot numbers, joint lines or hidden layers. The letter
    /// count rule (Settings > Lettering, Letter count) chooses which marks count: no spaces, commas or periods (dashes,
    /// &amp;, apostrophes and digits count), letters and digits only, or everything but spaces. The family name and
    /// names and dates can each be left out (LetteringParts). Lettering already in curves cannot be counted (it is
    /// reported apart), except Monu-Cad lettering from Import Monu-Cad, which carries its words (MonuCadWords).
    /// </summary>
    public static class LetteringCount
    {
        /// <summary>The letter count rule (a choice setting, owner's decision L3). The older on/off settings
        /// lettering.count-spaces, -commas and -periods are read only while no rule is saved (CarriedRule).</summary>
        internal const string RuleKey = "lettering.count-rule";
        private const string OldCommasKey = "lettering.count-commas", OldPeriodsKey = "lettering.count-periods";

        internal const string RuleNoPunctuation = "No spaces, commas or periods";
        internal const string RuleLettersDigits = "Letters and digits only";
        internal const string RuleAllButSpaces = "Everything but spaces";
        internal static readonly string[] Rules = { RuleNoPunctuation, RuleLettersDigits, RuleAllButSpaces };

        /// <summary>
        /// The rule in use: the one chosen on the Settings page, else the rule carried over from the older on/off
        /// settings (CarriedRule), which is also the rule's starting value on the Settings page, so the rule shown is the
        /// rule counted. Nothing is written to the files for this.
        /// </summary>
        internal static string Rule()
        {
            var saved = (ToolSettings.Text(RuleKey) ?? "").Trim();
            return Rules.FirstOrDefault(r => r.Equals(saved, StringComparison.OrdinalIgnoreCase)) ?? CarriedRule();
        }

        /// <summary>
        /// The older on/off settings as a rule, for a PC where no rule was chosen yet: count commas or count periods on
        /// gives Everything but spaces; otherwise No spaces, commas or periods. Not exact in two cases, as no rule
        /// matches them: only one of commas or periods on (the other now counts too), and count spaces on (spaces never
        /// count).
        /// </summary>
        internal static string CarriedRule()
        {
            return OldOn(OldCommasKey) || OldOn(OldPeriodsKey) ? RuleAllButSpaces : RuleNoPunctuation;
        }

        private static bool OldOn(string key)
        {
            try
            {
                var t = ToolSettings.Effective(key);
                if (t == null) return false;
                if (t.Type == JTokenType.Boolean) return (bool)t;
                if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) return t.Value<double>() != 0;
            }
            catch { }
            return false;
        }

        /// <summary>The rule in words, for the end of the count.</summary>
        internal static string RuleNote()
        {
            var rule = Rule();
            if (rule == RuleLettersDigits) return "Only letters and digits are counted: no spaces, commas, periods, dashes, & or apostrophes.";
            if (rule == RuleAllButSpaces) return "Every mark but spaces is counted: commas, periods, dashes, & and apostrophes too.";
            return "Spaces, commas and periods are not counted; letters, digits and every other mark (dashes, &, apostrophes) are.";
        }

        /// <summary>The letter count of one piece.</summary>
        public sealed class PieceLetters
        {
            /// <summary>The piece's name for the person, e.g. "Die (24 × 12 in)"; "Not on a piece" for lettering beside the pieces.</summary>
            public string Piece;
            /// <summary>The piece's StaticID (0 for lettering not on a piece).</summary>
            public int PieceId;
            public int Letters;
            public int Lines;
        }

        /// <summary>How many characters of these words count, by the shop's settings.</summary>
        public static int CountWords(string words)
        {
            if (string.IsNullOrEmpty(words)) return 0;
            var rule = Rule();
            if (rule == RuleLettersDigits) return words.Count(char.IsLetterOrDigit);
            if (rule == RuleAllButSpaces) return words.Count(ch => !char.IsWhiteSpace(ch) && !char.IsControl(ch));
            return words.Count(ch => !char.IsWhiteSpace(ch) && !char.IsControl(ch) && ch != ',' && ch != '.');
        }

        /// <summary>Hands <see cref="ForPiece"/> to the proof info bar (once; ToolCatalog.StartHooks calls it when the tool list is first read).</summary>
        internal static void Hook()
        {
            try { if (Proofs.ProofInfoBar.LetterCounter == null) Proofs.ProofInfoBar.LetterCounter = ForPiece; } catch { }
        }

        /// <summary>
        /// The letters on one piece for the proof info bar: the text riding on it (the shapes the info bar found on the
        /// piece), counted by the shop's settings, the same as the Letter count tool (a family name or names and dates
        /// the shop leaves out are not in it). Never the info bar, lot numbers or joint lines, never hidden text or text
        /// marked to be left off the plot; the hidden original lettering of an outline letter does count. Null when there
        /// is no text on the piece.
        /// </summary>
        public static int? ForPiece(Shape piece, IList<Shape> riders)
        {
            if (riders == null) return null;
            int n = 0;
            bool any = false;
            var texts = new List<KeyValuePair<Shape, string>>();
            foreach (var r in riders) Walk(r, 0, false, ref n, ref any, texts);
            if (!any) return null;
            if (n > 0 && (LetteringParts.FamilyLeftOut || LetteringParts.NamesLeftOut))
            {
                try { n = LetteringParts.Counted(LetteringParts.PartsOf(texts)); }
                catch (Exception ex) { Log.Write("lettering: parts not counted: " + ex.Message); }
            }
            return n;
        }

        private static void Walk(Shape s, int depth, bool inLetters, ref int n, ref bool any, List<KeyValuePair<Shape, string>> texts)
        {
            if (s == null || depth > 20 || StonePage.Skip(s)) return;
            try
            {
                bool letters = inLetters || EngravingTypes.PartOf(s) == "letters";
                if (!letters)
                {
                    bool visible = true;
                    try { visible = s.Visible; } catch { }
                    if (!visible || ToolKit.GetTag(s, PlotDraw.Tag) == "omit") return;
                }
                if (ToolKit.IsText(s))
                {
                    any = true;
                    var words = TextGeometry.Words(s);
                    n += CountWords(words);
                    texts.Add(new KeyValuePair<Shape, string>(s, words));
                }
                else if (MonuCadWords.Of(s) is string outlined)
                {
                    // Monu-Cad lettering (filled outlines carrying their words): counted like text (owner, 2026-12-08)
                    any = true;
                    n += CountWords(outlined);
                    texts.Add(new KeyValuePair<Shape, string>(s, outlined));
                }
                else if (ToolKit.IsGroup(s))
                {
                    foreach (Shape c in s.Shapes) Walk(c, depth + 1, letters, ref n, ref any, texts);
                }
            }
            catch (Exception ex) { Log.Write("lettering: shape not counted: " + ex.Message); }
        }

        /// <summary>
        /// The letter count on each piece of a page (the active page of the drawing when null), pieces from the top of
        /// the page down; lettering on no piece comes last as "Not on a piece". Never changes the drawing.
        /// </summary>
        public static List<PieceLetters> PerPiece(Document doc, Page page = null)
        {
            var list = new List<PieceLetters>();
            if (doc == null) return list;
            var unit = doc.Unit;
            try
            {
                doc.Unit = cdrUnit.cdrInch;
                if (page == null) page = doc.ActivePage;
                var sp = StonePage.Read(page);
                return PerPiece(sp, sp.Counted);
            }
            catch (Exception ex) { Log.Write("lettering: letters not counted: " + ex.Message); return list; }
            finally { try { doc.Unit = unit; } catch { } }
        }

        internal static List<PieceLetters> PerPiece(StonePage sp, IEnumerable<LetterText> texts)
        {
            var byPiece = new Dictionary<int, PieceLetters>();
            foreach (var p in sp.Pieces) byPiece[p.Id] = new PieceLetters { Piece = p.Name, PieceId = p.Id };
            var loose = new PieceLetters { Piece = "Not on a piece", PieceId = 0 };
            foreach (var t in texts)
            {
                int n = CountWords(t.Words);
                if (n == 0) continue;
                var p = sp.PieceOf(t.Box);
                var row = p == null ? loose : byPiece[p.Id];
                row.Letters += n;
                row.Lines += Math.Max(1, t.Words.Split('\n').Count(x => x.Trim().Length > 0));
            }
            var list = sp.Pieces.Select(p => byPiece[p.Id]).ToList();
            if (loose.Letters > 0) list.Add(loose);
            return list;
        }

        /// <summary>
        /// One line of the letters per piece, e.g. "Letters: Die 57, Base 12 (69 in all; 61 counted)" (pieces with no
        /// lettering left out): the same totals as the Letter count tool, counts only ("counted" only when the shop
        /// leaves out the family name or names and dates). Null when there is no lettering on any piece.
        /// </summary>
        public static string Summary(Document doc, Page page = null)
        {
            var tally = LetteringParts.Count(doc, page);
            var rows = tally.Rows.Where(r => r.Letters > 0 && r.PieceId != 0).ToList();
            if (rows.Count == 0) return null;
            var line = rows.Count == 1 ? "Letters: " + rows[0].Letters : "Letters: " + string.Join(", ", rows.Select(r => Short(r.Piece) + " " + r.Letters));
            var extra = new List<string>();
            if (rows.Count > 1) extra.Add(tally.OnPieces + " in all");
            if (tally.Counted != tally.OnPieces) extra.Add(tally.Counted + " counted");
            return extra.Count == 0 ? line : line + " (" + string.Join("; ", extra) + ")";
        }

        /// <summary>A piece's name without its size ("Die (24 × 12 in)" → "Die").</summary>
        internal static string Short(string piece)
        {
            var i = (piece ?? "").IndexOf(" (", StringComparison.Ordinal);
            return i > 0 ? piece.Substring(0, i) : piece;
        }

        /// <summary>Lettering already in curves on the page (marked with a cut type): it cannot be counted.</summary>
        internal static int CurvesLettering(Page page)
        {
            int n = 0;
            try
            {
                foreach (var hit in EngravingTypes.LetteringOnPage(page))
                {
                    var s = hit.Key;
                    if (hit.Value.ToLowerInvariant().Contains("panel")) continue;
                    // a type that only comes from the fill color (EngravingByColor) does not make a curve lettering:
                    // a black emblem or a K30 panel is not "lettering in curves"
                    if (!EngravingByColor.UserTypedHereOrAbove(s)) continue;
                    if (ToolKit.Leaves(s).Any(ToolKit.IsText)) continue;
                    if (MonuCadWords.Owner(s) != null) continue;     // Monu-Cad lettering: counted by its words
                    n++;
                }
            }
            catch { }
            return n;
        }
    }
}
