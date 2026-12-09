using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Granite drop-down (the class and the tool ids keep their first name, "fills", so saved settings keep
    /// working): granite on the finish shades (black lettering (cut) and white stay plain; the finishes, their keys and
    /// words are in FillsFinish, the tips name them with FillsFinish.ShadeList), gray and
    /// back, and two fill extras. The leaf
    /// colors and Take the paint off are in the Paint menu; the finish picker is the Finishes &amp; colors tab (2026-12-06).
    /// </summary>
    internal static class FillsTools
    {
        private const string G = "Granite";

        internal static IEnumerable<ToolDef> Tools()
        {
            // (the open / save behavior, FillsAuto.Start, is started by ToolCatalog.StartHooks)

            // (no "Pick a granite…" entry: the Granite tab of the DeepCarve Tools docker is the granite picker's one place)
            yield return new ToolDef
            {
                Id = "fills.apply", Group = G, Section = "Granite", Caption = "Apply last granite",
                Tip = "Puts the granite you used last on the selected shapes (also inside groups): granite shapes keep their finish; when nothing selected is granite stone yet, the selected shapes become granite pieces in their own finish (Polished when they have none). With nothing selected: on the finish shades (" + FillsFinish.ShadeList() + ") of the whole page.",
                Run = a =>
                {
                    var key = ToolSettings.Text(FillsActions.LastKey);
                    if (key == null)
                    {
                        ToolsDocker.Show("fills");
                        throw new ToolStop("Pick a granite in the Granite tab of the DeepCarve Tools docker first. After that, Apply last granite puts it on again.");
                    }
                    var line = FillsActions.Apply(key, out bool problems);
                    if (line != null && problems) ToolDialogs.Info("Apply last granite", line);
                }
            };
            // Which granite?, the Finishes & colors tab link and the five finish entries left the Granite menu (owner,
            // 2026-12-06): the Finishes & colors tab and the Granite tab call FillsActions.SetFinish / Which themselves.
            // Paint colors (replaced the stain colors, 2026-12-05): the owner's Lithichrome colors and the metallic paints
            // in one list, and gold, silver and copper leaf one click each, in the Paint menu (owner, 2026-12-06). Ids lettering.paint, fills.paint-gold-leaf,
            // fills.paint-silver-leaf, fills.paint-copper-leaf, fills.unpaint. Each colors the selected lettering and
            // carvings as one undo step and marks them, so the proof lists the paint.
            // Paint menu order: Paint or gold leaf, the Leaf submenu, Take the paint off (Save paint palette comes after, from FillsSpecialTools)
            yield return new ToolDef
            {
                Id = "lettering.paint", Group = "Paint", Section = null, Caption = "Paint or gold leaf", Run = FillsPaints.Run,
                Tip = "Paints the selected lettering or carving with a Lithichrome color, a metallic paint, or gold, silver or copper leaf. " +
                      "The proof lists it as Lithichrome paint or Gold leaf next to the cut type. Pick No paint to take it off."
            };
            foreach (var leaf in FillsPaints.All.Where(p => p.IsLeaf))
            {
                var paint = leaf;
                yield return new ToolDef
                {
                    Id = "fills.paint-" + paint.Name.ToLowerInvariant().Replace(' ', '-'), Group = "Paint", Sub = "Leaf",
                    Caption = char.ToUpperInvariant(paint.Name[0]) + paint.Name.Substring(1),
                    Tip = "Puts " + paint.Name + " (a metallic gradient) on the selected lettering or carving. Granite pieces keep their granite.",
                    Run = a =>
                    {
                        var line = FillsPaints.PaintSelection(paint, out bool problems);
                        if (problems) ToolDialogs.Info(paint.Name, line);
                    }
                };
            }
            yield return new ToolDef
            {
                Id = "fills.unpaint", Group = "Paint", Caption = "Take the paint off",
                Tip = "The selected lettering or carving goes back to its engraving type's gray, or the gray it had before it was painted.",
                Run = a => FillsPaints.RemoveFromSelection()
            };
            yield return new ToolDef
            {
                Id = "fills.to-grey", Group = G, Section = "This drawing", Caption = "Set Grayscale",
                Tip = "On every page, granite becomes its finish shade (" + FillsFinish.ShadeList() + ": muted blue grays, or grays if the shop picked them) and lettering turns black. Painted lettering turns black too, granite or not, and remembers its paint. Each shape remembers its granite and paint, so they can come back. Locked shapes stay locked.",
                Run = a => FillsActions.ToGray()
            };
            yield return new ToolDef
            {
                Id = "fills.restore", Group = G, Section = "This drawing", Caption = "Bring back granite",
                Tip = "On every page, the remembered granite comes back where it was, tile size and all, and grayed painted lettering gets its paint back. Also works on older gray drawings.",
                Run = a =>
                {
                    var line = FillsActions.Restore(out bool problems);
                    if (problems) ToolDialogs.Info("Bring back granite", line);
                }
            };
            yield return new ToolDef
            {
                Id = "fills.forget", Group = G, Section = "This drawing", Caption = "Forget granite",
                Tip = "The selected shapes keep their color but no longer remember a granite, so Bring back granite leaves them alone.",
                Run = a => { var line = FillsActions.Forget(); if (line != null) ToolDialogs.Info("Forget granite", line); }
            };
            yield return new ToolDef
            {
                Id = "fills.copier", Group = G, Section = "More", Caption = "Make black-and-white page",
                Tip = "Adds a page \"Black and white\" after this one where every fill that is not black is white, for fax and copier. This page is not changed.",
                Run = a => FillsExtras.BlackAndWhite()
            };
            yield return new ToolDef
            {
                Id = "fills.tile", Group = G, Section = "More", Caption = "Tile sample into shape",
                Tip = "Select a small sample and the shape to fill: the sample is repeated inside the shape from its top-left corner (placed inside with CorelDRAW's PowerClip).",
                Run = a => FillsExtras.TileInto()
            };
            yield return new ToolDef
            {
                // the one button that adds a granite swatch to the library (owner, round 2: "Add swatches" -> "Add a granite"):
                // its pictures (the sheet), its name and search words, and its color group
                Id = "fills.new-granite", Group = G, Section = "More", Caption = "Add a granite",
                Tip = "Adds a new granite swatch to DeepCarve's granite library. First click: a granite sheet with a box per finish; put the stone's pictures in the boxes. " +
                      "Second click, with that sheet open: type its name, search words and pick its color group, and it is saved.",
                Run = a => FillsNewGranite.Run()
            };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = "fills.export-dpi", Group = G, Label = "New granite resolution", Unit = "px/in",
                Help = "Pixels per inch of the pictures saved by Add a granite.", Default = 150, Min = 72, Max = 600
            };
            yield return new SettingDef
            {
                Key = "fills.tile-default", Group = G, Label = "Granite tile size", Unit = "in",
                Help = "The tile size for a granite whose library entry gives none.", Default = 12, Min = 1, Max = 120
            };
            yield return new SettingDef
            {
                Key = FillsActions.AskCutFinish, Group = G, Label = "Ask before changing cut lettering to a finish", Unit = "on/off", Default = 1, Min = 0, Max = 1,
                Help = "The finish picker asks before it turns black cut lettering (K100) into a finish, which makes the letters raised. \"Don't ask me again\" turns this off."
            };
            // owner, 2026-12-06 (docs\Later.md item 71): the finish shades are muted blue grays; Gray goes back to the old grays
            yield return new SettingDef
            {
                Key = FinishShades.SettingKey, Group = G, Label = "Finish shades", Unit = "", Kind = "choice",
                Options = FinishShades.Options, DefaultText = FinishShades.Blue,
                Help = "The flat color each finish gets when no granite picture is on it (gray design, proofs, printouts): Blue is a muted " +
                       "blue gray per finish, Gray the plain grays used before. Drawings made with either are read the same. Shapes already " +
                       "drawn keep their color; a shape takes the shade in use when it is given a finish again, or when its granite is put " +
                       "back and it goes to grayscale again."
            };
        }
    }
}
