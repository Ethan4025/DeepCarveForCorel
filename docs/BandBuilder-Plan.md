# Band builder plan (2026-12-14)

# Band Builder plan (DeepCarve for CorelDRAW, desktop)

Nothing was edited, built or opened in CorelDRAW. I only read code. Paths are relative to `C:\Users\Ethan\Desktop\DC Desktop\DC-bands`.

---

## Part A: For the owner, in plain words

### What a band is to the tool
A band is a strip of even height that runs from one side edge of a face to the other. It is always **sunk** (blasted down, frosted). Inside it you either leave it plain or fill it with a repeating pattern. You can then add the name as raised letters. The tool always knows the band's settings, so you can reopen it, change it and it redraws itself.

### Making a band, step by step
1. Select the die or tablet. That can be the stone on the main page or a face page from the Shape Builder. Click **Band**. This one button replaces both "Band section box" and "Build band". The Band window opens beside the drawing and stays open while you work.
2. **Where it goes:**
   - **Along the top.** It follows the top's shape: serp, curved, French curve, flat. You set **Offset from top** and **Band height**.
   - **Straight across.** You set **Height from the bottom of the stone** and **Band height**.
   - Either way it runs edge to edge and is cut off cleanly by the stone's sides.
3. **Plain or pattern:**
   - **Plain:** a frosted sunk strip. Done.
   - **Pattern:** pick a built-in pattern (Greek key, scroll, egg-and-dart and the others we already have) or **Design my own section**.
4. **Design my own section:** the tool puts a small frame next to the stone. It is the band's real height and a length you choose. You draw one section inside it with normal CorelDRAW tools: leaves, a key, anything. The frame is the only place the tool looks, so notes and lettering nearby are never picked up by mistake.
5. **Live preview:** the Band window shows the whole band on the stone outline. It updates while you draw in the frame or move a slider. **Show on drawing** puts a preview on the stone itself.
6. **How it repeats:**
   - **Fit whole sections (default).** The tool works out how many sections fit and stretches them very slightly, so the band ends on whole sections at both edges. The window says how much, for example "12 sections, stretched 2%".
   - **Keep exact size.** Sections are centred and the two ends get cut.
   - **Gap between sections.**
   - **Centre piece:** draw a second small frame, for example a cross. The pattern is fitted on each side of it.
   - **Plain space for the name** in the middle, with a width you choose. The pattern stops there.
   - **Mirror:** the left half is a mirror image of the right, so scrolls point toward or away from the centre.
7. **Finish:** the band is sunk and frosted. The pattern is left standing (polished) by default. See question 1.
8. **Build.** The real band is drawn. The section frame is kept aside on a non-printing layer, so you can change the section later.
9. **Name:** type the name with your usual lettering tools, select it and click **Raised name in band**. The letters are marked as left standing in the sunk band. The 3D proof shows them at the polished face with the band blasted down around them.

### End bands that wrap onto the front and back
1. Open the tablet's **end** face page from the Shape Builder face pages. Select the end and click **Band**.
2. The window shows a **Wrap** choice:
   - **No wrap**
   - **Part way:** you set "on to front" and "on to back" in inches.
   - **All the way:** across the whole front and back.
3. The band is designed once, as one continuous run. The pattern flows round the corners with no break. The tool draws the right piece on the end page, the front page and the back page. The band is sunk to the same depth on every face.
4. All the pieces belong to one band. Changing it on any of those pages redraws all of them. If the stone's length or thickness changes in the Shape Builder, the band is redrawn to fit, not just moved.
5. If the ends are **Rock Pitch**, the tool says so and asks you to make the ends polished or sawn first in the Shape Builder.
6. **3D proof:** the band shows sunk on all three faces. Phase 1 may show a small wall at the corner. A later step opens the corner so the band reads as one continuous cut round it.

---

## Part B: Technical plan

### B1. Why rebuild and not fix
The old `ShapesBand.cs`:
- never draws a band strip, so there is no sunk area and no finish;
- PowerClips its tiles, and FaceVector and Proof3D skip PowerClips (`Proof3D\FaceVector.cs:985-987`), so the band never reaches the 3D proof;
- leaves seams at every tile;
- kinks at the shoulders (`Extended(reach,1,0)` always runs horizontal);
- loops where it offsets round concave curves (`ShapesLine.Offset` never removes self-intersections);
- makes one COM call per shape per tile;
- deletes the wrong bands when you rebuild, because it matches on the box ID only;
- loses its links after copy-paste (StaticID links);
- picks up any shape whose middle falls in the box.

The new design keeps all geometry in pure C#. It writes a few curves per band and tags the result as a real sunk area.

### B2. Storage (edit and rebuild)
- **Band record:** tag `DeepCarveSunkBand`. The name is new on purpose: it avoids the old `DeepCarveBand` and `SbDraw`'s `DeepCarveShapeBand`. The tag is JSON: `{v:1, id:<guid>, piece:{stone, pieceId, partId, faceKey?}, place:"top"|"straight", offset, height, y, sideMargin, fill:"plain"|"pattern", pattern:{builtin?|sectionId, centreId?, nameGap, gap, mirror, fit:"whole"|"exact", patternFinish:"raised"|"sunk"}, wrap?:{endKey, front, back, all}, part:"main"|"end"|"front"|"back"}`.
  - It is written on the strip shape.
  - With a wrap, every page's part carries the same `id` plus its `part`.
  - The end page holds the master copy.
- **Section art:** the frame plus its art are grouped on the "Band sections" layer (keep `SectionsLayerName` for `PlotDraw.cs:170`). The group is tagged `DeepCarveBandSection={sectionId}` and is not a piece (plot omit).
  - Links go **by GUID in tags, not StaticID**. Copy-paste keeps the tags.
  - When a pasted band's `id` already exists on the page, it gets a new id. This fixes old problems 5 and 6.
- **Finding the piece:** keep the `stone|pieceId` key helper. Move it from `ShapesBand.cs:238` into `Tools\Bands\BandKeys.cs` and update the cites in `PaintPacket.cs:59` and `docs\Emblem-Editor-Plan.md`.
  - Fallback: the Shape Builder part whose outline contains the strip.
- **Settings:** dialog values are saved with `ToolSettings.RememberNumber/Text/Switch` only, never `Set*`. Keep the `shapes.band-` prefix so `SettingSections.cs:98` still works. The `shapes.band-gap` key stays because `ShopSetupSelfTest` uses it.

### B3. What gets drawn (per page)
One group tagged with the band record, holding:
1. **Strip:** one closed curve, K10 Frost (`FillsFinish.K(GraniteFinish.Frost)`), `EngravingTypes.Set(SunkPanel)`. It follows the `PanelsBuilder.cs:330-432` recipe; an optional K12 shadow can come from `MakeShadow`.
2. **Pattern:** one curve per section style (fill/outline). It is welded across all tiles and cut to the strip as real curves, with no PowerClip.
   - When `patternFinish = raised`, it is tagged `Polish letter in panel` (K30, kept at face level by p3-carve).
   - When it is `sunk`, it is tagged as a cut into the floor.
3. **Name:** stays the user's own text, tagged `Polish letter in panel` by the **Raised name in band** command. It must not be "Square raised", which stands 0.125" proud.

### B4. Geometry per case (pure C#, `Tools\Bands\BandGeometry.cs`)
All in inches, y up. No CorelDRAW calls in this file.

- **Straight at a height:** strip = rectangle `[xmin-1, xmax+1] × [y, y+h]`. It is then intersected with the piece outline in CorelDRAW, so slanted or curved sides cut the ends exactly.
- **Along the top:**
  1. Top line `T` = `ShapesLine.EdgeRun(0,1,…)`, limited to a steepness of about 60° so it stops before the shoulder goes vertical.
  2. Upper line = `T` offset inward by `offset`. Lower line = `T` offset by `offset+h`, using a **new `OffsetClean`**: vertex offset plus removal of self-intersection loops (n ≤ 4000, so a segment-grid sweep is fine). This fixes the loops in a concave serp dip.
  3. Each line is extended past its ends **along its own end tangent** until it is outside the outline bounding box. This replaces `Extended(reach,1,0)` and fixes the shoulder kink.
  4. The two lines are closed into a polygon, which is then **intersected with the outline** in CorelDRAW. The ends become the stone's real side edges.
- **Middle line for the pattern:** `ShapesLine.Halfway(upper, lower)` with arc length `L`.
- **Repeat plan:** `PlanTiles(L, sectionLen, gap, fit, centreLen, nameGap, mirror)` returns a list of `(s0, s1, mirrored)`.
  - "Whole": `n = round(Lavail/(w+gap))` and `period = Lavail/n`. This is the same fit as `ShapesMoldings.cs:156-163`.
  - Centre slot: split into `[0, mid-c/2]` and `[mid+c/2, L]`, fit each half and mirror the left half (u → 1-u).
  - Exact: fixed period, centred, ends clipped.
- **Mapping:**
  - Section paths are read **once** into a pure model: beziers via the `ReadCurve` approach, with text converted to curves on a temporary duplicate, never the original. Bitmaps are refused with a message.
  - Points are mapped through `ShapesLine.Band(s0,s1,h)`, keeping beziers with `Warp`/`SubBezier`; move both into BandGeometry.
  - Straight bands use the same code path, which is just an affine map. There is no `PlaceRigid`/`MoveAlong` split.
- **Seams:** the designer draws art that crosses the frame edges. All mapped tiles of one style are built as one `ShapesPath.ToCurve` curve, then **welded** (`EmblemClip.Weld` Union with its `Retry`), then intersected with the strip (`EmblemClip.Weld` Intersect, as in `EmblemStone.cs:74`). The vine is continuous and the art stays inside the stone.
- **Wrap (unrolled ring):** coordinate `t` along the ring and `y` measured from the **stone bottom**, not the page.
  - Segments in order: front `[-dF, 0]`, any edge strip pages, end `[0, W]` (W = `size.width`), edge strip, back `[W, W+dB]`. "All the way" uses dF = dB = face `w`.
  - Straight wrap: a rectangle in (t, y).
  - Top-following wrap: each face's top line is joined along t and offset **vertically**, not along the normal, so heights match exactly at the corners.
  - Tiles are fitted to the total t length, then the mapped geometry is split at segment boundaries and moved to each page's x using the turn rules from `sb-flatten.js`:
    - right end: page-left = front arris;
    - left end: page-left = back arris;
    - back: page-left = stone's right end.
  - Each piece is intersected with that face's `DeepCarveFaceOutline`. Each part records which page borders are "open" (the band continues across them).

**Pitfalls to avoid (from the old builder):**
- no PowerClips;
- no horizontal extension at shoulders;
- no un-cleaned offsets;
- no StaticID links;
- no "middle-in-box" pick-up;
- no per-tile COM duplicates;
- no swallowed `catch {}` (log through ToolKit);
- keep everything in one `ToolKit.Run` undo step;
- no envelope, blend or Fit to Path (FaceVector cannot read them);
- no fit-to-path text for the name.

### B5. Build order (each step testable)
1. **BandGeometry plus self-test** (`BandGeometrySelfTest`, added to `tools\check-build.ps1` in place of `'ShapesBand'`).
   - Cases: flat, serp, French curve, half-round, slanted sides, concave dip tighter than the offset (no loops), shoulder ends (end tangent, no kink).
   - Tile plan: n and stretch, centre slot symmetry, mirror flags, name gap, exact mode.
   - Wrap unroll: segment boundaries, page-x transforms for right and left ends, height match at the corners.
2. **Plain sunk band on a piece:** BandDraw writes the strip, intersects it with the outline, tags K10 and Sunk panel, and writes the record. Edit reads it back and rebuilds.
   - *Corel check:* the intersect result on a Shape Builder part, the 3D proof floor at 0.25", plot output, the info bar.
3. **Raised name in band** command.
   - *Corel check:* letters stand at face level in 3D and are not counted twice in `SbBlast`.
4. **Section frame and reader** (`BandSection.cs`): frame creation, reading art to the pure model, a text-to-curves copy, refusing bitmaps.
5. **Pattern:** mapping, weld per style, intersect with strip, raised/sunk tag, centre piece, name gap, mirror.
   - *Corel check:* WeldEx on large unions (Retry path), speed with 40+ tiles, beziers survive.
6. **Band window** (modeless docker on the existing `WebHost`/`WebBridge` pattern, like `ShapeBuilderDocker.cs`), in `ui\band\band.html/.js`.
   - The live preview is an SVG drawn in the window from pure C# output, with no COM per change.
   - **Show on drawing** draws a temporary preview group.
   - Auto-refresh comes from document change events on the frame, debounced.
   - Replace the two ToolDefs at `ShapesMoreTools.cs:39-51` with one. Keep the id `shapes.band-build` so toolbars persist, and drop `shapes.band-box`. Update the settings defs (`:87-96`), `ToolsToolbarHost.cs:44` tip, `ui\settings-layout.js:119-125`, and the help files (`ui\help\shapes.md`, `stone-pieces.md`, `settings.md`, `docs\tools\shapes.md`, changelog).
   - *Corel check:* docker events while the user draws, and that the preview layer is never plotted.
7. **Rebuild triggers:** Edit band; Shape Builder re-place or resize. Hook `SbFaces.Rebuild` (`SbFaces.cs:340-362`) so shapes with `DeepCarveSunkBand` are **rebuilt, not re-centred**. Do the same after `ShapeBuilder` redraws a part on the main page.
8. **End band wrap** (`BandWrap.cs`): find the end, front and back face pages by key (`<part>.right/left/front/back`); offer to create missing pages via `SbFaces.Place` or stop with a message; warn on Rock Pitch ends; draw a part per page; rebuild all parts from any page.
   - *Corel check:* twin sync of the front page band to the main page (`DeepCarveFaceTwin`); edge-strip pages; left-end mirroring.
9. **3D and price:**
   - `Proof3DCarve.cs`/`p3-carve.js` take the "open borders" flag so no wall is drawn at a wrapped corner (today p3-carve.js:136-139 treats the picture border as an edge).
   - `SbBlast.Read` bills a band by its strip area or length, not its bounding box.
   - OCC exact-solid cuts into the end face (x-axis cut in `occ-band.js`) come in a later phase.
10. **Retire old code:**
    - Delete the build code in `ShapesBand.cs`.
    - Keep the `SectionsLayerName` constant and the old tags in `FillsRelief.cs:203`/`ToolKit.cs:224`.
    - Selecting an old `DeepCarveBand` clip and clicking Band says "Made with the old band tool. Delete it and build a new one."

**Files to add:** `src\DeepCarveForCorel\Tools\Bands\BandGeometry.cs`, `BandGeometrySelfTest.cs`, `BandModel.cs`, `BandKeys.cs`, `BandSection.cs`, `BandDraw.cs`, `BandWrap.cs`, `BandDocker.cs`, and `ui\band\band.html`, `band.js`, `band.css`.

**Files to change:** `ShapesMoreTools.cs`, `ShapesBand.cs` (shrink), `ShapesLine.cs` (add `OffsetClean` and end-tangent extend), `SbFaces.cs`, `SbBlast.cs`, `Proof3DCarve.cs`, `ui\proof3d\p3-carve.js`, `ToolsToolbarHost.cs`, `ui\settings-layout.js`, `tools\check-build.ps1`, plus the help and docs.

**Must be checked inside CorelDRAW (cannot be self-tested):**
- `WeldEx` union and intersect on the welded pattern and strip (including `RPC_E_SERVERFAULT` retry);
- `GetPointPositionAt` sampling on Shape Builder outlines;
- converting text to curves on a duplicate;
- docker change events and preview speed;
- face-twin sync of band groups;
- the Plot/Collect output of the strip and pattern;
- the 3D proof depth for the sunk band and the raised name and pattern;
- the wrap corner after the open-border fix;
- undo as one step.

---

## Part C: Questions for the owner (max 5)
1. In a patterned band, are the leaves or the Greek key **left standing polished** like the name, or **blasted down** into the band?
2. When an end band wraps "all the way", does it stop at the far end of the front and back, or carry on round the other end too, making a full ring round the tablet?
3. When sections don't fit the length exactly, is it OK to **stretch them slightly** so whole sections fit (planned default), or should they keep their exact size with a cut piece at each end?
4. When a patterned band has a name, should the pattern **stop and leave a plain space** for the name, or should the name sit on top of the pattern?
5. How should a band be priced on the sandblast quote: by square inches of band, by running length, or a set price per band?
---

## Owner answers (2026-12-14)
1. Pattern finish: **choose per band** (left standing polished, or blasted down into the band floor).
2. Full wrap: **full ring**. "All the way" runs from the end across the front, round the other end and across the back, a closed ring round the tablet. "Part way" keeps a distance onto the front and onto the back.
3. Fitting: **choose per band** (stretch slightly so whole sections fit, or keep exact size with cut ends).
4. Name: **not part of the band builder.** "After placing the band we will add in the name." So: no name gap, no "Raised name in band" command.
5. Pricing: not answered yet; leave the quote as it is for now.
6. Pricing (owner, 2026-12-14): "By length, and a check box if it is shape carved. (we will add a feature for shape carving later)".
   A band is priced by its running length on the sandblast quote, with a "Shape carved" check box per band (shape
   carving itself comes later). To be built after the band builder steps.
   Built 2026-12-14 (ShapeBuilder\SbBands.cs): each band is one service row on its piece's quote line at its running length
   in linear feet (the record's "length", worked out when drawn; a wrapped band once, round every face it covers). DeepCarve
   services "Sunk Band" and "Sunk Band, Shape Carved" (by the linear foot), matched in the Pricing docker's Services tab (rows
   band, band-shape); shop rates per linear foot in Settings, said in the quote note only. Shape carving geometry: not built.
   Review fix: each wrapped piece also keeps its own share of the run and how many pieces the band has; a copy of only some
   pieces (pasted on its own, or left with the old id) is priced at those pieces' own lengths, not the whole run. Two
   "Sunk Band" rows on one line each keep their own price, page row and sentence (SbServices.RowOf / TakeOff).
