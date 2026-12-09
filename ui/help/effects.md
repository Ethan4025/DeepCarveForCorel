# Effects tools

The **Effects** drop-down on the DeepCarve Tools toolbar (also in the DeepCarve menu). Each tool is one [[Ctrl+Z]].

**Chisel bevel (V-cut look)**: makes text and black shapes look V-cut.

**Remove bevels**: takes every bevel off the selection, or off the whole page when nothing is selected: CorelDRAW bevel effects, the V-cut look of **Chisel bevel**, and any bevel parts left behind. The lettering and shapes stay as they are. If there is no bevel, it says so and changes nothing.

## Hide effects / Show effects

One entry whose name tells you what it will do for the drawing in front of you.

**Hide effects** takes these off every page of the drawing, so you see the bare artwork:
- drop shadows and inner shadows,
- the V-cut look of **Chisel bevel** (and of V sunk lettering),
- plain (even) see-through.

Each object remembers exactly what was taken off it. The entry then reads **Show effects**, which puts every effect back on the same object with the same settings. The drawing remembers this when it is saved and opened again. Objects with hidden effects pasted from another drawing are noticed too: the entry then reads **Show effects** the next time you open the menu.

**Undo:** Ctrl+Z after Hide or Show takes the effects off or puts them on again, but the entry's name may then be out of step. The next click sets it right: if an Undo put the effects back, it says they are already showing; if effects that Show had put back are gone (an Undo, or you deleted them by hand, even days later), it says how many shadows or bevels are gone and asks: **Leave them off** (the first button: they are forgotten and the effects still showing are hidden) or **Put them back**. If some effects cannot be put back, Show asks whether to keep them for next time or forget them.

**Remove bevels** and **Make cuttable** also forget the hidden effects of the shapes they change, so Show effects does not bring back bevels you removed or shadows on cut-ready shapes.

Left as they are, because they cannot be put back exactly: lenses, CorelDRAW's own Bevel effect, other extrusions, graded, pattern and texture see-through, and frozen see-through. Blends, contours, envelopes and text are never touched. Locked objects, and effects on hidden or locked layers, are skipped (the note says how many).

To get artwork ready to cut, use **Plot > Make cuttable**: it flattens the effects of the selection for good before it makes the cut shapes (see [Plot tools](#plot-tools)).
