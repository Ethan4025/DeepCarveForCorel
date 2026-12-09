# Lines tools

The **Lines** drop-down on the DeepCarve Tools toolbar (also in the DeepCarve menu). These tools work on
outlines, sandblast stencils and cutting files. All sizes are in inches (you can type 0.08, 1/8 or 2mm).
Each tool is **one Ctrl+Z**. Your ruler units are never changed.

Presets are on the one Settings page of the DeepCarve docker (Lines section). On tools marked "Ctrl: change ...", hold
**Ctrl** while clicking to type a new value. It is saved, then the tool runs. Cancel stops the tool and
changes nothing.

| Preset | Default | Used by |
|---|---|---|
| Stroke width | 0.01 in | Set stroke width |
| Stencil stroke width | 0.08 in | Stencil stroke width |
| Contour size (key `lines.bolder`) | 0.015 in | Contour (until it has been used once) |
| Small piece size | 0.1 in | Delete small pieces |
| Thickest line kept as a line | 0.06 in | Make cuttable vectors |
| Tiny bits removed | 0.09 in | Make cuttable vectors |
| Node reduction tolerance | 0.003 in | Reduce nodes, Make cuttable vectors |

**Shop grayscale** (used by several tools): pieces are filled black (K100). Counters (the holes inside
pieces) get the Steeled shade (`ToolKit.Shade(10)`: blue or gray) and sit in front of the piece around them. Lines that are not closed get a
thin black cutting outline (0.003 in) instead of a fill. Text is filled black and put on top.

---

## Width

### Set stroke width
(Was Set outline width.) Sets every selected stroke (outline) to the preset width. If none of the selected shapes has an outline, they get a
black outline of that width. Shapes inside groups are included.
- **Ctrl:** change the width.
- *Fixed:* The old add-on's dialog checked the wrong box and could save an empty value. Ours accepts
  only a length between 0.0005 and 1 in.

### Match stencil stroke width
Makes the artwork's strokes the width a sandblast stencil needs.
1. Draw a straight line across **one** stroke. Start and end it outside the stroke. Select the line.
2. Shift-select the artwork, then click the tool.
3. The stroke is measured along the line. The artwork is made thicker or thinner so its strokes match the
   preset. Then it gets the shop grayscale.

Text becomes curves. The measuring line is kept and left selected, so you can press Delete. A piece too
thin to shrink is left as it was, and you are told about it.
- **Ctrl:** change the stroke width.
- *Different:* if more than one line is selected, the straight two-node line is used. If the line doesn't
  cross a stroke, you get a clear message. Nothing is changed.

### Contour
(`lines.contour`, 2026-12-06; replaced Bolder and Thinner.) Asks for one size: a plain number grows the selected
shapes outward, a minus sign shrinks them inward. **Include holes** on: `Curve.Contour` on the whole curve (every
outline, a P's outside and its hole). Off: only the closed subpaths that lie inside no other closed subpath are
contoured; holes and open lines are put back unchanged (`LinesGeometry.Offset(s, by, outward, corner, holes)`).
**Corners**: Square (`cdrContourCornerMiteredOffsetBevel`, as before), Round, Bevel. Round end caps as before.
Text becomes curves. Lines, bitmaps, locked shapes and shapes on a locked layer are left alone. A piece too thin to
shrink is left as it was, and you are told. The toolbar tool and the DeepCarve window's Contour tab run the same code
(`LinesGeometry.ContourAll`, one corner mapper `ContourCorner`; since 2026-12-06 the toolbar also skips locked parts,
which before were counted as "could not be grown"; when only locked parts were selected, both say so).
- Starts with the last size, holes and corners (remembered on this PC: `lines.contour-last`, `lines.contour-holes`,
  `lines.contour-corner`, and the DeepCarve window's Keep the original `lines.contour-keep`, never in a shop setup), else the shop's **Contour size** (`lines.bolder`, 0.015) and Square.
- **Ctrl:** run with the last values without asking.
- The old ids `lines.bolder` and `lines.thinner` were hidden entries that opened Contour; they were removed 2026-12-06 (T1). The setting key `lines.bolder` (Contour size) stays.

## Gray design (Plot menu, section Ready to cut, since 2026-12-06)

### Gray design from outlines
Turns a selected outline panel into the shop grayscale. Use it for a DXF import or traced outlines. The
selection is ungrouped, combined and broken apart into pieces, then coloured. The result is left selected.
Lines that are not closed, and bitmaps, PowerClips or effects left as they were, are reported. PowerClips are
never combined, so their contents are kept.
- **Shift:** cutting outline instead: 0.003 in black outline, no fill, on every selected shape. Nothing is
  combined.

## Make cuttable (Plot menu, section Ready to cut, since 2026-12-06)

Ids unchanged (`lines.shop-grey`, `lines.vectorize`); both are still counted by the time tracker (the not-timed rule is now the `plot.` id prefix). When the selection has effects, Make cuttable first flattens them in the same undo step (`ExtrasEffects.FlattenForCut`, see `extras.md`; text stays text).

### Make cuttable
Turns the selection into solid shapes a cutter can follow:
- **bitmaps** are traced as line art, and white areas are dropped;
- **artistic media strokes** are released;
- **outlines** of the preset (0.06 in) or wider become shapes.

The parts are then welded together. Bits smaller than 0.09 in in both directions are removed. Nodes are
reduced (0.003 in), and the shop grayscale is applied. Thinner lines, text and PowerClips are left as they
were, and you are told how many.
- **Ctrl:** keep the original bitmap. The trace is placed on top of it.
- *Fixed:* The old add-on had a second Vectorize button that did nothing. It is gone.

## Strokes and nodes (Lines menu)

### Stroke to Shape
(Was Outline to shape; id `lines.outline-to-shape` unchanged.) Turns the selected strokes (outlines) into filled shapes.
- *Fixed:* The old add-on lost the original's fill. Ours keeps the fill as its own object, directly
  under the new outline shape.

### Remove extra nodes
Removes nodes the selected curves don't need. Each curve stays within the preset tolerance (0.003 in to start with; change it in Settings) of
its shape. Tells you how many nodes were removed. Text and plain rectangles or ellipses must be converted to
curves first.
- **Ctrl:** change the tolerance.

### Break up brush strokes
Breaks artistic media strokes into plain shapes and deletes the lines they were drawn along. The result is
left selected.
- *Renamed:* The old add-on called this "WeldArtisticMedia", but it never welded.

## Check

### Mark open lines
Finds every unclosed line in the selection, or on the page when nothing is selected. Each one gets a red
copy, with arrowheads at its ends, on a layer called **Open shapes**. That layer does not print, and your
working layer stays the active one. Tells you
how many it found. Running it again replaces the old marks. When you are done, delete the layer.
- *Fixed:* The old add-on recolored your artwork red. Ours never touches the artwork.

### Select open lines
Selects the unclosed curves (and open arcs) in the selection, or on the page when nothing is selected.

### Remove stacked duplicates
Deletes pieces that lie exactly on top of an identical piece (same outline, same fill, same outline
width and color). The front copy is kept. Pieces whose outlines
still cross another piece get a blue copy on a layer called **Overlaps**, which does not print. Tells you
how many of each.
- **Ctrl:** deep check, segment by segment. It also compares every part of every curve. A closed part that
  repeats another part of the same curve is removed (a closed part that matches a different shape is kept,
  because a knocked-out letter and the hole in its panel look exactly like that). So is a line whose every segment is drawn somewhere else (common in DXF
  files).
- *Fixed:* The old add-on combined the whole selection first, which gave everything one fill and removed
  the groups. Ours keeps groups, fills and stacking order.

## Clean up

### Delete small pieces
Finds the pieces smaller than the preset (0.1 in to start with; change it in Settings) in **both** width and height. Then:
1. It selects them so you can see them.
2. It asks, for example "Delete 14 pieces smaller than 0.1 in?". Click **Delete** to delete them, or
   Cancel to leave them (they stay selected).

It works on the selection. When nothing is selected, it asks before looking at the whole page (unlocked,
visible layers only). Text is never deleted. If some pieces look like dots, you are warned that they may be
i-dots or periods in lettering that was turned into curves.
- **Ctrl:** change the size.
- *Fixed:* The old add-on deleted from the whole page with no question and could remove i-dots and
  periods.

### Repair DXF import
Works on the current page, after asking:
1. Merges its unlocked, visible layers into one. Locked or hidden layers are left as they were, and you are
   told.
2. Combines the lines and joins their ends into closed shapes, using gaps of 0.01 in, then 0.1 in, then 1 in.
3. Closes pieces drawn with a shared edge (CAD and EGA drawings: a base or wing whose ends stop on the die's side).
   For each line still open it takes CorelDRAW's boundary (as Smart Fill makes it) on both sides of each segment,
   keeps the areas only those lines enclose, and replaces the line when every segment borders one. A line that
   hangs in the air stays open. Tested on EGA-713 and B-1753 (2026-12-04).
4. Applies the shop grayscale.

Tells you how many closed shapes it made and how many lines are still open.
- *Different:* in a file with several pages, it says that only this page is repaired. Run it on each page
  in turn. The old add-on said nothing and only worked well on single-page files.

### Knock out lettering

*Removed 2026-12-06 (owner, toolbar round 2):* `lines.knockout` and `LinesKnockout.cs`.

## Added 2026-12-03

- **Check for blastable lines** (`lines.blast-check`, section Check) and **Hide effects / Show effects** (Effects menu; replaced Remove effects): see `extras.md`. Preset `lines.blast-min` (Thinnest blastable line, 0.08 in; until set, the check follows `lines.stencil`).
- The "Thin lines" mark layer is never plotted (`PlotDraw.NonArtLayers`).
