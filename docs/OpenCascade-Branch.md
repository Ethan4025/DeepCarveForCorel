# The OpenCascade branch (Exact 3D)

Branch: `opencascade`, in its own folder: `C:\Users\Ethan\Desktop\DC Desktop\DC-opencascade`.
The main add-on (`DeepCarveForCorel`, branch `main`) is not changed by any of this. Nothing here has been published.

Started 2026-12-09, after your words: "make a branch ... have one continue in opencascade.js and leave the other be ...
you can start rebuilding the 3D model", and "use both" (replicad on top of OpenCascade).

## What was rebuilt

The 3D model of a stone can now be made by OpenCascade, the same kind of engine that CAD programs use. It makes each
stone as a real, exact solid, then cuts it into triangles to show it and to export it.

- **Stones from the Shape Builder outline:** any outline the Shape Builder draws. This includes straight, serpentine,
  oval, heart and circle tops. A tablet or upright is built from its front outline. A base or other flat piece is built
  from its end shape.
- **Edges:** the edge shapes are kept in one simple list: chamfer, round-over, bullnose, ogee and cove. Adding a new
  edge shape is one line in that list. The Shape Builder's own edges are built from the same list:
  - Bevel and wash are built as a chamfer.
  - Pencil is built as a round-over.
  - Margin and OG are built from their own shape.
- **Polish margins:** the polished band is a face of its own, so it gets its own finish. It sits 0.004 in below the face,
  which is far too small to see.
- **Cut-outs** go right through the stone. **Recessed panels** (pockets) are cut to the exact depth asked for.
- **Save STEP** (new): a button on the Shape Builder's 3D view saves the stone as a STEP file, the file CAD programs and
  CNC software read. The file is in inches, with Z up. Since 2026-12-10 (branch save-3d) it goes to the order's **3D**
  folder when the stone is one of an order's drawing and that drawing is in front (the add-on only reads the drawing's
  file name to know the order, and checks it against the order the page showed), else Windows' Save window asks. **Shape only (no lettering)** beside it leaves out what is carved into the
  solid (`OccSpec.shapeOnly`: `spec.pockets`, `spec.lettering`); the Shape Builder puts neither in a spec yet, so
  today the solids are the same and only the file name says "shape only".

All of this runs in the page's own background worker, not in CorelDRAW. A slow stone cannot freeze CorelDRAW, and
there is no new CorelDRAW (COM) work.

## What is better

- Round edges are truly round and serpentine tops are truly smooth. They are no longer made of small flat strips.
- The exported 3D file (GLB / USDZ) is one closed mesh per stone, with every face pointing out. The tablet's bottom,
  which sits on the base, is still left out.
- The 3D view shows the old model at once, then swaps each stone for the exact one when it is ready.
- Changing a finish no longer builds the stone again; only the colors change.
- The 3D Proof waits for the exact stone before it takes its picture.

## What still uses the old model

These stones show the old 3D model, with a short note under the 3D view (and in the 3D Proof notes):

- **Stones with any rock pitch face.** Rock pitch stays a chipped look, not a CAD shape. The rock pitch bulges past the
  outline, so an exact face next to it left a gap in the export. Until the rock look can be built onto the exact faces,
  the whole stone stays on the old model. This covers most stones with the builder's default rock sides.
  Save STEP still puts the exact solid of a rock pitch stone in the file, because rock pitch is a finish, not a shape.
- **Slant and bevel tops** (a lifted top), and **wings**.
- **Diminishing edges.**
- **Lettering.** It is still carved with the picture method. There is no vector lettering outline to cut with yet.
- Anything OpenCascade cannot build. That stone keeps the old model, and the note says why.

If OpenCascade does not load at all, everything stays on the old model, with a note. It is tried twice, then left off
for that page.

## Sizes and speeds

Added to the installer: about 23.9 MB before zipping and about 7.4 MB zipped. Most of it is OpenCascade itself
(`replicad_single.wasm`, 22.9 MB). That file is kept on its own, as its LGPL licence asks.

Measured under node on this PC:

| What | Time |
|---|---|
| Load OpenCascade (once per page) | about 155 ms |
| Sample tablet and base, through the whole page path | about 430 ms |
| Serpentine, oval, circle tablet | 105 to 130 ms |
| Heart tablet | about 2.2 s (the slowest) |
| Each Shape Builder edge type | 60 to 110 ms |
| Edge shapes: chamfer / round-over / bullnose / ogee / cove | 14 / 18 / 23 / 180 / 135 ms |
| Export of an exact stone (GLB/USDZ mesh step) | 3 to 20 ms |
| STEP file of a tablet | about 55 ms, 27 KB |

A 1 in thick tablet with 2 in pencil edges used to freeze Export 3D for minutes. It now exports in about 2 s in total,
as one closed mesh. The export also has a time limit, so no stone can freeze the page.

Inside CorelDRAW (WebView2) the times will be somewhat slower. They have not been measured there yet.

## How to try it

1. Build and run the add-on from this folder (`DC-opencascade`), not from the main one.
2. Turn it on or off in **Settings > Proofs > "Exact 3D (OpenCascade)"**. It is on by default on this branch.
3. Open the Shape Builder and switch to the 3D view. To see exact stones, give every face a finish other than rock
   pitch, for example polished.
4. If a stone keeps the old model, the reason is in the note under the 3D view.
5. Click **Save STEP** on the 3D view to save a STEP file. Open it in any CAD viewer to check it.
6. To check that it loaded: in the 3D view's developer tools (F12), the console should say
   "Exact 3D: OpenCascade loaded in ... ms".

## Safety checks done

- The build check prints 7 OK lines, and all node self-tests pass.
- The exact 3D self-test (`ui\proof3d\occ\occ-selftest.js`, run by the build check) now also checks:
  - Every exported stone is closed.
  - A rock pitch stone stays on the old model.
  - A 0.5 in margin on a base exports cleanly.
  - A finish change does not rebuild the stone.
  - The 3D Proof wait works.
  - Save STEP leaves out a part that is not exact, and names it.
  - The worker's time limits work.
- Review fixes, all in step 5:
  - The worker takes one job at a time, so a waiting job is never timed out.
  - A slow first load counts as a failed load.
  - Only a stone that really failed is remembered as failed.
  - If OpenCascade crashes, a new worker is started.
  - OpenCascade memory is freed after each build.

## What is next

1. **Try it inside CorelDRAW.** This is the main open question. The worker and the 22.9 MB wasm must start inside the
   docker's browser (WebView2) under the page's security settings. If the console does not say "OpenCascade loaded",
   the fix is to serve the worker file with its own security header, not to loosen the page.
2. **Rock pitch on exact stones:** build the chipped surface from the exact face's own edges, so most real monuments
   can use the exact model.
3. **Slant and bevel tops, wings and diminishing edges** as exact solids.
4. **Real cut lettering:** once vector outlines of the lettering are available, cut it as real V-cut or flat-bottom
   grooves, by type, for more realistic sunk text.
5. **Save STEP on the 3D Proof page**, with the pieces stacked in place.
6. **Heart speed:** simplify the heart outline before it is built (2.2 s now).
7. Check where the note box sits under the 3D view in the real docker layout.
