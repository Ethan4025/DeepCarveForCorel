# Finishing match: Shape Builder to DeepCarve quotes (2026-12-07)

This is a plan for your approval. Nothing here is built yet. Today the add-on sends the granite only. It sends no finishing and no services.

## 1. How it works

- **One button.** Prices are asked only when the user presses **Request Quote** at the end of the Shape Builder. There are no price checks in the background while the user works. Until then the builder shows the lines but no prices. A line that has no DeepCarve match is shown as **Request for Quote** and is not sent as finishing.
- **The add-on says which face and which finish.** For each billed face it sends the DeepCarve group, the sides (front, back, left, right, top, bottom) and the finish. It never sends square or linear feet.
- **DeepCarve works out feet and price.** The site measures the sides from the stone's size and applies its own minimums (for example 24" per side for 2" Margins).
- **Starburst is a service, added at upload.** In the Shape Builder, Starburst is only a look. It makes no line there. When the design is uploaded, the Starburst service is added to that piece's quote. Its name and how its square feet are measured are still open (questions 1 and 2).
- **A change makes a quote revision.** Changing a piece or its artwork after the quote exists makes a new revision of the quote. This is not proven yet. Today the add-on's change call overwrites the same version instead. It also refuses quotes that have finishing, services or adjustments added by hand on the site (questions 9 and 10).

## 2. Finish names

| Shape Builder finish | DeepCarve finish | How sure |
|---|---|---|
| Polished | Polish (the site says Polish, not "Polished") | Sure on beta (name and number). Production's numbers were never read, so match by name. |
| Rock Pitch | Rock Pitch | Sure on beta (name and number). Which groups offer it is not recorded. |
| Sawn | Sawn | Sure on beta (name and number). Which groups offer it is not recorded. |
| Steeled | Steeled | Sure on beta (name and number). Which groups offer it is not recorded. |
| Starburst | none. It is a service, not a finish (section 4). | Your decision. |
| A finish your shop added | the DeepCarve finish with the exact same name, if there is one | Guess. Otherwise Request for Quote (question 15). |

A finish must be on the group's own finish list. If it is not (for example Rock Pitch on Face), the line becomes Request for Quote.

## 3. One table per piece type

How to read the tables:

- **Since 2026-12-08 (owner: "the quote that was sent to the deep carve quote did not include the finishing, or the base (and the base finishing)") every face is sent, its standard finish too.** A face at its standard finish says "Standard finish: Request Quote sends it, DeepCarve prices it." A standard face DeepCarve has no group for is left off quietly (the log says which); a changed or billed face DeepCarve has no group for is still said in the note. The hidden setting `shapebuilder.quote.standardFaces` = false goes back to the old way (standard faces make no line). Your shop can change the standards with "Set as Standard", so "standard" means your shop's standard. Whether DeepCarve's granite price already includes these standards is not proven (question 5): if it does, the standard lines are billed twice.
- **Review fixes (2026-12-08).** A face kept in the granite with "Include it" at a finish that is NOT its standard is sent but not marked standard, so a missing DeepCarve group shows as Add in DeepCarve. A standard face is never put on the same DeepCarve line as a billed face, and each piece shows one "Standard face finishes" price line (the sum of DeepCarve's lines for its faces not billed as extra). Two linear-foot runs on the same side from different edges (a tablet's front/top and back/top chamfers) are two DeepCarve lines, so both runs are billed.
- **The log says what each quote line got** (owner, 2026-12-08): "shape builder: quote line N (Type): X finishing asked (S standard), P put on, H held back", then each held-back face and why.
- **Same group and same finish become one line** with several sides (for example front and back on one Face line).
- **Left follows right.** Mirror (symmetry) is on by default for every piece. The right end, right wing, right corners and right edges copy the left ones. They are sent as one line with both sides.
- **Before sending,** the add-on checks that the group is on that item type's list, that the finish is on the group's list, and that the sides are allowed. If not, the line is Request for Quote.
- **Sure** means the site data proves it. **Guess** means the meaning fits but it is not proven. **No match** means the line is Request for Quote.
- Only the Bevel's finish list was ever read on the site (Face, Straight Side, Oval Top, Oval Bevel Tops, 2" Margins, Dowel Hole). Every other item type's list was never read.

### Tablet (also Bench Legs, Bench Pedestal, Vase, Cross, Pedestal)

Only Tablet is a DeepCarve item type. Bench Legs, Bench Pedestal, Vase, Cross and Pedestal are not, so all their lines are Request for Quote until they get an item type (question 11).

| Shape Builder | DeepCarve group | Sides | Finish | How sure |
|---|---|---|---|---|
| Front (standard polished) | Face | front | the face's finish | Guess. Face is the only square-foot group seen. |
| Back (standard polished) | Face | back | the face's finish | Guess. |
| Front and Back, same finish | Face, one line | front + back | the shared finish | Guess. |
| Top, flat (standard rock) | Face or Straight Side | top | the face's finish | Guess. The top is a narrow strip across the thickness (question 3). |
| Top, serp (standard rock) | Serp Top | top | the face's finish | Guess. Your own proof table shows "Serp Top – Polish (Top)" on a Tablet. A serp top at rock pitch (the Tablet default) makes no line. |
| Top, oval | Oval Top | top | the face's finish | Guess. Seen on the Bevel list only. |
| Top, other shapes (rooftop, half serp, French curve, gothic, your own) | none | - | - | No match. |
| Left / Right End, straight (standard rock) | Straight Side | left, right | the face's finish | Guess. Its unit and allowed sides were never recorded. |
| Left / Right End, tapered, convex or concave | Straight Side, or none | left, right | the face's finish | Your decision (question 4). Today the builder prices these ends exactly like straight ends. |
| Left / Right End, your own side shape | none | - | - | No match. |
| Bottom (standard sawn) | Face or Straight Side | bottom | the face's finish | Guess, rarely needed. Same narrow strip as the top (question 3). |
| Special outline (heart, cross, circle...): Front and Back | Face | front, back | the face's finish | Guess, same as a plain Tablet. |
| Special outline: Top and Ends | none | - | - | No match. Corners are not offered on special outlines. |
| Left / Right Wing Face (recessed wings) | none | - | - | No match. These recessed panels have no site side. |

### Base, Flush, Bench Top (also Ledger, Coping, Footstone, Custom)

Base and Flush are DeepCarve item types. Bench Top is one on production, not on beta. Ledger, Coping and Footstone have none (question 11). DeepCarve's own Custom item type is priced by hand, so a builder Custom piece is Request for Quote.

| Shape Builder | DeepCarve group | Sides | Finish | How sure |
|---|---|---|---|---|
| Top (standard polished) | Face | top | the face's finish | Guess. |
| Front (standard rock; Flush: sawn) | Straight Side | front | the face's finish | Guess. |
| Back (standard rock; Flush: sawn) | Straight Side | back | the face's finish | Guess. |
| Left / Right End (standard rock; Flush: sawn) | Straight Side | left, right | the face's finish | Guess. |
| Several of front, back, ends with the same finish | Straight Side, one line | all of those sides | the shared finish | Guess. |
| Bottom (standard sawn) | Face | bottom | the face's finish | Guess, rarely needed. |
| Your own end profile, "Priced as the Item Type" | as the rows above | - | - | Guess, same as a plain piece. Flush cannot have its own profile. |
| Your own end profile with no price group | none | - | - | No match. |

### Bevel

| Shape Builder | DeepCarve group | Sides | Finish | How sure |
|---|---|---|---|---|
| Bevel Top, the sloping face (standard polished) | Face | top or front | the face's finish | Guess. Face is on the Bevel list. Which side it is was never shown (question 6). |
| Front, when the profile has a drop (standard rock) | Straight Side | front | the face's finish | Guess. Straight Side is on the Bevel list. |
| Back (standard rock) | Straight Side | back | the face's finish | Guess. |
| Left / Right End (standard rock) | Straight Side | left, right | the face's finish | Guess. |
| Bottom (standard sawn) | Face | bottom | the face's finish | Guess, rarely needed. |
| Shaped top, oval or serp | the Bevel Top line above, or Oval Bevel Tops / Serp Top in its place | top | the top's finish | Guess. The builder adds no extra line for these. Use the Face line or the shaped-top group, not both (question 7). |
| Shaped top, other shapes (rooftop, half serp, French curve, gothic) | none | - | - | No match. Note: today the builder adds this line even at the standard finish (question 7). |

### Slant

| Shape Builder | DeepCarve group | Sides | Finish | How sure |
|---|---|---|---|---|
| Slant Face (standard polished) | Face | front | the face's finish | Guess. |
| Back (standard sawn) | Face | back | the face's finish | Guess. |
| Left / Right End, triangular (standard rock; the builder counts "each") | Straight Side | left, right | the face's finish | Guess. The site's unit may not fit a triangle. |
| Front Nosing (standard rock) | Straight Side | front | the face's finish | Guess. It clashes with the Slant Face, which is also front (question 8). |
| Top Nosing (standard rock) | Straight Side | top | the face's finish | Guess. |
| Shaped top | as for Bevel | top | the top's finish | as for Bevel. |
| Bottom (standard sawn) | Face | bottom | the face's finish | Guess, rarely needed. |

### Columbarium

| Shape Builder | DeepCarve group | Sides | Finish | How sure |
|---|---|---|---|---|
| Every face and edge of base, walls, back, shelf, doors and cap | none | - | - | No match. Columbarium is not a DeepCarve item type. |

### Pet Marker, VA Marker, Backer

These DeepCarve item types have no Shape Builder piece. Nothing to match.

### Edges and margins (all piece types)

"Add Edge Finish" starts on Margin, 2", Polished. Edge finishes offered are Sawn, Steeled and Polished. Putting an edge where a corner is resets that corner to Sharp.

| Shape Builder | DeepCarve group | Sides | Finish | How sure |
|---|---|---|---|---|
| Margin 2" on a Base, Flush, Bevel or Slant top edge: top/front edge, top/back edge, top/left end, top/right end | 2" Margins | front, back, left, right | Sawn, Steeled or Polish | Sure that the group exists on Bevel with Front, Back, Left and Right, a 24" minimum per side, and $93.60 per side on production's own screen. Guess: which edge is which side, and the price through the add-on (beta gave $0). |
| Same 2" margin on several edges, same finish | 2" Margins, one line | all of those sides | the shared finish | Same as above. Production's screen: front + back $187.20, all four $374.40. |
| Margin 2" on a Tablet, on an edge of the front or back face (owner, 2026-12-08) | 2" Margins | top, left, right (the other face of the edge) | Sawn, Steeled or Polish | Guess: the group name on a Tablet was never seen on the site (question 12). A margin on the bottom edge is not sent. |
| Bevel or dimensional chamfer on a Tablet's front or back edge (owner, 2026-12-08) | Chamfers | top, left, right | the chamfer's finish | Guess: the group name. The chamfers of one side on the front and the back are one line (it may count them once). |
| Margin 2" on any other edge (upright corners, bottom edges, Slant nosing edges) | none | - | - | No match. |
| Margin 1", 1.5", 2.5", 3", 4", 5" or 6" | none | - | - | No match, unless the site has such groups (question 13). |
| The old on/off margin setting stored with each piece | - | - | - | Does nothing. Remove it. |
| The 0.5" and 1" margin layers in the face drawing | - | - | - | Not a finish. They are engraving guides. |

## 4. Not finishing

- **Starburst.** A look only in the builder (2D, 3D and CorelDRAW). No line in the builder. At upload, the Starburst service is added to that piece. DeepCarve services seen so far are priced per piece (flat) or per instance (price x quantity). No per-square-foot service has been seen. So either the site measures the Starburst area, or you allow the add-on to send its square feet as the quantity (question 2). This replaces the older notes that looked for a Starburst finish type.
- **Shape patterns** (gothic top, heart, double heart, circle, diamond, cross outline). The builder adds these "to the granite price". This happens on Tablets and also on Bevel and Slant shaped tops. A Cross piece always gets "Latin Cross Pattern". Service by exact name, or Request for Quote (question 14).
- **Additions** (notch, name chamfer, facets, recessed area, stipple or thermal finish, tapered ends, core hole, dowel or lug hole, spot joint, ceramic picture recess; hidden unless your shop shows them: flutes, wire saw cut-out, drop wash, bevel front, pencil round, vase cut). Each is sent as a service by its exact name, or is Request for Quote. Notch, name chamfer, drop wash, bevel front, facets and pencil round carry a finish. A service has no finish, so the finish would be lost (question 14).
- **Dowel or Lug Hole.** The site has a "Dowel Hole" finish group (per instance) on Bevel. The names differ, and the builder's dowel has no finish, so it cannot match that group today (question 16).
- **Corners** (check, round, scotia, OG, straight cut). Tablets only. Each carries a finish. Service by name, or Request for Quote. None seen on the site.
- **Other edges** (bevel or chamfer, diminishing chamfer, drop wash, pencil round, OG). Service by name, or Request for Quote. None seen.
- **Extras** (Wire Saw Cross, Heart, Square, Circle; Recessed Area). Tablets only. Service by name, or Request for Quote.
- **Recessed Wings** (the cut). Quantity is the number of wings, doubled when recessed on front and back. Service by name, or Request for Quote.
- **Lettering and artwork.** These come from the CorelDRAW design, not from the Shape Builder. Letters go to "Additional Character" ($3 each on beta and on production's screen). Names and dates go to a sized service such as "Additional Names & Dates (24"-30" Single Memorial)", so the right size must be picked (question 17). Artwork goes to services such as "Sandblast - Corner Artwork".

## 5. Questions for you

1. Starburst: what is the exact name of its DeepCarve service?
2. Starburst area: should the site measure it, or may the add-on send its square feet (the one exception to "never send feet")?
3. On a Tablet, is a billed flat top (or bottom) "Face" or "Straight Side"?
4. Tapered, convex or concave ends: send them as "Straight Side", or always Request for Quote?
5. Does DeepCarve's granite price already include each piece's standard finishes (for example a Tablet polished front and back, rock ends and top)?
6. On a Bevel, is the sloping polished top side Top or side Front?
7. On a Bevel or Slant with an oval or serp top, send the Face line, or "Oval Bevel Tops" / "Serp Top" instead? And should a rooftop or gothic top still be charged when it is at the standard finish?
8. On a Slant, which side is the front nosing, since the face is already Front?
9. When a site user has added finishing, services or adjustments by hand, should a new revision keep them or replace them?
10. How should a quote that was already sent be revised: reopen it as a draft, or start a new revision?
11. Should Bench Legs, Bench Pedestal, Vase, Cross, Pedestal, Ledger, Coping, Footstone (Flush?) and Columbarium get DeepCarve item types, or stay Request for Quote?
12. Do 2" Margins apply to a Tablet, and if so, which sides?
13. Are there margin groups for sizes other than 2"?
14. Should shape patterns, additions, corners, other edges and extras be services on the site? Will you add them, and should their finish be part of the name?
15. Should a finish your shop added be matched to a DeepCarve finish by name, or always be Request for Quote?
16. Are "Dowel or Lug Hole" and "Dowel Hole" the same, and which finish should it use?
17. How should the add-on pick the size of "Additional Names & Dates" (for example 24"-30" Single Memorial)?
18. Beta priced 2" Margins at $0 while production charged $93.60 per side. Should beta be fixed before finishing is tested there? (A $0 line must never be sent with totals that match, or beta may save a quote.)

## 6. Sources

- `ui\shapebuilder\sb-data.js`: shapes and groups 17-55; finishing types 65-94; faces 101-107; standards and item types 108-127; finishes 129; additions 130-148.
- `ui\shapebuilder\sb-app.js`: finish choices 426; new piece and defaults 455-466; mirror 469-482; edge names 644-660; Tablet parts 906; price lines 989-1064 (faces 989-1006, patterns 1011 and 1039, shaped tops 1037-1043, end profile 1044, wings 1030, edges 1045-1054, additions 1055-1064); Set as Standard 1858; edge defaults 1998-2006.
- `ui\shapebuilder\sb-corel.js`: background price check 76-81 (replaced by the one button).
- `src\DeepCarveForCorel\ShapeBuilder\SbPricing.cs`: finish matching skipped when there is no finish, 517.
- `src\DeepCarveForCorel\ShapeBuilder\SbSiteBook.cs`: finish names, services, lines with no finishing or services.
- `src\DeepCarveForCorel\ShapeBuilder\SbQuote.cs`: Update Quote refusal 407-409.
- `docs\QuoteIntegration-2026-12-07.md`: line 9; section 2 lines 42-64 (change, new version and refresh calls); section 4 lines 125-134 ($0 margins); section 5 lines 150-159 (the background-check text is replaced); section 6 lines 163-238 (item types, Custom, finishing, finish names, Starburst line 221 replaced, services); section 13 lines 379-417 (production screen); section 14 lines 471-488.
- `docs\Later.md`: lines 91-95 (open points; Starburst finish type replaced); lines 243-245 (your proof table, "Serp Top – Polish (Top)").
- `docs\ShapeBuilder_ItemType_Mapping.md`: line 38 (Footstone as Flat Marker or Flush).

## 7. What beta's finishing lists say (read 2026-12-07, Georgia Grey, read only)

These are beta's finishing groups for each item type, with their units, allowed sides and minimums. Production's lists
could not be read from the open production tab: that account answered 404 and showed only Pet Marker and Custom. They
may differ from beta, so the add-on matches by name and refreshes the lists at every sign-in, or at least once a week.

| Item type | Group | Unit | Finishes | Allowed sides | Min L x W |
|---|---|---|---|---|---|
| Base (12) | Face | sq ft | Dusted, Polish, Rock Pitch, Sawn, Steeled | (none listed) | - |
| Base | Straight Side | lin ft | all five | front back left right | - |
| Base | Bevel Front | lin ft | Polish, Rock Pitch | front | 24 |
| Base | 2" Margins | lin ft | Polish, Sawn, Steeled | front back left right | 24 |
| Tablet (13) | Face | sq ft | all five | - | - |
| Tablet | Back | sq ft | all five | - | W 4 |
| Tablet | Flat Top / Serp Top / Oval Top | lin ft | all five | top | 24 x 4 |
| Tablet | Half Serp Top, Roof Top, Gable Top, Ridge Top, Apex Top, Bevel Top | lin ft | Dusted, Polish, Rock Pitch, Sawn (some unread) | - | - |
| Tablet | Straight Side | lin ft | all five | left right | 24 x 4 |
| Tablet | Chamfers | lin ft | Polish, Steeled | - | 24 x 12 |
| Tablet | Notch (up to 3"), Deep Notch, End Notch | each | Polish, Steeled (Notch also Sawn) | - | W 4 |
| Tablet | Saw Notch (Corner), Spot Joint | each | Sawn | - | W 4 |
| Slant (14) | Face, Full Face, Back | sq ft | Face/Back all five; Full Face Polish, Steeled | - | 24 x 10 |
| Slant | Flat Top / Serp Top / Oval Top | lin ft | all five | top | 24 x 10 |
| Slant | Front Nosing | lin ft | all five | front | 24 x 10 |
| Slant | Straight Sides | per piece | all five | - | W 10 |
| Slant | Corner Rounds | per piece | all five | - | 12 x 12, min charge 35 |
| Slant | 2" Margins | lin ft | Polish, Sawn, Steeled | - | W 10 |
| Bevel (15) | Face | sq ft | all five | - | - |
| Bevel | Straight Side | lin ft | all five | front back left right | - |
| Bevel | Oval Top, Oval Bevel Tops | lin ft | Oval Top all five | - | L 24 |
| Bevel | 2" Margins | lin ft | Polish, Sawn, Steeled | front back left right | 24 x 24 |
| Bevel | Dowel Hole | each | Sawn | - | - |
| Flush (16) | Face | sq ft | all five | - | - |
| Flush | Straight Side | lin ft | all five | - | 72 x 12 |
| Flush | Pencil Round | lin ft | Polish, Sawn | front back left right | 24 x 24 |
| Flush | 2" Margins | lin ft | Polish, Sawn, Steeled | - | L 24 |
| Flush | Dowel Hole | each | Sawn | - | - |

What this settles:
- Tablet tops have their own groups: Flat Top, Serp Top, Oval Top, Half Serp Top, Roof Top, Gable Top, Ridge Top,
  Apex Top and Bevel Top. So a Tablet's top is never "Face".
- A Tablet's back is its own group, "Back". The front is "Face".
- Notches, chamfers and spot joints are finishing groups, priced each or by linear foot. They are not services.
- Slant ends are "Straight Sides", priced per piece.
- "Dusted" is a finish type on most groups. Starburst is not a finish type.
- Some groups (Straight Side on Base and Bevel) have all-$0 cells on beta. A $0 line must never be sent with totals that
  match, or beta may save a quote.

Services on beta (Tablet, 57 in all): 54 are priced each, 2 per piece and 1 by the square foot ("Full Engraving on
Back", minimum charge 404). So a service can be priced by the square foot, but **there is no Starburst service on beta**.
DeepCarve needs to add a "Starburst" service priced by the square foot before the add-on can price it.
