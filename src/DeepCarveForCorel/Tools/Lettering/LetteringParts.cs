using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The letter count by part (family name, names and dates, epitaph, other lettering) and the shop's choice of what
    /// counts. Settings > Lettering, "Letter count": the letter count rule (LetteringCount: which marks count), and for
    /// the family name and for names and dates "Count" or "Leave out". The epitaph and other lettering always count.
    /// Letter pricing was taken out on 2026-12-06 (owner: "we just need to count them"); the old price settings
    /// (lettering.price-free, -per-letter, -family-rate, -names-rate) are no longer read and stay in the files as they are.
    /// The old family name and names-and-dates choices (lettering.price-family, lettering.price-names) are read while the
    /// new ones are not set, so a shop that left them out of the count still does: "Leave out of the count" is Leave
    /// out; "Count with the rest" and "Charge a different rate" are Count. A line's part is its DeepCarveLetterRole tag,
    /// else the role guess (LetteringRoles). Never changes the drawing.
    /// </summary>
    internal static class LetteringParts
    {
        internal const string FamilyKey = "lettering.count-family";
        internal const string NamesKey = "lettering.count-names";
        /// <summary>The older choices (letter pricing, until 2026-12-06): read only while the new ones are not set.</summary>
        internal const string OldFamilyKey = "lettering.price-family";
        internal const string OldNamesKey = "lettering.price-names";
        private const string OldLeaveOut = "Leave out of the count";

        internal const string CountIt = "Count";
        internal const string LeaveOut = "Leave out";
        internal static readonly string[] Modes = { CountIt, LeaveOut };

        /// <summary>The settings, for Settings > Lettering ("Letter count", after the letter count rule).</summary>
        internal static IEnumerable<SettingDef> Settings(string group)
        {
            yield return new SettingDef
            {
                Key = FamilyKey, Group = group, Label = "Family name", Unit = "", Kind = "choice", Options = Modes, DefaultText = Carried(OldFamilyKey),
                Help = "Count: the family name's letters are in the count. Leave out: they are shown apart and not counted."
            };
            yield return new SettingDef
            {
                Key = NamesKey, Group = group, Label = "Names and dates", Unit = "", Kind = "choice", Options = Modes, DefaultText = Carried(OldNamesKey),
                Help = "Count: the first names and the dates are in the count. Leave out: they are shown apart and not counted."
            };
        }

        /// <summary>The old pricing choice as a counting choice (Count when none was saved).</summary>
        private static string Carried(string oldKey)
        {
            try { return OldLeaveOut.Equals((ToolSettings.Text(oldKey) ?? "").Trim(), StringComparison.OrdinalIgnoreCase) ? LeaveOut : CountIt; }
            catch { return CountIt; }
        }

        private static string Mode(string key, string oldKey)
        {
            var saved = (ToolSettings.Text(key) ?? "").Trim();
            return Modes.FirstOrDefault(m => m.Equals(saved, StringComparison.OrdinalIgnoreCase)) ?? Carried(oldKey);
        }

        internal static bool FamilyLeftOut => Mode(FamilyKey, OldFamilyKey) == LeaveOut;
        internal static bool NamesLeftOut => Mode(NamesKey, OldNamesKey) == LeaveOut;

        /// <summary>The letters that count of these parts (by LetterRole), after the parts the shop leaves out.</summary>
        internal static int Counted(int[] parts)
        {
            if (parts == null) return 0;
            int n = parts.Sum();
            if (FamilyLeftOut) n -= parts[(int)LetterRole.FamilyName];
            if (NamesLeftOut) n -= parts[(int)LetterRole.Names] + parts[(int)LetterRole.Dates];
            return n;
        }

        // ------------------------------------------------------------ the count by part

        /// <summary>The letters of a page: per piece, and on the pieces by part.</summary>
        internal sealed class Tally
        {
            public List<LetteringCount.PieceLetters> Rows = new List<LetteringCount.PieceLetters>();
            /// <summary>The letters of each piece by part (LetterRole), by piece id.</summary>
            public Dictionary<int, int[]> ByPiece = new Dictionary<int, int[]>();
            public int Family, Names, Dates, Epitaph, Other;
            /// <summary>Letters on the pieces (the parts add up to this).</summary>
            public int OnPieces => Family + Names + Dates + Epitaph + Other;
            /// <summary>Letters beside the pieces: shown, never counted.</summary>
            public int Loose;
            public int[] Parts => new[] { Family, Names, Dates, Epitaph, Other };
            /// <summary>Letters on the pieces that count, after the parts the shop leaves out.</summary>
            public int Counted => LetteringParts.Counted(Parts);
            public int CountedOn(int pieceId) => ByPiece.TryGetValue(pieceId, out var p) ? LetteringParts.Counted(p) : 0;
        }

        /// <summary>Counts a page (inches already set by the caller).</summary>
        internal static Tally Count(StonePage sp)
        {
            var tally = new Tally { Rows = LetteringCount.PerPiece(sp, sp.Counted) };
            tally.Loose = tally.Rows.Where(r => r.PieceId == 0).Sum(r => r.Letters);

            var texts = sp.Counted.Where(t => sp.PieceOf(t.Box) != null && LetteringCount.CountWords(t.Words) > 0).ToList();
            // each piece is guessed on its own, so two stones on one page each get their own family name
            foreach (var group in texts.GroupBy(t => sp.PieceOf(t.Box)))
            {
                var parts = PartsOf(group.Select(t => new KeyValuePair<Shape, string>(t.Shape, t.Words)).ToList());
                tally.ByPiece[group.Key.Id] = parts;
                tally.Family += parts[(int)LetterRole.FamilyName];
                tally.Names += parts[(int)LetterRole.Names];
                tally.Dates += parts[(int)LetterRole.Dates];
                tally.Epitaph += parts[(int)LetterRole.Epitaph];
                tally.Other += parts[(int)LetterRole.Other];
            }
            return tally;
        }

        /// <summary>Counts a page of a drawing (the active page when null), in inches.</summary>
        internal static Tally Count(Document doc, Page page = null)
        {
            if (doc == null) return new Tally();
            var unit = doc.Unit;
            try
            {
                doc.Unit = cdrUnit.cdrInch;
                return Count(StonePage.Read(page ?? doc.ActivePage));
            }
            catch (Exception ex) { Log.Write("lettering: letters not counted: " + ex.Message); return new Tally(); }
            finally { try { doc.Unit = unit; } catch { } }
        }

        /// <summary>
        /// The letters of the texts on one piece (shape, its words) by part (by LetterRole). The parts of each text always
        /// add up to that text's own count (inches already set by the caller).
        /// </summary>
        internal static int[] PartsOf(IList<KeyValuePair<Shape, string>> texts)
        {
            var parts = new int[5];
            var byShape = new Dictionary<Shape, List<LetteringRoles.Line>>();
            bool familyFound = false;
            var shapes = texts.Select(t => t.Key).Where(s => s != null).Distinct().ToList();
            if (shapes.Count > 0)
            {
                try
                {
                    foreach (var l in LetteringRoles.Guess(shapes))
                    {
                        if (l?.Shape == null) continue;
                        if (!byShape.TryGetValue(l.Shape, out var own)) byShape[l.Shape] = own = new List<LetteringRoles.Line>();
                        own.Add(l);
                        if (l.Role == LetterRole.FamilyName) familyFound = true;
                    }
                }
                catch (Exception ex) { Log.Write("lettering: parts not guessed: " + ex.Message); }
            }

            foreach (var t in texts)
            {
                int total = LetteringCount.CountWords(t.Value);
                if (total == 0) continue;
                var own = new int[5];          // by LetterRole
                if (t.Key != null && byShape.TryGetValue(t.Key, out var lines))
                {
                    foreach (var l in lines)
                    {
                        if (l.Role == LetterRole.Other && (l.Words ?? "").Contains("\n"))
                        {
                            // a block of lines that could not be split into paragraphs and mixes dates with other lines:
                            // line by line (dates, an epitaph line, a family name over the names, the names). A text
                            // tagged names or dates holds only names and dates.
                            var split = l.Words.Split('\n');
                            LetterRole? tagged = null;
                            try { tagged = LetteringRoles.TaggedRole(l.Shape); } catch { }
                            var roles = LetteringRoles.BlockRoles(split, tagged == null && !familyFound);
                            for (int i = 0; i < split.Length; i++)
                            {
                                var role = roles[i];
                                if (tagged != null && role != LetterRole.Dates) role = LetterRole.Names;
                                if (role == LetterRole.FamilyName) familyFound = true;
                                own[(int)role] += LetteringCount.CountWords(split[i]);
                            }
                        }
                        else own[(int)l.Role] += LetteringCount.CountWords(l.Words);
                    }
                }
                // lines without letters (a lone "&") go with the part that has the most letters; nothing guessed counts
                // as other lettering
                int sum = own.Sum();
                if (sum == 0) own[(int)LetterRole.Other] = total;
                else if (sum < total) own[Array.IndexOf(own, own.Max())] += total - sum;
                else
                {
                    for (int extra = sum - total; extra > 0;)
                    {
                        int i = Array.IndexOf(own, own.Max());
                        int take = Math.Min(extra, own[i]);
                        own[i] -= take; extra -= take;
                    }
                }
                for (int i = 0; i < 5; i++) parts[i] += own[i];
            }
            return parts;
        }

        // ------------------------------------------------------------ in words

        private static string Letters(int n) => n + (n == 1 ? " letter" : " letters");

        /// <summary>The count by part and how letters are counted, in plain words, for the Letter count tool.</summary>
        internal static List<string> Report(Tally t)
        {
            var lines = new List<string>();
            if (t.OnPieces == 0) return lines;
            bool family = FamilyLeftOut, names = NamesLeftOut;
            lines.Add("By part:");
            if (t.Family > 0) lines.Add("• Family name: " + Letters(t.Family) + (family ? " (left out)" : ""));
            if (t.Names + t.Dates > 0)
                lines.Add("• Names and dates: " + Letters(t.Names + t.Dates) + (t.Names > 0 && t.Dates > 0 ? " (names " + t.Names + ", dates " + t.Dates + ")" : "") + (names ? " (left out)" : ""));
            if (t.Epitaph > 0) lines.Add("• Epitaph: " + Letters(t.Epitaph));
            if (t.Other > 0) lines.Add("• Other lettering: " + Letters(t.Other));
            return lines;
        }

        /// <summary>How a letter is counted, by the shop's settings, one rule a line (for the end of the count).</summary>
        internal static List<string> Rules()
        {
            return new List<string>
            {
                "• " + LetteringCount.RuleNote(),
                "• " + (FamilyLeftOut ? "The family name is left out." : "The family name is counted."),
                "• " + (NamesLeftOut ? "Names and dates are left out." : "Names and dates are counted."),
                "• The epitaph and other lettering on the pieces are always counted.",
                "• Lettering beside the pieces, the proof info bar and lot numbers are never counted.",
            };
        }
    }
}
