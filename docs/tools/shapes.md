# Shapes tools

The **Shapes** drop-down of the DeepCarve Tools toolbar (also in the DeepCarve menu). Every tool that changes
the drawing is one undo step (Ctrl+Z), works in inches, and leaves your ruler units alone.

Code: `src/DeepCarveForCorel/Tools/Shapes/`, panel page: `ui/tools/shapes.js`.

## Stone shape builder (Shapes tab)

The **Shapes** tab of the DeepCarve Tools docker (the old "Build a stone…" drop-down entry was removed on 2026-12-03). It draws a stone: the die, an optional base with a
polished margin, and optional vases.

> **Retired 2026-12-04.** The Shapes tab is gone from the DeepCarve Tools docker; stones are designed in the
> DeepCarve Shape Builder docker (`src/DeepCarveForCorel/ShapeBuilder/`, `ui/shapebuilder.html`, contract
> `docs/ShapeBuilder_Bridge.md`). `ToolsDocker.Show("shapes")` opens that docker with the selected stone. The code
> below (ShapesStone, ShapeBuilderPanel, `ui/tools/shapes.js`) stays for stones already drawn with it, which the
> Shape Builder opens as a tablet (die only).

| Setting | Default | Notes |
|---|---|---|
| Top | Serp | **Serp** (S-curves up to a level crest), **Half serp** (high square left corner, one S-curve down to the right), **Roof** (straight lines to a peak; *Peak offset* moves the peak right, or left below 0), **Oval** (a circular arc), **Flat** (the drop and taper boxes become the four corner radii). |
| Length × Height | 36 × 20 in | The die. Height is at the highest point. |
| Top drop L / R | 1.5 in | How far each top corner sits below the highest point. Half serp: only R is used (how far the right end drops). |
| Side taper L / R | 0 in | How far each side leans in at the top. |
| Include base | on | Base length × height 48 × 6 in. The base length follows *die length + 12* until you type one; the "die + 12" link puts it back. |
| Polished margin | 0 in | A polished strip along the top of the base (part of the base height). |
| Add vases | off | 5 × 9 in, centered between the end of the die and the end of the base. |
| Apply fills | on | Die, margin and vases in the Polished shade, base in the Rock Pitch shade, so the Granite panel can put granite on them. |
| Live preview on the drawing | off | Draws navy outlines of the stone on a temporary layer while you type. |

- Boxes take inches as `36`, `3'6"`, `3' 6 1/2"`, `1/8` or `12mm`. The small arrows (and the Up/Down keys) step
  1/8 in; Shift+Up/Down steps 1 in. A value that does not work is outlined in red with the reason.
- The lock buttons keep left and right the same.
- The picture in the panel always shows the stone as it will be drawn, without touching the drawing.
- **Create stone** draws it. A new stone goes 12 in right of the stones already on the page (bottoms level), or in
  the page center on a page without stones. The gap is the *Gap to the next stone* preset.
- The parts are named **Die**, **Base**, **Base margin**, **Vase left**, **Vase right**. Each part carries the tag
  `DeepCarveShape` with the stone's id and all its settings.
- **Editing:** select any part of a stone made here and open the panel: it loads that stone's settings. Click
  **Update stone** to replace it (in its place, in one undo step). **Stop editing** leaves the stone as it was.
  If a stone is selected while the panel is open, an "Edit it" link appears (typed values are never thrown away
  on their own).
- The last values used are the starting values next time (`shapes.builder` in tools.json).

**Fixed compared with the old design add-on's Shape Builder:**
- Cancel (Stop editing) never deletes the stone being edited. The preview is separate shapes on a temporary
  layer; canceling removes only those.
- Turning live preview off removes only preview shapes (tagged as preview), never other stones.
- Closing the docker mid-edit leaves the original untouched. A leftover preview is removed at the next panel
  action, when you work in another drawing, and always before the drawing is saved (so it is never saved).
- No half-renamed parts: every new part is built, named and tagged before the old parts are deleted; if
  anything fails, the new parts are removed and the old stone stays.
- A copied stone (Ctrl+C / Ctrl+D) keeps the same settings tag. Update only replaces the copy you selected,
  never the other one; with nothing of it selected it asks you to select it.
- Granite (or any fill other than a plain gray) on the old parts stays on the new parts, with its granite tag.
- Update stops, changing nothing, if a part of the stone is locked or holds PowerClip contents (they would be
  lost with the old part).
- Stones drawn with real bezier curves (serp, half serp, oval) and real corner radii (flat).
- Our own part names; stones drawn by the old add-on are not recognized for editing because they carry no
  settings.

## Insert

*Removed 2026-12-06 (owner):* the Vase insert (`shapes.vase`) and its Inserts folder setting (`paths.inserts`). The Vase or urn piece tool is separate and stays.
## Looks and arcs (was Effects, renamed 2026-12-06 when the Effects menu came)

| Caption | What it does | Keys |
|---|---|---|
| **3-D look** | Extrudes each selected shape (pieces inside groups too) back towards one shared vanishing point up and to the right, shaded from 30% gray to black. CorelDRAW's Effects > Clear Extrude takes it off. Shapes that cannot be extruded (bitmaps, shapes with an effect already) are left as they were and counted. | |
| **Reflection** | A mirrored copy of the selection just below it, fading from the preset strength at the top to nothing at the bottom. The original is not changed. Named "Reflection". A locked selection is refused; if anything fails, the copy is removed. | Ctrl: change the strength (preset, %). |
| **Three click arc** | Click where the arc starts, a point it passes through, and where it ends. Draws the circular arc, with a cross on its center. Esc (or 30 s without a click) stops quietly. | Shift: big center marker (2 in). Ctrl: no marker. |
| **Three circle arc** | Select exactly three circles: draws an arc through their centers (the two farthest apart are the ends). Three centers in a line give a straight line. | |

## Presets (Settings page, Shapes)

| Key | Label | Default |
|---|---|---|
| `shapes.offset` | Gap to the next stone | 12 in |
| `shapes.reflection-opacity` | Reflection strength | 60 % |

## Added 2026-12-03

- **Granite pieces** section (`shapes.pieces-snap`, `shapes.pieces-joints`, `shapes.iso-view`) and five presets: see `pieces.md`. `shapes.pieces-mark`, `shapes.pieces-unmark`, `shapes.piece-type` and `shapes.insert` are in Granite > Pieces since 2026-12-06.

## Added 2026-12-04 (ShapesMoreTools)

Help: `ui/help/stone-pieces.md`. Code: `Tools/Shapes/Shapes{Line,Sketch,Band,Moldings,Accessories,Iso,Inlay,MoreTools}.cs`,
`Tools/Pieces/PieceRoles.cs`.

| Id | Section | What it does |
|---|---|---|
| shapes.piece-type | Granite > Pieces | Set piece type (24 types with a stacking level; tags DeepCarvePieceRole, DeepCarveThickness). Snapping only drops a piece onto a lower level. |
| shapes.iso-view | Granite pieces | Isometric proof view (isometric or oblique; DeepCarveIso, never plotted). |
| shapes.insert | Granite > Pieces | Insert in another granite (DeepCarveInsert, recess ring K100). |
| shapes.band-build | Design drop-down (no section) | **Band** (2026-12-14): opens the Band docker (`Tools/Bands/BandDocker.cs`, `ui/band/`): a sunk K10 strip along the top or straight across, plain or patterned, live SVG preview, Show on drawing, build or change. `shapes.band-box` is gone (docs/BandBuilder-Plan.md). |
| shapes.molding | (no section) | Border or molding (8 patterns along a line or inside an edge). |
| shapes.vase-piece / bench / cremation-bench / sundial | (no section) | Starter pieces; notes on the "Setting notes" layer (never plotted). |

"Setting notes" and "Band sections" are in `PlotDraw.NonArtLayers`. 15 settings in the Shapes group.

## Changed 2026-12-14 (band builder, docs/BandBuilder-Plan.md steps 6 and 10)

- One **Band** entry (id `shapes.band-build`, kept so toolbars keep it) opens the Band docker; **Band section box**
  (`shapes.band-box`) is gone. The old builder's code is gone from `ShapesBand.cs` (only its tag names and the "Band
  sections" layer name are kept); an old band picked with Band says "Made with the old band tool. Delete it and build a
  new one."
- Settings (Stones > Bands): `shapes.band-place`, `-offset`, `-y`, `-height`, `-section-length`, `-gap`, `-mirror`,
  `-fit`, `-finish`. Gone: `shapes.band-box-width`, `-box-height`, `-position`, `-contour`, `-width`, `-centered`. The
  window remembers what a band was built with on this PC only (`ToolSettings.Remember*`).

## Changed 2026-12-06 (toolbar cleanup, owner)

- Removed: Column or pilaster…, Canopy…, Buttress…, Acanthus leaf (`shapes.column`, `shapes.canopy`, `shapes.buttress`,
  `shapes.acanthus`), their code (`ShapesColumns.cs`) and the Column height setting. The piece types Column, Canopy and
  Buttress stay in Set piece type (`PieceRoles`).
- The section headings Bands and borders, Columns and ornaments and Vases and benches are gone: Border or molding, Vase
  or urn, Bench, Cremation bench and Sundial sit straight in the Shapes drop-down. There is no Columbarium tool (only a
  Shape Builder pattern).
- Band section box and Build band moved to the new **Design** drop-down (ids unchanged; their settings stay under
  Shapes / Stones in Settings). The new **Library** drop-down is empty and shows "Nothing here yet".

## Changed 2026-12-06 (B29, tool dialog values on this PC only)

- What is typed in these tools' own boxes is remembered on this PC only (`ToolSettings.RememberNumber` /
  `RememberText`, `ToolSettings.RememberSwitch`), never written to the shop settings file: Isometric proof view (view,
  thickness), Border or molding (pattern, height, inset), Insert in another granite (granite, recess gap), Vase or urn,
  Bench, Cremation bench, Sundial (sizes, latitude, the notes switch), Band section box (width, height) and Reflection
  (Ctrl, strength). A value already in the shop settings file still wins when the box opens (it is the Settings
  page's value); the typed value is used for that run. Reflection now uses the typed strength even then.
- Not changed (owner's question Q1 in docs\TechDebtReview-2026-12-06.md): the Ctrl presets of Plot, Lettering and
  Lines, the Plot convert minimum and the DeepCarve window's panel margins and Extra node allowance.

## Emblems: Mark, Compound and Uncompound (emblem plan rounds 1-4, 2026-12-09)

Plan and owner answers: `docs/Emblem-Editor-Plan.md` (sections 8-11 override the rest). Help: `ui/help/emblems.md`.
Code: `Tools/Library/Emblems.cs` (tags, members, silhouette), `EmblemTools.cs` (the Emblems drop-down),
`EmblemCompound.cs` (Compound, Uncompound, round 4 checks), `EmblemClip.cs` (cutting, round 3), `EmblemRules.cs` (pure
rules), `EmblemSelfTest.cs` (in the build check), `EmblemProbe.cs` (CorelDRAW checks, not run by the build).

- **emblems.mark / emblems.unmark** tag the selected top-level shapes `DeepCarveEmblem=1` (or take it off), one undo
  step. Built panels (`DeepCarvePanelId`) count without a mark (owner Q2). Import Monu-Cad marks its emblems (Q3).
- **emblems.compound**: one undo step "Compound emblems" (`Pieces.RunQuiet`). Copies are cut (the higher emblem wins,
  owner 2026-12-08), one joined outer line with the top emblem's line (Q5); the user's own shapes go, untouched, into a
  hidden "Emblem originals" sub-group (`DeepCarveEmblem=original`, `DeepCarvePlot=omit`). Emblems that don't touch are
  left out and named (Q4). Round 4: above 5,000 lines or 200,000 points it asks first (`EmblemRules.TooBig`); a WeldEx
  that fails with RPC_E_SERVERFAULT is tried once more with Optimization off (`EmblemClip.Retry`).
- **emblems.uncompound**: one undo step "Uncompound emblems". Originals come back on their layer (by name, on the page the
  piece is on now) and in their place (`DeepCarveEmblemAnchor`). Round 4: ONE `ToolDialogs.Confirm` before anything is
  thrown away when the piece has an effect (envelope, perspective, contour ...), was edited (node counts against
  `DeepCarveEmblemParts`, line colour against `DeepCarveEmblemPaint`), or its order record is damaged. No changes
  nothing; from the DeepCarve window the bottom line says "Nothing was changed" (`cancelled` in the reply).
- **DeepCarve window** (round 4): new kind `emblem` (`WindowKinds.Emblem`, tabs Emblem, Size), after piece and before
  panel; the Panel part gets an Emblem tab (`ui/window/views/emblem.js`). An emblem with lettering or plain lines is Mixed,
  with the Emblems block under the Size tab.
- Not yet: paint on emblems, finish inside, the paint packet (round 5); panel rebuild and the sunk panel (round 6).
