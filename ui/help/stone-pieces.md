# Piece types, bands, vases and benches

More tools on the **Shapes** drop-down (also in the DeepCarve menu): moldings, vases, benches and the sundial, and the isometric proof view. **Set piece type** and **Insert in another granite** are in the **Granite** drop-down, section Pieces. The band tools are in the **Design** drop-down. Every tool is one [[Ctrl+Z]]. Tools that draw new pieces place them beside the selection, or in the middle of the page when nothing is selected.

## Granite pieces

**Set piece type** names the selected granite piece and keeps its thickness. Types: tablet, cap, first, second and third base, sub-base, plinth, pedestal, wings, post, vase, bench, ledger, slant, bevel, flat marker, band, insert, column, canopy, buttress, bench leg and sundial dial.
- Leave the thickness at 0 to keep the piece's own, or to use the type's usual thickness.
- [Snapping](#snapping) follows the stacking order: a tablet drops onto its base and a cap onto a tablet, never the other way round. Band and Insert are not stacked.
- Shape Builder parts and shapes named like a type (Die, Base, Vase left ...) are worked out by themselves.
- Lettering, notes, bands, moldings and isometric views cannot get a piece type.
- **Import Monu-Cad** marks the stone's outlines as granite pieces with no piece type: set one here if you want. See [Import Monu-Cad](#monu-cad).

**Isometric proof view** draws a 3-D look of the selected pieces beside them for the proof: the front face plus the visible top and side. Faces use the piece's own granite, lighter on top and darker on the side. Pick true isometric, or keep the front face true. Drawing it again replaces the old view. It is never plotted. (Not the same as **3-D look** in Shapes, section Looks and arcs, which extrudes artwork.)

**Insert in another granite** sets an insert (rectangle, rounded rectangle, oval or arch top, or a shape you drew) into the selected stone, with a recessed outline around it. Put the granite on with the Granite tools; the granite name is kept for the quote.

## Bands (Design drop-down)

1. **Design > Band section box** draws a navy box. *Ctrl: set its size.* Draw one section of the band inside it.
2. Select the stone and click **Design > Build band**. The section is repeated across the piece, always edge to edge (the band is PowerClipped into the piece's outline, so it stays editable with Edit PowerClip). Choose the **Position** (Top, Middle, Bottom, Left or Right) and **Contour**: on, the band follows that side of the outline (a serp or French curve top right down to its shoulders, tapered, convex or concave sides), each section bent along it; off, the band is straight whatever the sides are (a straight Top band sits under the lowest point of the top, Offset in from each side, so on a serp it stays whole on the stone). **Width** is across the band (the section is stretched to it; it starts at the section box's height) and **Offset** is from the chosen edge (for Middle, from the centre, + up). The band runs from the middle or from one end, with a gap and an option to mirror the left half. For an L of polished bands (one up the left side, one along the bottom), build two bands. A Shape Builder piece can be picked as it is: its outline is used. If the whole stone is grouped (tablet, base and sub-base), hold Ctrl and click the one piece the band goes on.

The box and the section sit on a non-printing **Band sections** layer and are never plotted. Building again from the same box replaces the old band.

## Borders and moldings

**Shapes > Border or molding** runs a pattern along the selected line, or inside the selected panel or cap edge (top edge only, or all the way around): egg-and-dart, dentil, Greek key, scroll, ogee, scotia, fluting or serpentine. Carved parts are cut (black), raised parts polished. Ogee and scotia shading is for the proof only.

## Vases, benches and the sundial

These sit straight in the **Shapes** drop-down, under the moldings.

- **Vase or urn**: square vase, round vase or urn, as granite pieces. (The **Vase** entry under Insert places a picture instead.)
- **Bench**: a seat on two legs.
- **Cremation bench**: with the urn spaces in its pedestals and lettering areas.
- **Sundial**: the dial piece plus a top view with hour lines and a gnomon set for the latitude in Settings.

Drain-hole notes, dowel marks and lettering areas go on a **Setting notes** layer that is never plotted (turn them off in Settings). Sizes are typical starting sizes: change them to the job.

## Settings

[Settings](#settings) > **Shapes**: band section width and height, band position, *Bands follow the contour*, band width, offset and gap, *Bands start in the middle*, *Mirror the left half of a band*, molding height and inset, isometric view thickness, insert recess gap, *Drain-hole and dowel notes*, sundial latitude.

## See also

- [Shapes tools](#shapes), [Pieces that snap together](#snapping), [Shape Builder](#shape-builder).
