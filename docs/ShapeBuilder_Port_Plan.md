# Shape Builder: what it does and how to bring it into DeepCarve for CorelDRAW

Source: the "DeepCarve Shape Builder" web page (claude.ai artifact 1ErZhS5gXboVAzh82QQnTP, version 1796098308-c37d).
A full copy of the page, exactly as served, is kept at `docs\reference\ShapeBuilder_artifact.html` (about 1.6 MB, most of it granite photos).
This plan was written on 2026-12-03 from that copy and from the add-on's code as it stood that day. Nothing in the add-on was changed.

---

## Part 1. What the Shape Builder does (in shop terms)

The Shape Builder is a one-page program for designing a single granite piece: you pick what it is, shape it, set the finish of every face and edge, add cuts and holes, and it prices the piece and makes engraving and 3D files. It runs in a browser with no server; everything is in one HTML file.

### 1.1 Screen layout

- **Top bar:** the DeepCarve name, three pages (**Builder**, **Library**, **Admin**), a summary of the piece (item, size, total or "Request for Quote") and an **Admin** switch. Admin shows extra buttons everywhere and the Admin page.
- **Tool rail (left):** four buttons that open one docked panel at a time (about 320 px wide): **Granite**, **Finishing**, **Engraving**, **Quote**. The Quote button shows a count of lines that have no price; Finishing shows how many additions are on the piece.
- **Viewer (middle):**
  - a **2D / 3D** switch;
  - a **Face** choice (Front, Back, Left End, Right End, Top, Bottom);
  - **Undo / Redo** (Ctrl+Z, 100 steps);
  - an **Edit Points** switch, with **Make Curve** and **Delete Point**;
  - a hint line.
- **Point editor:** takes over the viewer while a shape is being drawn. It has Make Curve / Make Corner, Delete Point, **Symmetric**, **Sized by** (width and depth, or radius, for corners), the finishing group (which sets the price), a name, and **Cancel / Use on This Piece / Save Changes / Save as New Type**.
- **Pop-up on the piece:** click a face, edge, corner or addition in 2D or 3D to get a small panel. It shows finish ticks with a ring on the standard finish, **Bill it / Include it** (charge it as finishing, or include it in the granite price), the shape rows, and the list of edges.
- **Dialogs:** shape upload, shape details, item type editor, and "place on the face" (draw a rectangle, oval or pen shape on a face that is laid flat).

### 1.2 Item types (what the piece is)

There are 16 built-in item types. An admin can add more.

- **Uprights** (shaped from the front): tablet, cross, vase, footstone, pedestal and others.
- **Profiles** (shaped from the end): base, flush, bevel, slant, bench top, ledger, coping.
- **Assemblies:** columbarium, built as 8 boxes.
- **Bench parts:** bench legs, bench pedestal.
- **Custom.**

Each item type sets:
- its family (upright, profile or assembly);
- its starting size, and the names of its three sizes (Length / Thickness / Height for an upright, Length / Width / Height for the others);
- how it is priced: square feet on length × height, square feet on length × width, per linear foot, or per piece;
- which size picks the price row;
- the **standard finish of every face**, and which faces may be engraved.

Sizes snap to 2" steps, go up to 120", and can be typed as 2-6 (2 ft 6 in) or in feet or inches.

### 1.3 Shapes (Library categories)

All shapes are drawn as points with curve handles, in a frame that stretches to the piece. The standard ones:

| Category | Standard shapes | Settings |
|---|---|---|
| **Top** | Flat, Oval, Serp, Rooftop (Gable), Half Serp, French Curve (3/4 Serp), Gothic (+$95) | Rise; flip left/right |
| **Side (end of an upright)** | Straight, Tapered In, Tapered Out, Convex, Concave | Amount in or out, left and right separately or the same |
| **Corner** | Sharp, Check, Round, Scotia (cove), OG, Straight Cut | Width × depth, or radius; finish. Per corner (top left, top right, bottom left, bottom right) |
| **Whole outline** | Single Heart (+$113), Double Heart (+$190), Circle/Oval, Diamond, Latin Cross (+$216) | Replaces the built outline |
| **Extra** (cut into a face) | Cross, Heart, Square and Circle cut-outs (through, 2" in from the edge), Recessed Panel (0.5" deep) | Where it may go (anywhere, set distance in, on an edge, on a corner), depth (through, recessed, surface) |
| **Edge** (cross-section) | Margin, Bevel/Chamfer, Diminishing Chamfer (tapers out), Drop Wash, Pencil Round, OG Edge | Size (from a list or typed), finish, where a taper runs out |
| **End profile** (for profile pieces) | Rectangle, Slant, Bevel | Top nosing, front nosing, drop |

Other shape settings:
- **Wings:** extra pieces on the left and/or right of an upright, each with its own width, height, rise, top and recess. Can match each other, on the front, the back or both.
- **When the piece stretches:** whether the rise, corners and sides keep their size or scale with the piece.
- **Shaped top on a slant or bevel:** a top shape can be put on a slant or bevel, and its rise lifts the sloped face.

### 1.4 Finishing (the Finishing panel)

- **Face finish grid:** one row per face and one column per finish (**Polished, Steeled, Sawn, Rock Pitch**), plus an extra-price column. A ring marks each face's standard finish; any other choice is an extra charge. "Reset to Standard" puts them back, and in Admin "Set as Standard" saves the current choice for that item type. With Symmetric on, the right end follows the left.
- **Edge finishes:** pick the edge shape, size and finish once, then tick every edge it goes on (top/front, top/left and so on). Edges that share the same settings are shown as one card.
- **Corners** (uprights): pick the corner shape, size and finish once, then tick the corners it goes on.
- **Additions:** each goes on a face, shows on the piece, and is cut out of the engraving area. The kinds are:
  - holes with a count and spacing, depth priced per inch (core hole, dowel);
  - flutes;
  - recessed areas, drawn as a rectangle, an oval or with the pen;
  - stipple;
  - spot joints (ground flat on rock pitch);
  - name chamfer (a bevel along part of an edge);
  - notches (cut into the outline of an upright);
  - drop wash, bevel front, facets, pencil round, tapered ends, ceramic photo, vase cut, wings.
- **Granite by part:** a different granite per part (for assemblies and bench parts).
- **Granite picker:** a search box over 58 granites (22 domestic, 36 imported), grouped Domestic/Imported with swatches. Most granites have a real photo (12" repeat); the rest get a drawn swatch. Library > Colors shows each granite at true scale, and an admin can set how many inches one photo repeat covers.

### 1.5 Pricing (the Quote panel)

- Each piece gets **granite lines** (the stone, by its item type's pattern and the price book's size row) and **finishing lines** (each face, edge, corner, shape and addition charged extra). Every line is rounded to the nearest $0.50.
- A line with no rate in the price book makes the piece a **Request for Quote**. The banner says how many lines are missing.
- **Price book:** "Central Granite 2026 · Georgia Grey". Its tables are:
  - stone by thickness break (4, 6, 8, 10, 12 and 14 in);
  - finishing per linear foot and per square foot;
  - tops, margins and corners;
  - slant face rates;
  - additions;
  - finishing types (members) with their sizes and prices.
  A finishing type is sized by stretch, a list of sizes, or a fixed size, and priced per linear foot, per square foot or each, by finish, with a minimum.
- **Save This Piece / Saved Pieces:** keeps the whole piece (shape rules, faces, additions), so it can be opened and stretched later. (Not in the add-on since 2026-12-06: a stone in the drawing is opened again with Edit selected.)
- **Price Engine Hand-Off:** a JSON block that holds:
  - the item type and its pricing pattern;
  - the price book name and the granite;
  - each part's granite and size;
  - the granite lines and the finishing lines (with face and Request for Quote flags);
  - every face's finish and billing;
  - the total, and the lines that are Requests for Quote.

### 1.6 Engraving and 3D files (the Engraving panel)

- **Faces for Engraving:** every face, edge and corner surface is laid flat at true size. Curved and sloped faces are unrolled, so a curved top comes out as long as the curve. Each face is its own SVG file, sized to the face, with these layers:
  - **engravable**;
  - **non-engravable** (locked);
  - two unseen margin outlines, **0.5"** and **1"** in from the edge.

  Holes and additions are cut out of the engravable area. There is a download for all faces as one ZIP, and a download or copy for each single face.
- **Engraving rules** (Admin):
  - Rock Pitch is never engraved.
  - An exemption allows engraving on a finish where a rule would stop it.
  - "No engraving" can be set by finish, and by item type and face.
- **3D file:** the whole stone, standing upright, with every cut and the rock pitch surface. It downloads as **STEP** (CAD programs open it as a solid; flat faces are true flat faces) or **STL** (a mesh), in inches or millimetres.

### 1.7 The 3D view

The 3D view is drawn with three.js. It shows:
- each face and edge with the granite photo and a finish look (polished shine, steeled, sawn, pitched rock with a rough surface);
- real cuts for holes, notches and chamfers.

You can turn the view, zoom, and click a face to select it.

### 1.8 Library and Admin pages

- **Library** (everyone): Top Shapes, Side Shapes, Corners, Edges, Extras, Shapes (outlines), Colors. You can search, filter by group and tag, and **Use** a shape on the current piece.
- **Admin:**
  - **Asset Library:** the same categories with **Upload DXF or SVG**, **Draw New**, **Copy**, **Points**, **Details**, **Approve** and **Delete**.
    - New and changed shapes wait as **Pending** until approved.
    - A changed shape is saved as a new **version**, so pieces built with the old one keep it.
    - Details sets the name, group, tags, finishing type, what it is drawn for, which item types it applies to, where it fits, whether it can be flipped, and its drawn size.
  - **Pricing:** Price Book grids, Finishing Types, Finishes, Additions.
  - **Items and Rules:** Item Types (the editor in 1.2), Engraving Rules.
- **Upload a shape:** reads DXF (lines, arcs, circles, polylines with bulges, ellipses, splines, copied exactly as Bezier curves) and SVG (paths, polygons, rects, circles and ellipses, with transforms). The upload dialog:
  - picks the longest outline;
  - shows it **As Drawn** with its real size and on a **Sample Tablet**;
  - offers Rotate and Mirror and a choice of units;
  - fits the shape to its category's frame.

### 1.9 Where it keeps things

- **Stored data** is in four collections:
  - **types:** custom shapes;
  - **defs:** item types, finishing types, finishes, additions, engraving rules and granite pattern sizes;
  - **books:** price books;
  - **assets:** saved pieces.
- **Where the data lives:** in the browser's localStorage under `deepcarve-sb-<collection>`, or in a shared claude.ai database (`window.claude.use('db')`) when the page is shared. Downloads use `window.claude.use('downloads')` when they are available.
- **Outside files it needs:**
  - the Geist fonts from Google Fonts (since 2026-12-06 the add-on bundles them in ui/fonts instead; see docs/Fonts.md);
  - three.js r128 from cdnjs.

  Everything else is inside the page, including the granite photos as base64 JPEGs. The page says the granite photos are supplied by Gemstone Memorials.
- **No hand-off to CorelDRAW.** The only exports are the SVG/ZIP, STEP, STL and the hand-off JSON. There is no DXF export of the outline.

---

## Part 2. How it maps onto our add-on

### 2.1 What the add-on has today

| Area | Today | Where |
|---|---|---|
| Stone builder | Five tops (serp, half serp, roof, oval, flat), length/height, drop and taper per side, roof peak offset, base (auto length = die + 12"), base margin strip, two vases, fills on/off, live preview on the drawing | `Tools\Shapes\ShapesStone.cs`, `ShapesBuilder.cs`, `ShapesPreview.cs`, `ShapeBuilderPanel.cs`, `ui\tools\shapes.js` |
| Parts on the drawing | Curves named **Die**, **Base**, **Base margin**, **Vase left**, **Vase right**, each tagged `DeepCarveShape` = `{stone, part, settings}`; editing replaces the stone in one undo step and keeps any granite already on it | `ShapesBuilder.Build`, `KeepFinish` |
| Pieces | Snapping, joint lines, riders. A shape counts as a piece if it has `DeepCarvePiece`=1, a `DeepCarveShape` tag, or a `DeepCarveGranite` tag | `Tools\Pieces\*` |
| Granite | `DeepCarveGranite` tag `{granite, name, finish, k, stain, tile}`; library is the Granite textures plus our own | `Tools\Fills\*` |
| Docker | WebView2 page `https://deepcarve.local/tools.html`; tabs Granite, Panels, Lettering, Shapes, Plot, Help; `DCT.call(panel, action, args)` → `IToolPanel.Handle` on Corel's thread; `ToolsDocker.Push` for events | `Tools\ToolsDocker.cs`, `ui\tools.html`, `ui\tools\core.js` |
| Drawing work | `ToolKit.Run(undoName, work)`: one undo step, inches, redraw. Tags are shape properties (`GetTag` / `SetTag`) | `Tools\ToolKit.cs` |
| Settings | `%LOCALAPPDATA%\DeepCarveForCorel\tools.json`; own files under `Documents\DeepCarve` | `ToolSettings`, `ToolPaths` |
| Pricing | DeepCarve's quote calculator uses `/api/item-types`, `/api/pricing/config`, `/api/pricing/stones/for-line-item`, `/api/pricing/finish-rates/for-line-item`, `/api/pricing/services/for-line-item` (read-only so far) | `docs\DeepCarve_API_Map.md` |

So the Shape Builder is a much bigger version of our Shapes tab. Ours draws one upright on a base; the Shape Builder adds every item type, corners, edges, wings, outlines, extras, additions, per-face finishes, pricing and engraving faces.

### 2.2 Recommended approach

**Put the Shape Builder's 2D editor and side panel in the Shapes tab of the DeepCarve Tools docker, and let C# draw the result on the CorelDRAW page as tagged granite pieces.** The 2D view in the docker is the designer's working view, and the CorelDRAW page is the proof.

1. **Host it in the Shapes tab.**
   - The builder becomes `ui\tools\shapebuilder\` (its own JS and CSS files split out of the one page).
   - The current simple builder becomes its quick mode, or is retired once the new one covers it.
   - The docker is narrow, so the four rail panels become sub-tabs (Granite, Finishing, Engraving, Quote) under a small 2D preview. **Open full builder** opens a wider window: the same page in a second WebView2 window, the way DeepCarve Files does.
   - Library and Admin pages stay out of the docker (see 2.4).
2. **Send outlines and piece data to C#.** A new action on the shapes panel, `build`, receives one message per piece:
   - each part's **outline** as SVG path data in inches (the page already samples every Bezier, and can send the true Bezier nodes instead);
   - its **role** (die, base, base margin, vase, wing, slant, bevel, bench top, column part...);
   - its **size**, **granite** key, **face finishes**, **top / side / corner / edge / profile** choices and **additions**;
   - the page's whole piece state `P`, so the piece can be edited again.

   C# draws each part with `ToolKit.Run`:
   - one undo step;
   - parts named by role;
   - tagged `DeepCarveShape` with the existing tag (`stone`, `part`) and a new `builder: "sb"` field holding the piece state;
   - granite put on through the existing Fills code (`DeepCarveGranite`), so snapping, joint lines, riders, plot and proofs work unchanged;
   - the same replace-in-place and keep-the-granite rules as `ShapesBuilder.Build` today.

   The end view of a profile piece (slant, bevel) can be drawn as a second shape, tagged as a side view, for the "side profile" CM idea.
3. **Read existing pieces back for re-editing.** `load` already finds the selected stone. It returns the stored piece state, so the docker opens exactly that piece. Stones built by the current builder (no `builder` field) are converted to the new piece state: serp/roof/oval/flat top, drop as rise, taper as side amount, base, margin and vases as parts.
4. **Reuse as-is:**
   - the geometry code: built outline, special outline, profiles, shaped tops on slants, edges, corners, holes and extras, wings, columbarium parts, notches;
   - the 2D drawing with handles and click-to-type sizes;
   - the point editor;
   - the DXF/SVG reader with exact spline conversion;
   - the face finish grid, edge and corner cards and additions panel;
   - the pricing code (`priceAll`), kept for a local estimate and a Request for Quote check;
   - the laid-flat engraving faces and their SVG layers;
   - the Price Engine Hand-Off JSON shape.
5. **Change:**
   - **localStorage / claude.ai db → our files.** Write a small `store` adapter with the same `storeSet / storeDel / onSnapshot` calls, backed by a new `ShapeBuilderPanel` action that reads and writes JSON files:
     - custom shapes and item types in `Documents\DeepCarve\Shapes\`;
     - saved pieces in `Documents\DeepCarve\Pieces\`;
     - the last-used values in `tools.json` (`shapes.builder2`).
   - **Price book → DeepCarve pricing.** Item types, stone prices by size, finish rates and services come from the DeepCarve pricing API (the calls in the API map), cached for the session.
     - The page's DEF_BOOK stays only as an offline fallback, clearly marked "estimate".
     - Finishing types are mapped to DeepCarve Finish Types / Finishing.
     - A piece's hand-off JSON goes to the order's quote once a write call is confirmed.
   - **Granite list → our granite library.** Map the 58 GR_LIST granites to the keys `FillsGranite` uses. The 2D preview uses our own granite tiles (the same pictures CorelDRAW fills with), so the docker and the drawing match. The embedded base64 photos are dropped from the page.
   - **Fonts offline.** Geist and Geist Mono are bundled in `ui\assets\fonts` with `@font-face`. `tools.html` loads them from Google today, and that changes too.
   - **Downloads.** `window.claude.use('downloads')` → a `save` action that shows a Windows Save dialog (or writes into the order's folder). ZIP, SVG, STEP and STL output stays.
   - **Admin switch.** It follows the DeepCarve sign-in role (admin or not) instead of a switch anyone can flip.
6. **Drop:**
   - the **3D view** (three.js, WebGL, rock pitch meshes, 3D picking): too heavy for a docker, and three.js would have to ship offline;
   - the **Admin pricing pages** (Price Book grids, Finishing Types, Finishes, Additions rates): these belong in deepcarve.online's Pricing module, which already has Item Type, Price Matrix, Finish Types, Finishing and Services;
   - the **Item Types admin**, if DeepCarve's item types are the master list (see the open questions);
   - shared claude.ai storage and the "Pending approval" flow, unless the owner wants approval kept (see the open questions).

   STEP/STL export depends on the 3D mesh code (`solidTris` runs on three.js meshes). Drop it at first; bring it back later only if the shop needs it, using a small mesh builder that does not draw anything.

### 2.3 Approved CM items it already covers

| CM item (docs\CM_Manual_Feature_Ideas.md) | Covered by | Gap |
|---|---|---|
| Top and end shape maker (Yes) | Top, side and corner shapes, rise, taper, flip, symmetric | Add "Straight diminish" and "Rounds" as named sides if they differ from Tapered and Convex |
| Edge profiles (Yes) | Margin, bevel/chamfer, diminishing chamfer, drop wash, pencil round, OG; corner check, round, scotia | Bead, batter, arris and apex are not there; add them as edge or corner types |
| Taper and nosing (Yes) | Tapered sides; top and front nosing and drop on profile pieces; tapered ends addition | Reverse taper on thickness |
| Base with wash and rabbets (Yes) | Drop wash, bevel front, base item type, margin edge, check corners | Front and end rabbets as named options; sub-base and plinth as stacked parts |
| Marker templates and side views (Yes, changed) | Flush, bevel, slant (top or front nosing), ledger, upright, end profile view | The isometric "3-D look" on the proof is not covered once 3D is dropped. It could be a flat isometric drawing made from the same faces (later step) |
| Named piece types (Yes) | Item types and part names (die, base, wings, vase, bench parts, columbarium) | Cap, sub-base, plinth, post, band and insert roles; stacking order belongs to Pieces |
| Different granite per piece (Yes) | Granite by Part | None |
| Vases and accessories (Yes) | Vase item type, core hole and dowel additions | Drain-hole note text |
| Cremation and garden: cremation bench (Yes, some) | Bench top, legs, pedestal | Sundial is not there |
| Insert/inlay in another granite (Yes) | Recessed panel extra, recessed area addition, ceramic addition | The insert as its own piece with its own granite |
| Slab sizes from DeepCarve (Changed) | Sizes in 2" steps, price by thickness break | The size lists must come from DeepCarve's Price Matrix |
| Overall sizes per piece (Yes, changed) | Each part's sizes are known | The info bar must read them from the tags |
| Per-face finish editor | Listed as "handled by the DeepCarve quote module" | The Shape Builder already has one. This needs a decision (see the open questions) |

### 2.4 Step list with effort

Estimates are working days for one developer who knows this code. They assume the page's own code is lifted, not rewritten.

| # | Step | Days |
|---|---|---|
| 1 | Split the page into `ui\tools\shapebuilder\*.js` and css; remove the 3D view, the photo data and the claude.ai calls; bundle the Geist fonts; make it load in the Shapes tab (narrow layout with sub-tabs) | 3 |
| 2 | Storage adapter and C# file store for custom shapes, saved pieces and last-used values | 1.5 |
| 3 | `build` action: outline + role + granite + finishes → tagged CorelDRAW curves in one undo step, replacing in place; granite put on through Fills | 3 |
| 4 | `load` back from the tags, plus conversion of stones built by today's builder | 1.5 |
| 5 | Granite list mapped to our library keys; preview uses our tiles | 1.5 |
| 6 | Read item types and sizes from DeepCarve; price lines from the pricing API, with the local book as a marked fallback | 4 |
| 7 | Engraving faces: save SVG/ZIP through a Windows Save dialog or into the order folder; optional "place face on page" | 1.5 |
| 8 | DXF/SVG upload and the point editor in the docker (or the wide window) | 1.5 |
| 9 | "Open full builder" window (second WebView2 window sharing the panel bridge) | 1.5 |
| 10 | Pieces and info bar: roles from the new tag, per-piece sizes and finishes on the proof info bar | 2 |
| 11 | Help article and testing on real orders (upright on base, slant, bench, columbarium) | 2 |
| | **Total** | **about 23 days** |
| Later | Flat isometric view for proofs (CM item); STEP/STL without three.js; missing edge types (bead, batter, arris, apex); sundial | 5–10 |

### 2.5 Open questions for the shop owner

1. **Finishes per face:** the CM list says the DeepCarve quote module handles the per-face finish editor, but the Shape Builder already has one. Should the add-on keep the finish grid and send it to the quote, or show only what the quote module stores?
2. **Pricing master:** is DeepCarve's Pricing module the only price book? Can the local "Central Granite 2026" book go, apart from an offline estimate? And should shape surcharges (Gothic +$95, hearts, Latin cross) move into DeepCarve?
3. **Item types:** should the builder's 16 item types be replaced by DeepCarve's item types, or kept, with DeepCarve's names mapped onto them?
4. **Shape approval:** keep the Pending → Approved step for new shapes? If yes, who approves, and should approved shapes be shared through DeepCarve so every PC sees them, rather than each PC's own folder?
5. **Granite photos:** the page's photos are said to come from Gemstone Memorials. May we use them, or should the builder use only the granite fills we already have?
6. **3D:** is the 3D view or the STEP/STL file needed in CorelDRAW at all, or is a flat isometric picture on the proof enough?
7. **Engraving faces:** where should the laid-flat face SVGs go: a download, the order's folder, or straight onto a new CorelDRAW page for the stencil work?
8. **Today's Shapes tab:** retire it once the new builder is in, or keep it as a quick mode for a plain die on a base?

---

## Appendix A. Technical notes

### A.1 Page structure (from the saved copy)

- **Whole page.** One IIFE in a single `<script>`. Vanilla JS with a small `h(tag, attrs, ...children)` element builder. `refresh(quiet)` rebuilds the panels; `LAST = {e, parts, q, marks}` holds the result of the last build.
- **Key state:**
  - `P`: the piece;
  - `eff()`: the piece with defaults filled in;
  - `buildParts(e)`: the list of parts, each `{id, name, kind: upright|profile, dims, front|prof, fdefs, pos}`;
  - `S`: the stored collections;
  - `ED`: the point editor;
  - `VIEW` / `FACE`: the view and face shown;
  - `ADMIN`.
- **Shape type:**
  - fields: `{kind, name, nodes:[{x,y,hi:[dx,dy],ho:[dx,dy],smooth}], sizing, group, def:{rise|amt|w|h|d}, drawnFor, appl, items, flip, set, tags, status, ver, lineage, place, inset, depth, recess}`;
  - built-in ids look like `top:serp`, `corner:round`, `edge:margin`, `profile:slant`; custom ids are `c:<storeId>`; one-off shapes are `job:<n>`.
- **Unit frames per kind:**

  | Kind | Frame |
  |---|---|
  | top | x 0..1, y 0 (shoulder) .. 1 (full rise) |
  | side | x = in or out by amount, y 0..1 up the side |
  | corner | from (0,1) to (1,0) |
  | outline / profile | x 0..1, y 0..1, bottom flat |
  | extra | a closed loop in a 0..1 box |
  | edge | x 0..1, y 0..1, looking at the end of the stone |

- **Piece `P`** (from `newPiece`):
  - name, itemType, granite, unit;
  - `dims {length, width, height}`;
  - `outlineMode built|special`, outline, top, rise, flip, sym;
  - `leftType / leftAmt / rightType / rightAmt`;
  - `corners {tl,tr,bl,br: {type,w,d,r,finish}}`;
  - `profile`, `prof {topNosing, frontNosing, drop}`, `asm`;
  - `faces {'part.face': {finish, billing: granite|finishing}}`, `partGranite`;
  - `extras [{uid,type,x,y,w,h}]`;
  - `edges {'part.a~b': {type,size,finish,fade}}`;
  - `wings {on, sides, match, faces, L, R}`, `margin`;
  - `additions [{uid, def, variant, finish, qty, len, area, face, dx, dy, w, h, h2, depth, gap, side, shape, pts}]`;
  - `stretch {rise, corners, sides}`, `unitPrice`.
- **Surface keys:** `part.face` (e.g. `main.front`), `part.e_a~b` (an edge), `part.c_tl` (a corner) and `part.a_<uid>` (an addition). These keys can go into the CorelDRAW tag so finishes survive a round trip.

### A.2 Proposed message shapes

These are additions; the existing `load / update / create / cancel` actions stay.

```
DCT.call('shapes', 'sbBuild', {
  stone: "<id being edited or null>",
  piece: { ...P },                          // stored on every part for re-editing
  parts: [
    { role: "die", name: "Die", granite: "gt/GeorgiaGrey",
      path: "M0 0 C... Z",                  // inches, y up, die bottom-left at 0,0
      offset: [x, y],                       // where the part sits relative to the die
      size: { length, width, height },
      faces: { front: "polished", back: "polished", top: "polished", left: "steeled", right: "steeled", bottom: "sawn" },
      edges: [ { on: "top~front", type: "edge:margin", size: "1", finish: "polished" } ],
      holes: ["M... Z"] }                    // through cut-outs, drawn as combined curves
  ],
  endView: { path: "M... Z" } | null
}) -> { stone, replaced }

DCT.call('shapes', 'sbLoad') -> { stone, piece | null, legacy: { settings } | null }
DCT.call('shapes', 'sbStore', { op: "get|set|del", coll: "types|defs|assets", id, data })
DCT.call('shapes', 'sbSave', { name, mime, base64 })      // engraving ZIP or SVG
DCT.call('shapes', 'sbPrices', { itemType, granite, dims }) // via the DeepCarve pricing API (SbPricing.PricesAsync, never called, was
                                                            // deleted in the 2026-12-05 cleanup; the page prices through the 'sizes' and 'pricing' bridge actions, ShapeBuilder_Bridge.md 3.6 and 3.7)
```

- **Tag on each part:** `DeepCarveShape = {"stone": id, "part": role, "builder": "sb", "piece": P}`. Part names stay plain words (Die, Base, Base margin, Vase left, Vase right, Wing left, Wing right, Slant, Bevel...).
- **Granite:** written through `FillsGranite.WriteTag`, so Pieces (`KindOf` → Builder) and Plot treat the parts as today.
- **Large tags:** Corel shape properties hold strings. A full `P` is a few KB, which should be fine; check this with a columbarium (8 parts).

### A.3 Things to watch

- **Coordinates.** The page draws with y down in SVG and y up in its own geometry. `ShapesPath` is y up in inches. Send the page's own geometry, not the SVG.
- **Curves.** `sampleNodes` turns curves into polylines for drawing. For CorelDRAW, send the Bezier nodes (`{x, y, hi, ho}` after placing them in the frame), so the curves stay true curves. Otherwise the outline gets many points, which matters for plotting.
- **Notches.** These change the outline (`notchOutline`), so they must be sent as part of the part path, not as a separate cut.
- **Cut-outs.** Holes and through extras become holes in the part's curve (combined), not separate shapes. Otherwise the granite fill covers them.
- **Docker width.** The panel is about 320 px in the page; the docker is often narrower. The finish grid has a column per finish and needs about 300 px.
- **Fonts.** `tools.html` and `index.html` load Geist from Google today. Bundle them for offline use at the same time.
- **Granite photos.** The base64 photos make up most of the 1.6 MB page. Leave them out of the shipped add-on (see question 5).
- **Old DXF reader.** If an older DXF reader is wanted for the shop's existing shape files, the page's `parseDXF` and `chainSegs` can run in the page unchanged. Nothing has to be ported to C#.

## Owner's decisions, 2026-12-03 evening (these override the plan above)

- **Own docker:** the Shape Builder gets its own "DeepCarve Shape Builder" docker (opens floating and large; can be docked or moved to a second screen). No second "full builder" window (step 9 changes to this). One button in the Shapes group + one DeepCarve menu entry; cog = shared Settings page, (?) = Help.
- **Old Shapes tab: retire it.** The Shapes tab/toolbar entry opens the Shape Builder docker. Stones built by the old builder are converted when loaded.
- **Finishes:** keep the per-face finish grid in the builder; finishes go on the proof info bar and are sent to DeepCarve's quote.
- **Prices:** DeepCarve's Pricing module is the only price book. The local "Central Granite 2026" book stays only as an offline fallback marked "estimate"; shape surcharges (Gothic, hearts, Latin cross) belong in DeepCarve.
- **Item types:** keep the builder's 16 types and map them to DeepCarve item types ONLY where the match is certain. Leave the uncertain ones unmapped and list them for the owner to go over.
- **New shapes:** no approval step; saved shapes go straight into a shared DeepCarve shapes folder every PC uses.
- **Granite pictures:** the Gemstone Memorials photos are the shop's own and may be used. The granite texture swatches are not theirs and will all be replaced before launch: start by adding the Gemstone photos to the DeepCarve granite library (under Documents\DeepCarve\Granite Fills, never editing the Granite textures) and preferring them over the texture swatches of the same granite.
- **3D:** no 3D view and no STEP/STL export, BUT keep the builder's geometry/model code the same so 2D shapes and curves come out exactly as they do now. Do not rewrite the curve math; only remove the on-screen 3D view.
- **Engraving faces:** always placed on a new CorelDRAW page of the order drawing. Faces that carry a design are also saved to the order's folder; faces with no design are not saved.
