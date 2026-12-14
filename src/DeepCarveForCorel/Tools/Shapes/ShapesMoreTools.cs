using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// More shapes: piece types and inserts (Granite menu, Pieces section; owner 2026-12-06), the 3-D view (Shapes, Granite pieces), the border/molding patterns, and vases,
    /// benches, cremation bench and sundial templates straight in the Shapes menu; the band builder is in the Design
    /// menu (owner, 2026-12-06; the column, canopy, buttress and acanthus tools were removed then). The work is in
    /// BandWindow (the Band window, 2026-12-14), ShapesMoldings, ShapesAccessories, ShapesIso, ShapesInlay and <see cref="PieceRoles"/>.
    /// </summary>
    internal static class ShapesMoreTools
    {
        private const string SecPieces = "Granite pieces";
        // vases, benches and the sundial sit straight in the Shapes menu, with no heading (owner, 2026-12-06)
        private const string SecAccessories = null;

        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = "shapes.piece-type", Group = "Granite", Section = "Pieces", Caption = "Set piece type",
                Keys = "Hold Ctrl to clear the piece type.",
                Tip = "Names the selected piece (tablet, cap, first base, vase...) and its thickness. Pieces snap in order: a tablet sits on its base, a cap on a tablet. The proof and quote use the name.",
                Run = PieceRoles.SetTool
            };
            yield return new ToolDef
            {
                Id = "shapes.iso-view", Group = "Shapes", Section = SecPieces, Caption = "Isometric proof view",
                Tip = "Draws an isometric drawing of the selected pieces beside them for the proof: front, top and side in lighter and darker granite shades, using each piece's thickness. Never plotted. Drawing it again replaces it. (3-D look in Shapes, Looks and arcs, adds an extrude to the shape itself instead.)",
                Run = ShapesIso.Tool
            };
            yield return new ToolDef
            {
                Id = "shapes.insert", Group = "Granite", Section = "Pieces", Caption = "Insert in another granite",
                Tip = "Sets an insert of another granite into the selected stone, with a recessed outline cut round it. Select the stone, or the stone and a shape you drew for the insert.",
                Run = ShapesInlay.Tool
            };

            // docs\BandBuilder-Plan.md B5 step 6 (2026-12-14): one Band button replaces "Band section box" and "Build band".
            // It keeps the id shapes.band-build, so toolbars and My buttons keep it; shapes.band-box is gone.
            yield return new ToolDef
            {
                Id = "shapes.band-build", Group = "Design", Section = null, Caption = "Band",
                Tip = "Opens the Band window on the selected die or tablet (or its face page): a sunk, frosted band along the top or straight across, edge to edge, plain or with a repeating pattern (built in, or a section you draw), with a live preview. Select a band to change it.",
                Run = BandWindow.Tool
            };
            yield return new ToolDef
            {
                Id = "shapes.molding", Group = "Shapes", Section = null, Caption = "Border or molding",
                Tip = "Runs a pattern along the selected line, or inside the edge of the selected panel or cap: egg-and-dart, dentil, Greek key, scroll, ogee, scotia, fluting or serpentine.",
                Run = ShapesMoldings.Tool
            };

            yield return new ToolDef
            {
                Id = "shapes.vase-piece", Group = "Shapes", Section = SecAccessories, Caption = "Vase or urn",
                Tip = "Draws a square or round vase or an urn as a granite piece, with drain-hole and dowel notes on the Setting notes layer.",
                Run = ShapesAccessories.Vase
            };
            yield return new ToolDef
            {
                Id = "shapes.bench", Group = "Shapes", Section = SecAccessories, Caption = "Bench",
                Tip = "Draws a granite bench: a seat on two legs, with dowel marks.",
                Run = ShapesAccessories.Bench
            };
            yield return new ToolDef
            {
                Id = "shapes.cremation-bench", Group = "Shapes", Section = SecAccessories, Caption = "Cremation bench",
                Tip = "Starts a cremation bench: a seat on two hollow pedestals for the urns, with lettering areas.",
                Run = ShapesAccessories.CremationBench
            };
            yield return new ToolDef
            {
                Id = "shapes.sundial", Group = "Shapes", Section = SecAccessories, Caption = "Sundial",
                Tip = "Starts a sundial: base, pedestal, cap and dial, a lettering area, and the dial's hour lines seen from above.",
                Run = ShapesAccessories.Sundial
            };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            // the Band window's starting values (plan B2/B5 step 6, 2026-12-14; owner: pattern finish and fitting per band).
            // shapes.band-offset, -gap and -mirror keep their keys; the old builder's box size, position, contour, width and
            // "start in the middle" are gone with it.
            yield return new SettingDef { Key = BandWindow.PlaceKey, Group = "Shapes", Label = "Band place", Unit = "", Kind = "choice", Options = BandPreview.Places, DefaultText = BandPreview.Places[0], Help = "Where a new band goes: along the top (it follows the top's shape) or straight across." };
            yield return new SettingDef { Key = BandWindow.OffsetKey, Group = "Shapes", Label = "Band offset from the top", Help = "From the top of the stone down to a band that runs along the top.", Unit = "in", Default = BandPreview.DefaultOffset, Min = 0, Max = 48 };
            yield return new SettingDef { Key = BandWindow.YKey, Group = "Shapes", Label = "Band height from the bottom", Help = "From the bottom of the stone up to a straight band.", Unit = "in", Default = BandPreview.DefaultY, Min = 0, Max = 240 };
            yield return new SettingDef { Key = BandWindow.HeightKey, Group = "Shapes", Label = "Band height", Help = "How tall a new band is, across it.", Unit = "in", Default = BandPreview.DefaultHeight, Min = 0.05, Max = 96 };
            yield return new SettingDef { Key = BandWindow.SectionLengthKey, Group = "Shapes", Label = "Band section length", Help = "The length of a new section frame (one repeat of a band you design).", Unit = "in", Default = BandPreview.DefaultSectionLength, Min = 0.25, Max = 240 };
            yield return new SettingDef { Key = BandWindow.GapKey, Group = "Shapes", Label = "Band gap", Help = "Space between the sections of a patterned band.", Unit = "in", Default = 0, Min = 0, Max = 48 };
            yield return new SettingDef { Key = BandWindow.MirrorKey, Group = "Shapes", Label = "Mirror the left half of a band", Help = "The left half of a patterned band is a mirror image of the right half.", Unit = "on/off", Default = 0, Min = 0, Max = 1 };
            yield return new SettingDef { Key = BandWindow.FitKey, Group = "Shapes", Label = "Band fitting", Unit = "", Kind = "choice", Options = BandPreview.Fits, DefaultText = BandPreview.Fits[0], Help = "Fit whole sections (stretched slightly so the band ends on whole sections) or keep the exact size (the ends are cut). Chosen per band." };
            yield return new SettingDef { Key = BandWindow.FinishKey, Group = "Shapes", Label = "Band pattern finish", Unit = "", Kind = "choice", Options = BandPreview.Finishes, DefaultText = BandPreview.Finishes[0], Help = "A patterned band's pattern: left standing polished, or blasted down into the band floor. Chosen per band." };
            yield return new SettingDef { Key = ShapesMoldings.HeightKey, Group = "Shapes", Label = "Molding height", Help = "How wide a border or molding band is.", Unit = "in", Default = 1, Min = 0.1, Max = 24 };
            yield return new SettingDef { Key = ShapesMoldings.InsetKey, Group = "Shapes", Label = "Molding inset", Help = "How far a molding sits in from the edge of a panel or cap.", Unit = "in", Default = 0.5, Min = 0, Max = 24 };
            yield return new SettingDef { Key = ShapesIso.ThicknessKey, Group = "Shapes", Label = "Isometric view thickness", Help = "Thickness used for a piece that has none of its own.", Unit = "in", Default = 6, Min = 0.25, Max = 240 };
            yield return new SettingDef { Key = ShapesInlay.GapKey, Group = "Shapes", Label = "Insert recess gap", Help = "How much larger the pocket cut for an insert is, all round.", Unit = "in", Default = 0.06, Min = 0, Max = 2 };
            yield return new SettingDef { Key = ShapesAccessories.NotesKey, Group = "Shapes", Label = "Drain-hole and dowel notes", Help = "New vases and benches get their setting notes on the Setting notes layer.", Unit = "on/off", Default = 1, Min = 0, Max = 1 };
            yield return new SettingDef { Key = ShapesAccessories.LatitudeKey, Group = "Shapes", Label = "Sundial latitude", Help = "The shop's latitude, for a new sundial's hour lines and gnomon.", Unit = "°", Default = 40, Min = 10, Max = 65 };
        }
    }
}
