using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>What a line of lettering is on the stone.</summary>
    public enum LetterRole { FamilyName, Names, Dates, Epitaph, Other }

    /// <summary>
    /// Guessing what each line of lettering is (family name, names, dates, epitaph) from its size and words, and
    /// putting a font set on it. The designer corrects the guess in the dialog before anything changes.
    /// </summary>
    internal static class LetteringRoles
    {
        internal static readonly string[] RoleWords = { "Family name", "Names", "Dates", "Epitaph", "Leave as it is" };

        private static readonly Regex Year = new Regex(@"\b(1[5-9]|20)\d\d\b");
        private static readonly Regex NumericDate = new Regex(@"\b\d{1,2}\s*[/.\-]\s*\d{1,2}\s*[/.\-]\s*\d{2,4}\b");
        private static readonly Regex Month = new Regex(@"\b(jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\.?\b", RegexOptions.IgnoreCase);
        private static readonly string[] SmallWords = { "in", "our", "the", "of", "and", "is", "with", "to", "a", "forever", "always", "loving", "memory", "rest", "peace", "together", "god", "lord", "until", "we", "meet", "again", "beloved" };

        /// <summary>One line and its guess.</summary>
        internal sealed class Line
        {
            public Shape Shape;
            public string Words;
            public double Height;      // letter height (in), for ordering
            public LetterRole Role;
            /// <summary>The line's place in the text's story (a paragraph), or -1 when the line is the whole text.</summary>
            public int Start = -1, End = -1;
        }

        /// <summary>
        /// The lines of a text: one per paragraph that has letters or digits (names and dates are often one text with
        /// a line each), or the whole text when it has one line or cannot be split.
        /// </summary>
        private static List<Line> LinesOf(Shape t)
        {
            var list = new List<Line>();
            var all = TextGeometry.Words(t);
            if (!all.Any(char.IsLetterOrDigit))
            {
                // not text: Monu-Cad lettering (Import Monu-Cad) carries its lines and their letter heights
                foreach (var kv in MonuCadWords.Lines(t))
                    if (kv.Key.Any(char.IsLetterOrDigit)) list.Add(new Line { Shape = t, Words = kv.Key, Height = kv.Value, Role = LetterRole.Names });
                return list;
            }
            var paragraphs = new List<TextRange>();
            try { foreach (TextRange p in t.Text.Story.Paragraphs) paragraphs.Add(p); } catch { paragraphs.Clear(); }
            if (paragraphs.Count > 1 && !TextGeometry.Linked(t))
            {
                double scaleY = LetteringCheck.ScaleY(t);
                foreach (var p in paragraphs)
                {
                    try
                    {
                        var words = (p.Text ?? "").Replace("\r", "").Replace("\n", "");
                        if (!words.Any(char.IsLetterOrDigit)) continue;
                        double h = 0;
                        try
                        {
                            bool bold = false, italic = false;
                            try { bold = p.Bold; italic = p.Italic; } catch { }
                            var per = LetteringFonts.CapHeightPerEm(p.Font, bold, italic, words);
                            h = (per ?? 0.7) * p.Size / 72.0 * scaleY;
                        }
                        catch { }
                        list.Add(new Line { Shape = t, Words = words.Trim(), Height = h, Role = LetterRole.Names, Start = p.Start, End = p.End });
                    }
                    catch (Exception ex) { Log.Write("lettering: a line was not read: " + ex.Message); }
                }
                if (list.Count > 0) return list;
            }
            double ht = 0;
            try { var runs = LetteringCheck.Runs(t); ht = runs.Count == 0 ? 0 : runs.Max(r => r.Height); } catch { }
            if (ht <= 0) { try { ht = t.SizeHeight / Math.Max(1, all.Split('\n').Length) * 0.7; } catch { } }
            list.Add(new Line { Shape = t, Words = all, Height = ht, Role = LetterRole.Names });
            return list;
        }

        internal static bool IsDate(string words)
        {
            var w = (words ?? "").Trim();
            if (w.Length == 0) return false;
            int letters = w.Count(char.IsLetter), digits = w.Count(char.IsDigit);
            if (NumericDate.IsMatch(w)) return true;
            if (Year.IsMatch(w) && (digits >= letters || Month.IsMatch(w) || w.Contains("-") || w.Contains("–") || w.Contains("—"))) return true;
            if (Month.IsMatch(w) && digits > 0 && letters <= 20) return true;
            return false;
        }

        private static bool SentenceLike(string words)
        {
            var parts = Regex.Split((words ?? "").Trim(), @"\s+").Where(p => p.Length > 0).ToList();
            if (parts.Count >= 4) return true;
            if (words.IndexOfAny(new[] { '"', '“', '”' }) >= 0) return true;
            int small = parts.Count(p => SmallWords.Contains(p.Trim(',', '.', '!', '\'').ToLowerInvariant()));
            return parts.Count >= 2 && small >= 1 && parts.Any(p => p.Any(char.IsLower));
        }

        private static bool OneCapitalWord(string words)
        {
            var w = (words ?? "").Trim();
            return w.Length > 1 && !Regex.IsMatch(w, @"\s") && w.Any(char.IsLetter) && !w.Any(char.IsLower);
        }

        private static readonly Regex DateWords = new Regex(@"\b(born|died|b|d|age|aged|years?|yrs|months?|days?)\b\.?|(?<=\d)(st|nd|rd|th)\b", RegexOptions.IgnoreCase);

        /// <summary>A date line that also carries a name ("JOHN 1940 - 2020"), not only dates and month words.</summary>
        private static bool HasName(string words)
        {
            var w = Month.Replace(words ?? "", " ");
            w = DateWords.Replace(w, " ");
            return w.Count(char.IsLetter) >= 2;
        }

        /// <summary>
        /// The parts of a block of lines that could not be split into paragraphs and mixes dates with other lines (role
        /// Other): dates by their numbers, sentence-like lines as epitaph, a one-word capital first line over more names
        /// as the family name (only when <paramref name="familyAllowed"/>), the rest names.
        /// </summary>
        internal static LetterRole[] BlockRoles(IList<string> parts, bool familyAllowed)
        {
            var roles = new LetterRole[parts.Count];
            int firstName = -1, names = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                var p = (parts[i] ?? "").Trim();
                if (IsDate(p)) roles[i] = LetterRole.Dates;
                else if (SentenceLike(p)) roles[i] = LetterRole.Epitaph;
                else
                {
                    roles[i] = LetterRole.Names;
                    if (p.Any(char.IsLetterOrDigit)) { if (firstName < 0) firstName = i; names++; }
                }
            }
            // SMITH over JOHN (or over JOHN 1940 - 2020): the family name
            bool more = names >= 2 || parts.Where((p, i) => roles[i] == LetterRole.Dates && HasName(p)).Any();
            if (familyAllowed && firstName >= 0 && more && OneCapitalWord(parts[firstName])
                && !parts.Take(firstName).Any(p => (p ?? "").Any(char.IsLetterOrDigit)))
                roles[firstName] = LetterRole.FamilyName;
            return roles;
        }

        /// <summary>Guesses the role of each text: dates by their numbers, the family name by being clearly the
        /// largest (or one word in capitals), the epitaph by sentence-like words or small size, the rest names.</summary>
        internal static List<Line> Guess(IEnumerable<Shape> texts)
        {
            var lines = new List<Line>();
            var tagged = new HashSet<Line>();
            foreach (var t in texts)
            {
                var own = LinesOf(t);
                lines.AddRange(own);
                // the role the lettering tools wrote on the text comes first; the guess is only the fallback
                var role = TaggedRole(t);
                if (role == null) continue;
                foreach (var l in own)
                {
                    l.Role = role.Value;
                    if (role.Value == LetterRole.Names || role.Value == LetterRole.Dates)
                    {
                        if (l.Start < 0 && l.Words.Contains("\n"))
                        {
                            var parts = l.Words.Split('\n').Where(x => x.Any(char.IsLetterOrDigit)).ToList();
                            l.Role = parts.Count > 0 && parts.All(IsDate) ? LetterRole.Dates : parts.Any(IsDate) ? LetterRole.Other : LetterRole.Names;
                        }
                        else l.Role = IsDate(l.Words) ? LetterRole.Dates : LetterRole.Names;
                    }
                    tagged.Add(l);
                }
            }
            foreach (var l in lines)
            {
                if (tagged.Contains(l)) continue;
                if (l.Start < 0 && l.Words.Contains("\n"))
                {
                    // a text that could not be split into lines: dates only when every line is a date, never a whole
                    // block of names and dates
                    var parts = l.Words.Split('\n').Where(x => x.Any(char.IsLetterOrDigit)).ToList();
                    if (parts.Count > 0 && parts.All(IsDate)) l.Role = LetterRole.Dates;
                    else if (parts.Any(IsDate)) l.Role = LetterRole.Other;
                    continue;
                }
                if (IsDate(l.Words)) l.Role = LetterRole.Dates;
            }
            bool familyKnown = tagged.Any(l => l.Role == LetterRole.FamilyName);
            GuessRest(lines.Where(l => !tagged.Contains(l) && l.Role != LetterRole.Other).ToList(), familyKnown);
            return lines;
        }

        private static void GuessRest(List<Line> lines, bool familyKnown)
        {
            var rest = lines.Where(l => l.Role != LetterRole.Dates).OrderByDescending(l => l.Height).ToList();
            if (rest.Count == 0) return;

            var top = rest[0];
            bool clearlyLargest = rest.Count >= 2 && top.Height >= rest[1].Height * 1.25;
            // one word in capitals is the family name only when it stands out: not beside another one-word name of its
            // size (JOHN and MARY), and not when it is the only name and the dates carry no name (JOHN over 1940 - 2020
            // is the person's own name; SMITH over JOHN 1940 - 2020 is the family name)
            bool oneWord = OneCapitalWord(top.Words);
            if (oneWord && rest.Count >= 2 && OneCapitalWord(rest[1].Words) && rest[1].Height >= top.Height * 0.99) oneWord = false;
            if (oneWord && rest.Count == 1)
            {
                var dates = lines.Where(l => l.Role == LetterRole.Dates).ToList();
                if (dates.Count > 0 && !dates.Any(l => HasName(l.Words))) oneWord = false;
            }
            if (!familyKnown && !SentenceLike(top.Words) && (clearlyLargest || (oneWord && (rest.Count == 1 || top.Height >= rest[1].Height * 0.99))))
            {
                top.Role = LetterRole.FamilyName;
                rest.RemoveAt(0);
            }
            if (rest.Count == 0) return;
            double namesHeight = rest.Where(l => !SentenceLike(l.Words)).Select(l => l.Height).DefaultIfEmpty(rest[0].Height).Max();
            foreach (var l in rest)
                l.Role = SentenceLike(l.Words) || l.Height < namesHeight * 0.72 ? LetterRole.Epitaph : LetterRole.Names;
        }

        /// <summary>
        /// Puts the set's fonts on the lines by their role. With <paramref name="keepHeight"/> each line is scaled back
        /// to the letter height it had (fonts differ in how tall their capitals are). Inside <see cref="ToolKit.Run"/>.
        /// Returns how many lines changed; <paramref name="skipped"/> counts locked or linked lines left alone.
        /// </summary>
        /// <remarks>A line of a split text gets its font on its own paragraph; its size is set from the fonts' capital
        /// H heights so the letter height stays. A whole text is measured in the drawing and scaled.</remarks>
        internal static int Apply(List<Line> lines, FontSet set, bool keepHeight, out int skipped)
        {
            skipped = 0;
            int done = 0;
            // a text split into lines: each line gets its own font (and size, to keep its letter height)
            foreach (var text in lines.Where(l => l.Start >= 0).GroupBy(l => l.Shape))
            {
                var todo = text.Where(l => set.FontFor(l.Role) != null).ToList();
                if (todo.Count == 0) continue;
                bool locked = false;
                try { locked = text.Key.Locked; } catch { }
                if (locked || TextGeometry.Linked(text.Key)) { skipped += todo.Count; continue; }
                double cx = 0, cy = 0;
                try { cx = text.Key.CenterX; cy = text.Key.CenterY; } catch { }
                var story = text.Key.Text.Story;
                foreach (var l in todo)
                {
                    try
                    {
                        var font = set.FontFor(l.Role);
                        var r = story.Range(l.Start, l.End);
                        double? before = null;
                        float size = 0;
                        bool bold = false, italic = false;
                        try { bold = r.Bold; italic = r.Italic; } catch { }
                        if (keepHeight)
                        {
                            try { size = r.Size; before = LetteringFonts.CapHeightPerEm(r.Font, bold, italic, "H"); } catch { before = null; }
                        }
                        r.Font = LetteringFonts.CorelName(font);   // review, owner 2026-12-08: CorelDRAW's own spelling of the name
                        if (keepHeight && before != null && size > 0)
                        {
                            var after = LetteringFonts.CapHeightPerEm(font, bold, italic, "H");
                            if (after != null && after.Value > 1e-6 && Math.Abs(after.Value / before.Value - 1) > 1e-4)
                                r.Size = (float)(size * before.Value / after.Value);
                        }
                        done++;
                    }
                    catch (Exception ex) { Log.Write("lettering: font not set on a line: " + ex.Message); skipped++; }
                }
                try { text.Key.CenterX = cx; text.Key.CenterY = cy; } catch { }
            }
            foreach (var l in lines.Where(x => x.Start < 0))
            {
                var font = set.FontFor(l.Role);
                if (font == null) continue;
                bool locked = false;
                try { locked = l.Shape.Locked; } catch { }
                if (locked || TextGeometry.Linked(l.Shape)) { skipped++; continue; }
                try
                {
                    double before = keepHeight ? TextGeometry.MeasureCap(l.Shape, "H") : 0;
                    double cx = l.Shape.CenterX, cy = l.Shape.CenterY;
                    l.Shape.Text.Story.Font = LetteringFonts.CorelName(font);   // review, owner 2026-12-08: CorelDRAW's own spelling
                    if (keepHeight && before > 1e-6)
                    {
                        double after = TextGeometry.MeasureCap(l.Shape, "H");
                        if (after > 1e-6 && Math.Abs(after / before - 1) > 1e-4)
                        {
                            double f = before / after;
                            l.Shape.StretchEx(l.Shape.CenterX, l.Shape.CenterY, f, f, true);
                        }
                    }
                    l.Shape.CenterX = cx;
                    l.Shape.CenterY = cy;
                    done++;
                }
                catch (Exception ex) { Log.Write("lettering: font not set on a line: " + ex.Message); skipped++; }
            }
            Retag(lines);
            return done;
        }

        /// <summary>
        /// After the roles were confirmed in the font set dialog: a text that carries a role tag gets the role its lines
        /// now have, so a corrected role is not undone by an old tag next time (font sets, panel kind, fit margins).
        /// Names and dates lines are one role here ("names" when any line is a name, else "dates"). When the lines of
        /// one text now have different roles (a family name and names), the text's own tag is cleared. Lines left
        /// "as they are" do not count. Texts without a tag are not tagged (a guess stays a guess).
        /// </summary>
        private static void Retag(List<Line> lines)
        {
            foreach (var text in lines.GroupBy(l => l.Shape))
            {
                try
                {
                    var had = TaggedRole(text.Key);
                    if (had == null) continue;
                    var roles = text.Select(l => l.Role).Where(r => r != LetterRole.Other).ToList();
                    if (roles.Count == 0) continue;
                    var kinds = roles.Select(r => r == LetterRole.Dates ? LetterRole.Names : r).Distinct().ToList();
                    string want;
                    if (kinds.Count > 1) want = null;
                    else if (kinds[0] == LetterRole.Names) want = roles.Contains(LetterRole.Names) ? TagValue(LetterRole.Names) : TagValue(LetterRole.Dates);
                    else want = TagValue(kinds[0]);
                    var hadValue = TagValue(had.Value);
                    bool same = want == hadValue || (want != null && hadValue != null && FromTag(want) == FromTag(hadValue))
                                || (had.Value == LetterRole.Names && want == TagValue(LetterRole.Dates));   // a names text with only dates left
                    if (same) continue;
                    bool locked = false;
                    try { locked = text.Key.Locked; } catch { }
                    if (locked) continue;
                    ToolKit.SetTag(text.Key, RoleTag, want);
                    Log.Write("lettering: role tag " + (hadValue ?? "none") + " -> " + (want ?? "cleared") + " (font set)");
                }
                catch (Exception ex) { Log.Write("lettering: role tag not updated: " + ex.Message); }
            }
        }

        // ------------------------------------------------------------ the role tag

        /// <summary>
        /// The shape tag the Family name, Names and dates and Epitaph tools write on the text they make or restyle:
        /// "family", "names", "dates" or "epitaph". It decides a line's role before any guess (and a panel's kind).
        /// </summary>
        internal const string RoleTag = "DeepCarveLetterRole";

        /// <summary>The tag's value for a role ("family", "names", "dates", "epitaph"), or null for Other.</summary>
        internal static string TagValue(LetterRole r)
        {
            switch (r)
            {
                case LetterRole.FamilyName: return "family";
                case LetterRole.Names: return "names";
                case LetterRole.Dates: return "dates";
                case LetterRole.Epitaph: return "epitaph";
                default: return null;
            }
        }

        /// <summary>The role a tag value names, or null.</summary>
        internal static LetterRole? FromTag(string value)
        {
            switch ((value ?? "").Trim().ToLowerInvariant())
            {
                case "family": case "familyname": case "family name": return LetterRole.FamilyName;
                case "names": case "name": return LetterRole.Names;
                case "dates": case "date": return LetterRole.Dates;
                case "epitaph": return LetterRole.Epitaph;
                default: return null;
            }
        }

        /// <summary>Writes the role tag on a shape (inside the caller's undo step).</summary>
        internal static void Tag(Shape s, LetterRole r)
        {
            var v = TagValue(r);
            if (s != null && v != null) ToolKit.SetTag(s, RoleTag, v);
        }

        /// <summary>The role tagged on a text or on the nearest group around it; null when none is.</summary>
        internal static LetterRole? TaggedRole(Shape s)
        {
            var at = s;
            for (int depth = 0; at != null && depth < 20; depth++)
            {
                try
                {
                    var r = FromTag(ToolKit.GetTag(at, RoleTag));
                    if (r != null) return r;
                    at = at.ParentGroup;
                }
                catch { return null; }
            }
            return null;
        }

        internal static int Index(LetterRole r) => (int)r;
        internal static LetterRole FromIndex(int i) => i >= 0 && i <= 3 ? (LetterRole)i : LetterRole.Other;
    }
}
