using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Family name, Names and dates and Epitaph tools (owner's decision P2, 2026-12-04). With text selected they put
    /// the shop's font for that role on it (and the role's letter height when Settings say so); with nothing (or a
    /// panel) selected they ask for the words and place them centered on the panel or the page. Either way the text is
    /// tagged "DeepCarveLetterRole" (family, names, dates, epitaph), which the font sets and the Panels tools read before
    /// any guess. Each run is one undo step.
    /// </summary>
    internal static class LetteringRoleTools
    {
        private const string G = "Lettering";

        internal const string FamilyFontKey = "lettering.role-font-family";
        internal const string NamesFontKey = "lettering.role-font-names";
        internal const string DatesFontKey = "lettering.role-font-dates";
        internal const string EpitaphFontKey = "lettering.role-font-epitaph";
        internal const string FamilyHeightKey = "lettering.role-height-family";
        internal const string NamesHeightKey = "lettering.role-height-names";
        internal const string DatesHeightKey = "lettering.role-height-dates";
        internal const string EpitaphHeightKey = "lettering.role-height-epitaph";
        internal const string UseHeightKey = "lettering.role-use-height";
        /// <summary>The date format names and dates are written in (DateText.Formats, kept as its example words). This PC
        /// only (ToolSettings.PerPcKeys), round 11.</summary>
        internal const string DateFormatKey = "lettering.role-date-format";

        /// <summary>This PC's date format (Settings > Lettering; the Names and dates dialog keeps the last one picked).</summary>
        internal static DateText.Format DateFormat() => DateText.Find(ToolSettings.Text(DateFormatKey, DateText.Default.Example));

        private const int NameLines = 6, EpitaphLines = 4;

        /// <summary>One role's Settings: font key and default, height key and default, words for the person.</summary>
        private sealed class RoleDef
        {
            public LetterRole Role;
            public string FontKey, DefaultFont, HeightKey, Words;
            public double DefaultHeight;
        }

        private static readonly RoleDef[] Roles =
        {
            new RoleDef { Role = LetterRole.FamilyName, FontKey = FamilyFontKey, DefaultFont = "MLC Roman Bold SS", HeightKey = FamilyHeightKey, DefaultHeight = 3, Words = "family name" },
            new RoleDef { Role = LetterRole.Names, FontKey = NamesFontKey, DefaultFont = "MLC Classic Roman SR", HeightKey = NamesHeightKey, DefaultHeight = 1.5, Words = "names" },
            new RoleDef { Role = LetterRole.Dates, FontKey = DatesFontKey, DefaultFont = "MLC Classic Roman SR", HeightKey = DatesHeightKey, DefaultHeight = 1.25, Words = "dates" },
            new RoleDef { Role = LetterRole.Epitaph, FontKey = EpitaphFontKey, DefaultFont = "MLC Vermarco SR", HeightKey = EpitaphHeightKey, DefaultHeight = 0.875, Words = "epitaph" },
        };

        private static RoleDef Def(LetterRole r) => Roles.First(x => x.Role == r);

        /// <summary>The shop's preferred font for a role (Settings > Lettering).</summary>
        internal static string FontFor(LetterRole r)
        {
            var d = Def(r);
            var f = (ToolSettings.Text(d.FontKey, d.DefaultFont) ?? "").Trim();
            return f.Length == 0 ? d.DefaultFont : f;
        }

        /// <summary>The shop's preferred letter height for a role (inches).</summary>
        internal static double HeightFor(LetterRole r)
        {
            var d = Def(r);
            var h = ToolSettings.Number(d.HeightKey, d.DefaultHeight);
            return h > 0 ? h : d.DefaultHeight;
        }

        // ------------------------------------------------------------ catalog

        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = "lettering.role-family", Group = G, Section = "Add lettering", Caption = "Family name", Run = a => RunRole(LetterRole.FamilyName),
                Tip = "With text selected: puts it in the shop's family name font and marks it the family name. " +
                      "With nothing selected (or a panel): asks for the name and centers it on the panel or the page. Fonts and heights are in Settings > Lettering."
            };
            yield return new ToolDef
            {
                Id = "lettering.role-names", Group = G, Section = "Add lettering", Caption = "Names and dates", Run = a => RunRole(LetterRole.Names),
                Tip = "With text selected: puts the names in the shop's names font and the dates in the dates font, and marks them. " +
                      "With nothing selected (or a panel): asks for the lines and centers them on the panel or the page; dates typed in any usual way " +
                      "(10-8-26, 10/8/2026, Oct 8 2026) are written in the date format picked there."
            };
            yield return new ToolDef
            {
                Id = "lettering.role-epitaph", Group = G, Section = "Add lettering", Caption = "Epitaph", Run = a => RunRole(LetterRole.Epitaph),
                Tip = "With text selected: puts it in the shop's epitaph font and marks it the epitaph. " +
                      "With nothing selected (or a panel): asks for the words and centers them on the panel or the page."
            };
            yield return new ToolDef
            {
                Id = FormatDatesId, Group = G, Section = "Add lettering", Caption = "Format dates", Run = a => FormatDates(a.Ctrl),
                Tip = "Writes every date in the selected names and dates lettering in this PC's date format (Settings > Lettering), e.g. 10-8-26 as OCTOBER 08, 2026. " +
                      "Only dates change; font, size and place stay. Only lettering marked names and dates is changed (text with no mark only when it is " +
                      "the one text selected); family name, epitaph and other text is left alone, and lot or section numbers are never read as dates. Dates placed by Place inscription are changed too. Says what changed.",
                Keys = "Hold Ctrl to pick another date format first."
            };
        }

        internal const string FormatDatesId = "lettering.format-dates";

        internal static IEnumerable<SettingDef> Settings()
        {
            foreach (var d in Roles)
            {
                var label = char.ToUpperInvariant(d.Words[0]) + d.Words.Substring(1);
                yield return new SettingDef
                {
                    // owner, 2026-12-08: picked from a drop-down of the installed fonts (Kind "font"), not typed
                    Key = d.FontKey, Group = G, Label = label + " font", Unit = "", Kind = "font", DefaultText = d.DefaultFont,
                    Help = "The font the " + Caption(d.Role) + " tool uses for the " + d.Words + ". Pick a font from the list of fonts installed on this computer (type to search)."
                };
            }
            foreach (var d in Roles)
            {
                var label = char.ToUpperInvariant(d.Words[0]) + d.Words.Substring(1);
                yield return new SettingDef
                {
                    Key = d.HeightKey, Group = G, Label = label + " letter height",
                    Help = "How tall the " + d.Words + " are when the " + Caption(d.Role) + " tool places them (capital letter height).",
                    Default = d.DefaultHeight, Min = 0.1, Max = 24
                };
            }
            yield return new SettingDef
            {
                Key = UseHeightKey, Group = G, Label = "Use the preferred height on selected text", Unit = "on/off",
                Help = "Family name, Names and dates and Epitaph also set selected text to the preferred letter height. Off: the text keeps its height.",
                Default = 0, Min = 0, Max = 1
            };
            yield return new SettingDef
            {
                Key = DateFormatKey, Group = G, Label = "Date format", Unit = "", Kind = "choice",
                Options = DateText.Examples, DefaultText = DateText.Default.Example,
                Help = "How Names and dates and Format dates write a date (October 8, 2026 shown). Two-digit years up to this year are 20xx, above are 19xx. This PC only."
            };
        }

        private static string Caption(LetterRole r) =>
            r == LetterRole.FamilyName ? "Family name" : r == LetterRole.Epitaph ? "Epitaph" : "Names and dates";

        // ------------------------------------------------------------ the tools

        private static void RunRole(LetterRole role)
        {
            var title = Caption(role);
            var sel = ToolKit.Selection(0);
            var texts = sel != null && sel.Count > 0 ? LetteringTools.TextsIn(sel) : new List<Shape>();
            if (texts.Count > 0) { Restyle(title, role, texts); return; }
            // new lettering only when the selection holds no lettering at all (e.g. just the piece or a panel):
            // lettering that can't be restyled here is never covered by a second, new text
            if (sel != null && sel.Count > 0 && ToolKit.Look(d => HoldsLettering(sel)))
                throw new ToolStop("The selection holds lettering that " + title + " can't change: outline letters, lettering already in curves, a lot number or the proof's info bar. Select plain text to restyle it, or select only the piece or panel to add new lettering.");
            Place(title, role, sel != null && sel.Count > 0 ? sel : null);
        }

        // any lettering in the selection: text of any kind (also an outline letter's hidden words, a lot number, the
        // info bar) or a shape or group tagged as lettering (outline letters, lettering in curves)
        internal static bool HoldsLettering(ShapeRange sel)
        {
            foreach (Shape top in sel)
            {
                try
                {
                    if (ToolKit.IsText(top) || PanelsModel.IsLettering(top)) return true;
                    if (ToolKit.GetTag(top, StonePage.LotTag) != null || Proofs.ProofInfoBar.IsInfoBar(top)) return true;
                    foreach (var s in ToolKit.Leaves(top))
                        if (ToolKit.IsText(s) || PanelsModel.IsLettering(s)) return true;
                }
                catch { }
            }
            return false;
        }

        /// <summary>Stops the tool when a font is not installed, naming it.</summary>
        internal static void NeedFonts(IEnumerable<string> fonts)
        {
            var missing = fonts.Where(f => !LetteringFonts.Installed(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (missing.Count == 0) return;
            throw new ToolStop((missing.Count == 1 ? "The font \"" + missing[0] + "\" is" : "The fonts \"" + string.Join("\", \"", missing) + "\" are") +
                               " not installed on this computer. Install " + (missing.Count == 1 ? "it" : "them") + ", or choose another font in Settings > Lettering.");
        }

        private static List<string> SplitLines(string words) =>
            (words ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(x => x.Trim()).Where(x => x.Any(char.IsLetterOrDigit)).ToList();

        // ------------------------------------------------------------ selected text

        private static void Restyle(string title, LetterRole role, List<Shape> texts)
        {
            bool useHeight = ToolSettings.Switch(UseHeightKey, false);
            // which fonts this needs: for names and dates, the dates font only when a line looks like a date
            var fonts = new List<string>();
            if (role == LetterRole.Names)
            {
                var lines = ToolKit.Look(d => texts.SelectMany(t => SplitLines(TextGeometry.Words(t))).ToList());
                if (lines.Any(l => !LetteringRoles.IsDate(l))) fonts.Add(FontFor(LetterRole.Names));
                if (lines.Any(LetteringRoles.IsDate)) fonts.Add(FontFor(LetterRole.Dates));
                if (fonts.Count == 0) fonts.Add(FontFor(LetterRole.Names));
            }
            else fonts.Add(FontFor(role));
            NeedFonts(fonts);

            // round 11 review (owner answer 4: Names and dates text "recognizes typed dates and changes the format"): the
            // dates of selected text are written in this PC's date format too, in the same undo step as the fonts
            var dateFormat = role == LetterRole.Names ? DateFormat() : null;
            int thisYear2 = DateText.ThisYear2;
            var datesDone = new List<DateText.Found>();
            var datesMissed = new List<string>();
            int skipped = 0, fromOrder = 0;
            int done = ToolKit.Run(title, d =>
            {
                int n = 0;
                foreach (var t in texts)
                {
                    bool locked = false;
                    try { locked = t.Locked; } catch { }
                    if (locked || TextGeometry.Linked(t)) { skipped++; continue; }
                    try
                    {
                        if (role == LetterRole.Names) RestyleNames(t, useHeight);
                        else
                        {
                            SetWholeText(t, FontFor(role), useHeight ? HeightFor(role) : (double?)null);
                            LetteringRoles.Tag(t, role);
                        }
                        n++;
                    }
                    catch (Exception ex) { Log.Write("lettering: " + title + " not applied to a text: " + ex.Message); skipped++; continue; }
                    if (dateFormat == null) continue;
                    // lettering Place inscription made keeps the order's date format (the customer's choice; Format dates
                    // still changes it when asked)
                    if (ToolKit.GetTag(t, InscriptionPlace.OrderTag) != null)
                    {
                        string w0 = null;
                        try { w0 = t.Text.Story.Text; } catch { }
                        DateText.Rewrite(w0, dateFormat, thisYear2, out var ch0);
                        if (ch0.Count > 0) fromOrder++;   // counted only when it held a date this PC's format would change
                        continue;
                    }
                    try { FormatDatesIn(t, dateFormat, thisYear2, datesDone, datesMissed); }
                    catch (Exception ex) { Log.Write("lettering: " + title + ": dates of a text not changed: " + ex.Message); datesMissed.Add("a text (" + ex.Message + ")"); }
                }
                EngravingByColor.Apply(texts);                // the shop's color table: the cut type of the text's fill color
                return n;
            });
            Log.Write("lettering: " + title + " on " + done + " texts, skipped " + skipped + (dateFormat == null ? "" : ", dates " + datesDone.Count + " changed, " + datesMissed.Count + " not"));
            if (done == 0) throw new ToolStop("No text was changed. Locked text, and text flowing through linked frames, is left alone.");
            var said = new List<string>();
            if (skipped > 0)
                said.Add(done + (done == 1 ? " text" : " texts") + " changed; " + skipped + (skipped == 1 ? " text was" : " texts were") +
                          " left alone (locked, or flowing through linked frames).");
            if (datesDone.Count > 0)
            {
                const int show = 12;
                said.Add(ToolKit.Count(datesDone.Count, "date") + " written as " + dateFormat.Example + " (this PC's date format):\n" +
                          string.Join("\n", datesDone.Take(show).Select(f => "• " + DateText.Describe(f))) +
                          (datesDone.Count > show ? "\n• and " + (datesDone.Count - show) + " more" : ""));
                if (DateText.YearOnly(dateFormat)) said.Add("The month and day were taken out of these dates (year only).");
            }
            if (fromOrder > 0) said.Add(ToolKit.Count(fromOrder, "text") + " placed by Place inscription kept the order's date format (Format dates changes it if wanted).");
            if (datesMissed.Count > 0) said.Add("Dates not changed (the text could not be matched; change them by hand): " + string.Join("; ", datesMissed) + ".");
            if (datesDone.Count > 0) said.Add("Edit > Undo (Ctrl+Z) puts the fonts and the dates back. Format dates writes them in another format.");
            if (said.Count > 0) ToolDialogs.Info(title, string.Join("\n\n", said));
        }

        /// <summary>Puts one font on a whole text, then sizes it: to <paramref name="height"/> when given, else back to the letter height it had.</summary>
        private static void SetWholeText(Shape t, string font, double? height)
        {
            double cx = t.CenterX, cy = t.CenterY;
            double before = height == null ? TextGeometry.MeasureCap(t, "H") : 0;
            t.Text.Story.Font = LetteringFonts.CorelName(font);   // review, owner 2026-12-08: CorelDRAW's own spelling of the name
            double want = height ?? before;
            double after = TextGeometry.MeasureCap(t, "H");
            if (want > 1e-6 && after > 1e-6 && Math.Abs(want / after - 1) > 1e-4)
                t.StretchEx(t.CenterX, t.CenterY, want / after, want / after, true);
            t.CenterX = cx;
            t.CenterY = cy;
        }

        /// <summary>
        /// Names and dates on one text: each line (paragraph) that looks like a date gets the dates font, the others the
        /// names font. The text is tagged "dates" when every line is a date, else "names".
        /// </summary>
        private static void RestyleNames(Shape t, bool useHeight)
        {
            var paragraphs = new List<TextRange>();
            try { foreach (TextRange p in t.Text.Story.Paragraphs) paragraphs.Add(p); } catch { paragraphs.Clear(); }
            var withWords = paragraphs.Where(p => { try { return (p.Text ?? "").Any(char.IsLetterOrDigit); } catch { return false; } }).ToList();
            if (withWords.Count <= 1)
            {
                var words = TextGeometry.Words(t);
                var role = SplitLines(words).Count > 0 && SplitLines(words).All(LetteringRoles.IsDate) ? LetterRole.Dates : LetterRole.Names;
                SetWholeText(t, FontFor(role), useHeight ? HeightFor(role) : (double?)null);
                LetteringRoles.Tag(t, role);
                return;
            }
            double cx = t.CenterX, cy = t.CenterY;
            double scaleY = LetteringCheck.ScaleY(t);
            bool allDates = true;
            foreach (var p in withWords)
            {
                var words = (p.Text ?? "").Replace("\r", "").Replace("\n", "").Trim();
                var role = LetteringRoles.IsDate(words) ? LetterRole.Dates : LetterRole.Names;
                if (role != LetterRole.Dates) allDates = false;
                SetRange(p, FontFor(role), useHeight ? HeightFor(role) : (double?)null, scaleY);
            }
            t.CenterX = cx;
            t.CenterY = cy;
            LetteringRoles.Tag(t, allDates ? LetterRole.Dates : LetterRole.Names);
        }

        /// <summary>
        /// Puts a font on part of a text and sizes it from the fonts' capital H heights: to <paramref name="height"/>
        /// (inches, at the text's scaling) when given, else so its letter height stays.
        /// </summary>
        private static void SetRange(TextRange r, string font, double? height, double scaleY)
        {
            bool bold = false, italic = false;
            try { bold = r.Bold; italic = r.Italic; } catch { }
            float size = 0;
            double? before = null;
            if (height == null)
            {
                try { size = r.Size; before = LetteringFonts.CapHeightPerEm(r.Font, bold, italic, "H"); } catch { before = null; }
            }
            r.Font = LetteringFonts.CorelName(font);   // review, owner 2026-12-08: CorelDRAW's own spelling of the name
            var after = LetteringFonts.CapHeightPerEm(font, bold, italic, "H");
            if (height != null)
            {
                double per = after ?? 0.7;
                double pt = height.Value / per / Math.Max(1e-6, scaleY) * 72.0;
                if (pt > 0 && pt < 3000) r.Size = (float)pt;
            }
            else if (before != null && after != null && after.Value > 1e-6 && size > 0 && Math.Abs(after.Value / before.Value - 1) > 1e-4)
                r.Size = (float)(size * before.Value / after.Value);
        }

        // ------------------------------------------------------------ Format dates (round 11)

        /// <summary>Whether Format dates changes the dates of a text with this lettering mark: names and dates lettering
        /// always; a text with no mark only when it is the one text selected; family name, epitaph and Other lettering never.
        /// Lettering placed by Place inscription is marked names or dates, so it is formatted like any other: it is NOT
        /// left in the order's date format (owner, 2026-12-09, answer 5 "No"). Self-test: DateTextSelfTest.</summary>
        internal static bool FormatDatesTakes(LetterRole? role, bool oneText)
            => role == LetterRole.Names || role == LetterRole.Dates || (role == null && oneText);

        /// <summary>
        /// Format dates: every date in the selected lettering written in one format (DateText). Only texts tagged Names or
        /// Dates are changed; a text with no tag only when it is the one text selected (btn-fix: Select All must not rewrite
        /// proof notes or order stamps). Family name, epitaph and Other texts are left alone; locked text and text flowing
        /// through linked frames too. Only the date's characters are
        /// replaced (the range keeps its font and size); the text keeps its place on the side it is aligned to. One undo
        /// step. Says what changed, what was read day first, and what could not be changed. Lettering placed by Place
        /// inscription is changed too (owner, 2026-12-09).
        /// </summary>
        private static void FormatDates(bool pick)
        {
            const string title = "Format dates";
            var sel = ToolKit.Selection(1, "Select the names and dates lettering first.");
            var all = LetteringTools.TextsIn(sel);
            if (all.Count == 0) throw new ToolStop("The selection holds no text. Select names and dates lettering that is still text (not curves).");
            var format = DateFormat();
            if (pick)
            {
                var r = ToolDialogs.Form(title, "Write the dates of the selected lettering as:",
                    new FormField { Key = "f", Label = "Date format", Kind = "choice", Options = DateText.Examples, Value = DateText.IndexOf(format) });
                if (r == null) return;
                if (r.TryGetValue("f", out var fi) && fi is int idx && idx >= 0 && idx < DateText.Formats.Length) format = DateText.Formats[idx];
            }
            int thisYear2 = DateText.ThisYear2;

            // what is there now (read before the undo step): texts with a date to change
            // only names and dates lettering (marked Names or Dates by the lettering tools); text with no mark (proof
            // notes, lot numbers, order stamps) only when it is the one text selected, so Select All never rewrites it
            int otherRole = 0, alone = 0, notMarked = 0;
            bool oneText = all.Count == 1;
            var plan = ToolKit.Look(d =>
            {
                var list = new List<Shape>();
                foreach (var t in all)
                {
                    var role = LetteringRoles.TaggedRole(t);
                    if (role == LetterRole.FamilyName || role == LetterRole.Epitaph) { otherRole++; continue; }
                    if (!FormatDatesTakes(role, oneText))
                    {
                        string w0 = null;
                        try { w0 = t.Text.Story.Text; } catch { }
                        DateText.Rewrite(w0, format, thisYear2, out var ch0);
                        if (ch0.Count > 0) notMarked++;   // counted only when it held a date to change
                        continue;
                    }
                    bool locked = false;
                    try { locked = t.Locked; } catch { }
                    string words = null;
                    try { words = t.Text.Story.Text; } catch { }
                    DateText.Rewrite(words, format, thisYear2, out var ch);
                    if (ch.Count == 0) continue;
                    if (locked || TextGeometry.Linked(t)) { alone++; continue; }
                    list.Add(t);
                }
                return list;
            });
            if (plan.Count == 0)
                throw new ToolStop(alone > 0 ? "The dates found are in locked text or text flowing through linked frames, which is left alone."
                                 : notMarked > 0 ? ToolKit.Count(notMarked, "text") + " with dates " + (notMarked == 1 ? "is" : "are") + " not marked as names and dates lettering, so " + (notMarked == 1 ? "it was" : "they were") + " left alone. To change one, select that text by itself and run Format dates again."
                                 : "No date to change was found in the selected " + (otherRole > 0 && otherRole == all.Count ? "lettering: family name and epitaph lettering is left alone." : "lettering (dates already written as " + format.Example + " stay as they are)."));

            var done = new List<DateText.Found>();
            var missed = new List<string>();
            ToolKit.Run(title, d =>
            {
                foreach (var t in plan)
                {
                    try { FormatDatesIn(t, format, thisYear2, done, missed); }
                    catch (Exception ex) { Log.Write("lettering: " + title + ": a text was not changed: " + ex.Message); missed.Add("a text (" + ex.Message + ")"); }
                }
            });
            Log.Write("lettering: " + title + ": " + done.Count + " changed, " + missed.Count + " not, as " + format.Example);
            if (done.Count == 0) throw new ToolStop("No date was changed. " + (missed.Count > 0 ? "Not changed: " + string.Join("; ", missed) + "." : ""));

            var lines = new List<string> { ToolKit.Count(done.Count, "date") + " written as " + format.Example + ":" };
            const int show = 12;
            lines.AddRange(done.Take(show).Select(f => "• " + DateText.Describe(f)));
            if (done.Count > show) lines.Add("• and " + (done.Count - show) + " more");
            if (missed.Count > 0) lines.Add("\nNot changed (the text could not be matched; change it by hand): " + string.Join("; ", missed) + ".");
            if (alone > 0) lines.Add("\n" + ToolKit.Count(alone, "text") + " left alone (locked, or flowing through linked frames).");
            if (otherRole > 0) lines.Add("\n" + ToolKit.Count(otherRole, "family name or epitaph text", "family name or epitaph texts") + " left alone.");
            if (notMarked > 0) lines.Add("\n" + ToolKit.Count(notMarked, "text") + " with dates not marked as names and dates lettering left alone.");
            if (DateText.YearOnly(format)) lines.Add("\nThe month and day were taken out of these dates (year only).");
            lines.Add("\nEdit > Undo (Ctrl+Z) puts every date back.");
            ToolDialogs.Info(title, string.Join("\n", lines));
        }

        /// <summary>Replaces each date of one text in place (inside the undo step), last first so the earlier places stay
        /// right. A date's characters are found in the story and checked before they are replaced.</summary>
        private static void FormatDatesIn(Shape t, DateText.Format format, int thisYear2, List<DateText.Found> done, List<string> missed)
        {
            var story = t.Text.Story;
            var full = story.Text ?? "";
            DateText.Rewrite(full, format, thisYear2, out var changes);
            if (changes.Count == 0) return;
            // the side the text is aligned to stays where it is (left, center or right)
            double left = t.LeftX, cx = t.CenterX, right = t.RightX;
            cdrAlignment align = cdrAlignment.cdrLeftAlignment;
            try { align = story.Alignment; } catch { }
            var here = new List<DateText.Found>();
            foreach (var f in changes.OrderByDescending(x => x.Index))
            {
                TextRange at = null;
                // CorelDRAW counts the story's characters from 0; one further is tried too, and the place counting a "\r\n"
                // line break as one character; the words must match before anything is replaced
                int pairs = 0;
                for (int i = 0; i + 1 < f.Index && i + 1 < full.Length; i++) if (full[i] == '\r' && full[i + 1] == '\n') pairs++;
                foreach (var start in new[] { f.Index, f.Index + 1, f.Index - pairs, f.Index - pairs + 1 }.Distinct())
                {
                    try
                    {
                        var r = story.Range(start, start + f.Length);
                        if (r != null && string.Equals(r.Text, f.From, StringComparison.Ordinal)) { at = r; break; }
                    }
                    catch { }
                }
                if (at == null) { missed.Add(f.From); continue; }
                at.Text = f.To;
                here.Insert(0, f);
            }
            done.AddRange(here);
            try
            {
                if (align == cdrAlignment.cdrCenterAlignment) t.CenterX = cx;
                else if (align == cdrAlignment.cdrRightAlignment) t.RightX = right;
                else t.LeftX = left;
            }
            catch { }
        }

        // ------------------------------------------------------------ new lettering

        private static void Place(string title, LetterRole role, ShapeRange spot)
        {
            // the words
            List<string> lines;
            var dateChanges = new List<DateText.Found>();   // names and dates: the dates written again, told after placing
            DateText.Format dateFormatUsed = null;
            if (role == LetterRole.FamilyName)
            {
                var r = ToolDialogs.Form(title, "Type the family name. It goes in " + FontFor(role) + ", " + ToolDialogs.Num(HeightFor(role)) + " in tall.",
                    new FormField { Key = "words", Label = "Family name", Kind = "text", Value = "" });
                if (r == null) return;
                lines = SplitLines((string)r["words"]);
            }
            else
            {
                int count = role == LetterRole.Names ? NameLines : EpitaphLines;
                var prompt = role == LetterRole.Names
                    ? "Type the names and dates, one line each. Names go in " + FontFor(LetterRole.Names) + " (" + ToolDialogs.Num(HeightFor(LetterRole.Names)) +
                      " in), lines that look like dates in " + FontFor(LetterRole.Dates) + " (" + ToolDialogs.Num(HeightFor(LetterRole.Dates)) + " in). Leave a line empty to skip it."
                    : "Type the epitaph, one line each. It goes in " + FontFor(role) + ", " + ToolDialogs.Num(HeightFor(role)) + " in tall. Leave a line empty to skip it.";
                var fields = Enumerable.Range(1, count).Select(i => new FormField { Key = "line" + i, Label = "Line " + i, Kind = "text", Value = "" }).ToList();
                // names and dates: dates typed in any usual way are written in one format (owner answer 4, round 11)
                if (role == LetterRole.Names)
                    fields.Add(new FormField { Key = "dateFormat", Label = "Date format", Kind = "choice", Options = DateText.Examples, Value = DateText.IndexOf(DateFormat()) });
                var r = ToolDialogs.Form(title, prompt, fields.ToArray());
                if (r == null) return;
                lines = Enumerable.Range(1, count).Select(i => r.TryGetValue("line" + i, out var v) ? ((v as string) ?? "").Trim() : "")
                                  .Where(x => x.Any(char.IsLetterOrDigit)).ToList();
                if (role == LetterRole.Names)
                {
                    var format = DateFormat();
                    if (r.TryGetValue("dateFormat", out var fi) && fi is int idx && idx >= 0 && idx < DateText.Formats.Length)
                    {
                        format = DateText.Formats[idx];
                        // the format picked becomes this PC's default (the setting is this PC's own); year only never does,
                        // so later lettering does not quietly lose its months and days (pick it in Settings if wanted)
                        if (format != DateFormat() && !DateText.YearOnly(format)) ToolSettings.RememberText(DateFormatKey, format.Example);
                    }
                    lines = lines.Select(l => { var w = DateText.Rewrite(l, format, DateText.ThisYear2, out var ch); dateChanges.AddRange(ch); return w; }).ToList();
                    if (dateChanges.Count > 0) Log.Write("lettering: " + title + ": " + dateChanges.Count + (dateChanges.Count == 1 ? " date" : " dates") + " written as " + format.Example);
                    dateFormatUsed = format;
                }
            }
            if (lines.Count == 0) throw new ToolStop("Type the words first.");

            var roles = lines.Select(l => role == LetterRole.Names && LetteringRoles.IsDate(l) ? LetterRole.Dates : role).ToList();
            NeedFonts(roles.Select(FontFor));

            Shape made = ToolKit.Run(title, d =>
            {
                var m = Make(d, role, lines, roles, spot);
                if (m != null) EngravingByColor.Apply(new[] { m });   // the shop's color table: the cut type of the new text's color
                return m;
            });
            Log.Write("lettering: " + title + " placed, " + lines.Count + (lines.Count == 1 ? " line" : " lines"));
            if (made != null) LetteringPresets.Select(new[] { made });

            // what the dates became (as Format dates says it), so a changed number is never a surprise
            if (made != null && dateChanges.Count > 0 && dateFormatUsed != null)
            {
                var note = new List<string> { ToolKit.Count(dateChanges.Count, "date") + " written as " + dateFormatUsed.Example + ":" };
                note.AddRange(dateChanges.Take(12).Select(f => "• " + DateText.Describe(f)));
                if (dateChanges.Count > 12) note.Add("• and " + (dateChanges.Count - 12) + " more");
                if (DateText.YearOnly(dateFormatUsed)) note.Add("\nThe month and day were taken out of these dates (year only).");
                note.Add("\nEdit > Undo (Ctrl+Z) takes the new lettering away.");
                ToolDialogs.Info(title, string.Join("\n", note));
            }
        }

        /// <summary>Makes the text (inside the undo step, inches), centered on the spot (a panel) or the page. Also used by
        /// Place inscription (InscriptionPlace.cs), which then moves each text into its row.</summary>
        internal static Shape Make(Document d, LetterRole role, List<string> lines, List<LetterRole> roles, ShapeRange spot)
        {
            // where it goes
            double cx, cy;
            Layer layer = null;
            if (spot != null && spot.Count > 0)
            {
                double x, y, w, h;
                spot.GetBoundingBox(out x, out y, out w, out h);
                cx = x + w / 2;
                cy = y + h / 2;
                try
                {
                    var first = spot[1];
                    if (!LetteringPresets.LayerLocked(first)) layer = first.Layer;
                }
                catch { }
            }
            else
            {
                var page = d.ActivePage;
                cx = page.CenterX;
                cy = page.CenterY;
            }
            if (layer == null || LetteringPresets.LayerLocked(layer)) layer = d.ActiveLayer;
            if (LetteringPresets.LayerLocked(layer)) throw new ToolStop("The active layer is locked. Unlock it first.");

            var firstFont = FontFor(roles[0]);
            double firstHeight = HeightFor(roles[0]);
            double per0 = LetteringFonts.CapHeightPerEm(firstFont, false, false, "H") ?? 0.7;
            // review, owner 2026-12-08: CorelDRAW's own spelling of the name
            var t = layer.CreateArtisticText(cx, cy, string.Join("\r", lines), Font: LetteringFonts.CorelName(firstFont),
                Size: (float)Math.Max(1, Math.Min(2999, firstHeight / per0 * 72.0)), Alignment: cdrAlignment.cdrCenterAlignment);

            // each line in its role's font and height
            if (lines.Count > 1)
            {
                var paragraphs = new List<TextRange>();
                try { foreach (TextRange p in t.Text.Story.Paragraphs) paragraphs.Add(p); } catch { paragraphs.Clear(); }
                var withWords = paragraphs.Where(p => { try { return (p.Text ?? "").Any(char.IsLetterOrDigit); } catch { return false; } }).ToList();
                for (int i = 0; i < withWords.Count && i < roles.Count; i++)
                {
                    try { SetRange(withWords[i], FontFor(roles[i]), HeightFor(roles[i]), 1); }
                    catch (Exception ex) { Log.Write("lettering: a line's font was not set: " + ex.Message); }
                }
            }

            // true letter height: the first line's capital H, measured in the drawing
            double measured = TextGeometry.MeasureCap(t, "H");
            if (measured > 1e-6 && Math.Abs(firstHeight / measured - 1) > 1e-4)
                t.StretchEx(t.CenterX, t.CenterY, firstHeight / measured, firstHeight / measured, true);
            t.CenterX = cx;
            t.CenterY = cy;

            var tagRole = role == LetterRole.Names && roles.All(r => r == LetterRole.Dates) ? LetterRole.Dates : role;
            LetteringRoles.Tag(t, tagRole);
            try { t.Name = Caption(role); } catch { }
            return t;
        }
    }
}
