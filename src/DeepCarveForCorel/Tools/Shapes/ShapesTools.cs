using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Shapes drop-down (stones are built in the Shape Builder, a docker of its own): the vase insert and effects (3-D look, reflection, arcs).
    /// </summary>
    internal static class ShapesTools
    {
        // (the stone preview is kept out of saved files by ShapesPreview.Watch, started by ToolCatalog.StartHooks)

        internal static IEnumerable<ToolDef> Tools()
        {
            // (no "Build a stone…" entry: stones are built in the Shape Builder, a docker of its own)
            yield return new ToolDef
            {
                Id = "shapes.3d", Group = "Shapes", Section = "Looks and arcs", Caption = "3-D look",
                Tip = "Gives the selection depth, shaded from 30% gray to black. CorelDRAW's Effects > Clear Extrude takes it off.",
                Run = ShapesEffects.ThreeD
            };
            yield return new ToolDef
            {
                Id = "shapes.reflection", Group = "Shapes", Section = "Looks and arcs", Caption = "Reflection",
                Keys = "Hold Ctrl to change how strong it is first.",
                Tip = "Adds a mirrored copy below the selection that fades out downward. The original is not changed.",
                Run = ShapesEffects.Reflection
            };
            yield return new ToolDef
            {
                Id = "shapes.arc-clicks", Group = "Shapes", Section = "Looks and arcs", Caption = "Three click arc",
                Keys = "Hold Shift for a big center marker, Ctrl for no marker.",
                Tip = "Click where the arc starts, a point it passes through, and where it ends. Esc stops.",
                Run = ShapesEffects.ArcByClicks
            };
            yield return new ToolDef
            {
                Id = "shapes.arc-circles", Group = "Shapes", Section = "Looks and arcs", Caption = "Three circle arc",
                Tip = "Draws an arc through the centers of the three selected circles.",
                Run = ShapesEffects.ArcByCircles
            };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = "shapes.offset", Group = "Shapes", Label = "Gap to the next stone",
                Help = "A new stone from the Shape Builder is placed this far right of the stones already on the page.",
                Unit = "in", Default = 12, Min = 0, Max = 240
            };
            yield return new SettingDef
            {
                Key = "shapes.reflection-opacity", Group = "Shapes", Label = "Reflection strength",
                Help = "How solid a reflection is at the top; it fades to nothing at the bottom.",
                Unit = "%", Default = 60, Min = 1, Max = 100
            };
        }
    }
}
