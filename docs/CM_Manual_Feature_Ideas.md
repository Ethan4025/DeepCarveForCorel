# Feature ideas from the CM (Certified Memorialist) manual: decided list

These ideas were inspired by the MBNA Certification Manual (paraphrased, not quoted). The shop owner reviewed them on 2026-12-03. This list keeps only the ideas marked **Yes**, **Changed**, **Maybe** or **To discuss**, with the details folded in. Ideas marked No were removed. Ideas the DeepCarve quote module will handle are listed at the end so they are not built twice.

Status words: **Yes** = build it. **Changed** = build it the way the owner described. **Maybe** = later, if time allows. **To discuss** = talk it over before building.

## 1. Engraving, carving and finish

| Status | Idea | What it does |
|---|---|---|
| Yes | **Carving type tag on every object** | Tag lettering, panels and emblems with how they are cut: skin cut, U sunk, V sunk, dusted letter in polish, polish letter in panel, dusted outline letter, polish outline letter, plus frosted, outline frosted, raised, round raised, double sinkage, sunk/raised panel, screen (lace) panel, bas-relief, etching, gold leaf, lithichrome paint, and the shop's own types. The proof shows the look, the info bar lists the types used, and plot pages know which stencil layer each object is on. (Being built now for the first seven types.) |
| Yes | **More lettering presets** | One-click V sunk, sandblast sunk, double outline (a deep outline around a polished letter on a frosted panel, or the reverse) and polished edge (a deep letter with a polished border in a frosted panel). Each sets the outline, offset and fill layers it needs and adds its legend line. |
| Yes | **Polish/frost swap on a panel** | One click swaps a panel between polished letters on a frosted background and frosted letters on a polished background. The info bar wording updates. |
| Yes | **Outline style that fits where the letter sits** | For outline styles such as polished inlaid, the tool checks whether the letter is inside a panel or on the polished face and picks the right edge (deep blast in a panel, frosted edge on polish). |
| Yes | **Cut-type advisor** | Warns or suggests when the cut type and the stone don't suit each other. Examples: U sunk or frosted on dark granite so letters read light; sunk into a steeled or frosted panel for dark letters on a light background; V-tooled only on polish. |
| Yes | **More finish swatches** | Proof swatches and tags for blued frost, steel-shot frost, stippled, bush-hammered (axed), pitched/rock pitch edge and buffed polish, next to the current shop greys. |
| Yes | **Paint and gold leaf** | Lithichrome colours (common shades) and gold leaf as fills for letters and carvings, shown on the proof and listed as an engraving type for the quote. |
| Yes | **Bas-relief (carved panel) look** | A low-relief effect for emblems and panels that draws a raised, shaded carving on the proof. It is listed as its own carving type. |
| Yes | **Etched portrait/scene panel** | A panel for laser or hand diamond-etched portraits and scenes. It holds a placed photo shown as an etching preview (grey on black), is tagged laser or hand etched, and warns if the granite is too light to etch well. |

## 2. Design checks

| Status | Idea | What it does |
|---|---|---|
| Yes | **Layout balance check** | Before a proof goes out, measures how much of each face is lettering, ornament and open polish. Checks the family name's size and height on the tablet, the side margins and symmetry. Flags crowded, too high/low or lopsided layouts, with ranges the shop can adjust. |
| Yes | **Font mix limit** | Warns when more than two or three font families are used on one stone. Offers proven font sets (name + dates + epitaph) in one click. |
| Yes | **Minimum letter size check** | Flags text whose letter height or stroke is too small to blast or read for its cut type (for example thin strokes in deep V sunk), using shop minimums per cut type. Works with the blastable 0.08 in check being built now. |
| To discuss | **Same-day birth/death dates** | A date layout for when both dates are the same day: one date set between a star and a cross, used automatically when the order's dates match. |
| To discuss | **A few design options side by side** | Two or three design versions (A/B/C) on one proof page instead of a big catalogue, each tied to its own quote. The owner likes the idea and wants to talk it through first. |

## 3. Shapes, pieces and components

| Status | Idea | What it does |
|---|---|---|
| Yes | **Named piece types that stack and snap** | Every granite piece has a role: tablet/die, cap, first/second/third base, sub-base, plinth, pedestal, wings, post, vase, bench, ledger, slant, bevel, flat marker, band, insert. Snapping knows the stacking order (a die sits on its base), and proofs, the info bar and the quote use the right part names. Builds on the snapping being built now. |
| Yes | **Top and end shape maker** | Draws a tablet from a top style (flat, oval, serpentine, gothic, gable/rooftop, straight) and an end style (straight, concave, convex, straight diminish, rounds), with width, height, arc rise and taper as settings. The result is a granite piece ready for fills and snapping. |
| Yes | **Edge profiles** | One-click chamfer, bead, batter (taper), check (rabbet), arris and apex on a piece, drawn on the proof and listed in the finish info with sizes. |
| Yes | **Taper and nosing** | Normal or reverse taper on width or thickness, and front/top nosing on any piece. |
| Yes | **Base with wash and rabbets** | A base maker that draws the wash bevel on the base top (polished wash / front wash). It can add front or end rabbets, a shoulder, sub-base or plinth, all as pieces that snap together. |
| Yes, changed | **Marker templates, side views and 3-D views** | Starting templates for flush/grass, bevel, slant (top or front nosing), ledger, upright tablet on base and monolith, with a side profile showing drop, slant angle and nosing. The owner added: build **isometric (3-D look) shapes** of each item type to show on the proof as well. |
| Changed | **Band builder** (replaces the nameplate band idea) | The designer draws or edits one small section inside a box. The tool repeats (tiles) it into a full band, either **one-way** (from one end to the other) or **centered** (starting at the middle and running around the edge in both directions). Only one section needs designing. |
| Yes | **Insert/inlay in a different granite** | An insert piece (for example an absolute black etched panel) set into a stone of another colour or into rough rock, with its own fill, recessed outline and quote line. |
| Yes | **Different granite per piece** | Easily set a different granite colour for each piece (statue, die, base), listed per piece in the info bar and quote. |
| Yes | **Classical columns and ornaments** | Resizable column and pilaster pieces in the five orders (Tuscan, Doric, Ionic, Corinthian, Composite), plus capitals, canopy, buttress and acanthus, for upright monuments, mausoleum fronts and niches. |
| Yes | **Border and molding patterns** | Repeat patterns that run along a path, panel edge or cap: egg-and-dart, dentil, Greek key (fret), scroll, ogee, scotia, fluting, serpentine. |
| Yes | **Vases and accessories** | Vases, urns and benches as pieces, with drain-hole notes and dowel/mounting marks. |
| Yes, some | **Cremation and garden templates** | Starter shapes with typical sizes and lettering areas: **cremation bench** and **sundial** (chosen 2026-12-03). Not wanted: boulder with plaque, bird bath, columbarium niche front, cremation upright and flat markers. |
| Changed | **Slab sizes from DeepCarve** | Thickness and size drop-downs filled from DeepCarve's Price Matrix (Pricing module) when making dies, markers and bases, with the shop's defaults first. Any size can still be typed. |
| Maybe | **Rough boulder outline from a photo** | Trace a rough or native stone from a photo into a granite piece, so lettering and plaques can be laid out on the real shape. |

## 4. Sizes on the proof

| Status | Idea | What it does |
|---|---|---|
| Yes, changed | **Overall rise and sizes, per piece** | Part of the proof info bar: width × thickness × height for **each piece**, plus the overall rise of the stacked pieces. |

## 5. Design time and revisions

| Status | Idea | What it does |
|---|---|---|
| Yes | **Revision count and design fee** | Count proof versions per order (this also fills the info bar's version). Flag orders with many revisions and, if the shop wants, add a design fee. Design time comes from the time tracker (first design vs revisions vs added time). |

## 6. New tools the owner asked for

| Status | Idea | What it does |
|---|---|---|
| Yes | **Character count per piece** | Counts the letters on each granite piece, only for text that is on the piece (never the info bar). Settings choose whether **spaces, commas and periods** count. The count shows per piece, can go in the info bar, and can feed the lettering price. |
| Yes | **Lot number tool** | Puts a lot number in a corner of a piece. The number is typed in, and the settings choose size, font, corner, alignment, and paint colour or no paint. |

## Handled by the DeepCarve quote module (not built here)

- **Finish code picker**: standard trade codes per piece (Pol 2, Pol 5, B/S, BRP, PT&M, PFT, PB, PW…) expanded to plain English.
- **Per-face finish editor**: click the faces of a piece (front, back, top, ends, margin, bevel/wash) to set polished, steeled, sawn, rock pitch or axed; the code (e.g. Pol 3) and the balance finish follow.

The proof info bar will show whatever finish the quote module stores for each piece.

## Terms to use in drop-down lists

- **Carving/lettering types:** Skin cut, U sunk, V sunk, V-tooled, Sandblast sunk, Round raised, Square raised, Double outline, Frost inlaid, Frost edge, Polished inlaid, Polished edge, Dusted letter in polish, Polish letter in panel, Dusted outline letter, Polish outline letter, Frosted, Outline frosted, Double sinkage, Raised panel, Sunk panel, Framed panel, Screen (lace) panel, Shape carving, Bas-relief, High relief, Etching (laser / hand diamond / colour), Gold leaf, Lithichrome paint.
- **Surface finishes:** Polished, Buffed, Honed, Sawn, Steeled (dusted), Frosted, Blued, Steel-shot frost, Stippled, Bush-hammered (axed), Rock pitch (pitched), Carbo.
- **Top shapes:** Flat, Straight, Oval, Serpentine, Gothic, Gable (rooftop).
- **End shapes:** Straight, Concave, Convex, Straight diminish, Rounds.
- **Edge profiles:** Chamfer, Bead, Batter (taper), Check (rabbet), Arris, Apex, Fluting.
- **Piece roles:** Tablet/die, Screen, Cap, First/second/third base, Sub-base, Plinth, Pedestal, Wings, Post, Vase, Bench, Ledger, Slant, Bevel, Flat marker, Band, Insert.
- **Marker types:** Flush/grass marker, Bevel marker, Slant marker (top nosing / front nosing), Ledger, Upright tablet on base, Monolith.
- **Moldings:** Egg-and-dart, Dentil, Greek key (fret), Scroll, Ogee, Scotia, Fluting, Serpentine.
- **Column orders:** Tuscan, Doric, Ionic, Corinthian, Composite.

## Owner's answers, 2026-12-03 evening (use these when building)

- **Band builder:** the band either follows the **top shape** of the piece (tile repeats along the top outline, inset from the edge) or, if that option is off, runs **straight across the face** as a strip. One-way or centered tiling in both cases.
- **Revisions:** track each proof revision and the design time spent on each one (first design, revision 1, 2, …) and **export** it to DeepCarve (order note). No fee or costing in the add-on: DeepCarve's main application does the costing.
- **Paint (lithichrome) colors**, exact values:

| Name | Hex | | Name | Hex |
|---|---|---|---|---|
| Violet | #5E2E6A | | Tan | #A26928 |
| Purple | #190740 | | Light Brown | #B68336 |
| Blue | #113870 | | Warm Brown | #854F1B |
| Light Blue | #1386C5 | | Maroon | #5E2130 |
| Dark Green | #054C3E | | Dark Brown | #352624 |
| #5 Green | #196743 | | Rust Red | #7A371E |
| Leaf Green | #467741 | | Red | #E63232 |
| Light Green | #70C6A2 | | Pink | #CE7A90 |
| Light Yellow | #F9E91B | | Flesh | #F6D3D1 |
| Golden Yellow | #EAC31F | | Gray | #262628 |
| Auburn Orange | #D2721C | | | |

  Metallic paints: Silver #778184, Gold #82743D, SF 80 Gold #897638, Bronze #5D4732.
  Leaf: **gradient fills for Gold leaf, Silver leaf and Copper leaf**.
- **Font sets:** use the MLC fonts. Most sets: a roman font for the names, Elbreco or Vermarco (more popular) for the epitaph; family names use more detailed fonts. Make starter pairs for the owner to review. Settings also need a **smallest size allowed per font** (used by the minimum letter size check).
- **Panels keep their line width (owner request, 2026-12-03):** name-and-date panels and family-name panels keep the same outline (line) width when stretched or resized: the add-on corrects the stroke after any resize of a tagged panel (DeepCarvePanel), and in Panels tools.
- **Panel proportion check + quick fix:** part of the design checks: compare the names/dates block to the panel it sits in, and the family name to its panel; flag panels that are too small (crowded) or too large (lost text) using adjustable ratio ranges in Settings. A one-click "Fit panel to names" tool resizes the panel around its text to a good proportion (margins in Settings), keeping the line width the same.
