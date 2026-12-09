using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Dates typed on names and dates lettering, found and written again in one date format (owner answer 4, 2026-12-08:
    /// "10-8-26" becomes "OCTOBER 08, 2026", "OCT. 8, 2026" or the year only). Plain text in, plain text out: no
    /// CorelDRAW here (the Names and dates tool and Format dates use it; self-test DateTextSelfTest).
    ///
    /// What is read as a date (anything else is never changed):
    ///  - numbers: 10-8-26, 10/8/2026, 10.08.26 (the same mark both times), and 2026-10-08 (year first);
    ///  - a month word with a day and a year: Oct 8 2026, Oct. 8, 2026, October 8, 2026, OCTOBER 08, 2026, Oct 8th, 2026,
    ///    8 Oct 2026, 8th of October, 2026; a two-digit year may have an apostrophe (Oct 8 '26).
    /// Not changed: number groups right after LOT, SEC, SECTION, ROW, SPACE, GRAVE, BLOCK, PLOT, NO. or "#" (LOT 12-3-45),
    /// a year alone (1940 - 2020), a month and year with no day (October 2026), a month and day with no year
    /// (October 8), a day that the month does not have (2-30-2026), two numbers over 12 (13-14-2026).
    /// Month first (US): 10-8-26 is October 8. Only when the first number is over 12 and the second is not is it read
    /// day first (25-12-2026 = December 25), and the change says so.
    /// Two-digit years: up to this year's two digits are 20yy, above are 19yy (in 2026: 26 = 2026, 27 = 1927).
    /// </summary>
    internal static class DateText
    {
        /// <summary>One way to write a date. <see cref="Example"/> is October 8, 2026 written that way, also the words the
        /// Settings page and the dialogs show and what the setting keeps.</summary>
        internal sealed class Format
        {
            public string Example;
            public Func<int, int, int, string> Write;   // (year, month, day)
        }

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly string[] MonthNames = CultureInfo.GetCultureInfo("en-US").DateTimeFormat.MonthNames;

        private static string Long(int m) => MonthNames[m - 1];
        /// <summary>A short month: three letters and a period, except September, which is "Sept." (owner, 2026-12-09:
        /// short September is SEPT. everywhere dates are written), and May, a whole word with no period. Place inscription
        /// (Connection\OrderInscription.cs) writes September the same way.</summary>
        internal static string Short(int m) => m == 5 ? "May" : m == 9 ? "Sept." : Long(m).Substring(0, 3) + ".";
        private static string D2(int v) => v.ToString("00", Inv);
        private static string Y4(int v) => v.ToString("0000", Inv);

        /// <summary>The formats, in the order the lists show them. The owner gave three (answer 4): OCTOBER 08, 2026,
        /// OCT. 8, 2026 and year only (2026); the other five (October 8, 2026, 10-08-2026 and the last three) are other
        /// common monument ways added without the owner; the ninth (Oct. 08, 2026) is the order form's style, added at the
        /// owner's yes on 2026-12-08. The first is the default.</summary>
        internal static readonly Format[] Formats =
        {
            new Format { Example = "OCTOBER 08, 2026", Write = (y, m, d) => Long(m).ToUpperInvariant() + " " + D2(d) + ", " + Y4(y) },
            new Format { Example = "OCT. 8, 2026", Write = (y, m, d) => Short(m).ToUpperInvariant() + " " + d.ToString(Inv) + ", " + Y4(y) },
            new Format { Example = "October 8, 2026", Write = (y, m, d) => Long(m) + " " + d.ToString(Inv) + ", " + Y4(y) },
            new Format { Example = "10-08-2026", Write = (y, m, d) => D2(m) + "-" + D2(d) + "-" + Y4(y) },
            new Format { Example = "2026", Write = (y, m, d) => Y4(y) },
            new Format { Example = "OCTOBER 8, 2026", Write = (y, m, d) => Long(m).ToUpperInvariant() + " " + d.ToString(Inv) + ", " + Y4(y) },
            new Format { Example = "Oct. 8, 2026", Write = (y, m, d) => Short(m) + " " + d.ToString(Inv) + ", " + Y4(y) },
            new Format { Example = "10/08/2026", Write = (y, m, d) => D2(m) + "/" + D2(d) + "/" + Y4(y) },
            // owner, 2026-12-08: the order form's style ("Feb. 03, 1931")
            new Format { Example = "Oct. 08, 2026", Write = (y, m, d) => Short(m) + " " + D2(d) + ", " + Y4(y) },
        };

        internal static string[] Examples => Formats.Select(f => f.Example).ToArray();

        internal static Format Default => Formats[0];

        /// <summary>The format whose example is these words (exact first, then upper/lower case not minding); the default when none is.</summary>
        internal static Format Find(string example)
        {
            var w = (example ?? "").Trim();
            return Formats.FirstOrDefault(f => f.Example == w)
                ?? Formats.FirstOrDefault(f => string.Equals(f.Example, w, StringComparison.OrdinalIgnoreCase))
                ?? Default;
        }

        internal static int IndexOf(Format f) => Math.Max(0, Array.IndexOf(Formats, f));

        /// <summary>The year-only format ("2026"): writing a date this way removes its month and day from the drawing.</summary>
        internal static bool YearOnly(Format f) => f != null && ReferenceEquals(f, Formats[4]);

        /// <summary>One date found in the words.</summary>
        internal sealed class Found
        {
            public int Index, Length;
            public string From, To;
            public int Year, Month, Day;
            /// <summary>Why it was read the way it was, when that may surprise (day first, a two-digit year); null otherwise.</summary>
            public string Note;
            public bool Changes => !string.Equals(From, To, StringComparison.Ordinal);
        }

        // ------------------------------------------------------------ reading

        private const string MonthWord =
            @"(?<mon>january|february|march|april|may|june|july|august|september|october|november|december|sept|jan|feb|mar|apr|jun|jul|aug|sep|oct|nov|dec)(?![a-z])\.?";
        private const string Sp = @"[ \t ]";
        private const string Day = @"(?<day>\d{1,2})(?!\d)(?:st|nd|rd|th)?";
        private const string Year = @"(?:(?<y4>\d{4})|['’]?(?<y2>\d{2}))(?!\d)";

        // Oct 8 2026, Oct. 8, 2026, October 08,2026, Oct 8th, '26
        private static readonly Regex MonthDayYear = new Regex(
            @"(?<![A-Za-z])" + MonthWord + Sp + "*" + Day + "," + "?" + Sp + "*" + Year + @"(?![A-Za-z])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // 8 Oct 2026, 8th of October, 2026
        private static readonly Regex DayMonthYear = new Regex(
            @"(?<![\w./-])" + Day + Sp + "+(?:of" + Sp + "+)?" + MonthWord + "," + "?" + Sp + "+" + Year + @"(?![A-Za-z])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // 2026-10-08 (also / or .)
        private static readonly Regex YearFirst = new Regex(
            @"(?<![\w./-])(?<y4>\d{4})(?<s>[-/.])(?<a>\d{1,2})\k<s>(?<b>\d{1,2})(?![\w]|[-/.]\d)",
            RegexOptions.CultureInvariant);

        // 10-8-26, 10/8/2026, 10.08.26
        private static readonly Regex Numbers = new Regex(
            @"(?<![\w./-])(?<a>\d{1,2})(?<s>[-/.])(?<b>\d{1,2})\k<s>(?:(?<y4>\d{4})|(?<y2>\d{2}))(?![\w]|[-/.]\d)",
            RegexOptions.CultureInvariant);

        // a number group right after one of these words (or a "#") is a lot, section or plot number, never a date:
        // "LOT 12-3-45", "SEC. 4.5.21", "ROW: 2-3-26", "#4-5-21"
        private static readonly Regex PlotLabel = new Regex(
            @"(?:(?<![A-Za-z])(?:lot|lots|sec|sect|section|row|space|spaces|grave|block|blk|plot|tier|site|no|nos|number|crypt|niche)\.?" + "[ \\t\u00a0]*:?|#)[ \\t\u00a0]*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>True when the words just before <paramref name="index"/> name a lot, section, row, space, grave,
        /// block or number ("LOT 12-3-45"): the number group after them is left alone.</summary>
        internal static bool AfterPlotLabel(string text, int index)
        {
            if (string.IsNullOrEmpty(text) || index <= 0) return false;
            int from = Math.Max(0, index - 16);
            return PlotLabel.IsMatch(text.Substring(from, index - from));
        }

        /// <summary>This year's last two digits (the two-digit year rule). The self-test gives its own.</summary>
        internal static int ThisYear2 => DateTime.Today.Year % 100;

        /// <summary>A two-digit year as a full year: up to <paramref name="thisYear2"/> is 20yy, above is 19yy.</summary>
        internal static int FullYear(int yy, int thisYear2) => yy <= thisYear2 ? 2000 + yy : 1900 + yy;

        private static int MonthOf(string word)
        {
            var w = (word ?? "").Trim().TrimEnd('.').ToLowerInvariant();
            if (w == "sept") return 9;
            for (int i = 0; i < 12; i++)
                if (MonthNames[i].ToLowerInvariant().StartsWith(w, StringComparison.Ordinal) && w.Length >= 3) return i + 1;
            return 0;
        }

        private static bool Real(int y, int m, int d) => y >= 1 && y <= 9999 && m >= 1 && m <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, m);

        private static int Year4(Match m, int thisYear2, out bool twoDigits)
        {
            twoDigits = false;
            if (m.Groups["y4"].Success) return int.Parse(m.Groups["y4"].Value, Inv);
            twoDigits = true;
            return FullYear(int.Parse(m.Groups["y2"].Value, Inv), thisYear2);
        }

        /// <summary>
        /// Every date in <paramref name="words"/>, in order, written in <paramref name="format"/> (<see cref="Found.To"/>).
        /// A date already written that way is found too (From equals To). Never overlapping.
        /// </summary>
        internal static List<Found> FindAll(string words, Format format, int thisYear2)
        {
            var text = words ?? "";
            format = format ?? Default;
            var found = new List<Found>();
            bool Free(int start, int len) => !found.Any(f => start < f.Index + f.Length && f.Index < start + len);

            void Add(Match m, int y, int mo, int d, string note)
            {
                if (!Real(y, mo, d) || !Free(m.Index, m.Length)) return;
                found.Add(new Found { Index = m.Index, Length = m.Length, From = m.Value, Year = y, Month = mo, Day = d, Note = note, To = format.Write(y, mo, d) });
            }

            foreach (Match m in MonthDayYear.Matches(text))
            {
                int y = Year4(m, thisYear2, out var two);
                Add(m, y, MonthOf(m.Groups["mon"].Value), int.Parse(m.Groups["day"].Value, Inv), two ? TwoDigitNote(m.Groups["y2"].Value, y) : null);
            }
            foreach (Match m in DayMonthYear.Matches(text))
            {
                int y = Year4(m, thisYear2, out var two);
                Add(m, y, MonthOf(m.Groups["mon"].Value), int.Parse(m.Groups["day"].Value, Inv), two ? TwoDigitNote(m.Groups["y2"].Value, y) : null);
            }
            foreach (Match m in YearFirst.Matches(text))
                if (!AfterPlotLabel(text, m.Index)) Add(m,int.Parse(m.Groups["y4"].Value, Inv), int.Parse(m.Groups["a"].Value, Inv), int.Parse(m.Groups["b"].Value, Inv), null);
            foreach (Match m in Numbers.Matches(text))
            {
                if (AfterPlotLabel(text, m.Index)) continue;   // LOT 12-3-45: a plot number, not a date
                int a = int.Parse(m.Groups["a"].Value, Inv), b = int.Parse(m.Groups["b"].Value, Inv);
                int y = Year4(m, thisYear2, out var two);
                string note = two ? TwoDigitNote(m.Groups["y2"].Value, y) : null;
                if (a >= 1 && a <= 12) Add(m, y, a, b, note);                       // month first (US), also when both are 12 or less
                else if (b >= 1 && b <= 12)                                           // 25-12-2026: only day first fits
                    Add(m, y, b, a, "read day first (" + a.ToString(Inv) + " is not a month)" + (note == null ? "" : "; " + note));
            }
            found.Sort((x, y) => x.Index.CompareTo(y.Index));
            return found;
        }

        private static string TwoDigitNote(string yy, int year) => "'" + yy + "' read as " + year.ToString(Inv);

        /// <summary>The words with every date written in <paramref name="format"/>; <paramref name="changes"/> lists the
        /// dates that read differently now (a date already in the format is not listed).</summary>
        internal static string Rewrite(string words, Format format, int thisYear2, out List<Found> changes)
        {
            var text = words ?? "";
            var all = FindAll(text, format, thisYear2);
            changes = all.Where(f => f.Changes).ToList();
            if (changes.Count == 0) return text;
            var sb = new System.Text.StringBuilder(text);
            foreach (var f in changes.OrderByDescending(f => f.Index))
                sb.Remove(f.Index, f.Length).Insert(f.Index, f.To);
            return sb.ToString();
        }

        /// <summary>One line of the report: "10-8-26 to OCTOBER 08, 2026 ('26' read as 2026)".</summary>
        internal static string Describe(Found f) => f.From + " to " + f.To + (f.Note == null ? "" : " (" + f.Note + ")");
    }
}
