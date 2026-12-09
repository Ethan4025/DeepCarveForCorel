using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// More Lettering tools (CM manual list, 2026-12-04): font sets, the smallest size per font, the lettering check
    /// (letter size, font mix, cut-type advisor), letter count per piece, more lettering presets and the lot number.
    /// The work is in Tools\Lettering\*.cs; this class lists the tools and their settings for ToolCatalog.
    /// </summary>
    internal static class LetteringTools
    {
        private const string G = "Lettering";

        internal static IEnumerable<ToolDef> Tools()
        {
            // (the proof info bar's letter counter, LetteringCount.Hook, is started by ToolCatalog.StartHooks)

            // ---- Add lettering (Family name, Names and dates, Epitaph)
            foreach (var t in LetteringRoleTools.Tools()) yield return t;

            // ---- Fonts
            yield return new ToolDef
            {
                Id = "lettering.font-set", Group = G, Section = "Fonts", Caption = "Apply font set", Run = ApplyFontSet,
                Tip = "Puts a proven font set on the selected lettering: one font for the family name, the names, the dates and the epitaph. " +
                      "You check which line is which before anything changes. Letter heights stay the same."
            };
            yield return new ToolDef
            {
                Id = "lettering.font-sets-edit", Group = G, Section = "Fonts", Caption = "Edit font sets", Run = EditFontSets,
                Tip = "Opens the shop's font sets file (Documents\\DeepCarve\\Lettering\\font-sets.json) to add, change or remove sets."
            };
            yield return new ToolDef
            {
                Id = "lettering.font-groups-edit", Group = G, Section = "Fonts", Caption = "Edit font groups", Run = EditFontGroups,
                Tip = "Opens the shop's font groups file (Documents\\DeepCarve\\Lettering\\font-groups.json): which fonts are script, line fonts, outline fonts and so on. " +
                      "Each group's smallest letter height is in Settings > Lettering."
            };
            yield return new ToolDef
            {
                // "Font Sizes" (owner, round 2; was Smallest size per font)
                Id = "lettering.font-min", Group = G, Section = "Fonts", Caption = "Font Sizes", Run = FontMinimum,
                Tip = "Sets the smallest letter height for one font, when it differs from its font group. Check lettering and the proof pre-check flag lettering below it.",
                Keys = "Hold Ctrl to list the font groups and every font that has its own smallest size."
            };

            // ---- Check
            yield return new ToolDef
            {
                Id = "lettering.check", Group = G, Section = "Check", Caption = "Check lettering", Run = CheckLettering,
                Tip = "Checks the selected lettering: letters smaller than their font or cut type allows, more font families than the shop uses, " +
                      "and cut types that do not suit the granite.",
                Keys = "Hold Ctrl to also select the lettering it flags."
            };
            yield return new ToolDef
            {
                Id = "lettering.cut-advice", Group = G, Section = "Check", Caption = "Cut-type advisor", Run = CutAdvice,
                Tip = "For each selected lettering with a cut type, says whether the cut suits the granite and where it sits (in a panel or on the polished face), with a suggestion."
            };
            yield return new ToolDef
            {
                Id = "lettering.count", Group = G, Section = "Check", Caption = "Letter count", Run = CountLetters,
                Tip = "Counts the letters on each granite piece of the page, and by part (family name, names and dates, epitaph). " +
                      "Settings > Lettering > Letter count decides what counts."
            };

            // ---- Engraving presets (join the Engraving section of the Lettering drop-down)
            yield return new ToolDef
            {
                Id = "lettering.preset-v-sunk", Group = G, Section = "Cut presets", Caption = "V sunk", Run = a => LetteringPresets.Solid(a, LetteringPresets.VSunk, true),
                Tip = "Marks the selected lettering V sunk, gives it the lettering gray and a chisel bevel so it reads V-cut on the proof."
            };
            // (Sandblast sunk was merged into V sunk, owner 2026-12-06: lettering.preset-sandblast is gone)
            yield return new ToolDef
            {
                Id = "lettering.preset-double-polished", Group = G, Section = "Cut presets", Caption = "Double outline (polished letter)", Run = LetteringPresets.DoubleOutlinePolished,
                Tip = "A deep outline around a polished letter, for lettering on a steeled panel.",
                Keys = "Hold Ctrl to change the band width first, Shift to also make the panel the lettering sits on steeled."
            };
            yield return new ToolDef
            {
                Id = "lettering.preset-double-frosted", Group = G, Section = "Cut presets", Caption = "Double outline (dusted letter)", Run = LetteringPresets.DoubleOutlineFrosted,
                Tip = "A deep outline around a dusted letter, for lettering on the polished face.",
                Keys = "Hold Ctrl to change the band width first."
            };
            yield return new ToolDef
            {
                Id = "lettering.preset-polished-edge", Group = G, Section = "Cut presets", Caption = "Polished edge", Run = LetteringPresets.PolishedEdgeLetter,
                Tip = "A deep letter with a polished border, for lettering in a steeled panel.",
                Keys = "Hold Ctrl to change the band width first, Shift to also make the panel the lettering sits on steeled."
            };
            // (Outline that fits the spot, lettering.preset-fits, was removed in toolbar round 2, owner 2026-12-06)

            // ---- Lot number
            yield return new ToolDef
            {
                Id = "lettering.lot-number", Group = G, Section = "Lot number", Caption = "Lot number", Run = LotNumber.Run,
                Tip = "Puts a lot number in a corner of the selected granite piece, in the size, font, corner and paint from Settings > Lettering. " +
                      "It is never counted as lettering."
            };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            foreach (var s in LetteringRoleTools.Settings()) yield return s;
            yield return new SettingDef
            {
                Key = LetteringCheck.FontMixKey, Group = G, Label = "Most font families on one stone", Unit = "fonts",
                Help = "Check lettering and the proof pre-check warn when a stone uses more font families than this.", Default = 3, Min = 1, Max = 10
            };
            yield return new SettingDef
            {
                Key = LetteringCheck.SizeCheckKey, Group = G, Label = "Check letter sizes", Unit = "on/off",
                Help = "Flag lettering smaller than its font's smallest size or its cut type's minimum.", Default = 1, Min = 0, Max = 1
            };
            yield return new SettingDef
            {
                Key = LetteringCheck.AdvisorKey, Group = G, Label = "Cut-type advisor in the checks", Unit = "on/off",
                Help = "Check lettering and the proof pre-check say when a cut type does not suit the granite or the spot.", Default = 1, Min = 0, Max = 1
            };
            yield return new SettingDef
            {
                Key = LetteringCheck.MinAnyKey, Group = G, Label = "Smallest lettering: any other cut",
                Help = "The smallest letter height for lettering with no cut type, or one not listed below.", Default = 0.375, Min = 0.05, Max = 6
            };
            foreach (var c in LetteringCheck.CutMins)
                yield return new SettingDef
                {
                    Key = c.Key, Group = G, Label = "Smallest lettering: " + c.Type,
                    Help = "The smallest letter height (cap height) the shop cuts " + c.Type + " at.", Default = c.Default, Min = 0.05, Max = 6
                };
            foreach (var s in LetteringGroups.Settings(G)) yield return s;
            yield return new SettingDef
            {
                Key = LetteringCount.RuleKey, Group = G, Label = "Marks that count", Unit = "", Kind = "choice",
                Options = LetteringCount.Rules, DefaultText = LetteringCount.CarriedRule(),
                Help = "Letters and digits always count; spaces never do. Dashes, & and apostrophes count unless you pick Letters and digits only, and commas and periods count only with Everything but spaces."
            };
            foreach (var s in LetteringParts.Settings(G)) yield return s;
            yield return new SettingDef
            {
                Key = LotNumber.SizeKey, Group = G, Label = "Lot number letter height",
                Help = "How tall the lot number's capitals and digits are.", Default = LotNumber.DefaultSize, Min = 0.05, Max = 6
            };
            yield return new SettingDef
            {
                Key = LotNumber.InsetKey, Group = G, Label = "Lot number distance from the edges",
                Help = "How far the lot number sits from every edge of the piece in its corner.", Default = LotNumber.DefaultInset, Min = 0, Max = 24
            };
            yield return new SettingDef
            {
                Key = LotNumber.CapsKey, Group = G, Label = "Lot number in all capitals", Unit = "on/off",
                Help = "The lot number is typed in capital letters, whatever was typed.", Default = 1, Min = 0, Max = 1
            };
            yield return new SettingDef
            {
                // owner, 2026-12-08: picked from a drop-down of the installed fonts (Kind "font")
                Key = LotNumber.FontKey, Group = G, Label = "Lot number font", Unit = "", Kind = "font", DefaultText = LotNumber.DefaultFont,
                Help = "Pick a font from the list of fonts installed on this computer (type to search)."
            };
            yield return new SettingDef
            {
                Key = LotNumber.CornerKey, Group = G, Label = "Lot number corner", Unit = "", Kind = "choice", Options = LotNumber.Corners, DefaultText = LotNumber.Corners[0],
                Help = "The corner of the piece the lot number goes in."
            };
            yield return new SettingDef
            {
                Key = LotNumber.AlignKey, Group = G, Label = "Lot number alignment", Unit = "", Kind = "choice", Options = LotNumber.Aligns, DefaultText = LotNumber.Aligns[0],
                Help = "How the lot number's lines line up with each other. The number always sits inside the corner."
            };
            yield return new SettingDef
            {
                Key = LotNumber.PaintKey, Group = G, Label = "Lot number paint", Unit = "", Kind = "choice", Options = LotPaints(),
                Help = "The paint the lot number gets, or None for a cut-only number (shown in the lettering gray)."
            };
        }

        /// <summary>None plus every paint name, for the lot number paint setting.</summary>
        private static string[] LotPaints()
        {
            try { return new[] { LotNumber.NoPaint }.Concat(LotNumber.Paints().Select(p => p.Name)).ToArray(); }
            catch { return new[] { LotNumber.NoPaint }; }
        }

        // ------------------------------------------------------------ font sets

        /// <summary>Asks the set and the role of each line, then puts the fonts on (one undo step).</summary>
        private static void ApplyFontSet(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the lettering of the stone first.");
            var texts = TextsIn(sel);
            if (texts.Count == 0) throw new ToolStop("There is no text in the selection. Font sets work on text that is not yet converted to curves.");
            ApplyFontSetTo(texts);
        }

        /// <summary>The font set dialog and the work, for these text objects.</summary>
        internal static void ApplyFontSetTo(List<Shape> texts)
        {
            var sets = LetteringData.FontSets();
            if (sets.Count == 0) throw new ToolStop("There are no font sets yet. Use Edit font sets to add some.");
            var lines = ToolKit.Look(d => LetteringRoles.Guess(texts));
            if (lines.Count == 0) throw new ToolStop("The selected text has no letters.");

            int last = Math.Max(0, sets.FindIndex(s => s.Name.Equals(ToolSettings.Text("lettering.font-set-last", ""), StringComparison.OrdinalIgnoreCase)));
            var fields = new List<FormField>
            {
                new FormField
                {
                    Key = "set", Label = "Font set", Kind = "choice", Value = last,
                    Options = sets.Select(s => s.Name + (string.IsNullOrWhiteSpace(s.Why) ? "" : " · " + s.Why)).ToArray()
                }
            };
            bool perLine = lines.Count <= 14;
            if (perLine)
            {
                for (int i = 0; i < lines.Count; i++)
                    fields.Add(new FormField
                    {
                        Key = "line" + i, Kind = "choice", Options = LetteringRoles.RoleWords, Value = LetteringRoles.Index(lines[i].Role),
                        Label = LetteringCheck.Quote(lines[i].Words) + " · " + ToolDialogs.Num(Math.Round(lines[i].Height, 2)) + " in"
                    });
            }
            fields.Add(new FormField { Key = "keep", Label = "Keep each line's letter height", Kind = "check", Value = true });
            var prompt = perLine ? "Choose the set, and check which line is which." :
                "Choose the set. " + lines.Count + " lines: " + string.Join(", ", Enumerable.Range(0, 4).Select(r => lines.Count(l => (int)l.Role == r) + " " + LetteringRoles.RoleWords[r].ToLowerInvariant())) + " (guessed by size and words).";
            var r = ToolDialogs.Form("Apply font set", prompt, fields.ToArray());
            if (r == null) return;
            var set = sets[Math.Max(0, Math.Min(sets.Count - 1, (int)r["set"]))];
            if (perLine)
                for (int i = 0; i < lines.Count; i++) lines[i].Role = LetteringRoles.FromIndex((int)r["line" + i]);
            bool keep = (bool)r["keep"];
            ToolSettings.SetText("lettering.font-set-last", set.Name);

            var used = lines.Select(l => set.FontFor(l.Role)).Where(f => f != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var missing = used.Where(f => !LetteringFonts.Installed(f)).ToList();
            if (missing.Count > 0 && !ToolDialogs.Confirm("Apply font set",
                    "Not installed on this computer: " + string.Join(", ", missing) + ". CorelDRAW will show another font for " + (missing.Count == 1 ? "it" : "them") + ". Go ahead?",
                    "Go ahead", "Cancel"))
                return;

            int skipped = 0;
            int done = ToolKit.Run("Apply font set", d => LetteringRoles.Apply(lines, set, keep, out skipped));
            Log.Write("lettering: font set " + set.Name + " on " + done + " lines, skipped " + skipped);
            if (done == 0 && skipped == 0) throw new ToolStop("No line was changed: every line was left as it is.");
            if (skipped > 0)
                ToolDialogs.Info("Apply font set", done + (done == 1 ? " line" : " lines") + " now in " + set.Name + "; " + skipped +
                    (skipped == 1 ? " line was" : " lines were") + " left alone (locked, or flowing through linked text frames).");
        }

        private static void EditFontSets(ToolArgs a) => OpenShopFile(LetteringData.FontSetsFile, "font sets");

        private static void EditFontGroups(ToolArgs a) => OpenShopFile(LetteringGroups.ShopFile, "font groups");

        /// <summary>Opens one of the shop's lettering files in Notepad (<paramref name="what"/>: "font sets", "font groups").</summary>
        private static void OpenShopFile(Func<string> getFile, string what)
        {
            string file;
            try { file = getFile(); }
            catch (ToolStop) { throw; }
            catch (Exception ex) { throw new ToolStop("The " + what + " file could not be made: " + ex.Message); }
            try { Process.Start("notepad.exe", "\"" + file + "\""); }
            catch (Exception ex) { throw new ToolStop("The file could not be opened: " + ex.Message + "\n\n" + file); }
        }

        // ------------------------------------------------------------ smallest size per font

        private static void FontMinimum(ToolArgs a)
        {
            var table = LetteringData.FontMinimums();
            if (a.Ctrl)
            {
                var lines = new List<string> { "Font groups (sizes in Settings > Lettering):" };
                lines.AddRange(LetteringGroups.All().Select(g => "• " + LetteringGroups.Describe(g)));
                lines.Add("");
                if (table.Count == 0) lines.Add("No font has its own smallest size. Fonts whose names give a size, such as \"… .75in-1in\", use the low end of it.");
                else
                {
                    lines.Add("Fonts with their own smallest size:");
                    lines.AddRange(table.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => "• " + k.Key + ": " + ToolDialogs.Num(k.Value) + " in"));
                }
                ToolDialogs.Info("Font Sizes", string.Join("\n", lines));
                return;
            }
            // the font of the selected text, when there is one
            string font = null;
            try
            {
                var sel = ToolKit.Selection(0);
                if (sel != null && sel.Count > 0) font = TextsIn(sel).SelectMany(LetteringCheck.FontsOf).FirstOrDefault();
            }
            catch { }
            font = font ?? ToolSettings.Text("lettering.font-min-last", "");
            // the font's own value only (a group or the size in the name is shown, not copied into the font's own value)
            double own = 0;
            if (!string.IsNullOrWhiteSpace(font) && table.TryGetValue(font.Trim(), out var ov)) own = ov;
            var applies = LetteringData.MinimumFor(font, table, out var src);
            string now = applies == null ? "" :
                src == "name" ? "Now " + ToolDialogs.Num(applies.Value) + " in, from the size in its name. " :
                src != null && src.StartsWith("group: ", StringComparison.Ordinal) ? "Now " + ToolDialogs.Num(applies.Value) + " in, from the " + src.Substring(7).ToLowerInvariant() + " group. " :
                "";
            var r = ToolDialogs.Form("Font Sizes", "The smallest letter height (cap height) this font may be cut at, when it differs from its font group.",
                new FormField { Key = "font", Label = "Font", Kind = "text", Value = font, Help = "The name as CorelDRAW lists it. Select text first to fill it in. A design name without the size covers its versions, but a size in a version's name comes first: type that version's exact name to change it." },
                new FormField { Key = "size", Label = "Smallest letter height", Kind = "length", Value = own, Min = 0, Max = 12, Help = now + "0 uses the font's group (or the size in its name)." });
            if (r == null) return;
            var name = ((string)r["font"] ?? "").Trim();
            if (name.Length == 0) throw new ToolStop("Type the font's name.");
            double size = Convert.ToDouble(r["size"], System.Globalization.CultureInfo.InvariantCulture);
            LetteringData.SetFontMinimum(name, size > 0 ? size : (double?)null);
            ToolSettings.SetText("lettering.font-min-last", name);
        }

        // ------------------------------------------------------------ checks

        /// <summary>The lettering to check: the selection, or (after asking) the whole active page.</summary>
        private static List<LetterText> Target(StonePage sp, string title)
        {
            var sel = ToolKit.Selection(0);
            if (sel != null && sel.Count > 0) return LetteringCheck.Within(sp, sel);
            if (!ToolDialogs.Confirm(title, "Nothing is selected. Check all the lettering on this page?", "Check the page", "Cancel")) return null;
            return sp.Texts;
        }

        private static void CheckLettering(ToolArgs a)
        {
            const string title = "Check lettering";
            var sp = ToolKit.Look(d => StonePage.Read(d.ActivePage));
            var texts = Target(sp, title);
            if (texts == null) return;
            if (texts.Count == 0) throw new ToolStop("There is no lettering (text) to check. Lettering in curves cannot be measured.");
            var found = ToolKit.Look(d => LetteringCheck.Find(sp, texts));
            Log.Write("lettering: checked " + texts.Count + " texts, " + found.Count + " findings");
            if (found.Count == 0) { ToolDialogs.Info(title, "All good: " + texts.Count + (texts.Count == 1 ? " line" : " lines") + " of lettering checked."); return; }
            if (a.Ctrl) LetteringPresets.Select(found.SelectMany(f => f.Shapes));
            var lines = new List<string>();
            foreach (var group in new[] { "size", "fonts", "cut" })
            {
                var part = found.Where(f => f.Kind == group).ToList();
                if (part.Count == 0) continue;
                lines.Add(group == "size" ? "Too small:" : group == "fonts" ? "Font mix:" : "Cut type:");
                lines.AddRange(part.Take(12).Select(f => "• " + f.Text));
                if (part.Count > 12) lines.Add("• … and " + (part.Count - 12) + " more.");
                lines.Add("");
            }
            var message = string.Join("\n", lines).TrimEnd();
            if (found.Any(f => f.Kind == "fonts"))
            {
                if (ToolDialogs.Choose(title, message, "Apply font set", "Close") == 0)
                {
                    var shapes = texts.Where(t => t.Owner == null).Select(t => t.Shape).ToList();
                    if (shapes.Count == 0) throw new ToolStop("The lettering here is all outline letters; take them apart (Edit Outlined Letters) to change their font.");
                    ApplyFontSetTo(shapes);
                }
                return;
            }
            ToolDialogs.Info(title, message);
        }

        private static void CutAdvice(ToolArgs a)
        {
            const string title = "Cut-type advisor";
            var sp = ToolKit.Look(d => StonePage.Read(d.ActivePage));
            var texts = Target(sp, title);
            if (texts == null) return;
            var marked = texts.Where(t => t.Cut != null).ToList();
            if (marked.Count == 0) throw new ToolStop("None of this lettering has a cut type yet. Use Set engraving type or a lettering preset first.");
            var lines = ToolKit.Look(d => marked.Select(t =>
            {
                var piece = sp.PieceOf(t.Box);
                var light = StonePage.LightnessOf(piece, out var granite);
                var panel = sp.PanelOf(t.Box, t.Owner);
                var advice = LetteringCheck.Advice(t.Cut, light, granite, panel, piece != null);
                var where = (panel != null ? "in a panel" : "on the polished face") + (granite != null ? ", " + granite : light != Lightness.Unknown ? ", " + light.ToString().ToLowerInvariant() + " granite" : "");
                return LetteringCheck.Quote(t.Words) + " · " + t.Cut + " (" + where + "): " + (advice ?? "suits the stone.");
            }).ToList());
            ToolDialogs.Info(title, string.Join("\n\n", lines.Take(15)) + (lines.Count > 15 ? "\n\n… and " + (lines.Count - 15) + " more." : ""));
        }

        private static void CountLetters(ToolArgs a)
        {
            var doc = ToolKit.Doc;
            var tally = LetteringParts.Count(doc);
            var rows = tally.Rows;
            int curves = ToolKit.Look(d => LetteringCount.CurvesLettering(d.ActivePage));
            if (rows.Count == 0 || rows.All(r => r.Letters == 0))
                throw new ToolStop("There is no lettering (text) on this page's granite pieces." + (curves > 0 ? " Lettering in curves cannot be counted." : ""));
            string Letters(int n) => n + (n == 1 ? " letter" : " letters");
            var lines = rows.Select(r =>
            {
                if (r.PieceId == 0) return r.Piece + ": " + Letters(r.Letters) + " (not counted)";
                int counted = tally.CountedOn(r.PieceId);
                return r.Piece + ": " + Letters(r.Letters) + (counted != r.Letters ? " (" + counted + " counted)" : "");
            }).ToList();
            lines.Add("Letters counted: " + tally.Counted);
            var byPart = LetteringParts.Report(tally).ToList();
            if (byPart.Count > 0) { lines.Add(""); lines.AddRange(byPart); }
            lines.Add("");
            lines.Add("How letters are counted:");
            lines.AddRange(LetteringParts.Rules());
            if (curves > 0) lines.Add("• " + curves + (curves == 1 ? " lettering in curves is" : " letterings in curves are") + " not counted (curves have no letters to read).");
            Log.Write("lettering: counted letters on " + rows.Count + " pieces");
            ToolDialogs.Info("Letters per piece", string.Join("\n", lines).Trim());
        }

        // ------------------------------------------------------------ helpers

        /// <summary>The text objects in a selection (also inside groups), not the info bar, lot numbers or locked text.</summary>
        internal static List<Shape> TextsIn(ShapeRange sel)
        {
            var list = new List<Shape>();
            foreach (Shape top in sel)
            {
                if (StonePage.Skip(top)) continue;
                foreach (var s in ToolKit.Leaves(top))
                {
                    if (!ToolKit.IsText(s) || StonePage.Skip(s)) continue;
                    if (EngravingTypes.PartOf(s) == "letters") continue;          // hidden words of an outline letter
                    list.Add(s);
                }
            }
            return list;
        }
    }
}
