# Plot tools

The **Plot** drop-down on the DeepCarve Tools toolbar (also in the DeepCarve menu) and the **Plot** tab of this docker. These make the drawing ready for the cutter (Ready to cut, Plot page, Marks) and export it. Exports and prints never change your drawing: they work on a temporary copy.

## The Plot tab

**Leave off the plot page**: select photos, notes and other objects that should not be plotted and click **Leave off**. **Put back** undoes it. The list shows everything left off on this page; click a row to select it. Joint lines, the proof info bar and the marks on the Thin lines, Open shapes and Overlaps layers are always left off and are not listed.

**Plot page**: the choices for the plot page (remembered, also used by the toolbar):
- **Add corner brackets** (was Add plot border): corner brackets around the plot, the same marks as **Plot > Corner brackets**.
- **Add alignment marks**: red ticks on each side.
- **Optimize for cutting**: overlapping pieces of the same color are welded into one cut line. Text stays text.
- **Convert thick outlines to shapes**: outlines thicker than the width shown become shapes, so the cutter follows both edges.

**Make plot page** (navy) makes it.

**Exports**: the exports folder, with **Open folder**.

The drop-down has no entry for the tab: open it in this docker (**DeepCarve > Show DeepCarve Tools docker**, then **Plot**).

## Ready to cut

**Gray design from outlines** turns a selected outline drawing (a DXF import, traced outlines) into the shop grayscale (see [Lines tools](#lines)). *Shift: cutting outline instead (thin black outline, no fill).*

**Make cuttable** turns the selection into solid shapes a cutter can follow. First, when the selection has effects, they are flattened for good: lenses, shadows, extrusions, bevels and see-through are taken off, blends and contours become plain shapes, and envelopes, distortions and perspective are kept as they look (as curves). Text stays text. Then pictures are traced, brush strokes are released, thick outlines (0.06 in or more) become shapes, parts are welded, tiny bits (under 0.09 in) and extra nodes are removed, and the shop grayscale is applied. One [[Ctrl+Z]]; a note lists what was taken off. *Ctrl: keep the original picture under the trace.* To only hide effects for a while, use **Effects > Hide effects** (see [Effects](#effects)).

## Plot page

**Make plot page** copies the selection to a new last page named "Plot". On the copy only: effects, shadows and pictures are removed, groups are taken apart, granite is cleared, and every shape gets no fill and a thin black outline (0.003 in). Objects left off are skipped, and so are the joint lines between granite pieces and the proof info bar (always). Text stays text. Your design page is not touched.

## Marks

Added beside the selection; the selected artwork is never deleted.

- **Alignment marks**: four red ticks around the selection. *Ctrl: change the tick length.*
- **Corner brackets**: four corner brackets around the selection. *Ctrl: change the length.*
- **Cutting outline**: no fill and a thin black outline on the selected shapes. *Ctrl: change the width.*

## Export

Files go to the exports folder (`Documents\DeepCarve\Exports`, a folder per kind), named after the drawing (`name.pdf`, `name-2.pdf` ...). A note says where the file went, with **Show file**.

- **Export PDF**: with something selected, only the selection, in its place on a page the size of the drawing's page; with nothing selected, the whole page (it asks first, unless that is turned off). Artwork bigger than the page goes on a temporary page that fits it, or is shrunk onto the page when *Shrink big artwork to the page* is on.
- **Export for Illustrator (AI)**: the selection, text as curves. With photos or granite it offers a gray copy.
- **Export plotter file (PLT)**: the selection, text as curves.
- **Export picture (JPEG)**: the selection as a JPEG 1920 pixels wide. *Ctrl: 1280 pixels.*
- **Open exports folder**: opens the exports folder in Windows.
- **Quick print**: asks how many copies and prints a copy scaled to 10 × 8 in.

## PDF settings

All PDF choices are on the one [Settings](#settings) page, under **Plot** (there is no separate PDF settings window):
- PDF margin, when the artwork is bigger than the page (0.5 in),
- PDF picture resolution for color and gray pictures (200 px/in),
- PDF black-and-white resolution (600 px/in, so thin black lines stay sharp),
- PDF JPEG quality (90%),
- PDF: text as curves (on: the PDF looks right on computers without the fonts),
- PDF: shrink big artwork to the page (off: the PDF page is made big enough instead),
- PDF: ask before exporting the whole page (on).

## Folder locations

Where DeepCarve saves and looks for files is set on the [Settings](#settings) page. Each folder is listed with the tools that use it. Leave a box empty (or press Reset) for the usual folder.

| Folder | Where in Settings | Used for |
|---|---|---|
| DeepCarve folder | Plot | Order drawings, new granites, paint palettes, inserts and exports, unless those have a folder of their own (Documents\DeepCarve) |
| Exports folder | Plot | PDF, Illustrator, plotter files and pictures |

The granite textures are read from the **Granite Textures** folder inside the DeepCarve folder (only read, never changed); Settings > Granite & finishes lists it as *Granite textures*. Order drawings are kept in the **Orders** folder inside the DeepCarve folder; drawings saved before the folder was changed are still found where they are.

## Proof

**Preview proof info bar**: shows or hides the [info bar](#info-bar) on the drawing, around the selection or the whole page.

## DeepCarve

- **Make proof**: opens the proof screen of the DeepCarve Orders docker with the selected artwork. See [Proofs](#proofs).
- **Size and area**: the selection's width × height and square feet. Prices are set in DeepCarve.

## Not timed

Plot pages and the tools of this drop-down are not counted by the [time tracker](#time-tracker), except **Gray design from outlines** and **Make cuttable** (design work, counted as before they moved here from Lines).

## Presets

Every length above is in [Settings](#settings) under Plot.
