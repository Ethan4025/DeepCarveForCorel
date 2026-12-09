using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The self-test of round 11, batch btn: date recognition and formats (DateText), the Format dates tool and date
    /// format setting (LetteringRoleTools), and the My buttons list (MyButtons.Clean, ButtonCaption, Defaults). Plain text
    /// only: no CorelDRAW, no file read or written (the real tools.json is never touched), no network. Run by
    /// tools\check-build.ps1.
    /// </summary>
    internal static class DateTextSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            const int Y = 26;   // as in 2026: 26 and below are 20xx, 27 and above 19xx
            var F = DateText.Formats;
            string W(string words, int f = 0, int y = Y) => DateText.Rewrite(words, F[f], y, out _);
            int N(string words, int f = 0, int y = Y) { DateText.Rewrite(words, F[f], y, out var ch); return ch.Count; }

            try
            {
                // the formats: the owner's five first, the default first
                Check(F.Length == 9, "nine date formats");
                Check(F[8].Write(1931, 2, 3) == "Feb. 03, 1931" && F[8].Write(1990, 5, 3) == "May 03, 1990", "the order form's style (owner, 2026-12-08)");
                Check(W("2-3-31", 8) == "Feb. 03, 1931" && W("Feb. 03, 1931", 0) == "FEBRUARY 03, 1931", "to and from the order form's style");
                Check(DateText.Default == F[0] && F[0].Example == "OCTOBER 08, 2026", "default OCTOBER 08, 2026");
                var oct8 = F.Select(f => f.Write(2026, 10, 8)).ToArray();
                for (int i = 0; i < F.Length; i++) Check(oct8[i] == F[i].Example, "format " + i + " writes its own example (" + oct8[i] + ")");
                Check(F.Select(f => f.Example).Distinct().Count() == F.Length, "examples all differ");
                Check(F[1].Write(1990, 5, 3) == "MAY 3, 1990", "May has no period");
                // short September is SEPT. everywhere (owner, 2026-12-09); the other short months stay three letters
                Check(F[1].Write(2000, 9, 1) == "SEPT. 1, 2000", "September short is SEPT.");
                Check(F[6].Write(2000, 9, 1) == "Sept. 1, 2000" && F[8].Write(1931, 9, 3) == "Sept. 03, 1931", "mixed-case short September is Sept.");
                var sept = F.Select(f => f.Write(2024, 9, 30)).ToArray();
                Check(sept.SequenceEqual(new[] { "SEPTEMBER 30, 2024", "SEPT. 30, 2024", "September 30, 2024", "09-30-2024", "2024",
                                                 "SEPTEMBER 30, 2024", "Sept. 30, 2024", "09/30/2024", "Sept. 30, 2024" }),
                      "September 30, 2024 in all nine formats (got " + string.Join(" | ", sept) + ")");
                var shortMonths = Enumerable.Range(1, 12).Select(m => F[1].Write(2026, m, 1).Split(' ')[0]).ToArray();
                Check(shortMonths.SequenceEqual(new[] { "JAN.", "FEB.", "MAR.", "APR.", "MAY", "JUN.", "JUL.", "AUG.", "SEPT.", "OCT.", "NOV.", "DEC." }),
                      "every short month (got " + string.Join(" ", shortMonths) + ")");
                Check(Enumerable.Range(1, 12).All(m => DateText.Short(m) == F[6].Write(2026, m, 1).Split(' ')[0]), "the short month helper is what the formats write");
                // every month, every format: written, then read back, gives the same date (a year-only date keeps only its year)
                for (int m = 1; m <= 12; m++)
                    for (int i = 0; i < F.Length; i++)
                    {
                        if (DateText.YearOnly(F[i])) continue;
                        var written = F[i].Write(1999, m, 28);
                        var back = DateText.FindAll(written, F[0], Y);
                        Check(back.Count == 1 && back[0].Month == m && back[0].Day == 28 && back[0].Year == 1999 && back[0].Length == written.Length,
                              "month " + m + " in format " + i + " (" + written + ") reads back");
                    }
                Check(W("SEPT. 1, 2000", 6) == "Sept. 1, 2000" && W("Sep. 1, 2000", 1) == "SEPT. 1, 2000" && W("Sept 1 2000", 1) == "SEPT. 1, 2000"
                      && W("9-1-00", 1) == "SEPT. 1, 2000", "SEP., SEPT. and numbers all become SEPT.");
                Check(N("SEPT. 1, 2000", 1) == 0 && N("Sept. 03, 1931", 8) == 0, "SEPT. already written: no change listed");
                Check(W("Sep. 1, 2000", 1) != "SEP. 1, 2000", "SEP. is never written");
                // leap years: Feb 29 only in a leap year (2000 yes, 1900 no, 2024 yes, 2023 no)
                Check(W("2-29-2000", 1) == "FEB. 29, 2000" && W("2-29-1900", 1) == "2-29-1900" && W("2-29-2024", 8) == "Feb. 29, 2024"
                      && W("Feb 29 2023", 1) == "Feb 29 2023" && W("2-29-00", 2) == "February 29, 2000", "leap days");
                Check(F[6].Write(2000, 6, 30) == "Jun. 30, 2000", "mixed-case short month");
                Check(F[3].Write(1931, 2, 3) == "02-03-1931" && F[7].Write(1931, 2, 3) == "02/03/1931", "numbers with leading zeros");
                Check(F[4].Write(1931, 2, 3) == "1931", "year only");
                Check(DateText.YearOnly(F[4]) && F.Count(DateText.YearOnly) == 1 && !DateText.YearOnly(null), "the year-only format is known");
                Check(F[0].Write(1931, 2, 3) == "FEBRUARY 03, 1931" && F[5].Write(1931, 2, 3) == "FEBRUARY 3, 1931" && F[2].Write(1931, 2, 3) == "February 3, 1931", "long month forms");

                // every typed form the owner named, to the default
                foreach (var typed in new[] { "10-8-26", "10/8/2026", "10.08.26", "Oct 8 2026", "Oct. 8, 2026", "October 8, 2026", "october 8,2026",
                                              "OCT 8 2026", "Oct 8th, 2026", "8 Oct 2026", "8th of October, 2026", "Oct 8 '26", "2026-10-08", "2026/10/8", "10-08-2026" })
                    Check(W(typed) == "OCTOBER 08, 2026", "typed " + typed + " gives OCTOBER 08, 2026 (got " + W(typed) + ")");
                Check(W("OCTOBER 08, 2026") == "OCTOBER 08, 2026" && N("OCTOBER 08, 2026") == 0, "already in the format: no change listed");
                Check(W("10-8-26", 1) == "OCT. 8, 2026", "10-8-26 as OCT. 8, 2026");
                Check(W("10-8-26", 4) == "2026", "10-8-26 as the year only");
                Check(W("Oct 8 2026", 3) == "10-08-2026" && W("Oct 8 2026", 7) == "10/08/2026", "to numbers");

                // two-digit years: up to this year's two digits are 20xx, above 19xx
                Check(DateText.FullYear(26, Y) == 2026 && DateText.FullYear(27, Y) == 1927 && DateText.FullYear(0, Y) == 2000 && DateText.FullYear(99, Y) == 1999, "two-digit year rule");
                Check(W("1-2-27", 4) == "1927" && W("1-2-26", 4) == "2026" && W("1-2-00", 4) == "2000" && W("1-2-99", 4) == "1999", "two-digit years in dates");
                Check(W("1-2-27", 4, 30) == "2027", "the rule follows the year given");
                DateText.Rewrite("1-2-27", F[0], Y, out var two);
                Check(two.Count == 1 && two[0].Note != null && two[0].Note.Contains("1927"), "a two-digit year is reported");
                Check(DateText.ThisYear2 == DateTime.Today.Year % 100, "this year's two digits");

                // month first (US); day first only when the first number cannot be a month
                Check(W("3-4-2020", 2) == "March 4, 2020", "3-4-2020 is March 4");
                Check(W("12-11-2020", 2) == "December 11, 2020", "both 12 or less: month first");
                DateText.Rewrite("25/12/2026", F[2], Y, out var dayFirst);
                Check(dayFirst.Count == 1 && dayFirst[0].To == "December 25, 2026" && (dayFirst[0].Note ?? "").Contains("day first"), "25/12/2026 read day first and said so");
                Check(W("2-29-2024", 2) == "February 29, 2024", "leap day");

                // never changed: not a date, or not a whole date
                foreach (var keep in new[] { "1940 - 2020", "JOHN SMITH", "October 2026", "October 8", "555-123-4567", "1-2-3", "Mark 8 2026",
                                             "IN GOD'S CARE", "13-14-2026", "2-30-2026", "2-29-2023", "10-8-26-5", "10-8/26", "Oct\r8 2026",
                                             "2026", "Lot 1234", "1/2", "8 Octopus 2026", "Mayor 5 2020", "" })
                    Check(W(keep) == keep && N(keep) == 0, "left alone: \"" + keep.Replace("\r", "\\r") + "\" (got \"" + W(keep).Replace("\r", "\\r") + "\")");
                Check(W(null) == "", "null words");

                // lot, section and plot numbers are not dates (checker, round 11 btn-fix)
                foreach (var keep in new[] { "LOT 12-3-45", "SEC 4.5.21", "Sec. 4-5-21", "SECTION 2-3-26", "ROW: 2-3-26", "SPACE 1-2-90", "GRAVE 3/4/20",
                                             "BLOCK 7-8-99", "#4-5-21", "No. 1-2-03", "PLOT 2026-1-5", "LOT 12-3-45 SEC 4.5.21" })
                    Check(W(keep) == keep && N(keep) == 0, "plot number left alone: \"" + keep + "\" (got \"" + W(keep) + "\")");
                Check(W("JOHN 10-8-26 LOT 12-3-45") == "JOHN OCTOBER 08, 2026 LOT 12-3-45", "a date beside a lot number: only the date changes");
                Check(W("SLOT 10-8-26") == "SLOT OCTOBER 08, 2026" && W("PILOT 10-8-26") == "PILOT OCTOBER 08, 2026", "a word that only ends in LOT is not a label");
                Check(W("LOT 12\r10-8-26") == "LOT 12\rOCTOBER 08, 2026", "a lot number on the line above does not stop the date");

                // in a line with other words, a range, several lines
                Check(W("10-8-26 - 11-9-26") == "OCTOBER 08, 2026 - NOVEMBER 09, 2026" && N("10-8-26 - 11-9-26") == 2, "a range of two dates");
                Check(W("JOHN 1-2-1940 - 3-4-2020") == "JOHN JANUARY 02, 1940 - MARCH 04, 2020", "names kept beside dates");
                Check(W("BORN Oct 8, 1940, DIED 3/4/2020.", 2) == "BORN October 8, 1940, DIED March 4, 2020.", "words and marks around dates kept");
                var lines = DateText.FindAll("JOHN\r10-8-26\rMARY\r5.3.90", F[0], Y);
                Check(lines.Count == 2 && lines[0].Index == 5 && lines[0].Length == 7 && lines[1].From == "5.3.90" && lines[1].To == "MAY 03, 1990", "dates found on several lines, places right");
                Check(W("JOHN\r10-8-26\rMARY\r5.3.90") == "JOHN\rOCTOBER 08, 2026\rMARY\rMAY 03, 1990", "several lines written again, line breaks kept");
                Check(DateText.Describe(dayFirst[0]).StartsWith("25/12/2026 to December 25, 2026 (", StringComparison.Ordinal), "the report line");

                // the setting's words
                Check(DateText.Find("Oct. 8, 2026") == F[6] && DateText.Find("OCT. 8, 2026") == F[1], "exact example first");
                Check(DateText.Find("oct. 8, 2026") == F[1] || DateText.Find("oct. 8, 2026") == F[6], "case not minded when no exact match");
                Check(DateText.Find("something else") == F[0] && DateText.Find(null) == F[0], "unknown words: the default");
                Check(DateText.IndexOf(F[4]) == 4, "index of a format");

                // the tool and the setting (LetteringRoleTools); the date format is this PC's only
                var tools = LetteringRoleTools.Tools().ToList();
                Check(tools.Any(t => t.Id == LetteringRoleTools.FormatDatesId && t.Caption == "Format dates" && t.Run != null && t.Group == "Lettering"), "Format dates tool listed");
                Check(tools.All(t => !t.Caption.Contains("…")), "no ellipsis in captions");
                var setting = LetteringRoleTools.Settings().FirstOrDefault(s => s.Key == LetteringRoleTools.DateFormatKey);
                Check(setting != null && setting.Kind == "choice" && setting.Options != null && setting.Options.SequenceEqual(DateText.Examples)
                      && setting.DefaultText == DateText.Default.Example, "date format setting: a choice of the examples, default first");
                Check(ToolSettings.PerPcKeys.Contains(LetteringRoleTools.DateFormatKey), "date format kept per PC");
                // which texts Format dates changes; Place inscription's lettering is marked names or dates, so it is changed
                // too (owner, 2026-12-09, answer 5 "No")
                Check(LetteringRoleTools.FormatDatesTakes(LetterRole.Names, false) && LetteringRoleTools.FormatDatesTakes(LetterRole.Dates, false)
                      && LetteringRoleTools.FormatDatesTakes(LetterRole.Names, true) && LetteringRoleTools.FormatDatesTakes(null, true), "Format dates takes names and dates lettering, and one unmarked text alone");
                Check(!LetteringRoleTools.FormatDatesTakes(null, false) && !LetteringRoleTools.FormatDatesTakes(LetterRole.Other, true)
                      && !LetteringRoleTools.FormatDatesTakes(LetterRole.FamilyName, true) && !LetteringRoleTools.FormatDatesTakes(LetterRole.Epitaph, false), "Format dates leaves the rest alone");

                // My buttons: the defaults are the three text tools, and they exist
                Check(MyButtons.Defaults.SequenceEqual(new[] { "lettering.role-family", "lettering.role-names", "lettering.role-epitaph" }), "my buttons default: the three text tools");
                Check(MyButtons.Defaults.All(id => tools.Any(t => t.Id == id && t.Run != null)), "default buttons are real tools");
                Check(MyButtons.ButtonCaption("lettering.role-family", "Family name") == "Family name text"
                      && MyButtons.ButtonCaption("lettering.role-names", "Names and dates") == "Names and dates text"
                      && MyButtons.ButtonCaption("lettering.role-epitaph", "Epitaph") == "Epitaph text", "text tool button words");
                Check(MyButtons.ButtonCaption("lines.blastable", "Make blastable") == "Make blastable", "other buttons keep the menu words");
                Check(!ToolSettings.PerPcKeys.Contains(MyButtons.Key) && MyButtons.Key == "toolbar.my-buttons", "my buttons key is not a setting (kept by Put in this PC's tools.json)");

                // My buttons: a saved list made safe
                var known = new HashSet<string>(MyButtons.Defaults.Concat(Enumerable.Range(1, 20).Select(i => "t." + i)).Concat(new[] { "menu.files" }));
                Check(MyButtons.Clean(null, known).SequenceEqual(MyButtons.Defaults), "nothing saved: the defaults");
                Check(MyButtons.Clean(new List<string>(), known).Count == 0, "an empty list stays empty");
                Check(MyButtons.Clean(new[] { "t.3", " t.1 ", "t.3", "gone.tool", "", null, "menu.files" }, known).SequenceEqual(new[] { "t.3", "t.1", "menu.files" }), "known ids, once each, in order, trimmed");
                Check(MyButtons.Clean(Enumerable.Range(1, 20).Select(i => "t." + i), known).Count == 20, "20 buttons kept (no 6 limit)");
                Check(MyButtons.Clean(new[] { "anything" }, null).SequenceEqual(new[] { "anything" }), "no known list: kept as saved");
                Check(MyButtons.Most >= 20, "more than 6 buttons allowed (owner, 2026-12-08)");
            }
            catch (Exception ex) { fails.Add("threw: " + ex); }
            return fails;
        }
    }
}
