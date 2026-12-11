# Granite tools (first called Fills)

The **Granite** drop-down (named Fills until 2026-12-03; tool ids keep `fills.*`) and two tabs of the DeepCarve Tools docker (**Granite**, and **Finishes & colors** since 2026-12-05) turn a shop-grayscale design into a granite picture and back.

## The finish key and the finish shades

Each shape's finish comes from its flat shade. The finish KEY is the old gray number (K): it is what tags (`DeepCarveGranite` k, panel rings, paint `was`), the color table rules and `FillsFinish.FromK` / `K` keep. The COLOR a finish is drawn with comes from one table, `FinishShades` (Tools\Fills\FillsLibrary.cs), owner's decision 2026-12-06 (docs\Later.md item 71): muted blue grays in the navy family (hue 217, about 22% saturation), the same light-to-dark order and about the same lightness as the grays, so black lettering stands out the same. The old gray table is kept beside it; the shop setting **Finish shades** (`fills.finish-shades`, Blue / Gray, Blue to start with) picks which one new fills use. Every reader (`ToolKit.GrayK`, so `FillsGranite.FillK`, `ShapeK`, `FinishOf`, `PanelsSwap`, the color table, stencils) knows BOTH tables, so old gray drawings and blue ones read the same whatever the setting. Writers use `ToolKit.Shade(key)` (a finish key gives its shade; 100 and 0 stay black and white); `ToolKit.Gray(k)` stays for grays that are not finishes (extrude shading, joint lines, plot export).

Notes (review 2026-12-06): the blue shades are read in CMYK only (an RGB look-alike is no finish; DeepCarve always writes them in CMYK). An old drawing's plain-gray stain (Gray K50, Dark Gray K80 ...) stays a plain K gray (`GrayTo(s, k, plainGray: true)`; `FillsGranite.PlainShapeK` / `ToolKit.PlainGrayK` never take a blue shade for one, though the Starburst shade has key 50 like the old "Gray" stain). To grayscale and gray-on-save never repaint a shape that already shows its finish in the other table (no silent recolor of old drawings); the finish picker does (`ToolKit.ShadeInUse`), as the user asked for that finish. Take the paint off / No finish swatch give the finish's shade in use (the mark keeps the key, not the exact color). The plot page welds a finish as one color whichever table drew it (`PlotPage.ColourKey`). A color-table row of kind rgb holding a neutral gray (#B3B3B3 ...) matches by key too, like K-only cmyk rows. `FinishShades.SelfTest` runs with the build check (through `PieceRoles.SelfTest`).

| Key | Blue shade (CMYK, screen) | Old gray | Finish | How it is filled |
|---|---|---|---|---|
| 100 | black K100 | K100 | Lettering (cut) (`GraniteFinish.Lettering`; old tags "Stain1") | Stays black; a remembered paint comes back (lettering, V-cut) |
| 0 | white K0 | K0 | White (`GraniteFinish.White`; old tags "Stain2") | Stays white |
| 50 | C37 M22 Y0 K39, #62799C | K50 | Starburst | `Starburst.fil`, one picture stretched over the shape |
| 40 | C25 M15 Y0 K31, #8496B0 | K40 | Sawn (enum `Rough`) | `Frost.fil`, tiled at the granite's size (owner, 2026-12-10; before: `Rough.fil`) |
| 30 | C17 M10 Y0 K24, #A1AEC2 | K30 | Polished (enum `Polish`) | `Polish.fil`, tiled |
| 20 | C10 M6 Y0 K16, #C1C9D6 | K20 | Rock Pitch (enum `Pitched`) | on a base piece (`FillsFinish.IsBaseRole`: Base, Sub-base, a columbarium's base part) `Horizontal.fil` on a wide shape, `Vertical.fil` otherwise, stretched; on every other piece `Rough.fil`, one picture covering the face in its own proportion (`FillsFinish.Covered` / `StretchSize`) (owner, 2026-12-10) |
| 15 | C20 M8 Y0 K8, #BCD8EB | K15 | Dusted (enum `Dusted`, added 2026-12-06: its own finish for dusted lettering, owner) | none of its own: shows the Steeled picture (`FillsFinish.Picture`), tiled |
| 10 | C6 M3 Y0 K8, #DDE4EB | K10 | Steeled (enum `Frost`) | `Steeled.fil` made by `FillsSteeled` from `Frost.fil` (+ a trace of `Polish.fil` and a fine grain; a little brighter than Sawn), kept in `Documents\DeepCarve\Granite Fills\Steeled\{gt\|dc}\<folder>\` with `Steeled.txt` (what it was made from), tiled; `Frost.fil` if it cannot be made (owner, 2026-12-10). A granite with only `Polish.fil` (the Gemstone granites) takes it from the `Frost.fil` of a granite of the same name or its twin first (`SbGranites.Resolve`, `FillsSteeled.HasFrost`; review 2026-12-10), from its own `Polish.fil` only when none has one |

Dusted sits between Steeled and Polished in lightness and is told apart from Steeled and Rock Pitch by being a clearer pale blue (the self-test keeps it at least 25 RGB steps from every other shade). It is left out of the light-to-dark ladder test; in the gray table it is K15, close to K10 and K20. A granite tag saying `Dusted` on a `Steeled.fil` (or, from before 2026-12-10, a `Frost.fil`) picture is in step (`FillsGranite.Trust`, `FillsFinish.Fits`: a picture read by its meaning now or before 2026-12-10); a picture with no tag reads back as Steeled. `Granite.Missing` never lists Dusted. The finish picker (`FillsFinish.Picker`), the window's finish tiles and the color table's finish list include Dusted.

People see the finish name ("Polished shade", `FillsFinish.ShadeWords`), never "K30" or "30% gray" for a finish (this also settles the K-number / % gray mix of item 71). The docker's finish dots, the color table swatches and the Shape Builder's flat faces get the shade's hex from C# (`hex` next to `k`). A preview of both tables: docs\previews\finish-shades-preview.html.

Finish words (owner, 2026-12-05): every tool, swatch, tooltip, message and help page shows the Shape Builder's words, Polished, Steeled, Sawn, Rock Pitch and Starburst (`FillsFinish.Words` / `Label` / `GrayWords`). Only the words changed: the enum names, the `DeepCarveGranite` tag's `Finish` (still written as `Polish`, `Frost`, `Rough`, `Pitched`, `Starburst`), the tool ids, settings keys, gray values and the library file names stay as they were. `FillsFinish.Parse` reads both the old words (Polish, Frost, Rough, Rock pitch, Pitched; "dusted" is the Dusted finish since 2026-12-06, it read as Frost before) and the new ones (Polished, Steeled, Sawn, Rock Pitch), so older drawings still work. Starburst is read only from "starburst" or a plain "star" (not a word that merely contains it, such as "mustard"); a plain "rock" reads as Rock Pitch (it read as Rough before 2026-12-05), as the Shape Builder means it.

Left alone: shapes in any other color (anything with C, M or Y that is not one of the blue shades); bevel and drop-shadow parts; black or white shapes with transparency; anything on a layer named **Notes**. Other colors are never converted to CMYK.

Each filled shape remembers its granite in the tag `DeepCarveGranite` (granite, finish, gray, remembered paint, tile placement; old drawings may also carry `stain`, read only). The drawing gets `DeepCarveGranite = Yes` while anything is tagged.

## Tools

The old "Granite panel…" / "Pick a granite…" entry was removed on 2026-12-03: the Granite tab is the granite picker's one place.

**Apply the last granite** puts the granite you used last on the selection (see "Granite click on any shape" below). With nothing selected it asks, then does the whole page's granite grays only (setting).

**Granite click on any shape** (owner's report 2026-12-05: "when I have one selected and click on a swatch it should turn it into a granite piece"). Every granite click (Granite tab tile, favorites, library, Apply, Apply last granite) goes through `FillsActions.Apply`. With a selection: the parts are `FillsGranite.PickerParts(FillsSpecial.TopLevel(sel))` (into groups and PowerClips; not Notes, bitmaps, no-fill shapes such as margin guides and outlines, hidden outline-letter words; locked shapes counted). Shapes that already are granite (`FillsGranite.TakesGranite`: finish gray, lettering K100 / white K0, library picture, a tag the fill still goes with) are taken from `FillsGranite.Parts` of the selection with the selection unlocked and locked again (`UnlockAll` / `Relock`, like the whole page), and go to `FillsGranite.Apply` as before (lettering keeps its paint). The rest are turned into granite only when the selection holds **no stone part** (`FillsGranite.IsStonePart`: a granite shape with a finish shade (keys 10-50, gray or blue) or a granite picture, not lettering or white): then `FillsGranite.MakeGranite` uses the finish picker's one-shape work (`FinishOne`, shared with `SetFinish`) with the clicked granite in the shape's own finish: its tag's finish (a finish since colored over), else the face page's finish for a Shape Builder face (`SbFaces.FaceFinish`, from the page mark's finish and look), else Polished. A selection that holds a stone part is a granite swap (the whole memorial selected): artwork, an emblem or colored text in it is left alone and counted as skipped, as before; the note says to select one by itself. Never turned into granite by a granite click (`FillsGranite.KeepsOwn`, counted as skipped): paint or leaf (`FillsPaints.PaintOwner`), finish swatches (`FillsFinishes.Of`), any shape with transparency; also black cut lettering and locked shapes. A text whose letters all have their own color becomes one fill. Log: "tools: granite KEY on N shapes, C turned into granite, S skipped (P painted, finish swatch or see-through), L locked, M missing finish"; note: "Mocha on 3 shapes (2 turned into granite pieces)." plus missing and locked lines. The whole-page mode (nothing selected) is unchanged: only granite grays.

**Shape Builder face pages** come in as granite pieces (`SbFaces.Lay` calls `SbDraw.FillPiece`, bridge 3.9): the face outline has the stone's granite in the face's finish and a `DeepCarveGranite` tag, so every tool here treats it as granite. Save Designed Faces, which grayed the face pieces for its SVG export (`Grey` / `Restore`), was taken out on 2026-12-06.

**Palette colors on face pages** (2026-12-05, owner: "it does not allow me to put a color fill into them"). Nothing in DeepCarve reverts or blocks fills: `DocumentEvents` hooks no ShapeChange, the only ShapeChange hook (`OrderTimer`) only updates the timer, and `Pieces` / `PanelsLineWidth` act on move, transform, create and delete. The cause was how the face SVG came in: the outline was three groups deep (file group > face group > unnamed engravable group), next to CorelDRAW's empty placeholders (type 0, `cdrNoShape`, from the SVG's `<desc>` and `<title>`s and an empty non-engravable group) and two unfilled margin curves; a click picked the outer group or a placeholder, which a palette color can't fill. `SbFaces` now takes the wrapper groups apart, deletes placeholders and empty groups and locks the margins, so a click selects the face outline itself. When no granite has been picked yet it opens the Granite tab and says so (the old Ctrl variant was removed).

**Which granite?** shows the granite, finish and paint of the one selected shape, e.g. "Bahama Blue — Polished".

**Set Grayscale** (`fills.to-grey`, was Granite to grayscale; same name in the Granite tab since round 2, was To grayscale there) grays the granite on every page and makes the lettering black. Each shape remembers its granite and where its tiles were. Locked shapes and layers are unlocked, changed and locked again. A granite shape you have since coloured or re-grayed by hand keeps its color.

A tagged shape you give another finish shade (say Polished changed to Starburst, gray or blue) takes the finish of its new shade the next time granite is applied.

**Bring back granite** (`fills.restore`; same name in the tab, was Bring back there) puts the remembered granite back on every page, with the tiles where they were. It lists what it could not do, e.g. "No Sawn finish for Absolute Black: 3 shapes left gray."

**Forget granite** (`fills.forget`; same name in the tab, was Forget there) removes DeepCarve's granite tags from the selected shapes. Their color stays the same. It asks first (setting).

**Black-and-white copy** makes a new page called "Black and white" after the current page. On it, every fill that isn't black becomes white, for fax and copier. The original page is not changed. The copy forgets its granite, and granite never comes back on "Black and white" pages.

**Tile a sample into a shape**: select a small sample and the shape to fill. The sample is repeated inside the shape as a PowerClip, starting at its top-left corner. The smaller of the two is the sample. The sample stays where it was. It stops if more than 2,500 copies would be needed, or if the shape to fill is a group.

**Add a granite** (`fills.new-granite`)
1. First click: a new drawing with six named boxes: Polished, Steeled, Sawn, Starburst, Rock Pitch across and Rock Pitch down (shape names stay "Granite Polish", "Granite Frost", "Granite Rough", "Granite Starburst", "Granite Pitched across", "Granite Pitched down"). Short instructions are on a "Notes" layer. Dusted has no box: it uses the Steeled picture (the Steeled label says so).
2. Put the granite picture into each box (PowerClip it, or give the box a picture fill). Size the Polished box to one tile.
3. Click again with that drawing open. Type a name and, if you like, search words, and pick a **Color group** ("Worked out from the picture", one of the built-in color families or one of the shop's own groups). A chosen group is saved with `FillsColors.Set` after the granite is found again in the library (own folder); if that fails the note says so. Since 2026-12-06 this is the one "Add a granite" button (also in Settings > Granite, without the ellipsis).

Each filled box is saved as a JPEG `.fil` at the **New granite resolution** preset (default 150 px/in). The thumbnail is saved as `Thumbnail.png` and the settings as `Fill.settings` (`Name|Size|Search words`). Size is the width of the Polished box. Everything goes into `Documents\DeepCarve\Granite Fills\Fills\<NameWithoutSpaces>\`. Replacing one of our own granites keeps its search words. `|`, `"` and `\` are removed from names and words. Empty boxes are skipped and listed.

## Granite tab

- **Favorites**: right-click → Unfavorite; drag to reorder. The slider (24–130 px) sizes both grids. Favorites are kept in `tools.json` by granite key. A renamed or deleted granite is just skipped.
- **Library**: click to put it on the selection. Right-click → Favorite. Search matches the name, the search words and the size, so "12" finds every 12-inch granite. The tooltip names the color and any missing finishes.
- **Library by color** (2026-12-05): below Favorites the library is an accordion, one section per color: Black, Gray, White, Pink, Red, Brown, Gold & tan, Blue, Green, Multi & other (`FillsColors.Families`). A color with no granites (or no search matches) is left out. Each header is a `<button aria-expanded>` with the color dot, name and count; a section's tiles are built only when it opens. The open sections are remembered per PC (`ToolSettings.RememberText("fills.open-colors")`, tab action `open-colors` {ids}); a PC that never chose opens the color of the last granite used. While searching, every color with a match shows open (not remembered); clearing the search goes back to the saved sections.
- **A granite's color** (`Tools\Fills\FillsColors.cs`), first that applies: (1) the shop's choice; (2) the Gemstone list's `family` in `ui\shapebuilder\granites\index.json`, matched by folder or name with HD, UHD, New, FM and metalcraft left out ("Grey" becomes Gray); (3) a color word in the name (Red, Rose, Pink, Black, Ebony, Mahogany, Bronze, Silver…); (4) the picture (`Thumbnail.png`, else `Polish.fil`, shrunk to 64 px): very dark is Black; little color is Black, Gray or White by lightness; warm is Pink when light, Red when strong, else Brown; then Gold, Green and Blue by hue. Picture results are cached in `Documents\DeepCarve\Granite Fills\granite-colors-cache.json` and redone only when the picture changes (or `GuessVersion` is bumped). Nothing is written into the Granite textures folder.
- **Color group**: right-click a tile (or its ⋯ button, or the menu key / Shift+F10) → Color group → a color, or **Back to … (worked out)**. Tab action `color` {key, color} (null or "auto" clears). Saved shop-wide in `Granite Fills\granite-colors.json` via `ToolSettings.ShopFile` (shop settings folder when set, else `Documents\DeepCarve\Granite Fills`), read each time it is used. `state` sends each granite's `color`, `colorBy` (shop, list, name or picture) and `colorAuto`, plus the open sections.
- **The shop's own color groups** (2026-12-05): **New color group** at the bottom of the Color group list opens a small window (name, dot color from ten swatches or an `<input type=color>`); tab action `group-new` {name, dot, key} makes the group and moves that granite into it. Name: trimmed (runs of spaces become one), required, at most `FillsColors.MaxName` (30, `state.maxGroupName`), unique ignoring case against the built-in labels and ids and the other groups (checked on the page, and again in C# while the file is held). Dot: `#rrggbb` (anything else refused; missing = gray). **Rename or remove groups** (in the same list once a group exists) or the ⋯ beside a group header: `group-edit` {id, name, dot} and `group-remove` {id} (the page confirms first; its granites' shop choices are dropped, so they go back to their worked-out color). Built-in colors refuse both.
  - File: the groups live in the same `granite-colors.json`, under `"groups": [{ "id": "g3f9a1c2e", "label": "Blue Pearl", "dot": "#3e5c86" }]` in the order made; a granite in a group has the group's id under `"colors"`, so a rename keeps it there. Every change is read-change-write on the open file held alone (`EditShop`); before writing it copies the last good text to `granite-colors.json.bak`, and `ReadShop` / `EditShop` fall back to that copy when the file does not parse (a save cut off partway), so the next save mends it. `ReadShop` waits up to ~2.5 s while another PC holds the file; when it still can't read, `TryCustom` says so (open-colors then keeps ids that look like shop groups), and `State` takes the granites and the group list from one read (`For(all, out groups)`); keys this version doesn't know (in the file or in a group) are kept. Old files (no `groups`) load as before; an older DeepCarve reading a newer file ignores `groups` and treats granites in a group as unknown, so it works their color out again. A group whose id is a built-in color, has no name or repeats an earlier id is skipped; a granite pointing at a missing group gets its worked-out color.
  - `state.colors` is the built-in colors (`custom: false`) then the shop's groups (`custom: true`, `dot`). The page shows a group even with no granites ("No granites yet"), except while searching; a new group starts open (saved in `open-colors`, which now accepts group ids too). Names only ever go into the page as text (`DCT.h`), never as HTML. A granite whose color the page doesn't know falls back to Multi & other, never to a shop group.
- (The finish picker and the Paint colors moved to the **Finishes & colors** tab on 2026-12-05, below.)
- **This drawing**: Set Grayscale, Bring back granite, Which granite?, Forget granite (the drop-down's names since round 2), and **Granite per piece** (runs `fills.per-piece` through the tab action `tool` {id}). The drop-down uses the same words, adding the noun where it stands alone (tech debt 71): section This drawing with Set Grayscale, Bring back granite, Forget granite. Which granite? and Granite per piece are on the tabs only since 2026-12-06 (`fills.per-piece` is hidden, Group null); Add a granite is in the drop-down's More section.
- **Settings** (moved to the one Settings page in the DeepCarve docker, Granite section; the tab has a "Granite settings" link):
  - ask before using the whole page when nothing is selected;
  - offer to save in grayscale;
  - bring the granite back after saving;
  - offer to bring the granite back on open;
  - ask before forgetting.

  The panel also lists both library folders: Granite textures (`Documents\DeepCarve\Granite Textures`, read only) and DeepCarve's own Granite Fills (saves here). It has **Add a granite** and **Reload library**.

## Finishes & colors tab

Tab id `finishes` (aliases finish, colors, paint, paints; `ToolsDocker.Show("finishes")`; the drop-down entry `fills.finishes-tab` was removed 2026-12-06). Script `ui\tools\finishes.js`; it calls the same C# panel `fills` (FillsPanel.cs): action `colors` returns {finishes, paints, paintLast, granite} and is read each time the tab opens, so the swatch pictures follow the granite picked last in the Granite tab. Since 2026-12-06 the finish swatches are tab-only and the paint and leaf entries are in the Paint drop-down.

- **Granite finish**: swatch buttons Polished, Steeled, Dusted, Sawn, Rock Pitch, Starburst, each with a dot of its shade (`hex` from `FillsPanel.Finishes`) (the Shape Builder's words, owner 2026-12-05; ids stay Polish, Frost, Rough, Pitched, Starburst; Dusted is `Dusted`); tab action `finish` {finish}. Since the owner's decision of 2026-12-05 it works on any shape; see "Finish picker on any shape" below.
- **Paint colors** (replaced the stain colors 2026-12-05): Lithichrome, Metallic paint and Leaf rows from `FillsPaints` (owner hex codes; Gold/Silver/Copper leaf gradients), plus **Take the paint off**. Tab actions `paint` {name}, `unpaint`; old `stain` action maps a stain to its paint. Shared check: `FillsPaints.IsPainted(shape)` / `PaintOwner(shape)` (counts a `DeepCarvePaint` tag only while the shape still shows paint, `StillPainted`). Old stain names are read by `FillsOldStains.cs`.
- **More**: Finish swatch (`fills.finish-swatch`), Which granite? (action `which`, the same words as the Granite tab), Save paint palette (`lettering.paint-palette`), and a link back to the Granite tab. Only `fills.per-piece`, `fills.finish-swatch` and `lettering.paint-palette` can be run through the action `tool`.

Library folders: `Granite Textures\<Folder>\` (read only) and `Granite Fills\Fills\<Folder>\` (new granites), each with `Fill.settings`, `Thumbnail.png` and `Polish/Frost/Rough/Starburst/Horizontal/Vertical.fil`. A folder without `Fill.settings` is listed under its folder name ("BahamaBlue" → "Bahama Blue"), using the **Granite tile size** preset (default 12 in).

## Automatic behavior

These always act on the drawing the event is about, never on whichever drawing is active.

- **Open**: a drawing saved in grayscale with granite tags asks "Bring back the granite?" (Bring back / Not now). The granite comes back without marking the file as changed.
- **Before save**: a drawing showing granite asks whether to save it in grayscale (much smaller file): Save in grayscale / Keep the granite. The answer is remembered for that drawing for the session, so Save All asks once.
- **After save**: the granite comes back on screen, and the file stays marked as saved. **This is on by default.** The old design add-on's was off, so drawings stayed gray after saving. Turn it off under Settings.
- Drawings with no granite are never asked about.

## Presets

| Key | Label | Default |
|---|---|---|
| `fills.export-dpi` | New granite resolution | 150 px/in (72–600) |
| `fills.tile-default` | Granite tile size | 12 in (1–120) |
| `fills.ask-cut-finish` | Ask before changing cut lettering to a finish | on (`Unit "on/off"`, kept as 1 / 0; shop-wide) |

## What we do differently from the old design add-on

- Hooks act on the document being opened or saved, not the active one. Save All can no longer gray or restore the wrong drawing.
- Restore after save is on by default.
- Applying granite never converts other colors to CMYK.
- Drop shadows are never broken apart; their parts are skipped.
- Locked shapes stay locked after grayscale and restore.
- Switching to a granite with a different size uses the new size.
- Missing finish files are reported, with how many shapes were left gray.
- A library folder without `Fill.settings` no longer stops anything.
- Favorites can't break.
- `|`, `"` and `\` in names or search words are cleaned before saving.
- Replacing a granite keeps its search words.
- New granites are saved at 150 px/in by default instead of 96, into DeepCarve's own folder. The Granite textures folder is never written.
- The black-and-white copy works on a new page, never on the original.
- Gold, Silver and Copper leaf are our own gradients (Paint colors), not the old add-on's `.cpt` files.

## Added 2026-12-04

Help: `ui/help/paints-finishes.md`, `ui/help/shape-builder.md`.

- fills.finish-swatch (section More since 2026-12-06, was Finishes; `FillsFinishes`, DeepCarveFinish tag, pictures in `Documents/DeepCarve/Library/Finishes`).
- fills.per-piece (`FillsPerPiece`, same piece rules as Pieces).
- fills.gemstone (`ShapeBuilder/SbGranites.cs`): imports the Gemstone photos from `ui/shapebuilder/granites`
  into `Documents/DeepCarve/Granite Fills/Fills`, never touching a shop folder of the same name. Hidden from the menus since
  2026-12-06 (Group null): the shop setup and the automatic path (`shapebuilder.auto-gemstone`) add them. The hidden id was removed 2026-12-06 (T1).

## Added 2026-12-05

Help: `ui/help/granite.md`, `ui/help/paints-finishes.md`, `ui/help/lettering.md`.

- Granite finish picker: tab-only since 2026-12-06 (Granite and Finishes & colors tab swatches, action `finish`, `FillsActions.SetFinish`). The drop-down ids `fills.finish-polish`, `fills.finish-frost`, `fills.finish-rough`, `fills.finish-rock-pitch`, `fills.finish-starburst` and `fills.finishes-tab` were deleted 2026-12-06.
- Paint colors: `fills.paint` (Paint color; hidden id removed 2026-12-06, T1), `fills.paint-gold-leaf`, `fills.paint-silver-leaf`, `fills.paint-copper-leaf`, `fills.unpaint`. `lettering.paint` shares the code. The stain colors, `Restain` and the stain list are gone; `FillsStains.cs` became `FillsOldStains.cs` (reads old stain names only). Leftover `fills.stain1` / `fills.stain2` settings are ignored.
- Text: granite apply, gray and back, swap and the picker work on artistic and paragraph text (and text in groups), run by run, without converting to curves. Repeated finishes tile at the granite size; Starburst and Rock Pitch stretch over the text box (paragraph text: the frame). Over the 59 in tile limit the picture is shrunk in proportion and repeated.
- Undo: `FillsGranite.ReadTag` trusts the fill over a stale tag. A pattern fill whose `PatternFill.FilePath` is a library file of a granite (matched by folder, or folder name) decides the granite and finish; a shop gray that disagrees with the tag decides the finish. The tag is repaired on the next write. `DeepCarvePaint` counts only while `FillsPaints.StillPainted(shape)`.

## Finish picker on any shape (owner's decisions, 2026-12-05)

Code: `FillsActions.SetFinish` (asks, then one `ToolKit.Run`), `FillsGranite.PickerParts` / `ShowsCut` / `SetFinish`, `ToolDialogs.ConfirmDontAsk`.

- **F1, every shape.** The picker (`fills.finish-*`, tab action `finish`) gives the finish to every fillable part of the selected shapes (`FillsSpecial.TopLevel`, so never the proof info bar; into groups and PowerClips; not on a Notes layer; bitmaps are skipped): gray, black and white shapes, color artwork, other picture fills (finish swatches too: their `DeepCarveFinish` mark is removed), painted lettering, text, shapes with transparency (the transparency stays). A text with letters of several fills becomes one fill (all letters take the finish). The granite: the shape's own (the library picture it shows, or the granite its tag remembers while the shape still goes with the tag), else the granite to apply (`fills.last`, picked in the Granite tab). The part gets that granite's library picture for the finish and a `DeepCarveGranite` tag {granite, name, finish, k}. A part that shows a finish shade (keys 10–50, gray or blue) and remembers a granite is a grayed granite shape: it gets the new finish's shade and its tag the new finish (the granite comes back with Bring back).
  - No granite picked, or no picture for the finish: the part gets the finish's shade and a pending tag {finish, k, no granite}. Apply puts the granite on later (the shade chooses the finish); Bring back and the open/save prompts ignore pending tags; Which granite? says "no granite yet". The note: "No granite picked yet: 3 shapes given the Polished shade; the granite goes on when you apply one (pick it in the Granite tab)." or "No Sawn finish for Absolute Black: …".
  - Paint: the `DeepCarvePaint` mark of the part, or of the painted group around it (`FillsPaints.PaintOwner`), is removed; the new tag remembers no paint or stain.
  - Locked shapes (or a locked layer, or locked parts inside a group) are skipped and counted ("2 shapes locked, left as they were."). One undo step; `MarkDoc` keeps the document's `DeepCarveGranite = Yes` mark in step.
- **F2, cut lettering.** Before the run, parts showing black cut lettering (K100; for a text with letters of several fills, any K100 letters) are counted. When there are any and `fills.ask-cut-finish` is on (default), it asks once per click: "Change N cut letters to Polished? They will be raised (not cut)." Yes / No with **Don't ask me again**. No keeps those parts as they are (counted, "4 cut letters left as they were.") and changes the rest; closing the window (or Esc) cancels the click. The check box sets `fills.ask-cut-finish` to 0 with `ToolSettings.SetNumber` (a registered setting: shop-wide when a shop folder is set), so the shop turns it back on in Settings > Granite. Scripted dialogs (`ToolDialogs.Scripted`): kind `confirm-dontask`; a bool answers with the box unchecked, a string `yes`, `no`, `yes+dontask`, `no+dontask` or `cancel` answers with the box as given.
- **F3, painted lettering in grayscale.** `FillsGranite.Gray` (Set Grayscale, and gray-on-save) turns painted lettering black (K100) even when it never had granite: a part that shows a paint itself (`FillsPaints.ShownPaint`, not a gray part of a painted group, not a text with several fills) and has no tag, or a tag with a finish gray it no longer shows. Its tag becomes {finish Lettering, k 100, paint, granite kept if any}. Bring back (`Restore` → `PutPlain`) puts the paint back exactly (flat color or leaf gradient, marked as before; the old `DeepCarvePaint` mark and its `was` are kept). Undo: tags are not undone, so after Ctrl+Z the shape shows its paint again and the tag is not used (`NeedsRestore` needs the black). `Count` and `AnyTagged` also count grayed painted lettering with no granite, so the open prompt and the document mark include it.
- **F4, old drawings.** Unchanged: nothing converts old stains when a drawing opens; the open prompt still only offers to bring grayed granite (and grayed paint) back. Old stains become paint colors only when granite goes on again or comes back.

## Changed 2026-12-06 (toolbar cleanup, owner)

- Off the Granite drop-down: the finish entries (`fills.finish-polish`, `-frost`, `-rough`, `-rock-pitch`, `-starburst`),
  `fills.finishes-tab` and `fills.which` (deleted: the Finishes & colors tab and the Granite tab call
  `FillsActions.SetFinish` / `Which` themselves), and `fills.per-piece` (kept, hidden with Group null: the Granite tab runs it
  by id).
- New **Paint** drop-down: `lettering.paint` (Paint or gold leaf), a **Leaf** submenu (`fills.paint-gold-leaf`,
  `-silver-leaf`, `-copper-leaf`; `ToolDef.Sub`), `fills.unpaint` (Take the paint off) and `lettering.paint-palette`.
  `fills.paint` (Paint color, the same as Paint or gold leaf) is hidden (removed 2026-12-06, T1). Ids unchanged.
- `fills.to-grey` caption: Set Grayscale (undo step too).
