using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Engraving types and outline letters (Lettering drop-down, section "Engraving"), and the proof info bar
    /// preview (Plot drop-down, section "Proof"). See <see cref="EngravingTypes"/>, <see cref="EngravingOutline"/>
    /// and <see cref="Proofs.ProofInfoBar"/>.
    /// </summary>
    internal static class EngravingTools
    {
        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = "lettering.engrave-set", Group = "Lettering", Section = "Engraving", Caption = "Set engraving type", Run = SetType,
                Tip = "Marks the selected lettering, lines or panels with how they are cut (Skin cut, U sunk, V sunk, dusted, polished…) " +
                      "and gives them the matching finish shade. The marks are listed on the proof."
            };
            yield return new ToolDef
            {
                Id = "lettering.outline-dusted", Group = "Lettering", Section = "Engraving", Caption = "Dusted outline letter", Run = a => Outline(a, EngravingTypes.DustedOutline),
                Tip = "Cuts a band inside the edge of each selected letter: the band is dusted, the inside stays polished. " +
                      "To change the words later, use Edit Outlined Letters.",
                Keys = "Hold Ctrl to change the band width first."
            };
            yield return new ToolDef
            {
                Id = "lettering.outline-polish", Group = "Lettering", Section = "Engraving", Caption = "Polish outline letter", Run = a => Outline(a, EngravingTypes.PolishOutline),
                Tip = "Cuts a band inside the edge of each selected letter: the band stays polished, the inside is dusted. " +
                      "To change the words later, use Edit Outlined Letters.",
                Keys = "Hold Ctrl to change the band width first, Shift to also make the panel the lettering sits on steeled."
            };
            yield return new ToolDef
            {
                Id = "lettering.outline-edit", Group = "Lettering", Section = "Engraving", Caption = "Edit Outlined Letters", Run = EditWords,
                Tip = "Takes the selected outline letters apart and selects their words so you can edit them. " +
                      "When you are done, select the words and click this again: the outline letter is built again with the same type."
            };
            yield return new ToolDef
            {
                Id = "lettering.engrave-show", Group = "Lettering", Section = "Engraving", Caption = "Show engraving types", Run = Show,
                Tip = "Lists the engraving types marked on this page and how many objects have each.",
                Keys = "Hold Ctrl to also select every marked object."
            };
            yield return new ToolDef
            {
                Id = "lettering.engrave-clear", Group = "Lettering", Section = "Engraving", Caption = "Clear engraving type", Run = Clear,
                Tip = "Removes the engraving type from the selection. Outline letters go back to the original lettering."
            };
            yield return new ToolDef
            {
                Id = "plot.proof-info", Group = "Plot", Section = "Proof", Caption = "Preview proof info bar", Run = PreviewInfoBar,
                Tip = "Shows or hides the frame and info bar that proofs get (order, family, granite, pieces, engraving, approval line) " +
                      "around the selected artwork, or the whole page when nothing is selected. Proofs add it by themselves when they are saved."
            };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = EngravingOutline.BandKey, Group = "Lettering", Label = "Outline letter band width",
                Help = "How wide the band inside the letter edge is, for Dusted outline letter and Polish outline letter.",
                Default = 0.10, Min = 0.01, Max = 1
            };
        }

        // ------------------------------------------------------------ engraving types

        /// <summary>Asks the type, then marks the selection (one undo step). Outline types build the outline letters.</summary>
        private static void SetType(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the lettering, lines or panels first.");
            var types = EngravingTypes.All;
            string first = null;
            foreach (Shape s in sel) { first = EngravingTypes.Of(s); if (first != null) break; }
            string last = EngravingTypes.Current(ToolSettings.Text("lettering.engrave-last", EngravingTypes.VSunk));
            int pick = Math.Max(0, types.FindIndex(t => t.Equals(first ?? last, StringComparison.OrdinalIgnoreCase)));
            var r = ToolDialogs.Form("Set engraving type", "How is the selection cut into the stone?",
                new FormField
                {
                    Key = "type", Label = "Engraving type", Kind = "choice", Options = types.ToArray(), Value = pick,
                    Help = "The shop's own types are added in DeepCarve Settings > Engraving."
                },
                new FormField { Key = "look", Label = "Also give it the matching finish shade", Kind = "check", Value = true });
            if (r == null) return;
            int chosen = (int)r["type"];
            if (chosen < 0 || chosen >= types.Count) return;
            var type = types[chosen];
            bool look = (bool)r["look"];
            ToolSettings.SetText("lettering.engrave-last", type);

            if (EngravingTypes.IsOutline(type)) { Outline(new ToolArgs { Ctrl = false, Shift = false }, type); return; }

            int marked = 0, locked = 0;
            ToolKit.Run("Set engraving type", d =>
            {
                foreach (var s in TopLevel(sel))
                {
                    if (ToolKit.IsLocked(s)) { locked++; continue; }
                    var target = EngravingOutline.IsResult(s) ? EngravingOutline.Unwrap(s) : s;
                    if (target == null) continue;
                    EngravingTypes.Set(target, type);
                    if (look) EngravingTypes.ApplyLook(target, type);
                    marked++;
                }
            });
            Log.Write("tools: engraving type " + type + " on " + marked + " objects");
            if (marked == 0) throw new ToolStop("Nothing in the selection could be marked. Select objects that are not locked.");
            if (locked > 0) ToolDialogs.Info("Set engraving type", ToolKit.Count(marked, "object") + " marked " + type + "; " + ToolKit.Count(locked, "locked object") + " left as they were.");
        }

        /// <summary>Lists the engraving types on the active page; Ctrl selects the marked objects.</summary>
        private static void Show(ToolArgs a)
        {
            var doc = ToolKit.Doc;
            var page = doc.ActivePage;
            var hits = EngravingTypes.AllOnPage(page);
            if (hits.Count == 0)
                throw new ToolStop("Nothing on this page has an engraving type yet. Select lettering and use Set engraving type.");
            var lines = hits.GroupBy(h => h.Value, StringComparer.OrdinalIgnoreCase)
                            .OrderBy(g => { int i = EngravingTypes.Known.Concat(EngravingTypes.Extras).ToList().FindIndex(t => t.Equals(g.Key, StringComparison.OrdinalIgnoreCase)); return i < 0 ? 999 : i; })
                            .Select(g => g.Key + ": " + ToolKit.Count(g.Count(), "object"));
            if (a.Ctrl)
            {
                var range = ToolKit.App.CreateShapeRange();
                foreach (var h in hits) { try { range.Add(h.Key); } catch { } }
                try { range.CreateSelection(); } catch (Exception ex) { Log.Write("tools: marked objects not selected: " + ex.Message); }
                ToolKit.Redraw();
            }
            ToolDialogs.Info("Engraving types on this page", string.Join("\n", lines));
        }

        /// <summary>Removes the engraving types from the selection; outline letters go back to their lettering.</summary>
        private static void Clear(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the marked objects first.");
            int cleared = 0, byColor = 0;
            ToolKit.Run("Clear engraving type", d =>
            {
                foreach (var s in TopLevel(sel))
                {
                    if (ToolKit.IsLocked(s)) continue;
                    foreach (var hit in EngravingTypes.Tagged(s).ToList())
                    {
                        // a type that only comes from the fill color (shop color table) has no tag to take off
                        if (!EngravingTypes.HasTag(hit.Key)) { byColor++; continue; }
                        if (EngravingOutline.IsResult(hit.Key))
                        {
                            var letters = EngravingOutline.Unwrap(hit.Key);
                            if (letters != null) { cleared++; continue; }
                        }
                        EngravingTypes.Set(hit.Key, null);
                        cleared++;
                    }
                }
            });
            Log.Write("tools: engraving type cleared on " + cleared + " objects");
            if (cleared == 0 && byColor > 0)
                throw new ToolStop("The selection's engraving type comes from its fill color (DeepCarve Settings > Engraving > Engraving by fill color). " +
                                   "Change the color, or set another type with Set engraving type.");
            if (cleared == 0) throw new ToolStop("Nothing in the selection has an engraving type.");
        }

        // ------------------------------------------------------------ outline letters

        private static void Outline(ToolArgs a, string type)
        {
            double width = ToolSettings.Number(EngravingOutline.BandKey);
            if (width <= 0) width = 0.10;
            if (a.Ctrl)
            {
                var def = ToolCatalog.Setting(EngravingOutline.BandKey);
                var typed = ToolDialogs.AskNumber(type, "How wide should the band inside the letter edge be?", width, "in", def?.Min ?? 0.01, def?.Max ?? 1);
                if (typed == null) return;
                width = typed.Value;
                ToolSettings.SetNumber(EngravingOutline.BandKey, width);
            }
            var sel = ToolKit.Selection(1, "Select the lettering first (text or letters in curves).");
            var objects = TopLevel(sel);
            bool panel = a.Shift && type == EngravingTypes.PolishOutline;
            var r = ToolKit.Run(type, d => EngravingOutline.Build(objects, type, width, panel));
            Log.Write("tools: " + type + " on " + r.Built + " objects, band " + ToolDialogs.Num(width) + " in, thin " + r.Thin + ", skipped " + r.Skipped + ", panels " + r.Panels);
            if (r.Built == 0) throw new ToolStop("Nothing in the selection can take an outline. Select text or letters in curves that are not locked.");
            try
            {
                var range = ToolKit.App.CreateShapeRange();
                foreach (var g in r.Groups) range.Add(g);
                range.CreateSelection();
            }
            catch { }
            var notes = new List<string>();
            if (r.Thin > 0) notes.Add("Check thin letters: " + ToolKit.Count(r.Thin, "letter or letter part", "letters or letter parts") + " had strokes thinner than twice the band (" + ToolDialogs.Num(width) + " in), so all of it became band with no inside. Use a narrower band (Ctrl+click) for them.");
            if (r.Skipped > 0) notes.Add(ToolKit.Count(r.Skipped, "object") + " left as they were: locked, or nothing to outline.");
            if (panel && r.Panels == 0) notes.Add("No panel was found around the lettering, so no panel was made steeled.");
            if (notes.Count > 0) ToolDialogs.Info(type, string.Join("\n\n", notes));
        }

        /// <summary>Outline letter → its words, selected to edit; words taken out that way → the outline letter again.</summary>
        private static void EditWords(ToolArgs a)
        {
            double width = ToolSettings.Number(EngravingOutline.BandKey);
            if (width <= 0) width = 0.10;
            var sel = ToolKit.Selection(1, "Select an outline letter, or words taken out of one, first.");
            var objects = TopLevel(sel);
            List<Shape> opened = null;
            var r = ToolKit.Run("Edit Outlined Letters", d => EngravingOutline.EditWords(objects, width, out opened));
            int n = opened?.Count ?? 0;
            Log.Write("tools: outline letter words opened " + n + ", rebuilt " + r.Built);
            if (n == 0 && r.Built == 0)
                throw new ToolStop("Select an outline letter to edit its words, or the words you took out of one to build it again.");
            try
            {
                var range = ToolKit.App.CreateShapeRange();
                foreach (var s in opened) range.Add(s);
                foreach (var g in r.Groups) range.Add(g);
                range.CreateSelection();
            }
            catch { }
            if (r.Thin > 0)
                ToolDialogs.Info("Edit Outlined Letters", "Check thin letters: " + ToolKit.Count(r.Thin, "letter or letter part", "letters or letter parts") +
                    " had strokes thinner than twice the band, so all of it became band with no inside.");
        }

        // ------------------------------------------------------------ proof info bar

        private static void PreviewInfoBar(ToolArgs a)
        {
            var message = Proofs.ProofInfoBar.TogglePreview();
            if (message != null) ToolDialogs.Info("Proof info bar", message);
        }

        // ------------------------------------------------------------ helpers

        private static List<Shape> TopLevel(ShapeRange sel)
        {
            var list = new List<Shape>();
            foreach (Shape s in sel) if (!Proofs.ProofInfoBar.IsInfoBar(s)) list.Add(s);
            return list;
        }
    }
}
