using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Panels drop-down: V-cut panels around lettering and panel shapes, exact spacing between objects
    /// (lettering by cap height and baseline), and splitting text into single lines.
    /// </summary>
    internal static class PanelsTools
    {
        internal static IEnumerable<ToolDef> Tools()
        {
            // (panels keep their line width when resized: PanelsLineWidth.Start is started by ToolCatalog.StartHooks)
            // (no "Panel options…" entry: the options are on the Panels tab of the DeepCarve Tools docker; Ctrl+Build panel opens it)
            yield return new ToolDef
            {
                Id = "panels.build", Group = "Panels", Section = "Build", Caption = "Build panel",
                Tip = "Builds a V-cut panel, with the saved panel options, around the selected lettering or panel shape. Selected text is split into single lines first.",
                Keys = "Hold Ctrl to open the panel options (Panels tab of the DeepCarve Tools docker) instead.",
                Run = Build
            };
            yield return new ToolDef
            {
                Id = "panels.fit", Group = "Panels", Section = "Build", Caption = "Fit panel to names",
                Tip = "Resizes the selected panel (or the panel the selected lettering is in) around its lettering, with the margins in Settings. "
                    + "Its lines keep their width and its corners their shape.",
                Run = PanelsFit.Run
            };
            // panels.swap-finish is the "piece and all inside" entry (owner, 2026-12-04; the docker's button uses it too).
            // "This piece" has its own id.
            yield return new ToolDef
            {
                Id = "panels.swap-finish", Group = "Panels", Section = "Build", Caption = "Swap polished and steeled: piece and all inside",
                Tip = "Steeled becomes polished and polished becomes steeled on the selected piece and on everything inside it: panels, steeled lines and lettering "
                    + "(letters with the same finish as their panel too; dusted letters become polished, and polished letters become dusted). Painted letters (paint or leaf), locked shapes and granite pictures are left as they are.",
                Run = PanelsSwap.Run
            };
            yield return new ToolDef
            {
                Id = "panels.swap-finish-piece", Group = "Panels", Section = "Build", Caption = "Swap polished and steeled: this piece only",
                Tip = "Steeled becomes polished and polished becomes steeled on just the selected piece. Nothing else is changed, and painted letters (paint or leaf) are left as they are. "
                    + "Lettering's engraving type changes with it, so the info bar says the right thing.",
                Run = PanelsSwap.RunPiece
            };
            yield return new ToolDef
            {
                Id = "panels.check", Group = "Panels", Section = "Check", Caption = "Check panel proportions",
                Tip = "Finds panels too small (crowded) or too big (lost lettering) for their family name, names and dates or epitaph, "
                    + "selects them and says why. Checks the selected panels, or the whole page when nothing is selected. Ranges are in Settings.",
                Run = PanelsCheck.Run
            };
            yield return new ToolDef
            {
                Id = "panels.kind", Group = "Panels", Section = "Check", Caption = "Set panel kind",
                Tip = "Marks the selected shape as a family name panel, a names and dates panel or an epitaph panel, so the checks and Fit panel to names "
                    + "treat it as one and it keeps its outline width when stretched.",
                Run = PanelsKind.Run
            };
            yield return new ToolDef
            {
                Id = "panels.space-across", Group = "Panels", Section = "Spacing", Caption = "Horizontal",
                Tip = "Sets the saved gap between the selected objects, left to right. The leftmost object stays put.",
                Keys = "Hold Ctrl to type a new gap first.",
                Run = a => Space(a, true)
            };
            yield return new ToolDef
            {
                Id = "panels.space-down", Group = "Panels", Section = "Spacing", Caption = "Vertical",
                Tip = "Sets the saved gap between the selected objects, top to bottom (lettering from baseline to capital height). The top object stays put.",
                Keys = "Hold Ctrl to type a new gap first.",
                Run = a => Space(a, false)
            };
            yield return new ToolDef
            {
                Id = "panels.spread", Group = "Panels", Section = "Spacing", Caption = "Space between points",
                Tip = "Click two points on the drawing: the selected objects are spaced evenly between them. Lettering is spaced by capital height so the baselines come out even. Esc stops.",
                Run = a => Spread()
            };
            yield return new ToolDef
            {
                Id = "panels.split-lines", Group = "Panels", Section = "Lettering", Caption = "Split into lines",
                Tip = "Turns a block of text (paragraph text, or text with several lines) into one text object per line, each where its line was, with the same font, size and alignment.",
                Run = a => SplitLines()
            };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = PanelsSpacing.AcrossKey, Group = "Panels", Label = "Horizontal gap",
                Help = "The gap Horizontal (spacing) sets between objects, left to right.", Default = 0.25, Min = 0, Max = 100
            };
            yield return new SettingDef
            {
                Key = PanelsSpacing.DownKey, Group = "Panels", Label = "Vertical gap",
                Help = "The gap Vertical (spacing) sets between objects, top to bottom (lettering: baseline to capital height).", Default = 0.5, Min = 0, Max = 100
            };
            yield return new SettingDef
            {
                Key = PanelsLineWidth.Key, Group = "Panels", Label = "Panels keep their line width",
                Help = "When a panel is stretched or resized, its lines and outline go back to their own width.",
                Unit = "on/off", Default = 1, Min = 0, Max = 1
            };
            foreach (var s in PanelsFit.Settings()) yield return s;
            foreach (var s in PanelsCheck.Settings()) yield return s;
        }

        private static void Build(ToolArgs a)
        {
            if (a.Ctrl) { ToolsDocker.Show("panels"); return; }
            var note = PanelsBuilder.Build(PanelsOptions.Saved());
            if (!string.IsNullOrEmpty(note)) ToolDialogs.Info("Build panel", note);
        }

        /// <summary>Stops before any change when a selected object is locked (CorelDRAW will not move or delete it).</summary>
        internal static void CheckUnlocked(ShapeRange sel)
        {
            foreach (Shape s in sel)
            {
                bool locked = false;
                try { locked = s.Locked; } catch { }
                if (locked) throw new ToolStop("A selected object is locked. Unlock it first (right-click > Unlock).");
            }
        }

        private static void Space(ToolArgs a, bool across)
        {
            var key = across ? PanelsSpacing.AcrossKey : PanelsSpacing.DownKey;
            var gap = ToolSettings.Number(key);
            if (a.Ctrl)
            {
                var title = across ? "Horizontal spacing" : "Vertical spacing";
                var v = ToolDialogs.AskNumber(title, across ? "Gap between the objects, left to right:" : "Gap between the objects, top to bottom:", gap, "in", 0, 100);
                if (v == null) return;
                gap = v.Value;
                ToolSettings.RememberNumber(key, gap);   // this PC only: a one-off gap never changes the shop setting
            }
            PanelsSpacing.Space(across, PanelsSpacing.Mode(across), gap);
        }

        private static void Spread()
        {
            var note = PanelsSpacing.Spread();
            if (note != null) ToolDialogs.Info("Space between points", note);
        }

        /// <summary>Splits the selected paragraph and multi-line text into single lines. Returns how many lines were made.</summary>
        internal static int SplitLines()
        {
            var sel = ToolKit.Selection(1, "Select the text to split into lines.");
            CheckUnlocked(sel);
            var texts = sel.Cast<Shape>().Where(PanelsText.NeedsSplit).ToList();
            if (texts.Count == 0) throw new ToolStop("Select paragraph text, or text with more than one line.");
            int made = ToolKit.Run("Split into lines", doc =>
            {
                var lines = new List<Shape>();
                foreach (var t in texts) lines.AddRange(PanelsText.SplitLines(t));
                doc.ClearSelection();
                foreach (var l in lines) l.AddToSelection();
                return lines.Count;
            });
            Log.Write("tools: panels: split " + texts.Count + " text objects into " + made + " lines");
            return made;
        }
    }
}
