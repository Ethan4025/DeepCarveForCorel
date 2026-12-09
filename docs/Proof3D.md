# 3D Proof: how it works (2026-12-07, batches p3a, p3b and p3c)

Owner: a viewer docker called "3D Proof", no settings. It shows EVERY Shape Builder stone of the drawing together,
stacked as they will be set. The Shape Builder files are not changed (ui\shapebuilder\*, ui\shapebuilder.html,
src\...\ShapeBuilder\*).

## Parts
- `src\DeepCarveForCorel\Proof3D\Proof3DDocker.cs`: docker b6559d4b-548c-41f6-8fe8-f19857860c9b, WebView2 on
  https://deepcarve.local/proof3d.html. Serves /fills/ like the Shape Builder docker (copied ServeFill). Adds
  ui\proof3d\p3-hook.js with AddScriptToExecuteOnDocumentCreated. Accepts messages only from proof3d.html. Same
  subscription lock as the Shape Builder (hello always answered). Since round 14 it hears the drawing's edits while loaded (see "Round 14" below).
- `Proof3DHost.cs`: page calls (panel "p3"): `hello` -> {locked, settings}; `sb` {action,args} -> only store.list (a
  read-only listing of the shared folder, never made or cleaned), granites, fills; `readStone` -> {stones, notes, order, drawing}.
  The shared folder is chosen as ShapeBuilderTools.Folder chooses it, without making anything (`SharedFolder`): the
  folder set in Settings when it is a whole path that is there or whose parent is there, else Documents\DeepCarve\Shape Builder.
- `Proof3DStone.cs`: the pure stone rules (Pick, Tier, SaveRefusal) and the read-only drawing scan (ToolKit.Look).
- `Proof3DSelfTest.cs` (namespace DeepCarve.Corel.Tools, run by tools\check-build.ps1).
- `ui\proof3d.html` + `ui\proof3d\`: p3-host (bridge), p3-relay (the engine's allowed calls), p3-stack (layout),
  p3-engine (the hidden Shape Builder frame), p3-view (viewer), p3-app (page), p3-hook (in the frame), p3-selftest (node).

## Messages
Page to add-on: `{type:"call", id, panel:"p3", action, args}`, `{type:"ready"}`, `{type:"openHelp"}`, `{type:"signIn"}`.
Add-on to page: `{type:"reply", id, ok, result | error, stop, locked}`, `{type:"event", panel:"p3", name:"load"}` (DeepCarve > 3D Proof while open).

readStone stone: `{stone, name, itemType, piece, types, granite, tier: "base"|"top"|"beside", roles}`.
Stones are every non-preview, non-end-view part with a stone id on pages that are not face pages, one per stone id
(first page wins), builder "sb" only (old Shapes-tab stones are left out with a note), at most 8.
Tier: all parts base-like = base; a set with its own base, ledger, flush, footstone, bench, columbarium = beside; else top.
The page then moves a "top" stone whose roles are all "custom" (a shop's own item type: the Shape Builder gives role
"base" only to its own Base) to the base row when its item type's name or id has the word base or sub-base
(`P3Stack.tierOf`; not Baseline, not Vase; assemblies are left as they are).

## The engine frame and what it relies on
The page loads shapebuilder.html in a hidden iframe (opacity 0, 320x240: WebGL needs it drawn). p3-hook.js, run first
there, replaces `window.chrome` with a stand-in whose postMessage goes to `top.P3Engine.fromFrame`, and makes
`window.SB.make3D` / `make3DCuts` accessors that wrap the factories. If the hook did not run, the page writes
shapebuilder.html into an empty frame with the hook loaded first. document.open() gives that frame the 3D Proof page's
own address (/proof3d.html), so the hook knows the written copy by the `__p3Written` mark p3-engine.js puts on the
frame's window before writing (the window is kept), by the frame being the `p3engine` frame, and by being loaded as
/proof3d/p3-hook.js. The written copy is on the same origin, so the granite library pictures still pass sb-corel.js's
address check; this backup has not been tried in CorelDRAW.

A stone is copied only when the build has settled: no rebuild for 0.8 s, no granites or fills call of the frame waiting
and none answered in the last 0.8 s, and no granite library picture (/fills/ address) still loading (p3-hook.js counts
them in `__p3.pics`); the engine starts building only after the shared folder lists and the granite library list are
in (or 12 s). After 20 s what is there is shown with a "still loading" note, and the viewer draws again when a picture
still loading comes in.

Shape Builder names relied on (checked at run time, `P3Engine.contract()`; a missing one stops with "The 3D Proof does
not match this Shape Builder"):
- `SB.make3D(args)` returns `{T3, rebuild3D, ...}`; `args.LIVE` with `VIEW` get/set; `T3.group`, `T3.ok`.
- `SB.make3DCuts(args)` returns `{marks3D, ...}`.
- `window.SBCore.{loadAsset({itemType, piece, types}), refresh(full), itemOf(id), LAST}`; `LAST.e.{itemType, dims}`.
- Mesh `userData.{key, look, lib, gray}`.
- The engine calls hello, store.list (types, defs, rules), granites, fills, readSelection, facePages by itself; p3-relay.js answers them all.

## Face page designs on the stone (batch p3b)
Before round 14 (now automatic, see "Round 14" below) only on the user's click: Load Again, or DeepCarve > 3D Proof (the menu sets the docker's pending load; `hello` answers
`fromMenu: true` once, and the page then reads the designs). A docker that opens by itself (CorelDRAW starting with it
open) shows the stones plain with the note "Click Load Again to put each face page's design on its side."

- readStone gives each stone its face pages: `faces: [{key, label, w, h, design}]` (Proof3DArt.FacePages: the page
  marks of SbFaces, the newest page per stone and key; `design`: SbLinks.FaceDesign is not empty).
- `faceArt {drawing, stones:[id]}` (Proof3DArt.Export, inside ToolKit.Look: no undo step). Refused with "The drawing in
  front changed. Click Load Again." when the drawing mark is not readStone's. For each face page with a design:
  - the face outline: the shape tagged `DeepCarveFaceOutline` with the face key, else the biggest shape with the key.
    Its box is the face's (0,0)-(w,h) (sb-app.js facesSVG draws the face with v up from its bottom). It must be within
    0.02 in of the mark's w and h, else the face is left off with a note.
  - the design box with outlines (ShapeRange.GetBoundingBox(..., true)); `rect = [DX-OX, DY-OY, DW, DH]` (inches, y up).
  - ppi: up to 150, about 2048 px on the face's long side, never under 24, lowered so the design's long side stays
    within 4096 px (never under 12) (`ArtPpi`).
  - the design is copied into a temporary document (`ShapeRange.CreateDocumentFrom(true)`, as PlotExport.OnCopy does),
    all selected there and exported as a transparent PNG of exactly `round(DW*ppi) x round(DH*ppi)` px; the header must
    match within 2 px. The temporary document is closed unsaved (Dirty=false), the drawing activated again, and its
    active page and selection put back if CorelDRAW moved them.
  - reply `{token, faces:[{stone, key, label, url, rect, face:[w,h], px:[w,h]}], notes}`, at most 48 faces.
- The PNGs are in Documents\DeepCarve\Temp\3D Proof\<8 hex> and served read only as
  https://deepcarve.local/p3art/<token>/<n>.png (only the newest token, only `^[0-9]{1,3}\.png$`, GET only, no-store).
  Older folders are deleted at the next export and when the docker starts.
- p3-engine.js `build` (stone.wantFaces) reads `SBCore.facesSVG(LAST.e, LAST.parts).facets` while the builder still
  holds the stone, and each mesh key's box and roughness on the copy.
- p3-map.js `dress` places each design: the facet of the same key; its size must match the page's face (0.02 in);
  the overlay is built from the facet's own pieces (`items[].{x, w, x0, y0, src}`): a page point (u, v) is the source
  point (u - o.x + o.x0, v + o.y0), then `src.cap(point)` (flat: front, back, ends, a flat top; normal `src.n`) or the
  strip's quads (`src.quads[{p2, p3}]`, normal away from `src.C`), plus `f.pos`: the Shape Builder's faceToWorld rule.
  A face with neither (rock pitch, the narrow faces round an edge) is left plain. Every triangle is turned to face out
  and pushed 0.02 in out; uv = (u/w, v/h); the texture is a canvas exactly the face (up to 2048 px, 150 per inch) with
  the PNG drawn at rect (y flipped). The overlay's box must be within 0.05 in (plus the push) of the stone's own meshes
  of that key, else it is left off ("could not be lined up exactly"). Material: MeshStandardMaterial, transparent,
  depthWrite off, polygon offset -2, the face's roughness, metalness 0. The overlay is a child of the stone's copied group
  (moves with the stack); its picture is freed when the view is cleared.
- Shape Builder names added to the list relied on: `SBCore.facesSVG(e, parts).facets[].{key, w, h, pos, items}`,
  `items[].{x, w, h, x0, y0, src.{poly, holes, cap, n, quads[{p2, p3}], C}}`.
- Holes in a face are left open; recessed additions (area cuts) are not: the design shows over them at the face.

### p3b fixes after review (code only, not tried in CorelDRAW)
- Export turns CorelDRAW's events off (`App.EventsEnabled = false`, only when they were on) and sets `SbLinks.Busy`
  (read and written from Proof3DArt; no Shape Builder file changed) around the whole loop, so the temporary copies do
  not start a face link (`SbLinks.Auto`), commit the order time per closed copy (`OrderTimer.Closed`) or raise
  WindowWatch / DocumentEvents. The page and selection are put back while they are still off; then Busy is put back and
  `ToolKit.Redraw()` turns the events on. The selection is compared by StaticID, not by count.
- The face box (`Proof3DArt.FaceBox`): the outline's sub-path boxes. The whole outline is tried first; when it does not
  fit (a notch cut of facesSVG's `cutD` reaching past the face edge), the face is measured from the first sub-path's
  bottom-left (the face's first piece, drawn first) with only the sub-paths inside the saved size, which must fill it.
- Docker: a menu load is taken only by the docker on screen (`IsLoaded`, `_newest == this`, a live browser); a closed
  docker leaves it waiting for the same docker's Loaded or a new docker's `hello` (`fromMenu`).
- Page: a DeepCarve > 3D Proof click while a load runs is kept and run right after. In faceArt only "The drawing in
  front changed." and "Open the order's drawing first." hide the stones; any other refusal is a note.
- p3-map.js: `facetData` keeps `look`; a rock pitch face is left off with "(rock pitch)" in its note. Wing faces
  (`.wingL` / `.wingR`, laid flat with no cap) get the front's cap on the wing's own plane from the wing mesh's box
  (`wingCap`; the box must be flat in z). p3-engine.js counts the meshes of each key (`keyParts`): a key made of
  several (a winged back: the main back plus the wing backs set in by `rd`, sb-3d.js) is lined up with `alignedIn`
  (the overlay inside the key's box, and on its outer side along the face's normal) when the exact box check fails.
  This looser check cannot catch a shift along the face inside the key's box.

## Save Picture and Make AR file (batch p3c)
Files: `Proof3D\Proof3DSave.cs` (the calls), `Proof3D\Proof3DFiles.cs` (pure rules and checks), `ui\proof3d\p3-export.js`
(stones on screen -> plain scene, the picture's caption), `p3-glb.js`, `p3-usdz.js` (our own writers, readers and checks).

Page to add-on, besides the calls above:
- `chunk {id, n, of, data}`: one piece (base64, 768 KB of bytes) of a file the page made; pieces in order, id `[a-z0-9]{1,32}`,
  at most 30 MB a file, at most 4 files held (Proof3DFiles.Chunks).
- `savePicture {id, drawing, stones}` (awaited: the docker's Handle is async for it): refused when `stones` is 0, the
  drawing has no order (SbFaces.OrderOf) or nobody is signed in (Proof3DStone.SaveRefusal), or the drawing mark is not
  readStone's. The pieces come from the order DeepCarve Orders last read (ProofInfoBar.Known), else GetOrderAsync. Version
  = max(ProofService.SavedVersions()[order], order.ProofVersion) + 1, as DeepCarve Orders numbers Make proof. Then, as
  WebBridge submitProof does: ProofService.CaptureFile(png, "proof") + Save(order, every piece, wholeOrder, version,
  notes "3D proof", send false, "png"), OrderTimer.ProofSubmitted, RecordProofAsync, ProofInfoBar.Remember,
  ProofUploader.UploadAsync (Design Proof). A failed upload leaves the proof saved ("Upload it from DeepCarve Orders").
  A failed RecordProofAsync stops before the upload, as in submitProof: the proof stays saved, the reply says "Not
  uploaded" (Proof3DFiles.NotRecorded) with status "Saved here".
  The PNG waits in Documents\DeepCarve\Temp\3D Proof\Pictures and is deleted after the save. Reply `{message, uploaded, version, file}`.
- `saveAr {glb, usdz, drawing, stones}`: needs a stone and an order (not a sign-in). Both files at most 25 MB and checked
  (CheckGlb, CheckUsdz) before anything is written to `<Orders>\<order>\proofs\3D\<order> 3D.usdz|.glb` ("(2)", "(3)" ...
  when either name is taken; written to a .part file, then moved in, so nothing is replaced). Explorer then opens the
  folder with the .usdz selected. Nothing goes to DeepCarve, nothing is added to proofs.json. Both are written by
  Proof3DFiles.WritePair: when the .glb cannot be written, the .usdz that call just wrote is deleted, so no half pair is left.

The picture: p3-view.js `picture(2400, 1800)` draws the view as turned on screen with the same renderer at that size on
white and copies it at once (no second WebGL context), then the screen is drawn again. p3-export.js `picture` adds a band
4.5% high under the view: "Order <n> · <stone names> · Colors are approximate" in Geist (the PNG is 2400 x 1881).

The AR files (p3-export.js `arFiles`): every visible mesh of the viewer's root (stones and face designs; lines left out),
its world matrix applied, the texture's repeat and offset baked into the uv (map.matrix), the rock look flat-shaded with
face normals and its chip colors averaged into the color; inches x 0.0254 = meters, centered on x and z, lowest point y = 0,
y up, front +z. Colors passed as they are: three.js r128 has no color management, so material and vertex colors are
already the linear values its shaders use (decoding them again made the AR files darker than the screen); the
builder's own finish tint kept as emissive. Granite pictures JPEG 0.85 at
most 1024 px, face designs PNG at most 2048 px; a file over 8 MB is made again at 1024 / 512, one over 15 MB is refused.
Materials with the same values are shared; meshes are not merged.
- .glb: header glTF / 2 / length, JSON chunk padded with spaces, BIN chunk with zeros, views 4-byte aligned, POSITION with
  min and max, NORMAL, TEXCOORD_0 with v = 1 - v, indices 16-bit under 65,536 points else 32-bit, images by buffer view,
  samplers repeat (granite) or clamp, metallic 0, roughness from the finish, alphaMode BLEND for the designs, doubleSided
  as the Shape Builder's material.
- .usdz: a zip, every entry stored, flags 0, the CRC in the local and central headers, each entry's data at a multiple of
  64 bytes (padded with an extra field, id 0x1986), `proof.usda` first, then `textures/tN.png|jpg`. The usda: defaultPrim
  Root, metersPerUnit 1, upAxis Y; one Mesh per mesh (points, faceVertexCounts, faceVertexIndices, normals and st by
  vertex, extent, subdivisionScheme none, doubleSided, material:binding); UsdPreviewSurface with the picture
  (UsdUVTexture, sRGB, wrap repeat or clamp, scale for a tint and for the material's own see-through amount) or a
  color, roughness, metallic 0, opacity from the picture's alpha for the designs.
- Checked twice: by the page (P3Glb.check, P3Usdz.check) and by the add-on (Proof3DFiles.CheckGlb, CheckUsdz).
  Tests: p3-selftest.js (one triangle written and read back: 36 in = 0.9144 m, lowest y 0, glTF magic, length, alignment,
  POSITION min/max, v flipped, 16/32-bit indices; usdz entries, 64-byte offsets for many name lengths, CRC32("123456789") =
  CBF43926, a changed byte fails) and Proof3DSelfTest (good and broken .glb and .usdz made in C#, file pieces, numbered
  names, never replaced, never outside the folder, versions, pieces, the save steps run with stand-ins: no proofs.json,
  no upload).

## Round 14 (owner, 2026-12-08): assemblies and designs that load by themselves (code only, not tried in CorelDRAW)
Owner: "can we show a 3D proof from our 2D drawing?" The 3D Proof now follows the drawing by itself.
- **Auto reload.** While the docker is loaded (`Listen(true)` on Loaded, `Listen(false)` on Unloaded) it hears the
  drawing's ShapeCreated, ShapeChanged, ShapesDeleted, ShapeMoved, ShapeTransformed, ToolFinished, Activated and
  PageActivated events. Each one restarts a 1.8 s timer (`ChangeMs`). When it runs out, `Proof3DDocker.ChangeReady`
  (pure, self-tested) waits while the add-on is busy, while a face picture export runs or just ended (1.5 s), while the
  mouse button is down or text is being typed, or while CorelDRAW is not in front; then the page gets
  `{type:"event", panel:"p3", name:"changed"}`. Events from the add-on's own work (SbLinks.Busy, Proof3DArt.Exporting)
  are ignored, so a reload cannot set off another one.
- **The page** (`p3-app.js onChanged`, `P3Stack.whenChanged` / `afterRead`): skips while reading, saving or hidden,
  else calls `readStone` and loads again, with the designs, only when the drawing mark changed. "Load Again" stays for
  a load by hand; a DRAWING_CHANGED stop during a load is retried quietly up to 3 times. The startup load now brings the
  designs too (no more "Click Load Again" note).
- **Per-face marks and a picture cache.** `Proof3DStone.FaceMarks` gives each face page its own mark (`FaceMarkOf`:
  stone, face key, page and the page's design text, which now includes fill type and uniform colour). The drawing mark
  is made from the stones' tag text and these face marks (`DrawingMarkOf`). `Proof3DArt.Export` keeps the PNG of a face
  whose mark and pixel size did not change (`_cache`, key `stone|key|faceMark`) and exports only the edited faces;
  every folder still used is served (`_live`, `ArtFileIn`), the others are cleaned.
- **Edge strips.** A chamfer strip carries its design only when the Shape Builder marks it `exact: true` (a straight
  chamfer at its true width). `exact: false` (rounded, ogee, widened) stays plain granite with a note. A sloping face
  that says nothing about `exact` is mapped as before (`P3Map.facetData`).
- **Assemblies.** An assembly (a die on a base, maybe on a sub-base) is ONE stone: its parts carry `pieceRole`, so any
  base or sub-base piece makes it a ground ("base" row) item, moved as a whole so its own setback stays
  (`Proof3DStone.Tier(roles, pieceRoles)`). Its item type is the `primary` part's (the die), never the base's. A
  single stone (piece role only "die", or none) is tiered as before. The engine gets every piece's faces from
  `SBCore.facesSVG` (the Shape Builder answers for the whole assembly), keyed by the stone's part ids (`p2.front`); the
  3D meshes of the other pieces are keyed `uid|key` and turned into face keys by `P3Map.faceKey`.
- **Review fixes (round 14).** A click (Load Again, DeepCarve > 3D Proof, the page opening) sends `faceArt {fresh:true}`
  and every face picture is made again; only the automatic reload keeps unchanged pictures. The face mark also holds
  each shape's outline (width, colour), a fountain fill's colours and angle, its transparency, a curve's node count and
  length, and a PowerClip's contents. The automatic reload keeps the view as the owner turned it (`show(list,
  {keepView:true})`, unless the stones grew past the view). It hands the stones `onChanged` read to `load`, and
  readStone and faceArt each read the face pages' designs once (`Proof3DStone.FaceMarks` gives the mark and "has a
  design" together; `Export` takes the marks already read), so one reload reads them twice, not four times.

## The engraving carved in 3D (owner, 2026-12-09; code only, not tried in CorelDRAW)
Owner: "can we also sink the text into or the panels (based on the type) into the model to make the text look more real?"
Lettering and panels now look cut into the granite (or standing out of it) by their engraving type, in the 3D Proof,
the Shape Builder's 3D view and Export 3D / Make AR file (GLB and USDZ). The stone's mesh is NOT changed: the clean,
welded outward mesh of p3-mesh.js stays exactly as it was (0 inward faces). The design's overlay gets a normal map, an
occlusion map and (for leaf) a metal map, so it is lit as if it were cut. Real cut geometry is in docs\Later.md.
- **Mask** (`Proof3D\Proof3DCarve.cs`, `Proof3DArt.Capture`). In the same temporary copy the face's picture is made in,
  after the picture is saved, every shape is given one gray that names its cut class (gray = id x 17, ids 1..15, 0 = no
  design), fill and outline, no transparency, the top shape winning as in the drawing (a polish letter over its sunk
  panel). A picture becomes a box of the face class (inside its PowerClip when it was in one, so it does not cover the
  cuts round it); a shape that takes no colour is turned to curves, else left off (the log says so). A blend's or
  contour's steps are separated and take the class of the shape they belong to; drop shadows, inner shadows,
  extrusions, bevels and lenses are cleared (all only in the temporary copy). A no-fill frame on the design's box
  keeps the mask's box the picture's box. Saved as `n.mask.png`, same pixels, no anti-aliasing. The face JSON gets
  `carve: { mask, classes: [{ id, cls, profile, depth, metal }] }`. When the mask fails the design is shown flat with a
  note ("The X design is shown flat (its carving could not be read).") and the log says why.
- **The class of a shape** (`Proof3DCarve.Classify`, pure, self-tested): the outermost typed group's engraving type
  (old names read as the new; Sandblast sunk is V sunk), DeepCarveLook (reliefs, etchings), the Panels pieces (a sunk
  build's panel and outline are sunk; dark rings and single outlines are hard lines; frost panels and bands are the face;
  a sunk panel's drawn shadow is left off, the real occlusion takes its place, and it is also left off the colour picture
  when the mask is made; a mask that fails keeps the picture with its shadow), paint (leaf is metal), finish swatches,
  then the shop gray the shape is filled with (the
  lettering gray is V-cut, Polish is polish, the rest the face). Text with no type is V-cut.
- **The page** (`ui\proof3d\p3-carve.js`, `P3Map.dress`): a height field from each class's profile and the exact
  distance to its edge (Felzenszwalb), 'on' classes (V, U, skin, hard lines, flat, shape) cut into the floor they lie on
  (a V letter in a sunk panel is cut from the panel's floor), 'floor' classes (sunk panel, double sinkage) set that
  floor, 'top' classes (polish, raised, relief) measured from the face. Then a tangent-space normal map (+y up the
  picture; one picture serves three.js, glTF and USD), an occlusion (cavity plus depth, 0.3..1) split half into the map
  and half into the colour picture (a viewer that reads the map darkens the cuts once, one that ignores it still shows
  them), and a metal/roughness map for leaf. Maps are made at most 1.6 million pixels a face (2048 a side); a wall or a
  raised edge is never narrower than 2 pixels. The maps of a face are kept (the last 6) by its mask, classes, place and
  roughness, so the Shape Builder's redraw after each edit does not make them again; every map is freed with its mesh.
  Leaf is half metal in the app's own views (they have no reflections, a whole metal looks nearly black) and whole metal
  in the AR files.
- **Files**: GLB `normalTexture`, `occlusionTexture`, `metallicRoughnessTexture`; USDZ `inputs:normal`,
  `inputs:occlusion`, `inputs:metallic`/`roughness` connected to UsdUVTexture shaders read `raw` (normal scale 2, bias
  -1). Both files' checks fail on a material naming a missing picture. A file over 15 MB with its carving maps is made
  once more with the designs flat (their colours keep the cuts' shading), and the note says so.
- **The 0 x 0 design (fixed here).** CorelDRAW gives every shape on a page that is not in front a size of 0, with no
  error (log, 2026-12-09 10:23 on: every face skipped "design has no size"). The design and its face outline are now
  copied into the temporary document first and measured there against the outline's copy; still 0: the face page is put
  in front for a moment (events are off, the page in front comes back) and it is tried again; then each shape's
  DisplayCurve. A design measured 0 still is skipped with the shapes' count, the first one's type and whether its page
  was in front in the log. An unchanged face (same mark, same face size, same carving setting) is reused and never
  measured again; a picture whose mask failed is made again. The face mark also holds each shape's matrix and a curve's
  node box (read the same on any page), so a design moved on a page not in front still changes it. The outline's copy is
  found only by its outline tag when it had one ("outline copy not found" is its own reason in the log). Once a session
  the log compares the design's size on its page (not in front) with its size in the copy, to confirm the cause.
  The carving settings are in the drawing's mark and the Shape Builder's design mark, so turning carving off or
  changing a depth draws the designs again without Load Again.

### The depths assumed (owner to confirm; Settings > Proofs > 3D carving, each with Reset)
| Class | Engraving types | Profile | Default |
|---|---|---|---|
| vcut | V sunk, Sandblast sunk, V-tooled, painted or leafed letters, lettering with no type | V to the stroke's centre line | 1/8 in |
| ucut | U sunk | round bottom | 1/8 in |
| skin | Skin cut | flat floor, steep wall | 1/16 in |
| line | panel hard lines, Double outline | V | 1/32 in |
| sunkpanel | Sunk panel, Framed panel, a Panels sunk panel | flat floor, 0.04 in wall | 1/4 in |
| double | Double sinkage | two steps of half the depth, 1/4 in apart | 1/4 in in all |
| surface | Dusted (all), frost panels and bands, etchings, finish swatches, pictures | the face (colour only) | - |
| polish | Polish letter in panel, Polished inlaid, Polished edge, Polish outline letter | left at the face | - |
| raisedR | Round raised | rounded, standing out | 1/8 in |
| raisedS | Square raised, Raised panel | square, standing out | 1/8 in |
| shape | Shape carving | sunk with a rounded inner form | 3/16 in |
| relief | Bas-relief | domed, standing out | 1/4 in |
| highrelief | High relief | domed, standing out | 1/2 in |
The log says them once a session: "3d carve: depths assumed (owner to confirm): ...". Settings > Proofs > 3D carving >
"Show the engraving carved" off gives the flat pictures of before.
- Tests: p3-selftest.js (distance transform against brute force, each profile, a V letter in a sunk panel, normals,
  occlusion, PNG round trip, GLB and USDZ maps and their checks, dress carved and flat), Proof3DSelfTest "3d carving"
  (Classify for every type, old names, panels, paint and leaf; the table, clamps, settings, ids, grays, the mask
  address, the cache's reuse and the design's place in the copy's frame). `node tools\export3d-sample.js <folder>
  --carve` writes a sample with a made-up carved design and checks it.
