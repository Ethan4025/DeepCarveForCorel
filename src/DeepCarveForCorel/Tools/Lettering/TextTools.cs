using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Lettering drop-down (first called Text): the outline looks (Steeled outline, Dusted outline, Shadow outline: the
    /// first section since toolbar round 2), Letter Size by true cap height, taking text out of the selection, and Weld
    /// letters (letters whose holes came loose). Chisel bevel is listed here but sits in the Effects menu (round 2).
    /// The lettering panel (LetteringPanel, ui\tools\lettering.js) holds the sizing and quick edit.
    /// </summary>
    internal static class TextTools
    {
        internal const string FrostedKey = "text.frosted";
        internal const string ShadowKey = "text.shadow-depth";

        /// <summary>
        /// The finish Dusted outline fills the letters with: the Dusted finish (its own shade since 2026-12-06, the same one
        /// the "Dusted outline letter" engraving type uses for its dusted band). It was the Steeled shade (Frost, K10) before.
        /// </summary>
        internal static readonly GraniteFinish DustedFinish = GraniteFinish.Dusted;

        /// <summary>Above this many curve pieces, rebuilding letters asks first (it may take a while).</summary>
        private const int ManyPieces = 200;

        internal static IEnumerable<ToolDef> Tools()
        {
            // Outlines: one section up, the first of the Lettering menu (owner, round 2). Steeled outline stays; Dusted
            // outline is new; Shadow outline was Shadow lettering (id text.shadow kept).
            yield return new ToolDef
            {
                Id = "text.frosted", Group = G, Section = "Outlines", Caption = "Steeled outline", Run = Frosted,
                Tip = "Fills the selected lettering with the Steeled shade and puts a black outline band behind it.",
                Keys = "Hold Ctrl to change the band width first. Hold Shift for Shadow outline instead."
            };
            yield return new ToolDef
            {
                Id = "text.dusted", Group = G, Section = "Outlines", Caption = "Dusted outline", Run = Dusted,
                Tip = "Fills the selected lettering with the Dusted shade and puts a black outline band behind it (the band width of Steeled outline).",
                Keys = "Hold Ctrl to change the band width first."
            };
            yield return new ToolDef
            {
                Id = "text.shadow", Group = G, Section = "Outlines", Caption = "Shadow outline", Run = Shadow,
                Tip = "Puts a solid black shadow behind the selected lettering, offset down and to the right.",
                Keys = "Hold Ctrl to change the shadow depth first."
            };
            // (no "Size and edit lettering" entry: that is the Lettering tab of the DeepCarve Tools docker)
            yield return new ToolDef
            {
                Id = "text.cap-height", Group = G, Section = "Size", Caption = "Set Letter Size", Run = CapHeight,
                Tip = "Scales each selected text so its key character (capital H unless changed on the Lettering tab) is exactly the height you choose (the capital height, the true letter size). " +
                      "Also works on one line of capitals already converted to curves."
            };
            // Chisel bevel: Effects menu (owner, round 2)
            yield return new ToolDef
            {
                Id = "text.bevel", Group = "Effects", Section = null, Caption = "Chisel bevel (V-cut look)", Run = Bevel,
                Tip = "Gives the text and black shapes of the selection a chiseled bevel, so they look V-cut on the proof."
            };
            yield return new ToolDef
            {
                Id = "text.leave-out", Group = G, Section = "Select", Caption = "Deselect lettering", Run = LeaveOut,
                Tip = "Takes the text out of the selection and keeps everything else selected."
            };
            yield return new ToolDef
            {
                Id = "text.rebuild-holes", Group = G, Section = "Repair", Caption = "Weld letters", Run = RebuildHoles,
                Tip = "Letters whose holes (the inside of an O, A, B…) became separate pieces are welded back together, " +
                      "so the holes cut through again. Works on the selection only."
            };
        }

        /// <summary>The drop-down these tools are in (the class and ids keep their first name, "text").</summary>
        private const string G = "Lettering";

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = FrostedKey, Group = G, Label = "Steeled and dusted outline width",
                Help = "How far the black band of Steeled outline and Dusted outline reaches past the lettering.", Default = 0.08, Min = 0.005, Max = 1
            };
            yield return new SettingDef
            {
                Key = ShadowKey, Group = G, Label = "Shadow depth",
                Help = "How far Shadow outline's shadow is offset down and to the right.", Default = 0.06, Min = 0.005, Max = 1
            };
        }

        // ------------------------------------------------------------ Size

        /// <summary>Asks the cap height (the remembered sizes or a typed one), then sizes the selection.</summary>
        private static void CapHeight(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the lettering first.");
            bool hasText = TextGeometry.Texts(sel).Any();
            var sizes = TextGeometry.Sizes();
            double last = TextGeometry.LastSize();
            int pick = sizes.FindIndex(v => Math.Abs(v - last) < 1e-6);
            var options = sizes.Select(v => ToolDialogs.Num(v) + " in").Concat(new[] { "Another size (type it below)" }).ToArray();
            var r = ToolDialogs.Form("Set Letter Size", "How tall should the capital letters be?",
                new FormField { Key = "pick", Label = "Letter Size", Kind = "choice", Options = options, Value = pick < 0 ? sizes.Count : pick },
                new FormField { Key = "other", Label = "Another size", Kind = "length", Value = last, Min = 0.01, Max = 100, Help = "Used when \"Another size\" is chosen above." },
                new FormField { Key = "curves", Label = "The selection is one line of capitals already converted to curves", Kind = "check", Value = !hasText });
            if (r == null) return;
            int chosen = (int)r["pick"];
            double target = chosen >= 0 && chosen < sizes.Count ? sizes[chosen] : (double)r["other"];
            bool curves = (bool)r["curves"];
            var done = TextGeometry.SizeSelection(sel, target, TextGeometry.KeyChar(), curves);
            if (done.Message != null) ToolDialogs.Info("Set Letter Size", done.Message);
        }

        // ------------------------------------------------------------ Effects

        /// <summary>Steeled (Frost, K10) fill plus a black outline band behind; Shift makes Shadow outline instead.</summary>
        private static void Frosted(ToolArgs a)
        {
            if (a.Shift) { Shadow(a); return; }
            Outlined(a, "Steeled outline", "steeled", GraniteFinish.Frost);
        }

        /// <summary>The Dusted shade (<see cref="DustedFinish"/>) plus the same black outline band behind.</summary>
        private static void Dusted(ToolArgs a) => Outlined(a, "Dusted outline", "dusted", DustedFinish);

        private static void Outlined(ToolArgs a, string title, string word, GraniteFinish face)
        {
            var width = Preset(FrostedKey, a.Ctrl, title, "How far should the black band reach past the lettering?");
            if (width == null) return;
            var sel = ToolKit.Selection(1, "Select the lettering first.");
            int n = ToolKit.Run(title, d => TextGeometry.Frost(sel, width.Value, face));
            Log.Write("tools: " + word + " outline on " + n + " objects, band " + ToolDialogs.Num(width.Value) + " in");
            if (n == 0) throw new ToolStop("Nothing in the selection can take a " + word + " outline. Select text or shapes that are not locked.");
        }

        /// <summary>A solid black shadow behind the lettering, offset down-right by the shadow depth.</summary>
        private static void Shadow(ToolArgs a)
        {
            var depth = Preset(ShadowKey, a.Ctrl, "Shadow outline", "How far should the shadow reach down and to the right?");
            if (depth == null) return;
            var sel = ToolKit.Selection(1, "Select the lettering first.");
            int n = ToolKit.Run("Shadow outline", d => TextGeometry.Shadow(sel, depth.Value));
            Log.Write("tools: shadow outline on " + n + " objects, depth " + ToolDialogs.Num(depth.Value) + " in");
            if (n == 0) throw new ToolStop("Nothing in the selection can take a shadow. Select text or shapes that are not locked.");
        }

        /// <summary>A chisel bevel on the text and black shapes of the selection.</summary>
        private static void Bevel(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the lettering first.");
            if (!TextGeometry.BevelTargets(sel).Any())
                throw new ToolStop("Select text or black shapes. Only those get the chisel bevel.");
            int failed = 0;
            int n = ToolKit.Run("Chisel bevel", d => TextGeometry.Bevel(sel, out failed));
            Log.Write("tools: chisel bevel on " + n + " objects, " + failed + " failed");
            if (failed > 0)
                ToolDialogs.Info("Chisel bevel (V-cut look)", (n == 0 ? "No object" : n == 1 ? "1 object" : n + " objects") + " got the bevel; " +
                    failed + (failed == 1 ? " object" : " objects") + " could not take it (they are left as they were).");
        }

        // ------------------------------------------------------------ Selection

        /// <summary>Deselects the text, keeps the rest selected. Changes nothing in the drawing.</summary>
        private static void LeaveOut(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the artwork first.");
            var texts = TextGeometry.Each(sel).Where(ToolKit.IsText).ToList();
            if (texts.Count == 0) throw new ToolStop("There is no text in the selection.");
            if (texts.Count == sel.Count) throw new ToolStop("The selection is all text: nothing would be left selected.");
            foreach (var s in texts) s.RemoveFromSelection();
            ToolKit.Redraw();
        }

        // ------------------------------------------------------------ Repair

        /// <summary>Puts loose holes back into their letters, on the selection only (asks first above 200 pieces).</summary>
        private static void RebuildHoles(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the lettering whose holes came loose.");
            int pieces = TextGeometry.CountPieces(sel);
            if (pieces < 2) throw new ToolStop("Select the letters together with their loose holes (lettering in curves).");
            if (pieces > ManyPieces && !ToolDialogs.Confirm("Weld letters",
                    "The selection has " + pieces + " pieces. Checking them all may take a while. Go ahead?", "Weld", "Cancel"))
                return;
            var done = ToolKit.Run("Weld letters", d => TextGeometry.RebuildHoles(sel));
            Log.Write("tools: rebuilt " + done.Letters + " letters with " + done.Holes + " holes from " + pieces + " pieces; "
                + done.Panels + " panels left alone, " + done.Failed + " failed");
            var msg = done.Letters == 0
                ? "No loose holes were found in the selection."
                : "Welded " + ToolKit.Count(done.Letters, "letter") + " with " + ToolKit.Count(done.Holes, "hole") + ".";
            if (done.Panels > 0)
                msg += " " + ToolKit.Count(done.Panels, "larger shape") + " around the lettering (a panel or border) " + (done.Panels == 1 ? "was" : "were") + " left as " + (done.Panels == 1 ? "it was" : "they were") + ".";
            if (done.Failed > 0)
                msg += " " + ToolKit.Count(done.Failed, "letter") + " could not be rebuilt (locked, for example) and " + (done.Failed == 1 ? "is" : "are") + " left as before.";
            ToolDialogs.Info("Weld letters", msg);
        }

        // ------------------------------------------------------------ helpers

        /// <summary>A preset length; with <paramref name="ask"/> (Ctrl) asks it first and saves it. Null when cancelled.</summary>
        private static double? Preset(string key, bool ask, string title, string prompt)
        {
            double v = ToolSettings.Number(key);
            if (!ask) return v;
            var def = ToolCatalog.Setting(key);
            var typed = ToolDialogs.AskNumber(title, prompt, v, "in", def?.Min ?? 0.001, def?.Max ?? 10);
            if (typed == null) return null;
            ToolSettings.SetNumber(key, typed.Value);
            return typed.Value;
        }
    }
}
