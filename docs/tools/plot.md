# Plot tools

The **Plot** drop-down of the DeepCarve Tools toolbar (also in the DeepCarve menu), and the **Plot** tab of the DeepCarve Tools docker.
Code: `src\DeepCarveForCorel\Tools\Plot\` and `ui\tools\plot.js`.

All sizes are in inches. Every change to the drawing is one Ctrl+Z. Exports, prints and the size note never
change the drawing: when they need changed shapes (text as curves, scaling, a bigger page) they work on a
temporary copy in a temporary document that is closed afterwards. Files go to `Documents\DeepCarve\Exports\...`
with numbered names (`name.pdf`, `name-2.pdf`, ...), named after the drawing in full ("Untitled-1" stays "Untitled-1").

## Plot tab

The **Plot** tab of the DeepCarve Tools docker (there is no drop-down entry for it any more; the old "Plot panel…" item was removed on 2026-12-03):

- **Leave off the plot page.** Select objects (photos, notes, ...) and click **Leave off**; **Put back** undoes it.
  The list shows every tagged object on the page; click one to select it, or **Put back** on its row.
  Tags are kept in the drawing (`DeepCarvePlot` = `omit`). Objects tagged by the old design add-on (its `PlotPage`
  property) count as tagged too and show "older tag"; putting one back marks it `keep` (the old
  property itself is never changed).
- **Plot page.** Makes the plot page (below) with these options, which are remembered and also used by the toolbar:
  - **Add corner brackets** (was Add plot border): corner brackets around the plot.
  - **Add alignment marks**: red ticks on each side.
  - **Optimize for cutting**: overlapping pieces that had the same color are welded into one cut line (text stays text).
  - **Convert thick outlines to shapes**, thicker than the value shown (preset `plot.convert-min`, 0.003 in).
- **Exports**: the exports folder, with **Open**.

*Different from the old design add-on:* its Add Plot Border, Add Alignment Marks and Optimize for Cutting boxes did
nothing. Ours work.

## Plot page

**Make plot page** copies the selection to a new **last** page named "Plot" ("Plot 2", ... when taken). On the copies only:
shadows, bevels, lenses, extrusions and transparency are removed; blends and contours become plain shapes; pictures
are removed, also inside PowerClips; everything is ungrouped; granite tags are cleared;
every shape gets no fill and a black outline (preset `plot.outline`, 0.003 in). Tagged objects are
left off. Text stays text. The plot page is sized to the result plus 0.5 in and shown. The design page is not touched.

*Removed 2026-12-06 (owner, toolbar round 2):* Make plot page with die marks (`plot.page-die`), the Ctrl die-marks option of Make plot page, `PlotOptions.DieMarks` and `PlotPageMaker.DieMarks`.

Always left off, whatever their tag says (`PlotDraw.AlwaysOff`): granite-piece joint lines (`DeepCarveJoint`), the proof info bar (`DeepCarveProofInfo`) and anything on the "Joint lines", "DeepCarve proof info" or "Thin lines" layers. These are not counted or listed as left-off items. Plot tools never count as design time (`ToolCatalog.Run` holds `OrderTimer.NotTimed()` for every `plot.*` tool). Gray design from outlines and Make cuttable (`lines.shop-grey`, `lines.vectorize`) sit in the Plot menu's first section, **Ready to cut**, since 2026-12-06 (see `lines.md`) and are still timed.
- A note appears only when something was left off.

## Marks

These add marks beside the selection; the selected artwork is never deleted. (Box around lettering line, `plot.inscription` with its preset `plot.inscription-margin` and `PlotMarks.Inscription`, was removed on 2026-12-06. Weed border, `plot.weed` with its preset `plot.weed-margin` and `PlotMarks.Weed`, was removed in toolbar round 3 on 2026-12-06; a saved `plot.weed-margin` value is ignored.)

| Tool | What it does | Ctrl |
|---|---|---|
| **Alignment marks** | Four red ticks (`plot.mark-length` 0.5 in) starting `plot.mark-gap` (0.125 in) outside the selection, grouped with it. | change the tick length |
| **Corner brackets** | Four corner brackets around the selection. | change the bracket length |
| **Cutting outline** | No fill and a 0.003 in black outline on the selected shapes (inside groups too; pictures skipped). | change the stroke width |

*Different from the old design add-on:* its plot border **deleted the selection**; ours keeps it.

## Export

| Tool | What it does | Keys |
|---|---|---|
| **Export PDF** | With something selected, only the selection, at its place on a page the size of the drawing's page. With nothing selected it asks "Export the whole page?" first (`plot.pdf-ask-empty`, on). If the artwork is bigger than the page, a temporary copy on a page that fits the artwork (plus `plot.pdf-margin`, 0.5 in) is exported, or, with `plot.pdf-shrink` on, the copy is scaled down onto the page. Color and gray pictures at `plot.pdf-dpi` (200 px/in), black-and-white pictures at `plot.pdf-mono-dpi` (600 px/in), text as curves (`plot.pdf-text-curves`, on), JPEG quality `plot.pdf-jpeg-quality` (90 %). The drawing is never changed, and the document's own PDF settings are put back afterwards. To `Exports\PDF`. | none |
| **Export for Illustrator (AI)** | The selection to `Exports\AI`, text as curves on a temporary copy. If it has photos or granite fills it offers a grayscale copy (granite plain gray, photos left out) instead of refusing. | |
| **Export plotter file (PLT)** | HPGL of the selection (text as curves, temporary copy) to `Exports\PLT`. | |
| **Export picture (JPEG)** | The selection as a JPEG `plot.picture-width` (1920) pixels wide, quality 90 %, to `Exports\Pictures`. | **Ctrl**: 1280 pixels. |
| **Open exports folder** | Opens the exports folder in Windows. | |
| **Quick print** | Asks how many copies, scales a temporary copy to fit `plot.print-width` × `plot.print-height` (10 × 8 in), prints it to the default printer at 300 dpi, and throws the copy away. Cancel stops quietly. | |

After an export a note says where the file went, with **Show file**.

**PDF settings are on the one Settings page only** (Settings > Plot): margin, picture resolution, black-and-white resolution, JPEG quality, and the three switches (text as curves, shrink to page, ask before the whole page). Export PDF's old **Shift** (PDF settings window) and **Ctrl** (open the PDF folder) variants and the "PDF settings…" entry were removed on 2026-12-03. `PlotExport.PdfSettings()` is no longer called.

*Different from the old design add-on:* PDF export **never enlarges or moves the page** (the old add-on changed the page
for good); names are never cut short ("Untitled-1" was "Untitl"); the PLT export no longer resizes the page or
overwrites old files; the JPEG quality is actually applied; the AI export offers a grayscale copy instead of
refusing; canceling Quick print no longer crashes; everything goes to `Documents\DeepCarve\Exports` instead of
the old add-on's folders.

## Folder locations

The folders are settings in `tools.json` (`ToolPaths` in `Tools\ToolPaths.cs`, edited through `ExtrasSettings`); an empty value keeps the default. They show on the Settings page with the group that uses them:

| Key | Settings section | Default | Used for |
|---|---|---|---|
| `paths.deepcarve` | Plot | `Documents\DeepCarve` | New granites, stains, inserts and exports (unless those have a folder of their own) |
| `paths.exports` | Plot | `<DeepCarve folder>\Exports` | PDF, AI, PLT and picture exports |

The granite textures are always read from `<DeepCarve folder>\Granite Textures` (`ToolPaths.Own("Granite Textures")` / `OwnPath`, read only, never created; listed on the Settings page under Granite & finishes as "Granite textures", Read only or Not found). The interim "Folder locations…" tool (`plot.folders`) was removed again in the same round, so the Settings page is the only place. Order drawings follow the DeepCarve folder too (`ArtboardService.Root` = `<DeepCarve folder>\Orders`; drawings already in `Documents\DeepCarve\Orders` are still found there), and the Tools docker maps `dclib.local` again when the folder changes.

## Proof

- **Preview proof info bar** (`plot.proof-info`, section Proof; code in `Tools\Engraving\EngravingTools.cs` and `Proofs\ProofInfoBar.cs`): shows or hides the proof info bar around the selection, or the whole page. See `docs\tools\engraving.md`.

## DeepCarve

- **Make proof**: opens the DeepCarve docker's proof screen with the selected artwork (`DeepCarveCommands.Run("proof")`),
  which saves and uploads proofs. Replaces the old add-on's Quick E-mail (Temp folder / Outlook) and proof JPEG export.
- **Size and area**: the selection's width × height (inches and feet) and square feet of its bounding box. No
  prices: prices are set in DeepCarve. Replaces the old add-on's Pricing button and pricing macros (their price
  bands jumped at the band edges and the laser minimum was wrong).

## Presets (Settings page, Plot)

`plot.outline` 0.003 in · `plot.convert-min` 0.003 in · `plot.mark-length` 0.5 in · `plot.mark-gap` 0.125 in ·
`plot.picture-width` 1920 px · `plot.print-width` 10 in ·
`plot.print-height` 8 in · `plot.pdf-margin` 0.5 in · `plot.pdf-dpi` 200 px/in · `plot.pdf-mono-dpi` 600 px/in ·
`plot.pdf-jpeg-quality` 90 %.
On/off (also on the Settings page): `plot.pdf-text-curves` (on), `plot.pdf-shrink` (off), `plot.pdf-ask-empty` (on).
Also kept in `tools.json`: `plot.panel` (the Plot tab's check boxes).
