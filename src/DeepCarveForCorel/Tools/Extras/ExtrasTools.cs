using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Extra tools, each listed in its own drop-down: Remove bevels and Hide / Show effects (Effects menu, toolbar round 2,
    /// 2026-12-06) and Check for blastable lines (Lines). Their presets are listed here too; the folders and on/off settings
    /// are in ExtrasSettings (Settings page only).
    /// </summary>
    internal static class ExtrasTools
    {
        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = "lettering.remove-bevels", Group = "Effects", Section = null, Caption = "Remove bevels",
                Tip = "Takes every bevel off the selection, or off the whole page when nothing is selected. The lettering and shapes stay as they are.",
                Run = ExtrasEffects.RemoveBevels
            };
            // Hide effects / Show effects (owner, round 2): replaced Remove effects. The caption follows the active drawing.
            yield return new ToolDef
            {
                Id = EffectsToggle.Id, Group = "Effects", Section = null, Caption = "Hide effects", LiveCaption = EffectsToggle.Caption,
                Tip = "Hide effects takes the drop shadows, inner shadows, the Chisel bevel V-cut look and plain (even) see-through off every page " +
                      "of this drawing, so the bare drawing shows. Show effects puts each one back on the same object with the same settings. " +
                      "One undo step each; the drawing remembers what is hidden when it is saved. Lenses, CorelDRAW's own bevels, graded " +
                      "see-through and blends, contours and envelopes are left as they are.",
                Run = EffectsToggle.Run
            };
            yield return new ToolDef
            {
                Id = "lines.blast-check", Group = "Lines", Section = "Check", Caption = "Check for blastable lines",
                Tip = "Finds every part of the lettering and dark artwork narrower than the thinnest line the shop can blast (the stencil stroke width to start with; change it in Settings) and marks it in red on a layer \"Thin lines\" that does not print. Checks the selection, or the page when nothing is selected. The artwork is not changed.",
                Keys = "Hold Ctrl to change the thinnest line first, Shift to check shapes of every color, not only dark ones.",
                Run = Blastable.Run
            };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = Blastable.MinKey, Group = "Lines", Label = "Thinnest blastable line",
                Help = "\"Check for blastable lines\" and the proof check mark anything narrower than this. Until it is set, the stencil stroke width is used (the same shop rule).",
                Unit = "in", Default = 0.08, Min = 0.005, Max = 1
            };
            // the PDF black-and-white resolution (PlotExport.MonoDpiKey) is listed once, with the Plot settings in PlotTools
        }
    }
}
