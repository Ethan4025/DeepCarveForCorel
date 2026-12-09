# Engraving types, outline letters and the proof info bar

Added 2026-12-03. Tools in the **Lettering** drop-down, section **Engraving**, plus **Preview proof info bar** in the **Plot** drop-down, section **Proof** (all also in the DeepCarve menu).

Code: `src\DeepCarveForCorel\Tools\Engraving\` (`EngravingTypes.cs`, `EngravingOutline.cs`, `EngravingTools.cs`), `src\DeepCarveForCorel\Proofs\ProofInfoBar.cs` (with `ProofInfoBar.Table.cs`, `.Measure.cs` and `.Draw.cs`) and the export in `Proofs\ProofService.Export.cs`. User articles: `ui\help\engraving-types.md`, `ui\help\info-bar.md`.

## Engraving types

Tag `DeepCarveEngrave` holds the type. Built in: Skin cut, U sunk, V sunk, Dusted letter in polish, Polish letter in panel, Dusted outline letter, Polish outline letter. The shop's own types are the list `lettering.engrave-extras`, saved for the whole shop (in `DeepCarve shop settings.json` when a shop settings folder is set, else in this PC's `tools.json`; a PC's own older list is read while the shop file has none) (edited in the DeepCarve Settings docker under Engraving, one per line); they are tags only.

Matching finish shade (when *Also give it the matching finish shade* is ticked in Set engraving type): Skin cut, U sunk, V sunk = Lettering (cut) black (K100); Dusted letter in polish, Dusted and Dusted inlaid = Dusted shade (finish key 15, its own finish since 2026-12-06; it was the Steeled shade before); Polish letter in panel = Polished shade (`ToolKit.Shade`: blue or gray, setting `fills.finish-shades`). (The cut type names are kept in the `DeepCarveEngrave` tag. Renamed 2026-12-06, owner: Frost edge, Frosted, Outline frosted and Frost inlaid became Dusted edge, Dusted, Outline dusted and Dusted inlaid. Old tags are never rewritten: `EngravingTypes.Current` / `Canonical` read the old names as the new ones (also color table rules, order services on the proof and the last type used). The setting key `lettering.min-frost-edge` keeps its name and is the Dusted edge smallest size. Code uses the `EngravingTypes` constants for every cut-type name: `LetteringPresets`, `LetteringCheck.CutMins` and the advisor.)

| Id | Caption | Keys |
|---|---|---|
| `lettering.engrave-set` | Set engraving type | Choosing an outline type builds the outline letters |
| `lettering.outline-dusted` | Dusted outline letter | Ctrl: band width |
| `lettering.outline-polish` | Polish outline letter | Ctrl: band width. Shift: also make the panel the lettering sits in steeled |
| `lettering.outline-edit` | Edit Outlined Letters (was Edit outline letter words) | Run on an outline letter: shows and selects the original words (tag `DeepCarveOutlineEdit` remembers the type). Run again on the words: rebuilds |
| `lettering.engrave-show` | Show engraving types | Ctrl: also select the marked objects |
| `lettering.engrave-clear` | Clear engraving type | Outline letters go back to the original lettering. A type that only comes from the color table is not cleared |
| `lettering.engrave-by-color` | Engraving by fill color | Sets the type from the color table on the selection (whole page when nothing is selected) |

Each is one undo step.

## Engraving by fill color (added 2026-12-05)

Code: `Tools\Engraving\EngravingByColor.cs`. Shop-wide setting `engraving.by-color` (SettingDef Kind `colorRules`, section `engraving`), saved as `[{ color: { kind, ... }, type }]`:
- `finish` `{ k, name }`: k is the finish key (Lettering (cut) 100, Polished 30, Steeled 10, Dusted 15, Sawn 40, Rock Pitch 20, Starburst 50, White 0). Matches GrayK == k (GrayK reads the old gray and the blue shade of a finish as its key, see `FinishShades`), or a granite/finish tag whose finish has that key. Shown as "Polished shade", "Lettering (cut) black"; the swatch is the shade in use.
- `paint` `{ name }`: `FillsPaints.ExactColor(fill)` has that name.
- `cmyk` `{ c, m, y, k }`: within 1 (2 after converting the fill to CMYK); a K-only row also matches GrayK.
- `rgb` `{ hex }`: within 3 per channel after converting to RGB.
First matching row wins; the same color twice is refused on save; at most 60 rows. No rows = no cost anywhere.

User type vs color type: the table writes `DeepCarveEngrave` plus `DeepCarveEngraveBy` = `color`. `EngravingTypes.Set` (Set engraving type, outline tools) clears the marker, so that type is the user's and is never touched by the table. A user tag on a parent group also wins. A marked type is re-read live from the fill (`EngravingTypes.Of`), and an untagged leaf counts as its color's type in `EngravingTypes.Tagged` and `LetteringPlace.CutOf`.

Written by: `FillsActions.SetFinish` (finish picker), `FillsPaints.PaintSelection` (Paint tool), `LetteringRoleTools` (restyle and Add lettering), the tool above and the settings docker's Apply now (`engraveByColor.apply`). Read by: Check lettering size minimums and the cut-type advisor (`LetterText.Cut`), the proof info bar, Show engraving types, letter count. Skipped: granite pieces, stone shapes, outline letter parts, lot numbers, plot-omit shapes, joints, the info bar.

## Outline letters

The letters' outline (live text through a copy turned to curves) is offset inward by the band width (`lettering.outline-band`, 0.10 in, 0.01 to 1) with round corners, and the band is trimmed out of the whole letter. Dusted: band in the Dusted shade, inside in the Polished shade. Polish: band Polished, inside Dusted (the Shift panel stays steeled).

- The result is one group, named and tagged with the type, holding the band, the inside (`DeepCarveEngravePart`) and the original lettering, which stays editable, hidden at the back and tagged `DeepCarvePlot` = `omit`.
- Running the tool again on the group rebuilds it.
- Letters whose strokes are too thin for the offset become band only; the note counts them one by one ("Check thin letters: N letters or letter parts ...").
- If the trim fails, the inside is laid on top of the letter (it looks the same).
- Shift on Polish outline letter makes only a real panel steeled: one made by the Panels tool (`DeepCarvePanel`, not its cut-line outline) or an untagged closed shape inside a clearly larger shape, on any visible layer, groups included. Never a granite piece (`DeepCarvePiece`, `DeepCarveGranite` or a granite fill). No panel: nothing is repainted and a note says so.
- Plot files saved from the docker leave out shapes tagged `DeepCarvePlot` = `omit` or `DeepCarveEngravePart` = `letters`, also inside groups (the group's other parts are exported one by one).

## Proof info bar

A navy frame around the whole artwork plus an info bar, on a layer "DeepCarve proof info", every shape tagged `DeepCarveProofInfo` and `DeepCarvePlot` = `omit`, the bar one group.

- **Layout:** wide artwork, bar underneath: with the approval in the right column three columns (order 25 %, granite table 47 %, notes + approval 28 %); with the approval "Along the bottom" two columns (order + notes 30 %, table 70 %) above a full-width approval strip (heading and sentence at the left 36 %, the lines to sign side by side in the rest) and the footer sentence along the bottom edge beside the version. Tall artwork, one column on the right either way. Text grows with the artwork to print at about 9 pt on a letter page. Geist if installed, otherwise Arial.
- **Contents** (`ProofInfoBar.Gather`): order number, family name, organization, "Proof v# · date", designer (the signed-in account's name only, left off if it looks like an e-mail address), the granite table, overall rise (inches, feet-inches beside it), letters per piece (setting), notes (cut at 12 lines), the approval block, "DeepCarve for CorelDRAW <version>". Nothing in the table: "Order details not loaded".
- **Granite table** (owner, 2026-12-06; `ProofInfo.Table`, rows `GraniteRow`, built by `BuildTable`): navy header (`COLOR | SIZE (IN) · ITEM | FINISHING & SERVICES`, white bold at 0.72 of the text size), rows white / `#EAF2FB` in turn, columns 26 / 30 / 44 % of the table, cells wrapped, a thin rule under it. One row per piece of `PieceSurvey` (always surveyed now; `proofs.info-sizes` only decides measured vs order sizes and the rise), matched to the order item in two passes: first the same letters (`Norm`), then one name containing the other, closest in length first (so "Base" never takes "Sub Base"); one piece + one item left: paired; unmatched order items get rows with the order's size. Size: inches to 1/8 (`Inches`, `InchSize`: W × T × H, T from the drawing or else the order), joined with no-break spaces so `WrapWords` never splits or cuts a size (`FitWidth` shrinks it). Finishing: Shape Builder grid lines (`Faces` reads the raw multi-line `SbDraw.FinishesTag`, skips its first line "Tablet 24 × 8 × 24, Jet Black"; faces "Front: Polished" → "Polished (Front)", edges "Top Edge Serp Top 2", Polish" → "Serp Top – Polish (Top)" (size dropped), corners "Top / Left End Radius 3", Polished" → "Radius 3" – Polished (Top / Left End)", additions as written, " (billed)" dropped; a "Part, " prefix sends the line to the measured piece of that name, else the piece with the tag), then the item finish only when no line already contains it, item services, engraving types / paints / finish swatches on the piece and its riders (`EngravingOf`), each once (`Same`), "Type: colors" written "Type – colors". A cell shows at most 8 lines (7 + "+ N more (see order)", `FinishCell`); `GraniteRow.Finishing` keeps all. Engraving in the artwork on no piece (`Leftover`: compared by type, a paint keeps only colors no row lists): on the only row, else a last "Whole order" row (`WholeOrder`) when there are 2+ rows; with no rows, "Order details not loaded" with the engraving as plain lines under it. Color: the piece's granite tag, else the item's, else the order's only granite. The old `Granites` / `Pieces` / `Sizes` / `Engraving` / `Services` lists are still filled but no longer drawn.
- **Approval block** (`ProofInfoBarSettings`, one for the whole shop): `proofs.approval-heading` ("CUSTOMER APPROVAL"), `proofs.approval-sentence`, `proofs.approval-lines` (kind "list": a one-per-line list box on the Settings page, saved as a JSON list with `ToolSettings.Put`; text saved earlier is still read, one per line or separated by commas or "|"; starts ["Signature", "Date"]; at most 8; repeats kept, so Signature twice then Date gives two signature lines), `proofs.approval-footer` (small, scale 0.75, muted), `proofs.approval-place` (choice "Right column" / "Along the bottom"). Empty text: left off; no lines: no signature lines. Defaults are used while nothing is saved, so the bar is right before the settings are listed. `ProofInfoBarSettings.Settings()` gives the five `SettingDef`s; they are registered through `DesignCheckTools.Settings()` (so shop-wide: `ToolSettings.IsShared` shares catalog keys), and the Settings page's "Proof info bar" group lists them under the sub-heading "Customer approval".
- **Order data:** `WebBridge` calls `ProofInfoBar.Connect(client)` and `Remember(...)` after searchOrders, refreshOrders, getOrder and RecordProofAsync; submitProof passes the order to `ProofService.Save`.
- **Saving a proof** (setting `proofs.info-bar`, "Add info bar to proofs", on; Settings > Proofs): only for artwork from CorelDRAW, not a picked file. The bar is drawn once, the PDF and the `.upload.png` are exported from that drawing, then `doc.Undo(1)` removes it and `doc.Dirty` is put back, so no undo entry and no unsaved mark are left. All of it runs inside `OrderTimer.NotTimed()`. A previewed bar selected with the artwork is always left out, of proofs and plot files alike. If drawing fails, the proof is saved without it and the reason is logged.
- **Preview:** `plot.proof-info` (toolbar/menu) and the docker's **Info bar** button on the proof screen (`infoBar.preview` / `infoBar.hide`; leaving the proof screen hides it). Around the selection, or the whole page; on an order's drawing it uses that order and the next version. The preview layer is locked until the next toggle; export unlocks and relocks it. Removing deletes only tagged shapes, and the layer only when empty.
- **Never plotted:** `PlotDraw.AlwaysOff` (tag or layer). Public check: `ProofInfoBar.IsInfoBar(Shape)`.

## Not tried in CorelDRAW yet

The contour/trim geometry on real lettering, the info bar layout and baseline placement (also the granite table and the
approval strip, 2026-12-06; `docs\previews\proof-info-bar-preview.html` draws the same layout in a browser), and Geist detection.

## Added 2026-12-04

- 22 more built-in types after the first seven (ids and order of the first seven unchanged).
- Paint and leaf live in `DeepCarvePaint` (`EngravingTypes.PaintTypes`), looks (Bas-relief, etchings) in
  `DeepCarveLook`; `OnPage` is cut types only, `AllOnPage` / `LetteringOnPage` / `PaintsOnPage` / `LooksOnPage` for the rest.
  `Known` = built-in + paint types (Settings shows it as taken names). Show engraving types lists all three.
- The proof info bar shows paints with their colors (`PaintsIn`) and finish swatches (`FillsFinishes.In`).
