using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// More shapes: piece types and inserts (Granite menu, Pieces section; owner 2026-12-06), the 3-D view (Shapes, Granite pieces), the border/molding patterns, and vases,
    /// benches, cremation bench and sundial templates straight in the Shapes menu; the band builder is in the Design
    /// menu (owner, 2026-12-06; the column, canopy, buttress and acanthus tools were removed then). The work is in
    /// ShapesBand, ShapesMoldings, ShapesAccessories, ShapesIso, ShapesInlay and <see cref="PieceRoles"/>.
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

            yield return new ToolDef
            {
                Id = "shapes.band-box", Group = "Design", Section = null, Caption = "Band section box",
                Keys = "Hold Ctrl to set the box size first.",
                Tip = "Puts a box beside the selection. Draw one section of the band inside it, then use Build band.",
                Run = ShapesBand.NewBox
            };
            yield return new ToolDef
            {
                Id = "shapes.band-build", Group = "Design", Section = null, Caption = "Build band",
                Tip = "Repeats the section in the box into a full band on the piece, edge to edge: along the top, middle, bottom, left or right, following the outline (Contour) or straight, centered or one-way. Select the box and the piece, or a band to build it again.",
                Run = ShapesBand.Build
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
            yield return new SettingDef { Key = ShapesBand.BoxWidthKey, Group = "Shapes", Label = "Band section width", Help = "Width of a new band section box (one repeat).", Unit = "in", Default = 3, Min = 0.25, Max = 120 };
            yield return new SettingDef { Key = ShapesBand.BoxHeightKey, Group = "Shapes", Label = "Band section height", Help = "Height of a new band section box (across the band).", Unit = "in", Default = 1.5, Min = 0.1, Max = 48 };
            // owner, 2026-12-08: Position, Contour, Width and Offset replace "Bands follow the top shape" and "Band inset"
            yield return new SettingDef { Key = ShapesBand.PositionKey, Group = "Shapes", Label = "Band position", Unit = "", Kind = "choice", Options = ShapesBand.Positions, DefaultText = "Top", Help = "Which edge of the piece a new band runs along (Middle: across the middle)." };
            yield return new SettingDef { Key = ShapesBand.ContourKey, Group = "Shapes", Label = "Bands follow the contour", Help = "Follow the outline of the stone (odd, curved or tapered sides). Off: always straight.", Unit = "on/off", Default = 1, Min = 0, Max = 1 };
            yield return new SettingDef { Key = ShapesBand.WidthKey, Group = "Shapes", Label = "Band width", Help = "Width across a new band; the section is stretched to it. 0: the height of the section box.", Unit = "in", Default = 0, Min = 0, Max = 48 };
            yield return new SettingDef { Key = ShapesBand.OffsetKey, Group = "Shapes", Label = "Band offset", Help = "From the chosen edge to the band. For Middle, from the centre (+ = up).", Unit = "in", Default = 0.5, Min = -48, Max = 48 };
            yield return new SettingDef { Key = ShapesBand.GapKey, Group = "Shapes", Label = "Band gap", Help = "Space between the sections of a band (below 0 overlaps them).", Unit = "in", Default = 0, Min = -12, Max = 48 };
            yield return new SettingDef { Key = ShapesBand.CenteredKey, Group = "Shapes", Label = "Bands start in the middle", Help = "On: centered, from the middle both ways. Off: one-way, from one end.", Unit = "on/off", Default = 1, Min = 0, Max = 1 };
            yield return new SettingDef { Key = ShapesBand.MirrorKey, Group = "Shapes", Label = "Mirror the left half of a band", Help = "A centered band's left half is a mirror image of its right half.", Unit = "on/off", Default = 0, Min = 0, Max = 1 };
            yield return new SettingDef { Key = ShapesMoldings.HeightKey, Group = "Shapes", Label = "Molding height", Help = "How wide a border or molding band is.", Unit = "in", Default = 1, Min = 0.1, Max = 24 };
            yield return new SettingDef { Key = ShapesMoldings.InsetKey, Group = "Shapes", Label = "Molding inset", Help = "How far a molding sits in from the edge of a panel or cap.", Unit = "in", Default = 0.5, Min = 0, Max = 24 };
            yield return new SettingDef { Key = ShapesIso.ThicknessKey, Group = "Shapes", Label = "Isometric view thickness", Help = "Thickness used for a piece that has none of its own.", Unit = "in", Default = 6, Min = 0.25, Max = 240 };
            yield return new SettingDef { Key = ShapesInlay.GapKey, Group = "Shapes", Label = "Insert recess gap", Help = "How much larger the pocket cut for an insert is, all round.", Unit = "in", Default = 0.06, Min = 0, Max = 2 };
            yield return new SettingDef { Key = ShapesAccessories.NotesKey, Group = "Shapes", Label = "Drain-hole and dowel notes", Help = "New vases and benches get their setting notes on the Setting notes layer.", Unit = "on/off", Default = 1, Min = 0, Max = 1 };
            yield return new SettingDef { Key = ShapesAccessories.LatitudeKey, Group = "Shapes", Label = "Sundial latitude", Help = "The shop's latitude, for a new sundial's hour lines and gnomon.", Unit = "°", Default = 40, Min = 10, Max = 65 };
        }
    }
}
