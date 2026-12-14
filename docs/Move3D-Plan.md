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

## Design (2026-12-14)

What the code does today, and what this design builds on:

- `sb-3d.js` `init3D` has one set of pointer handlers on the canvas: any button drags orbit (`T3.theta`, `T3.phi`), a
  press that moves < 6 px picks a face (`pick` -> `faceKey3` -> `select`), two touch points pinch-zoom, the wheel zooms.
  `render3D` puts the camera on a sphere round `T3.tgt`; `rebuild3DMesh` resets `T3.tgt` to the box centre and `T3.fit`
  on EVERY rebuild. Each piece is a `THREE.Group` at its `off` (`userData.piece` = 'active' or its uid); its meshes are
  keyed `key` (active piece) or `uid|key`.
- `sb-place.js` `placeAll(root)` is the only source of piece positions: `{uid:{x,y,z}}` from each piece's
  `place = {on, x, setback}` (x: centre from the support's centre, setback: from the support's front edge; ground pieces
  side by side `GROUND_GAP` apart, a typed ground x is the centre from the middle). `sb-app.js` `doRefresh` turns it into
  `LAST.all[i].off`, and everything else reads that: the 3D view, `otherShapes` (front / end / plan views), `insert`
  part positions (Bridge A3/A4: relative to the root die), the exact 3D items (`T3.occItems[].off`, Save STEP) and the
  3D Proof (a copy of `T3.group`).
- Sizes are `piece.dims {length, width, height}` (`setDim(k, v)` applies the piece's stretch rules and `snapQ`).
- The stone is saved as `ROOT` (its `stack`, each slot's `place`, each piece's `dims`): anything stored there is saved
  with the stone and sent to CorelDRAW with no add-on change (the add-on passes the piece JSON through; no C# reads
  `place`).
- Undo: `snap()` stores `JSON.stringify(ROOT)` (debounced 350 ms after each refresh); a step is made only when the JSON
  changed.

### 1. Mouse buttons in the 3D view (sb-3d.js init3D)

`pointerdown` records `down = {x, y, moved: 0, btn: ev.button, mode}`; only the first button of a press counts (a second
button pressed during a drag is ignored). `mode` is chosen at the press:

| Press | Drag | Click (moved < 6 px) |
|---|---|---|
| Left (0) on the stretch arrow | stretch (section 4) | nothing |
| Left (0) elsewhere | orbit, as today | `select(pick(ev))` as today, plus the arrow (section 4) |
| Wheel (1) | **pan** | nothing; a **double-click** (two wheel presses < 350 ms and < 6 px apart) re-centres |
| Right (2) on a piece | **move the piece** (section 3) | nothing |
| Right (2) on the background | nothing | nothing |
| Wheel turn | zoom, as today | |
| Two touch points | pinch-zoom, as today | |

- **Pan:** a new `T3.pan` (THREE.Vector3, starts 0). `render3D` aims at `T3.tgt + T3.pan` (camera position and
  `lookAt`). On a wheel drag, inches per pixel `s = 2 * R * tan(fov/2) / viewHeight` (R as in render3D); the camera's
  right and up axes (`T3.cam.matrixWorld` columns 0 and 1) give `T3.pan -= right * dx * s; T3.pan += up * dy * s`, so
  the stone follows the mouse in every direction. Re-centre: `T3.pan.set(0,0,0)` and a fresh fit (below). Cursor
  `move` while panning.
- **Browser autoscroll:** `pointerdown` and `mousedown` with `button === 1` call `ev.preventDefault()`; `auxclick` with
  button 1 is prevented too.
- **Context menu:** `contextmenu` on the canvas is prevented (only over the 3D view).
- **Camera fit kept steady:** `rebuild3DMesh` no longer resets `T3.tgt`/`T3.fit` on every rebuild. It refits only
  when the number of pieces changed, the piece being worked on changed to another stone (a new ROOT), the stone's box is
  no longer inside the fitted sphere, or after a re-centre. While a drag runs (`T3.drag` set) it never refits. (Without
  this a move or stretch makes the view jump on every step.)
- Hints: `#viewHint` / `#hint3d` / the `#view3d` aria-label become "Click a face to set its finish; drag its arrow to
  stretch it. Drag to turn, wheel-drag to pan, right-drag to move a piece, scroll to zoom."
- `Escape` during a move or stretch puts everything back as it was at the press (no change, no undo step).

### 2. Where placement is stored, and undo

All in the saved stone (`ROOT`), extending Bridge A1/A3 (both stay optional: a stone without them is placed exactly as
before):

```
place = { on, x, setback,            // as today
          z: null | number,          // NEW, ground pieces only: centre front-back from the middle (+ = front); Set mode
          free: null | {x, y, z} }   // NEW, Free mode: the piece's own place in the stone (x centre, y bottom, z centre)
```

- `SBPlace.placeAll(root, opt)` (opt optional; with none the result is as today, so every old test holds):
  - a piece with `free` is at `free` (`o.free = true`); what sits on it still sits on its top (its y and centre come
    from the free piece's place, as from any support);
  - a ground piece with `z` is at that z (today ground z is always 0);
  - `opt.proud(uid)` -> `{top, bottom, left, right, front, back}`: inches a rock pitch face stands out (section 3);
    `y = S.y + SH + max(proud(S).top, proud(me).bottom)`, and `o.spot` describes the spot joint that fills the gap.
- `sb-app.js` `doRefresh` passes `opt` (`proud` from each piece's face looks: `lookOf(face.finish) === 'rock'` on the
  main part's faces), so `LAST.all[].off` already carries moves and rock heights to the 3D view, the 2D views of the
  other pieces, `insert` (CorelDRAW drawing and face pages: same relative positions), exact 3D / Save STEP and the 3D
  Proof. Nothing in those needs a change of its own for placement.
- A stretch changes `piece.dims` (and, for Auto scale / one-sided growth, other pieces' `dims` and `place.x` /
  `setback` / `z`), all in `ROOT`.
- The Assembly section (`assemblySection`) shows the new values: a ground piece gets "Front-back offset (blank =
  in line)" for `z`; a freely placed piece says "Placed freely (Free mode)" with a **Put back on its support** link
  (deletes `free`); the spot joint line (section 3).
- **Undo:** one step per move or stretch. While `T3.drag` is set `snap()` returns at once (no step from a pause in the
  middle of a drag). At the drop: write the new values, `refresh(true)`, then `clearTimeout(HIST.timer); snap()` so the
  whole drag is ONE step; Undo/Ctrl+Z puts every piece and size back. Escape or a drop that changed nothing makes no
  step.

### 3. Moving pieces: Set mode and Free mode

**Toggle:** an icon button `#move3dMode` in `#viewbar`, shown only on the 3D view (with Export 3D). `aria-pressed`,
two icons (Set: a piece on a grid with a magnet; Free: four arrows). Tooltips:
- Set mode: "Set mode: right-drag slides a piece on what it sits on, in 2 in steps, snapping centred, flush back and
  flush to the ends. Pieces joint together and never overlap. Click for Free mode."
- Free mode: "Free mode: right-drag puts a piece anywhere, off what it sits on too. Hold Shift to move it up or down.
  Click for Set mode."
Page state `MOVE = 'set' | 'free'`, Set mode each time the builder opens (not saved).

**Drag (both modes):** right press on a piece: `hit.object` -> its group -> uid (`userData.piece`: 'active' =
`ACTIVE`). A single stone (no stack) does not move (note under the view: "Add a base or another piece to move pieces.").
The moving set = the piece and everything that sits on it, directly or through others (so dragging the bottom piece
moves the whole assembly). The drag plane is horizontal at the piece's bottom (Free mode with Shift: the vertical plane
through the piece facing the camera, only y changes). The grab offset is kept so the piece does not jump to the cursor.
Each move event: `SBPlace.dragTo(root, uid, want, opt)` (pure, below) -> `{x, y, z, place, snaps:[words], blocked}`;
the moving groups' `position` is set (no rebuild while dragging) and a small label by the cursor says what it snapped to
("Centred", "Flush back", "Flush left end", "Touching Base 2", "+4 in"). At the drop the `place` patch is written to
`placeOf(uid)`, the piece becomes the one being worked on, `refresh(true)`, one undo step.

**Set mode** (`opt.mode = 'set'`, `opt.step = 2`, `opt.near = 1` inch):
1. Piece on a support S: work in S's top (u = x - S.x, v = z - S.z).
   - Grid: `place.x = round(u / 2) * 2`; `place.setback` (from S's front edge) snapped to 2 in steps.
   - Anchors (win over the grid when within `near`): centred left-right (`x = 0`), centred front-back
     (`setback = null`), flush back (`setback = SW - W`), flush left end / flush right end (`x = -/+(SL - L)/2`).
   - Stays on S: the piece's footprint stays inside S's top (a piece longer or deeper than S stays over it, centred
     range `|u| <= (L - SL)/2`).
2. Piece on the ground: slides on the ground, `place.x` and the new `place.z` on the 2 in grid from the middle;
   anchors: z = 0 (in line) and flush back / flush front with each other ground piece.
3. **Joint together** (contact snapping): against every other piece whose height range overlaps and whose footprint
   overlaps across the gap, a face within `near` of the facing face snaps to touch it (gap 0, or the rock gap below).
   This wins over the anchors and the grid.
4. **No overlaps:** each piece's box = the union of its parts' boxes (pos + dims, wings included; outlines are inside
   their box, and pieces are never turned, so box tests are exact for every rectangular-bottomed piece), grown by its
   rock allowance on rock pitch sides. The candidate is tested against every piece except its own support chain and the
   pieces it carries; an overlap is pushed out along the axis of least overlap, toward the side the piece came from,
   to touch; if it still overlaps anything the last good place is kept (`blocked`, the label says "Blocked by Die 2").
5. At the drop, the other pieces on the same support that were automatic (`x == null`) get their current x typed in, so
   the even spacing of the rest does not move them into the dropped piece. `free` is deleted (a Set-mode drag puts a
   free piece back on its support).

**Free mode** (`opt.mode = 'free'`): `place.free = {x, y, z}` rounded to 1/4 in; no grid, no snaps, no collision test;
y never below 0. The support (`on`) is kept, so what it sits on in the panels and the price is unchanged.

**Rock pitch and the spot joint.** `SBPlace.ROCK_HIGH = 1.667` in: the highest a rock pitch chip stands out in the 3D
view (`rockDisp` in sb-3d.js and occ-rock.js: `0.25 + 0.9 + 0.4 + 0.18 * 0.65` at full depth; `rockCap` uses it
unscaled). `proud(uid)` gives ROCK_HIGH for each main-part face whose finish looks like rock pitch, else 0.
- A piece on a rock pitch top sits at `S.y + SH + ROCK_HIGH` (above the highest point, never into the rock), in Set
  mode and in the automatic placing; side contact against a rock pitch end or front keeps a ROCK_HIGH gap.
- `o.spot = {h, side, pads:[{x, y, z, w, d, t}]}` describes the **spot joint**: setting pads that fill the gap so the
  joint is tight. Geometry: square pads 4 x 4 in (smaller pieces: `min(4, L/4, W/4)`), thickness = the gap, inside the
  contact area (the piece's footprint on the support's top) 2 in from its edges, two rows (front and back) of
  `max(2, ceil(L / 24) + 1)` pads evenly spaced (one row when the contact is under 8 in deep). A side contact gets two
  vertical pads (thickness = the gap) at one and two thirds of the contact height.
- Drawn by `rebuild3DMesh` (from `item.spot`, LAST.all[].spot) as plain boxes in the piece's own group, after
  `orientPiece`, colour setting-compound grey `#c9c4b8`, `userData = {joint: true}` (no key: not pickable, no finish,
  `P3Map` skips them for faces, carving ignores them), named "Spot joint" for Export 3D. Exact 3D / Save STEP leave
  them out (they are not granite).
- Listed on the piece: the Assembly section shows "Spot joint: 6 setting pads 4 x 4 x 1 11/16 in under this piece (rock
  pitch top of the Base)". Not priced (open point below).

### 4. Stretching a face

**Which faces:** `SBPlace.faceAxis(key)` (pure) maps a face of a piece's **main part** to a size:
`main.left` -> length, -x; `main.right` -> length, +x; `main.front` -> width, +z; `main.back` -> width, -z;
`main.top` and its slopes (`main.t_*`, `faceKey3` already maps them to the top) -> height, +y. Everything else
(bottom, wings, bands, holes, cut surfaces, a model's parts) -> null: no arrow.

**Arrow:** after a click selects such a face (for another piece the click first makes it the one being worked on, as
today), `T3.arrow` (a THREE.Group: shaft cylinder + cone, navy, `depthTest: false`, drawn on top, length
`clamp(T3.fit * 0.08, 4, 18)` in) stands at the centre of that face of the piece's box, pointing out along the axis.
It is not in `T3.meshes`; a left press first tests the arrow (its own raycast) and starts a stretch instead of an orbit.
Hover over it: cursor `ew-resize` / `ns-resize`, the arrow lightens. It goes when the selection is cleared, another face
without a size is selected, or the view leaves 3D.

**Drag:** the mouse ray's closest point to the arrow's axis line gives the distance `d` dragged along the normal.
The change snaps to **2 in steps**: `dd = round(d / 2) * 2` (a 23 in die goes 25, 27 ...; see the open points).
Only when `dd` changes: the sizes are applied with `setDim` (its stretch rules, `snapQ`, never under 2 in or over
`MAXDIM`), `refresh()` rebuilds the view (exact 3D is not asked while `T3.drag` is set; it is asked once at the drop),
and a label by the cursor reads "Length 28 in (+4)". Drop: one undo step. In Set mode a growth that would run into
another piece stops at touching (unless Auto scale moves that piece, below).

**The two check boxes** (`P.stretch` stays the piece's own corner/rise rules; these are user preferences):
- **Auto scale** - setting `shapebuilder.stretch-auto-scale`, on/off, default **on**.
- **Center** - setting `shapebuilder.stretch-center`, on/off, default **off**.

They live in Settings > Shape Builder (`ShapeBuilderTools.Settings()` two `SettingDef`s, Group "Shapes"; rows in
`settings-layout.js`'s Shape Builder section), are saved by the add-on's settings like the other Shape Builder settings
(`ToolSettings.SetSwitch`), and reach the page in `PageSettings()` as `stretchAuto`, `stretchCenter` (sb-corel.js
`applySettings` keeps them in `ST.settings`; `SBX.stretchPrefs()` reads them). The same two check boxes also show on the
3D view bar (`#stretchAuto`, `#stretchCenter`, beside the mode button, only on the 3D view); changing one there calls a
new host action `setting {key, on}` (SbHost.cs; only these two keys are accepted) which saves it the same way and sends
the settings event back.

**The four behaviours** (`SBPlace.stretchPlan(root, uid, axis, side, dd, {auto, center}, boxes)`, pure; returns the
changes `[{uid, dims, place}]` that sb-app applies with `setDim` / `placeOf`):

| Auto scale | Center | The piece | Pieces around |
|---|---|---|---|
| on | on | grows `dd` on BOTH sides (size + 2*dd), centre stays | follow: its support (and the support's support, down the chain) grows by the same 2*dd in that direction, keeping its margins; pieces beside it on the same support / the ground move out `dd` on each side |
| on | off | grows `dd` on the dragged side only; the opposite face stays put (centre moves `dd/2`) | follow: the support grows `dd` on that same side (its opposite edge stays), so the margin on the dragged side is kept; pieces beside it on the dragged side move `dd` |
| off | on | grows `dd` on both sides, centre stays | nothing else changes |
| off | off | grows `dd` on the dragged side only; the opposite face stays put | nothing else changes |

- "Nothing else changes" includes the pieces that sit on the stretched piece: their current x is typed in first, so
  automatic spacing does not move them.
- Height (top face): the piece grows up (Center has no meaning for the top: the bottom always stays on its support);
  pieces on it rise with it in every case (they sit on its top). Auto scale changes no support for a height stretch.
- A one-sided growth moves the piece's centre: `place.x` (left/right) or `place.setback` / ground `z` (front/back) is
  typed in for it, so the opposite face stays where it was in the stone.

### 5. Changes file by file

- **ui/shapebuilder/sb-place.js** (pure): `placeAll(root, opt)` with `free`, ground `z`, `opt.proud`, `o.spot`;
  `ROCK_HIGH`; `spotPads(contact, gap)`; `pieceBoxes(list, off, boxes)`; `dragTo(root, uid, want, opt)` (Set grid,
  anchors, contact, no overlap; Free); `faceAxis(key)`; `stretchPlan(...)`. Exported on `SBPlace`.
- **ui/shapebuilder/sb-3d.js**: `init3D` button routing (pan, double-click re-centre, autoscroll and context menu
  prevented, right-drag move through hooks, arrow stretch through hooks, Escape); `T3.pan`, `T3.drag`, `T3.arrow`;
  `render3D` aims at `tgt + pan`; refit rule; spot joint pads in `rebuild3DMesh`; `rebuild3D` skips `occBuild` while
  `T3.drag`. New factory args `moveHooks {can(uid), start(uid), drag(uid, want, shift), drop(), cancel()}` and
  `stretchHooks {axisOf(key), start(key), drag(dd), drop(), cancel()}`; returns `showArrow(key)`, `hideArrow()`.
- **ui/shapebuilder/sb-app.js**: `MOVE` state and the mode button; the hooks (call `SBPlace.dragTo` / `stretchPlan`,
  move the groups live, write `place` / `dims` at the drop); `proud` from face looks passed to `placeAll`; `LAST.all[].spot`
  passed to `rebuild3D`; `select` shows/hides the arrow; `snap()` returns while `T3.drag`, drop makes one step;
  `assemblySection` (ground z, Free note and Put back, spot joint line); the hints' new words.
- **ui/shapebuilder.html**: `#move3dMode` button and the `#stretchAuto` / `#stretchCenter` check boxes in `#viewbar`;
  the `#view3d` aria-label and `#hint3d` words. **ui/app.css** (or the builder's css): the mode icon, the cursor label.
- **ui/shapebuilder/sb-corel.js**: `applySettings` keeps `stretchAuto` / `stretchCenter`; `SBX.stretchPrefs()`;
  the 3D-bar check boxes call `setting` and are set from the settings (`#move3dMode` and the boxes shown only on 3D).
- **src/DeepCarveForCorel/ShapeBuilder/ShapeBuilderTools.cs**: `StretchAutoKey`, `StretchCenterKey` (two `SettingDef`s),
  `PageSettings()` adds `stretchAuto`, `stretchCenter`. **SbHost.cs**: action `setting` (only those two keys;
  `ToolSettings.SetSwitch`, then the settings event). **ui/settings-layout.js**: the two rows ("Stretch: Auto scale",
  "Stretch: Center", with help text of the table above).
- **docs/ShapeBuilder_Bridge.md**: A1/A3 (`place.z`, `place.free`, rock height and spot joint), the `setting` action,
  the settings fields. **ui/help** Shape Builder article: the mouse buttons, the two modes, stretching.

### Self-test cases to add

sb-selftest.js (node):
- placeAll unchanged with no `opt` and no new fields (every current case still passes).
- `free`: the piece is at free, `o.free`; a die on a free base follows the base. Ground `z` moves a ground piece.
- Rock: base top looks rock -> die `y = 8 + ROCK_HIGH`, `spot.h = ROCK_HIGH`, pads inside the contact area 2 in from
  its edges, counts (24 in die: 2 rows x 2; 48 in: 2 x 3), one row under 8 in deep. `ROCK_HIGH` >= the largest
  `rockDisp` found by sampling (the function text is read out of sb-3d.js and occ-rock.js and must be the same).
- dragTo Set: 2 in grid (u 3.1 -> 4); anchors win within 1 in (centred, flush back = SW - W, flush ends); stays on
  the support; a die 0.6 in from another die snaps to touch; a die dragged into another is stopped touching (never
  overlaps); two ground bases butt together; automatic siblings are typed at the drop; a free piece put back.
- dragTo Free: no snap, 1/4 in rounding, y >= 0, Shift changes only y; `free` written, `on` kept.
- faceAxis for every key in the list above, including `main.t_front` -> height and `main.bottom` / `wingL.front` /
  a model part -> null.
- stretchPlan: die 24 on base 36 (6 in margins), dd = 4 on the right end: the four rows of the table (sizes, centres,
  base margins); top face height stretch lifts a piece on top; a growth in Set mode stops at a neighbour.
- Undo: `snap()` returns while `T3.drag` (source check) and the drop calls `snap()` once; a move then Undo restores
  the place JSON (run through the page functions the self test already loads, or a source check where it cannot).
- Source checks on sb-3d.js: `contextmenu` prevented, button 1 `preventDefault` on `pointerdown` and `mousedown`,
  `auxclick`, `T3.pan` in render3D's `lookAt`, the double-click re-centre, `occBuild` skipped while `T3.drag`.
- shapebuilder.html: `#move3dMode` with its title, `#stretchAuto`, `#stretchCenter`; the new hint words.
- Settings: ShapeBuilderTools.cs has both keys and `PageSettings` sends `stretchAuto`, `stretchCenter`; SbHost.cs
  `setting` accepts only the two keys; settings-layout.js lists both rows.

p3-selftest.js: a group with a `userData.joint` pad mesh maps no face and is kept in the copy (`P3Map`).

### Open points to ask the owner (defaults used until answered)

1. Stretch snapping: the CHANGE goes in 2 in steps (a 23 in die: 25, 27) - or should the size land on even inches
   (23 -> 24, 26)?
2. Default of the check boxes: Auto scale on, Center off?
3. Spot joint: pads 4 x 4 in, 2 in in from the edges, about every 24 in - and should it be a price line?
4. Set mode keeps a piece on what it sits on; dropping a die onto another base is done with "Sits on" in the Assembly
   panel. Should Set mode also move a die onto another base when it is dragged over it?

## Progress

- **Step 1 (2026-12-14, done):** wheel-drag pan in every direction and double-click of the wheel to re-centre
  (`T3.pan`, `aim3D`, `recentre3D`); browser autoscroll and the right-click menu stopped over the view; camera refit only
  when the piece count changes, the builder asks (`T3.refit`: new stone, new item type) or the stone no longer fits;
  right-drag moves a piece and what sits on it (`moveHooks` -> sb-app.js `mvStart/mvDrag/mvDrop/mvCancel`), Escape puts
  it back; the Set / Free toggle `#move3dMode`; `place.z` and `place.free` in `SBPlace.placeAll`, `carried`, `dragTo`
  (Set: 2 in grid, centred / flush back / flush front / flush ends within 1 in, stays over its support; ground: grid,
  in line, flush with another ground piece; Free: 1/4 in, Shift up and down, never below the ground) and `moveTo` (typed
  places for the automatic siblings, free pieces carried along); one undo step per move; Assembly panel: ground
  Front-back offset, Free note with Put back on its support. Self tests in sb-selftest.js.
- **Step 2 (2026-12-14, done):** Set mode joints pieces together and never overlaps them: `SBPlace.dragTo` takes
  `opt.proud` / `opt.boxes` / `opt.name` / `opt.last`; a face within 1 in of another piece's face snaps to touch it (rock
  gap kept on a rock pitch face, "Touching Base"), this wins over the grid and anchors; an overlap is pushed out toward
  where the piece came from, else the last good place is kept (`blocked`, "Blocked by Die 2"). Pieces overlapping before
  the move are left alone. Rock pitch: `SBPlace.ROCK_HIGH` (1.667), `placeAll(root, opt)` lifts a piece on a rock pitch top
  to the rock's highest point and adds `o.spot` / `o.joints` (setting pads, `spotPads`; side joints for a rock gap
  between pieces side by side). sb-app.js: `rockSides`, `partsBox`, `placeOpt` (LAST.popt) passed to placeAll and dragTo;
  pads drawn grey in the piece's group (sb-3d.js, `userData.joint`, not pickable, own stone in Export 3D); Assembly panel
  line (`spotLines`); `spotJoints` on the piece's first part in `insert` (Bridge A3/A4); help and tooltip words.
- **Step 3 (2026-12-14, done):** face stretching. `SBPlace.faceAxis` (main part's ends, front, back, top and its slopes) and
  `SBPlace.stretchPlan` (the four behaviours of Auto scale / Center, sizes held to 2 .. 120 in, the other pieces kept where they
  are by typing their places in, the support chain and the pieces beside it following with Auto scale, a height stretch lifting
  what sits on the piece, Set mode stopping a growth touching another piece: "Touching Die 2", "Blocked by Die 2"). sb-3d.js
  `arrow3D(key, dir)` (navy arrow on the selected face, drawn over the stone, a see-through sleeve to grab it) and the left
  press on it (`stretchHooks`, the mouse ray's nearest point on the arrow's line); sb-app.js `stStart/stDrag/stDrop/stCancel`
  (2 in steps, each step worked out again from the stone at the press, sizes through `setDim`, one undo step at the drop,
  Escape puts it back). Settings `shapebuilder.stretch-auto-scale` (on) and `shapebuilder.stretch-center` (off):
  ShapeBuilderTools.cs, `PageSettings` `stretchAuto` / `stretchCenter`, settings-layout.js rows, the `#stretchAuto` /
  `#stretchCenter` check boxes on the 3D view bar (sb-corel.js keeps them in step, host action `setting`, SbHost.cs, only those
  two keys). Self tests for each of the four combinations (sb-place and through the builder's hooks, with Undo), the top,
  Set-mode stop, Free mode, the arrow's place, the wiring.
- **Review fixes (2026-12-14):** automatic pieces side by side keep the room of their facing rock pitch ends (the row stays
  centred); two facing rock pitch faces keep BOTH rocks' room (sum, not the larger: each face's chips stand out from it) in
  placing, Set-mode contact and collisions, stretching and side spot joints; in Set mode a piece already in another (or its
  rock) at the press may come out but not go further in ("Blocked by"); a Free-mode drop types in the current place of the
  automatic pieces left beside it (they no longer jump at the drop); with Center a side stretch goes 1 in of drag per step,
  so the size changes in 2 in steps (owner answer 5).
- **Still open:** the owner's open points above (2 in change vs even sizes, check box defaults, spot joint pads and price, a
  die dragged onto another base in Set mode). The arrow is not drawn for a model's parts (no size of their own).
