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

A band is a strip of even height that runs across a face from one side edge to the other. It is always **sunk** (blasted down and frosted). Leave it plain, or fill it with a repeating pattern.

1. Select the die or tablet: the stone on the main page, a Shape Builder piece, or a face page's stone. If the whole stone is grouped (tablet, base and sub-base), hold Ctrl and click the one piece. Click **Design > Band**. The **Band** window opens beside the drawing and stays open while you work. Its preview shows the whole band on the stone and changes as you type.
2. **Where it goes**: **Along the top** follows the top's shape (serp, curved, French curve or flat); set **Offset from top** and **Band height**. **Straight across**: set **Height from the bottom** and **Band height**. Either way the band runs edge to edge and is cut cleanly by the stone's sides.
3. **Plain or pattern**: **Plain** is a frosted sunk strip. **Pattern**: pick a built-in pattern (egg-and-dart, dentil, Greek key, scroll, fluting, serpentine) or **My own section**.
4. **Design my own section** puts a navy frame beside the stone, the band's real height and the **Section length** you typed. Draw one section inside it with the usual CorelDRAW tools (art may run a little past the frame's ends, so a vine joins the next section). Only what is drawn in the frame is used, so notes and lettering nearby are never picked up. The preview follows as you draw. Pictures and PowerClips cannot be used in a section.
5. **How it repeats**: **Fit whole sections** stretches the sections very slightly so the band ends on whole sections at both edges (the window says how much, for example "12 sections, stretched 2%"); **Keep exact size** centres the sections and cuts the two ends. Set the **Gap between sections**, **Mirror the left half** (scrolls point toward or away from the centre), and **Add a centre piece** (a second frame, for a cross say: the pattern is fitted on each side of it). Fitting is chosen for each band.
6. **Pattern finish**, chosen for each band: **Left standing (polished)** or **Blasted down** into the band floor.
7. **Show on drawing** puts a temporary preview on the stone itself. It is never printed or plotted and goes when the band is built or the drawing is saved.
8. **Build band** draws the real band, one [[Ctrl+Z]]: the frosted strip (*Sunk panel*) and the pattern as real curves (no PowerClip), so the 3D proof and the plot see them. The section frame and its art are grouped and kept on the non-printing **Band sections** layer, so the band can be changed later.
9. To change a band, select it: the window opens it (**Change band**). Only that band is drawn again; a copy pasted from it is never touched.
10. **Round the corners** (only on a tablet's end face page, from the Shape Builder's face pages): **Part way** carries the band round both corners onto the front and the back, as far as you type (**Onto the front**, **Onto the back**); **All the way round** makes a closed ring round the tablet. The pattern runs on round each corner. Each face gets its own piece of the band on its own face page, and they are kept in step: change the band on any of them and every piece is drawn again. The other face pages must be there (import them from the Shape Builder first), and a Rock Pitch end cannot take a band: make the ends polished or sawn first in the Shape Builder. In the 3D proof the band runs on round the corner with no wall there.
11. **Shape carved**: tick it when the band is to be shape carved. Each band is priced on the quote by its running length (the length along its middle; a wrapped band once, round every face it covers), on DeepCarve's **Sunk Band** service, or **Sunk Band, Shape Carved** when the box is ticked, so the two can have their own price. Shape carving itself is not drawn yet: the box only changes the price.

When the Shape Builder changes the stone (its size, its top, its thickness), its bands are drawn again to fit, on the main page and on the face pages. A band that no longer fits is left as it was, and the Shape Builder says so.

Add the name afterwards with the usual lettering tools.

Bands made with the old band tool (before December 14, 2026: **Band section box** and **Build band**) cannot be changed by the Band window. Selecting one and clicking **Band** says "Made with the old band tool. Delete it and build a new one."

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

[Settings](#settings) > **Stones**:

- **Bands**: what a new band starts with (where it goes, offset from the top, height from the bottom, band height, section length, gap, *Mirror the left half*, fitting and pattern finish; the window remembers what you built with last on this PC).
- **Moldings**: molding height and inset.
- **Views and extras**: isometric view thickness, insert recess gap, *Drain-hole and dowel notes*, sundial latitude.
- **Quote: sandblast, etching and bands**: the DeepCarve services a sunk band and a shape carved band go on (by the linear foot), and the shop rates said in the quote note.

## See also

- [Shapes tools](#shapes), [Pieces that snap together](#snapping), [Shape Builder](#shape-builder).
