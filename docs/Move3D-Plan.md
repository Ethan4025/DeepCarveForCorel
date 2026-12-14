# Shape Builder 3D view: pan, move pieces, stretch faces

Owner request (2026-12-14): in the Shape Builder's 3D view, move the view with a scroll-wheel click and drag; click and
drag to move pieces and assemblies; click a face to get an arrow that stretches the piece in that direction, snapping
to 2" steps.

## Owner answers (2026-12-14)

1. **Scroll-wheel click and drag** pans the view in every direction (left/right and up/down), like CorelDRAW.
2. **Mouse buttons:** left-drag spins the view (as today). **Right-drag moves a piece.** Wheel still zooms.
3. **Joints and collisions:** "the pieces that are close to each other should always joint together and should not be
   able to collide with other pieces, including rock pitch it should have to sit above the surface and we can add a spot
   joint in order to make the connection tight."
   - A piece moved near another snaps against it (sits on it / butts against it). Pieces never overlap.
   - A piece on a rock-pitched surface rests on the HIGHEST point of the rock (it sits above the rock, not into it).
   - The gap that leaves is filled by a **spot joint** (setting pads) so the connection is tight; show it in 3D.
4. **Two modes**, a toggle (no names need to show; an icon toggle with a tooltip is fine):
   - **Free mode** ("C"): any piece can go anywhere, including off what it sits on.
   - **Set mode** ("A"): a piece slides on what it sits on (a die on its base, an assembly on the ground), snapping to
     2" steps and to centered / flush back / flush ends; pieces joint together and cannot collide.
5. **Stretching:** click a face, an arrow appears, drag it, size snaps to 2". Two settings check boxes:
   - **Auto scale** and **Center** both on: the piece grows equally both ways from its center AND pieces around it
     follow (e.g. the base grows with the die, keeping its margin).
   - **Auto scale** only: the opposite face stays put, and pieces around follow.
   - **Center** only: grows both ways, nothing else changes.
   - Neither: the opposite face stays put; nothing else changes.

## Notes

- Desktop tool, inside the CorelDRAW add-on's Shape Builder (ui/shapebuilder, sb-3d.js view, sb-place.js placing).
- Positions and sizes the user sets must save with the stone and carry to the face pages / Proof3D / exact 3D.
- Undo should step back a move or stretch.
- Click without dragging still picks a face for the finish panel (today's behaviour).
