using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Arrange drop-down: copy-and-flip, true size and layers (the useful tools of the retired Macros
    /// drop-down moved here). The work is in the other
    /// Arrange*/Macros* classes of this folder; this class only lists it.
    /// </summary>
    internal static class ArrangeTools
    {
        /// <summary>The Arrange entry that opens the DeepCarve window (ToolCatalog lets it through a closed subscription).</summary>
        internal const string EditArtboardId = "arrange.edit-artboard";

        // (the automatic page naming of new drawings is started by ToolCatalog.StartHooks: ArrangePages.Watch)

        internal static IEnumerable<ToolDef> Tools()
        {
            const string G = "Arrange";
            // ids keep their first names ("macros.*" for the ones that were in the retired Macros drop-down),
            // so remembered values and test scripts keep working
            yield return Tool("arrange.mirror", G, "Copy and flip", "Mirror copy",
                "Copies the selected objects and flips the copy across the center of the largest object behind them. Text is moved, not flipped, so it stays readable.",
                "Hold Ctrl to click the object to mirror across.", ArrangeMirror.MirrorCopy);
            yield return Tool("arrange.reverse", G, "Copy and flip", "Reverse layout",
                "Flips the whole selection left to right. Text moves to its mirrored place but stays readable.",
                null, a => ArrangeMirror.Reverse());

            yield return Tool("arrange.true-size", G, "Size", "True size from a line",
                "Draw a line across a known dimension, select it and the artwork, then type the real length. Scales the artwork so the line is that long.",
                null, a => ArrangeSize.TrueSize());
            yield return Tool("arrange.line-09", G, "Size", "Scale to line",
                "Select a line drawn across a stroke and the artwork. Scales both so the line is the saved length (0.09 in to start; change it in Settings).",
                "Hold Ctrl to type a new length first.", ArrangeSize.LineTo);

            // (Invert selection and the PAGES section were removed 2026-12-06; the DeepCarve window's page preset calls
            // ArrangePages.FitToArtwork itself, so Fit page to artwork has no tool id.) Edit artboard took the PAGES section's
            // place (owner): it only shows the DeepCarve window, never hides it.
            yield return Tool(EditArtboardId, G, "Page", "Edit artboard",
                "Opens the DeepCarve window, which shows and changes what is selected, or the page and the order when nothing is selected.",
                null, a => WindowDocker.Show());

            yield return Tool("arrange.to-layers", G, "Layers", "Each object on its own layer",
                "Puts each selected object on a new layer of its own, keeping the stacking order.",
                null, a => ArrangeLayers.ToLayers());
            yield return Tool("macros.layers-merge", G, "Layers", "Merge layers into one",
                "Moves everything on this page onto one layer named \"Layer 1\", keeping the stacking order.",
                null, a => ArrangeLayers.Merge());
            yield return Tool("macros.layers-empty", G, "Layers", "Delete empty layers",
                "Deletes the layers of this page that hold nothing. Master, guide and desktop layers are kept.",
                null, a => ArrangeLayers.DeleteEmpty());
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = ArrangeSize.LengthKey, Group = "Arrange", Label = "Stroke line length",
                Help = "Scale to line makes the selected line this long.",
                Unit = "in", Default = 0.09, Min = 0.001, Max = 100
            };
        }

        private static ToolDef Tool(string id, string group, string section, string caption, string tip, string keys, System.Action<ToolArgs> run)
            => new ToolDef { Id = id, Group = group, Section = section, Caption = caption, Tip = tip, Keys = keys, Run = run };
    }
}
