using System;
using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Plot tools: plot pages and plot marks for the plotter or cutter, exports (PDF, Illustrator, PLT,
    /// pictures), quick print, the DeepCarve proof, and size and area (see docs\tools\plot.md).
    /// </summary>
    internal static class PlotTools
    {
        private const string G = "Plot";

        internal static IEnumerable<ToolDef> Tools()
        {
            // (no "Plot page options…" entry: those options are the Plot tab of the DeepCarve Tools docker)
            yield return new ToolDef { Id = "plot.page", Group = G, Section = "Plot page", Caption = "Make plot page",
                Tip = "Copies the selection to a new last page named \"Plot\" as thin black outlines (no fills, effects or pictures). Your design page is not changed.",
                Run = a => MakePage() };
            // (plot.page-die "Make plot page with die marks" and the Ctrl die-marks option were removed 2026-12-06)

            yield return new ToolDef { Id = "plot.marks", Group = G, Section = "Marks", Caption = "Alignment marks",
                Tip = "Four red ticks just outside the selection, grouped with it.",
                Keys = "Hold Ctrl to change the tick length first.",
                Run = a => { if (Preset(a, "plot.mark-length")) PlotMarks.Alignment(); } };
            // (plot.inscription "Box around lettering line" was removed 2026-12-06)
            // (plot.weed "Weed border" was removed 2026-12-06; a saved plot.weed-margin value is ignored)
            yield return new ToolDef { Id = "plot.corners", Group = G, Section = "Marks", Caption = "Corner brackets",
                Tip = "Four corner brackets around the selection. The selection stays as it is.",
                Keys = "Hold Ctrl to change the bracket length first.",
                Run = a => { if (Preset(a, "plot.mark-length")) PlotMarks.Corners(); } };
            yield return new ToolDef { Id = "plot.cut-outline", Group = G, Section = "Marks", Caption = "Cutting outline",
                Tip = "A thin black outline and no fill on the selected shapes, ready for the cutter.",
                Keys = "Hold Ctrl to change the stroke width first.",
                Run = a => { if (Preset(a, "plot.outline")) PlotMarks.CuttingOutline(); } };

            yield return new ToolDef { Id = "plot.pdf", Group = G, Section = "Export", Caption = "Export PDF",
                Tip = "When something is selected, only the selection goes into the PDF; with nothing selected, the whole page. " +
                      "Saved in the PDF folder of the Exports folder (Documents\\DeepCarve\\Exports unless changed in Settings), named after the drawing. The page is never changed. " +
                      "The PDF options (margin, resolution, JPEG quality, text as curves, shrink to the page) are in Settings > Plot.",
                Run = a => PlotExport.Pdf() };
            // (no "PDF settings…" entry: the PDF choices are on the one Settings page, Plot section)
            yield return new ToolDef { Id = "plot.ai", Group = G, Section = "Export", Caption = "Export for Illustrator (AI)",
                Tip = "The selection as an Adobe Illustrator (.ai) file with text as curves, in the AI folder of the Exports folder (Documents\\DeepCarve\\Exports unless changed in Settings).",
                Run = a => PlotExport.Ai() };
            yield return new ToolDef { Id = "plot.plt", Group = G, Section = "Export", Caption = "Export plotter file (PLT)",
                Tip = "The selection as a PLT file (HPGL, the format plotters and cutters read), in the PLT folder of the Exports folder (Documents\\DeepCarve\\Exports unless changed in Settings).",
                Run = a => PlotExport.Plt() };
            yield return new ToolDef { Id = "plot.picture", Group = G, Section = "Export", Caption = "Export picture (JPEG)",
                Tip = "The selection as a JPEG picture, 1920 pixels wide (change it in Settings), in the Pictures folder of the Exports folder (Documents\\DeepCarve\\Exports unless changed in Settings).",
                Keys = "Hold Ctrl for a smaller picture, 1280 pixels wide.",
                Run = a => PlotExport.Picture(a.Ctrl ? 1280 : (int)Math.Round(ToolSettings.Number("plot.picture-width"))) };
            yield return new ToolDef { Id = "plot.exports-folder", Group = G, Section = "Export", Caption = "Open exports folder",
                Tip = "Opens the Exports folder (Documents\\DeepCarve\\Exports unless changed in Settings) in Windows, where the PDF, AI, PLT and picture exports are saved.",
                Run = a => PlotExport.Open(ToolPaths.Own("Exports")) };
            yield return new ToolDef { Id = "plot.print", Group = G, Section = "Export", Caption = "Quick print",
                Tip = "Prints the selection, scaled to fit 10 × 8 in (change it in Settings), on the default printer.",
                Run = a => PlotExport.Print() };

            yield return new ToolDef { Id = "plot.proof", Group = G, Section = "DeepCarve", Caption = "Make proof",
                Tip = "Makes a proof of the selected artwork in the DeepCarve Orders docker, which saves it with the order and uploads it to DeepCarve.",
                Run = a => Workspace.DeepCarveCommands.Run("proof") };
            yield return new ToolDef { Id = "plot.area", Group = G, Section = "DeepCarve", Caption = "Size and area",
                Tip = "The selection's width, height and square feet. Prices are set in DeepCarve.",
                Run = a => PlotExport.Area() };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef { Key = "plot.outline", Group = G, Label = "Plot stroke width", Help = "The black stroke (outline) of plot pages and cutting outlines.", Default = 0.003, Min = 0.0005, Max = 0.1 };
            yield return new SettingDef { Key = "plot.convert-min", Group = G, Label = "Convert outlines thicker than", Help = "On a plot page, outlines thicker than this can become shapes.", Default = 0.003, Min = 0, Max = 1 };
            yield return new SettingDef { Key = "plot.mark-length", Group = G, Label = "Mark length", Help = "Alignment ticks and corner bracket arms.", Default = 0.5, Min = 0.05, Max = 6 };
            yield return new SettingDef { Key = "plot.mark-gap", Group = G, Label = "Mark gap", Help = "How far outside the artwork marks start.", Default = 0.125, Min = 0, Max = 6 };
            yield return new SettingDef { Key = "plot.picture-width", Group = G, Label = "Picture width", Help = "Width of Export picture (JPEG). Hold Ctrl when exporting for 1280.", Unit = "px", Default = 1920, Min = 100, Max = 10000 };
            yield return new SettingDef { Key = "plot.print-width", Group = G, Label = "Quick print width", Help = "Quick print scales the artwork to fit this box.", Default = 10, Min = 1, Max = 48 };
            yield return new SettingDef { Key = "plot.print-height", Group = G, Label = "Quick print height", Help = "Quick print scales the artwork to fit this box.", Default = 8, Min = 1, Max = 48 };
            yield return new SettingDef { Key = "plot.pdf-margin", Group = G, Label = "PDF margin", Help = "Around the artwork when it is bigger than the page.", Default = 0.5, Min = 0, Max = 12 };
            yield return new SettingDef { Key = "plot.pdf-dpi", Group = G, Label = "PDF color and gray resolution", Help = "Color and gray pictures in PDFs are kept at this resolution.", Unit = "px/in", Default = 200, Min = 72, Max = 1200 };
            yield return new SettingDef { Key = PlotExport.MonoDpiKey, Group = G, Label = "PDF black-and-white resolution", Help = "Black-and-white pictures in PDFs are kept at this resolution.", Unit = "px/in", Default = 600, Min = 72, Max = 2400 };
            yield return new SettingDef { Key = "plot.pdf-jpeg-quality", Group = G, Label = "PDF JPEG quality", Help = "Pictures in PDFs: higher is sharper and a bigger file.", Unit = "%", Default = 90, Min = 10, Max = 100 };
        }

        // the plot page with the plot panel's saved choices; a note only when something was left off (the page itself shows)
        private static void MakePage()
        {
            var o = PlotOptions.Saved();
            var line = PlotPageMaker.Run(o, out var off);
            if (off > 0) ToolDialogs.Info("Make plot page", line);
        }

        /// <summary>
        /// With Ctrl, asks for a new value of the preset and saves it. Returns false when the question was
        /// cancelled (the tool then stops quietly), true otherwise.
        /// </summary>
        private static bool Preset(ToolArgs a, string key)
        {
            if (!a.Ctrl) return true;
            var def = ToolCatalog.Setting(key);
            var v = ToolDialogs.AskNumber(def.Label, def.Help, ToolSettings.Number(key), def.Unit, def.Min, def.Max);
            if (v == null) return false;
            ToolSettings.SetNumber(key, v.Value);
            return true;
        }
    }
}
