# Shape Builder and the DeepCarve quote module (research, 2026-12-07)

**Built from this the same night (sitebuild batch):** the real price addresses and the formulas in the Shape Builder,
Send to Quote (granite lines only), the real order status (Q3) and Admin from the account role (Q11). What was left out
and why: docs\Later.md, first section. Contract: docs\ShapeBuilder_Bridge.md 3.6, 3.7 and 3.14.
**Changed after the beta test of 2026-12-07 (section 14):** the price check sends -1 (proven: always 409, nothing
saved), quotes carry the item type's weight, and the preferred supplier is read from the whole Price Matrix.
**Changed after review (same night):** the price check sent stone totals of 1 at the time (proven in section 4); since
the beta test it sends -1 (section 14); Update Quote is refused when the quote has finishing, services or adjustments added on the site; a quote is
kept by order + stone id, so only a stone already put in CorelDRAW can be sent; Admin = role "admin" or
`item_type_configuration.update` true (question 5 still open), with the PC switch when DeepCarve says neither.

Owner, 2026-12-06: "We need to fully integrate the design tool with the quote module. You can test anything you want
on beta.deepcarve.online and when you connect it use deepcarve.online." Also Q3 (show each order's real status) and
Q11 ("Can we check the user type?").

Everything below was read on **beta** (`https://beta.deepcarve.online`, API `https://api-beta.deepcarve.online`),
signed in as the owner's account, on the night of 2026-12-06/07, from the site's own front-end code and the calls it
makes, plus the company's price engine source (`price-engine-src\deepcarve-price-engine-main`, "a little old but
still a good representation") and Calculation_Formulas.pdf. Production (`deepcarve.online`) was **not** opened or
called for sections 1 to 12; section 13, added later the same night, used only the production New Quote screen in
Test org, and nothing was saved there. No code was changed in this batch. No token, cookie, e-mail or customer value was written down: the values
below are field names, price-book data (stone colors, suppliers, rates) and formats only.

## 1. Short answers

| Question | Answer |
|---|---|
| Can the add-on make and change a quote on the site? | **Yes, proven on beta.** `POST /api/quoting` made quote Q-0002-26-2075, `PUT /api/quoting/{quote}/versions/1` changed its length, `PATCH /api/quoting/{quote}/status` archived it (section 4). |
| Can the add-on get the site's exact price without saving? | **Yes.** The server is the price authority: send the line with any totals and it answers `409 PRICING_CHANGED` with the current price of every part of every line, and saves nothing (section 5). |
| Does the Shape Builder's current pricing work? | **No.** `SbPricing.cs` reads the right addresses but expects per-square-foot rate rows; the site answers with price cells per size bracket that feed a per-item-type formula. Every line comes back Request for Quote today (section 7). |
| Q3: real order status | The order list's `status` is the real status (`Revise`, `DesignUploaded`, `Confirmed`, `Production`, `Ready to Ship`, `Ready to Deliver`, `Delivered`), and it equals `order_status` in the order detail (56 of 56 orders checked). `DeepCarveMapper.MapOrder` (`Connection\DeepCarveMapper.cs` lines 149-150) throws it away and sets `Draft`. Fix: show that word (section 8). |
| Q11: user type | **Yes.** `GET {web}/api/auth/session` gives `user.role` (`"admin"` for the owner's account), `user.org_type`, and `user.permissions`: one entry per site area with `create/read/update/delete/export/hard_delete` true/false (section 9). |

## 2. The calls (all with `Authorization: Bearer <accessToken>`, `Accept: application/json`)

Quote module (`/admin/quotes`, front-end module in chunk `7691-*.js`; base `/api/quoting`):

| Call | What |
|---|---|
| `GET /api/quoting?page=&limit=&search=&status=` | List. `{ data: [quote], pagination: { totalRecords, totalPages, currentPage, pageSize }, tiles }` |
| `GET /api/quoting/{quote_no}` | One quote with `versions[]` |
| `GET /api/quoting/{quote_no}/versions/{n}` | One version with `items[]` (the line items) |
| `POST /api/quoting` | Create (proven) |
| `PUT /api/quoting/{quote_no}/versions/{n}` | Change a version (proven) |
| `POST /api/quoting/{quote_no}/versions` | New version (not tried) |
| `PATCH /api/quoting/{quote_no}/status` | `{ action, version, versions }`; actions seen in the page: `reopen_draft`, `mark_sent`, `archive` (archive proven) |
| `POST /api/quoting/{quote_no}/refresh` | `{ source_version }`: reprice into a new version (not tried) |
| `POST /api/quoting/{quote_no}/confirm` | Confirm: turns the quote into an order (not tried: it makes an order) |
| `POST /api/quoting/{quote_no}/versions/{n}/send` | **E-mails the quote to the client. Never call from tests.** (not tried) |
| `POST .../decline`, `POST .../change-request`, `DELETE /api/quoting/{quote_no}` | Not tried |
| `GET/POST /api/quoting/{quote_no}/notes`, `PUT .../notes/{id}` | Notes `{ text, version }` |
| `GET /api/quoting/{quote_no}/audit-log`, `GET .../versions/{n}/pdf`, `GET .../documents`, `GET /api/quoting/orders/{order}/source` | Read |

Price book (front-end chunk `9309-*.js` / `1210-*.js`):

| Call | What it gives |
|---|---|
| `GET /api/item-types` | `{ data: [ { item_type_id, name, code, primary_axis, item_price_mode, item_pricing_pattern, item_price_preset, item_price_formula[], weight_formula[], finishing_pricing_pattern, finishing_sides, input_fields[] … } ] }` |
| `GET /api/pricing/config` | The engine's whole organization config: `{ version, markupChain: [ { orgId, entries: [ { category: "item_type" | "finishing" …, entityId, multiplier, fixedAmount } ] } ], freight, itemTypes }` (same shape as the price engine's `OrganisationPricingConfig`) |
| `GET /api/pricing/price-matrix` | `{ itemTypes, columns: [ { itemTypeId, itemTypeName, bracketId, label: "8\" Bevel", key } ], entries: [ { colour, code, rows: [ { stoneId, supplierName, isPreferred, limitsByItemType, prices: { "<itemTypeId>:<bracketId>": price } } ] } ] }` |
| `GET /api/pricing/stones/for-line-item` (no query) | `{ entries: [ { name, code, supplierId, supplierName, isOwn, itemTypes: [ { itemTypeId, stoneId, legacyId, bounds, cells: [ { id, bracketId, price } ] } ] } ] }` |
| `GET /api/pricing/finish-rates/for-line-item?stoneId=&itemTypeId=` | `{ entries: [ { id, name, finishNameId, finishTypes: [ { id, name } ], rates: [ { id, pricingType, minimumCharge, itemType: { id, bounds, allowedSides, dimConfig }, cells: [ { id, bracketId, finishTypeId, price } ] } ] } ] }` |
| `GET /api/pricing/services/for-line-item?stoneId=&itemTypeId=` | `{ entries: [ { id, name, serviceNameId, pricingType, minimumCharge, itemType, cells: [ { id, bracketId, price } ] } ] }` |
| `GET /api/pricing/adjustment-types?limit=200` | `{ entries: [ { id, name, category, operator: "subtract" …, valueMode, valueKind } ] }` |

Note the query names: `stoneId` and `itemTypeId` (camel case), where `stoneId` is the stone's `stoneId` for that item
type (from stones/for-line-item), not the color name.

## 3. What a quote line item looks like (same shape as an order's `lineItemList` row)

```
{ order_line_item_id (null when new), line_item_no,
  item_type: "Bevel", fk_item_type_id: 15,
  stone_color_name: "Georgia Grey", supplier_name, fk_supplier_id,
  fk_stone_color_pricing_id   = stones/for-line-item  itemTypes[].legacyId
  fk_ps_stone_id              = itemTypes[].stoneId
  fk_ps_stone_price_id        = the cell's id for the bracket
  fk_bracket_id = priceKey    = the cell's bracketId (the size bracket, e.g. 8" Bevel)
  granite_length, granite_width, granite_height, granite_quantity,
  granite_total_price (required), granite_base_price, granite_weight,
  finishing: [ { fk_finish_rate_group_id (entry id), fk_finish_rate_id (rate id), fk_finish_rate_price_id (cell id),
                 fk_finish_type_id, group_name, type_name, fk_finish_service_name, fk_finish_service_type_name,
                 quantity, total_price, top, bottom, left, right, front, back } ],
  service:   [ { fk_service_rate_group_id (entry id), fk_service_rate_price_id (cell id), group_name,
                 service_group_name, service_type_name, quantity, total_price,
                 is_price_adjustment: false, fk_adjustment_type_id, price_adjustment_type, adjusted_price } ] }
```

The server adds `pricing_source: "engine"`, `size_limits_applied`, `markup_amount`, `applied_multiplier`,
`applied_fixed_fee` per part. The create body around the items:
`{ fk_organization_id (null = direct customer of the signed-in shop), fk_client_org_user_id, reference_name,
client_name, client_email (required), items: [line], total_weight, net_price, list_price, pending_documents: [] }`
→ `201 { data: { quote_no, version } }`. With `fk_organization_id: null` the server filed it under the signed-in
user's own organization and made that user the sales rep.

Quote `status`: `draft`, `sent`, `confirmed`, `archived`. Version `status`: `active`, `converted`, `confirmed`,
`archived`. Versions also carry `valid_until`, `sent_at`, `confirmed_at`, `declined_at`, `change_request_note`.

## 4. What was proven on beta, and how

All from the owner's signed-in beta tab, with `fetch` calls in the page (the token stayed in the page):

1. `POST /api/quoting` with item totals missing: `400 Validation Error` naming `items[0].granite_total_price`.
2. Same with every total set to 1: `409 PRICING_CHANGED`, `changes: [ { lineRef, component: stone|finishing|service,
   ref, sent, current } ]` and `currentLines: [ { lineRef, stoneTotal, finishings: [ { ref, total } ],
   services: [ { ref, total } ], adjustments } ]`. Nothing was saved (the quote number was not used up).
3. Same with the server's totals: `201`, quote **Q-0002-26-2074**, reference "DeepCarve test (CorelDRAW add-on, safe
   to delete)", client "DeepCarve test", e-mail at example.com (a reserved domain; nothing was sent). One Bevel,
   Georgia Grey, 24 x 12 x 8, 8" Bevel bracket, 2" Margins Polish front and back, Additional Character x 10.
   Read back: list price $1,252.10 (stone $1,222.10, finishing $0, service $30), weight 253.33 lb.
4. `PUT .../versions/1` with the length changed to 30 and old totals: `409` with stone $1,451.69; again with that:
   `200 "Quote version updated"`. **Then Q-0002-26-2074 could no longer be found (404 on every read)**, and it is
   not in the list. Cause unknown: the PUT body was the whole create body (client fields included); possibly
   someone or something else removed it. Not repeated with that body.
5. Made **Q-0002-26-2075** the same way (`201`), read it twice 5 seconds apart and in the list (present), then
   `PUT .../versions/1` with only `{ items, total_weight, net_price, list_price }` (the line's
   `order_line_item_id` filled in): `409`, then `200`; read back length 30, list price $1,481.69, still version 1;
   the audit log shows "Quote created" and "Version 1 updated" (source `wholesale`).
   **Rule for the build:** until the owner answers question 9, the add-on's change call sends only
   `{ items, total_weight, net_price, list_price }` (the body proven here), never the full create body.
6. `PATCH .../status { action: "archive", version: 1, versions: [1] }`: `200`; Q-0002-26-2075 is now **archived**
   (Archived Quotes). It was not deleted.

Never called: send, confirm, decline, change-request, delete, refresh, new version, PDF.

**The price checks out against the item type formula.** Bevel on beta:
`(L×W÷144×72) + (L×W×H÷1728×200×0.52) + 126.54 + (L×W÷144×unitPrice)`, unitPrice = the 8" Bevel cell for Georgia
Grey = 50: 144 + 138.67 + 126.54 + 100 = **509.21** (the base price the server stored), × item-type markup 2.40 =
**1,222.10**. Weight `L×W×H÷1728×200×0.95` = 253.33 lb. Service: $3 per character × 10 = $30.

Not explained: 2" Margins Polish on front and back came back **$0** although the 8" Bevel Polish cell is $26 per
linear foot. Perhaps that finish is not offered for Bevel in this beta price book, or the Bevel's finishing settings
leave those sides out. To ask (section 11). Production charges $93.60 per side for the same line (section 13).

## 5. Getting the site's price for a Shape Builder stone

Two ways, both exact because the site does the sum:

- **Price check (recommended):** build the quote body from the stone (section 6) with every total 0 and send
  `POST /api/quoting`. The `409 PRICING_CHANGED` answer is the price of each line's stone, each finishing and each
  service; nothing is saved. Then the same body with those totals saves the quote. Cost: one call per check; cache by
  the line's content as the page already does.
- **Price locally:** read `/api/pricing/config`, `/api/item-types` and the three for-line-item lists, and run the
  same sums as the company's price engine (formula evaluator, bracket choice, finishing by sides, services by
  pricing type, the markup chain, rounding). The engine is pure TypeScript with no dependencies; its compiled
  JavaScript could run in the Shape Builder page. It is the company's own internal package (owner's question) and it
  can drift from the server (the engine source is "a little old"); the server's 409 check is the referee either way.

**Warning: the price check is a real create call.** `POST /api/quoting` answers 409 only when a sent total differs
from the server's price. If every total already matches (for example the add-on re-sends cached totals to check
again, or every part of a line is $0, as the 2" Margins finish was in section 4), the server **saves a quote**
(`201`) under whatever client was filled in. So a price check must always send a total that cannot be right (for
example `-1` on the stone line), and must treat a `201` as an error to report to the user, not a price. Custom lines
(total typed by hand) are never priced this way. See owner question 1.

**When these calls run.** Price checks and Send to quote run in the background, never inside a CorelDRAW event
callback and never on every change while the user types: wait until the user pauses, then reuse the cached answer.
Send to quote happens only when the user acts, and it changes nothing in the drawing, so it adds no undo step.

## 6. Mapping a Shape Builder stone to quote line items

One Shape Builder piece (part) = one quote line item. Look everything up **by name at run time**: the ids below are
beta's and production's will differ.

**Item type** (beta list: Base 12, Tablet 13, Slant 14, Bevel 15, Flush 16, Pet Marker 11, Custom 9, VA Marker 33,
Backer 35). The six certain builder types (`DC_ITEM` in `ui\shapebuilder\sb-corel.js`) map by name; **Bench Top is
not in beta's list**, so a bench top would be unmapped there. The site's own order screen also knows Bench Legs,
Bench Pedestal and Bench Top as names (chunk `3782-*.js`), so those exist on some price books.

**Size and bracket.** `granite_length` = the builder's length, `granite_width` = its width (front to back),
`granite_height` = its height. The price book's size brackets are the item type's thickness choice (its input field
of type Dropdown):

| Item type | Typed | Bracket (Dropdown) | Brackets on beta |
|---|---|---|---|
| Base | length, width | height | 4", 6", 8", 10", 12" |
| Bevel | length, width | height | 6", 8", 10", 12" |
| Flush | length, width | height | 4", 6" |
| Tablet | length, height | width | 6", 8", 10", 12" |
| Slant | length | width x height (double) | 10x12, 10x14, 10x16, 10x18, 12x12, 12x14, 12x16, 12x18 |
| Pet Marker, VA Marker | - | whole size (triple) | e.g. 16 x 8 x 2 |
| Custom | length, width, height | - | priced per unit, total typed by hand |

This matches the builder's thickness axis (`SbPricing.ItemAxis`: width for a tablet, height for a base, flush,
bevel). A thickness that is not one of the brackets has no price (the site's screen picks the nearest; the engine's
`nearest-bracket-selector`). The bracket list is `/api/pricing/price-matrix` `columns` for that item type;
`limitsByItemType` / `bounds` give the allowed size range.

**Granite.** The builder's granite name = a stones/for-line-item `entries[].name` (several suppliers can carry one
color: take the row the Price Matrix marks `isPreferred`, else the shop's own `isOwn`). From the entry's
`itemTypes[]` for the item type: `stoneId`, `legacyId`, and the cell for the bracket (cell `id` and `price`). A color
with no cell for that bracket is not offered in that size (Request for Quote).

**Formulas** (beta, per item type, `item_price_formula`; `unitPrice` = the cell price):

| Item type | Price |
|---|---|
| Base | `(L×W×H÷1728×200×0.52) + 24.54 + (L×W÷144×unitPrice)` |
| Bevel | `(L×W÷144×72) + (L×W×H÷1728×200×0.52) + 126.54 + (L×W÷144×unitPrice)` |
| Flush | `(L×W÷144×unitPrice) + (L×W÷144×38.77) + (L×W×H÷1728×200×0.52) + 259.54` |
| Tablet | `(L×W×H÷1728×200×0.52) + (L×H×0.7) + (L×H÷144×unitPrice) + 24.54` |
| Slant | `(L×W×H÷1728×200×0.52) + (L÷12×unitPrice) + 24.54 + (L×H×0.7)` |
| Pet Marker | `unitPrice`; VA Marker `unitPrice × wholesaleMarkUp` |
| Custom | none: the price is typed (`per_unit`) |

These agree with Calculation_Formulas.pdf (Base/Bevel/Flush by L×W÷144, Tablet by L×H÷144, Slant by L÷12 with the
slant size choosing the price column, Custom by hand), plus the shop's own fixed parts. Then the item-type markup
from `/api/pricing/config` (`category: "item_type"`, the higher of multiplier and fixed fee wins, applied for each
organization level).

**Finishing.** A builder finish line = a finish rate group by name (beta's list for Bevel: Face [square foot],
Straight Side, Oval Top, Oval Bevel Tops, 2" Margins [linear foot], Dowel Hole [per instance]) + a finish type:

| Builder finish | Site finish type (beta id) |
|---|---|
| polished | **Polish** (1) |
| rock | Rock Pitch (2) |
| sawn | Sawn (5) |
| steeled | Steeled (9) |
| starburst | Unknown: no Starburst finish type was recorded on beta; stays Request for Quote (owner question 11) |
| (not a builder finish; Dusted is a drawing finish only) | Dusted (177) |

The site says **Polish**, not "Polished": `SbPricing.FinishNames` must change when this is built. The line keeps the
group's entry id, the rate id, the cell id for (bracket, finish type), the finish type id, `quantity`, and the
**sides** (`front`, `back`, `left`, `right`, `top`, `bottom`; the rate's `allowedSides` says which may be chosen).
The site works out the square or linear feet itself from the stone's size and the sides (engine
`finishing-dimension-resolver`: front/back/top/bottom use the length, left/right the width or height as the item
type's `finishing_sides` says; ÷144 for square feet, ÷12 for linear feet). So the builder sends **which face and
which finish**, not its own square feet. Faces the builder draws that have no site group (shaped tops such as Serp
Top exist as groups on some price books: an earlier beta quote used "Serp Top / Polish") map by name or stay
Request for Quote, as now.

**Services.** By name (54 on beta, for example Additional Character, Additional Names & Dates (24"-30" Single
Memorial), Sandblast - Corner Artwork, Laser Etching - Photo Portrait, Ceramic Photo - Oval OC-4, Gold Leaf 23kt,
Memorial QR Code). `per_instance` = price × quantity (letters, names), `per_piece` = flat. The line keeps the entry
id, the cell id for the bracket, and the quantity. This is where the lettering count (Tools\Lettering\LetteringPrice)
and the builder's additions would go.

**Price adjustments** (Discount and others): a service row with `is_price_adjustment: true`, the adjustment type id,
and the entered value; no markup.

## 7. What is wrong in SbPricing.cs today (to fix when this is built)

- `stones/for-line-item` takes **no** query and answers `entries[]` per color with cells per bracket; SbPricing looks
  for rows with a per-square-foot rate (`RateOf`), so no granite line ever gets a rate.
- `finish-rates` and `services/for-line-item` need `stoneId` and `itemTypeId`; SbPricing sends `item_type_id`,
  `itemTypeId` (the item type only) and `item_type`, and no `stoneId`.
- The site's rates are inputs to item-type formulas and side-based finishing sums, then marked up; a builder line's
  "rate × quantity" cannot reproduce that. Use the price check (section 5).
- The Price Matrix address is right (`/api/pricing/price-matrix`, the first of `MatrixPaths`), but its rows are
  colors with prices per `itemTypeId:bracketId`, not length/width/height sizes: the sizes list gets only thickness
  brackets from it (the `columns` labels).
- `FinishNames` says Polished; the site says Polish.

## 8. Q3: the real order status

`GET /v1/order` rows: `status`; `GET /v1/order/{n}`: `order_status`. The same word on all 56 orders compared. Values
on beta (557 orders): Revise 476, Ready to Deliver 33, Production 25, Ready to Ship 11, DesignUploaded 5, Confirmed 4,
Delivered 3. The add-on already keeps it as `OrderSummary.DeepCarveStatus` and uses it for the production stage, but
`DeepCarveMapper.MapOrder` sets `Status = Draft` for every signed-in order (lines 149-150). Proposed (for a code
batch): show the status as the site says it, as a word plus a color (Revise amber; DesignUploaded "Design uploaded";
Confirmed navy; Production, Ready to Ship, Ready to Deliver, Delivered as stages; green for Delivered), drop Draft for
real orders, and keep the page's status filter working with these words. "DesignUploaded" needs a display spelling
(owner).

## 9. Q11: reading the user type for the Shape Builder Admin rights

`GET {web}/api/auth/session` (already read by `DeepCarveSession.ParseSession`, `Connection\DeepCarveSession.cs`
about lines 244-271) gives, besides name and e-mail:

- `user.role`: `"admin"` for the owner's account (string).
- `user.org_type` / `org_type_name` (`"monument manufacturer"` here), `business_type_name`, `parent_org_id`,
  `template_id`.
- `user.permissions`: an object with one key per site area, each `{ create, read, update, delete, export,
  hard_delete }` true/false. Areas include `item_type_configuration`, `price_matrix`, `finishing`, `finish_types`,
  `services`, `active_quotes`, `design_management`, `order_list`, `order_inscription`, `user_management`,
  `roles_control` (60 areas).

So Admin can come from the account: for example Shape Builder Admin = `role == "admin"`, or = `permissions.
item_type_configuration.update` (the people allowed to change the item types on the site may change the shop's
Shape Builder lists). `roles_control` means shops can make their own roles, so other `role` values exist; only
"admin" was seen (no other user was looked at). The PC switch `shapebuilder.admin` could stay as "show the Admin
switch" for an admin account only. Owner to choose (section 11).

Note for the code batch: today's `AccountInfo` (`Connection\DeepCarveSession.cs`) has only name, e-mail and the
internal user and shop ids; it needs `role` and `permissions` added. Admin from the account only hides the Admin
parts of the Shape Builder: the shared-folder files can still be changed by anyone with access to the folder, so
this check does not secure them.

## 10. Inscription data on an order (for the inscription batch)

`GET /v1/order/{order_number}` `data`:

- `decedents: [ { id, first_name, middle_name, last_name, maiden_name, date_of_birth, date_of_death,
  names_date_format, name_placement, is_active, notes: [ { note_text, is_inscription_level, fk_decedent_id,
  fk_epitaph_id, fk_wedding_id … } ] } ]`
- `epitaphs: [ { id, epitaph, placement, is_active, notes } ]`
- `weddings: [ { id, name1, name2, wedding_date, wedding_date_format, is_active, notes } ]`
- `decedent_info: { names_date_format, wedding_date_format, decedents, epitaphs, weddings, inscription_note }`
- `inscription_notes: []`

Formats: dates are `YYYY-MM-DD` text; a living person has `date_of_death: null`; `names_date_format` and
`wedding_date_format` were `Month D, YYYY` (the only value seen). `middle_name`, `maiden_name`, `name_placement` and
`placement` were null. Few beta orders carry an inscription (1 of the first 56 read). The other date-format choices
were not found in the loaded front-end code (they are on the order edit screen).

**The order form's choices (read on beta 2026-12-07 from the order create and edit screens' own code, chunks
`4547-*.js` and `9788-*.js`; no order was opened or changed):**

| Field | Choices the form offers | What is stored |
|---|---|---|
| `names_date_format`, `wedding_date_format` (one each per order) | `Month D, YYYY` (the first, used when none is set), `Mon. DD, YYYY`, `MM/DD/YYYY`, `YYYY (year only)` | the choice's words exactly as listed (not a date-fns pattern) |
| decedent `name_placement` | `Front`, `Back`, `Base`, `Other...` | the word, or for Other... the text typed in its box |
| epitaph `placement` | `Left`, `Right`, `Top`, `Bottom`, `Other...` | the word, or for Other... the text typed in its box |

So for the inscription batch: write dates as the format word says (`Month D, YYYY` = "February 3, 1931";
`Mon. DD, YYYY` = "Feb. 03, 1931" by its letters, to be checked against a real order; `MM/DD/YYYY` = "02/03/1931";
`YYYY (year only)` = "1931"); an empty or unknown format falls back to `Month D, YYYY` as the site does; a placement
that is not one of the listed words is the shop's own typed text. The month names in the form are full (January) and
three-letter (Jan).

**Used by Place inscription (2026-12-07 day, code only):** OrderInscription.FormatDate writes exactly these four
formats (any other words: `Month D, YYYY`, logged once); InscriptionPlace puts an epitaph `Top` above the names,
`Bottom` centered at the bottom, and every other placement below the names. `name_placement` (Front/Back/Base) is not
used yet. Still to check on a real order: that `Mon. DD, YYYY` really gives "Feb. 03" (and "May." for May) on the site.

## 11. Unknown, and questions for the owner

1. Price checks through `POST /api/quoting` + 409: is that acceptable to DeepCarve's developers as the way to price,
   or should they add a "price these lines" call? It saves nothing only while a sent total is wrong: if every total
   already matches (re-checked cached totals, a line whose parts are all $0) it saves a quote (section 5). A
   separate call that never saves would be safer.
2. May the add-on run the company's price engine (compiled) in the Shape Builder page for instant prices, or should it
   always ask the server?
3. Where should "Send to quote" live: Shape Builder top bar, the DeepCarve window, or both? New quote only, or also
   "add to an existing quote" (new version)?
4. Which customer: always a direct customer of the signed-in shop (as tested), or pick a retailer organization and
   contact (as the site's New Quote screen does)? The site needs a client e-mail; what should the add-on fill in?
5. Q11: Admin = `role == "admin"`, or = permission `item_type_configuration.update`, or another permission?
6. Q3: how to show "DesignUploaded" (for example "Design uploaded"), and should Revise be the attention color?
7. 2" Margins Polish on a Bevel priced $0 on beta: expected? (Production prices it, $93.60 per side here: section 13.)
8. Bench Top is not an item type on beta. Is it on production? (Yes: section 13.)
9. What happened to Q-0002-26-2074 (made and changed, then gone)? If DeepCarve deletes quotes on some condition, the
   add-on must know it.
10. Production: one read-only look at `/api/item-types`, `/api/pricing/price-matrix` and the three for-line-item lists
    on deepcarve.online with the owner's OK, to confirm the same shapes before connecting. (Partly done: the
    production screen called finish-rates and services for-line-item with the same addresses and query names, section
    13. Item types, the price matrix and the full lists were not read.)
11. The Shape Builder's Starburst finish: which site finish type is it (none was recorded on beta)? Until then it
    stays Request for Quote.

## 12. Test data left on beta

Q-0002-26-2075 "DeepCarve test (CorelDRAW add-on, safe to delete)", archived. Q-0002-26-2074 (same name) is gone.
Added 2026-12-07 (section 14): Q-0002-26-2076 and Q-0002-26-2077, same name, both archived.

## 13. Proven in production test org (2026-12-06/07 night)

Owner, 2026-12-06: "you can also test in prod under the test org" and "make sure that you only use that one." Done in
the owner's signed-in tab on `https://deepcarve.online/admin/quotes/new-quote`, through the site's own New Quote
screen only (clicks and typing in the form; no sign-in, no script calls, no other page opened). The Organisation name
field said **Test org** and the client **Test test** (no e-mail on file) the whole time, checked again just before
the save attempt. No other organization, customer, order, price, rate table, user, role or setting was opened or
changed. Nothing was sent.

**What was created: nothing.** The last step, the Save quote click, was refused by this session's own safety check
(it treats a write to the production site as needing the owner's direct OK in the chat), so no production quote
exists from this work and there is nothing to delete. The owner's tab was left on New Quote with the test line filled
in and Reference name "DeepCarve test (CorelDRAW add-on, safe to delete)", client e-mail `deepcarve-test@example.com`
typed but **not saved**; leaving the page or pressing the X on the line discards it. To finish the proof, the owner can
press **Save quote** (not "Save and send") on that screen, or OK it for the next run; to delete it afterwards: Active
Quotes, search "DeepCarve test", open it, archive (the beta proof used archive, `PATCH .../status { action: "archive" }`;
delete was never tried).

A pull of the price lists through the page's token (to read the finish rates in full) was also refused by the same
check and not tried again; everything below comes from what the screen showed and the addresses it called.

**Same line as beta, same answers on production** (Georgia Grey, Bevel, 24 x 12, 8" Bevel; 2" Margins Polish; Additional
Character x 10):

| Part | Production screen | Beta (section 4) |
|---|---|---|
| Granite (Bevel, Georgia Grey, 8" Bevel) | **$1,222.10** | $1,222.10 (server) |
| Weight | **253.33 lb** | 253.33 lb |
| 2" Margins, Polish, front + back | **$187.20** | $0 (server) |
| 2" Margins, Polish, all four sides (the screen's default) | **$374.40** | not tried |
| Additional Character x 10 | **$30.00** ($3 each) | $30 |
| Line / quote total (front + back) | **$1,439.30** | $1,252.10 |

What this proves:

- **Bevel is item type 15, as on beta; Georgia Grey's production stoneId is 2008** (beta's stoneId for it was not
  written down, so that one cannot be compared). The screen called
  `GET https://api.deepcarve.online/api/pricing/finish-rates/for-line-item?stoneId=2008&itemTypeId=15` and
  `.../services/for-line-item?stoneId=2008&itemTypeId=15` (Bevel = 15, as on beta), then
  `GET /api/pricing/adjustment-types?limit=200`. Same addresses and the same camel-case query names as section 2. Still
  look ids up by name at run time.
- **The New Quote screen prices in the browser.** Choosing the granite, item type, height, finish, sides and quantity
  made **no** pricing call: the screen loads the price lists once (stones before this session's watching began; finish
  rates and services when the stone and item type are both chosen) and does the sums itself. The server only checks
  them at save (section 5's 409). So the site has no "price these lines" call of its own today; the add-on's choices are
  still the 409 price check or the same local sums (owner questions 1 and 2).
- **Granite price confirmed on production**: the Bevel formula in section 6 with the 8" Bevel cell gives the same
  $1,222.10, so production's Bevel formula, Georgia Grey 8" cell and Bevel markup match beta's.
- **Finishing is priced by side, and beta's $0 was wrong or a beta-only gap.** Production priced 2" Margins Polish at
  $93.60 per side for this stone: each chosen side counts as 24" (2 linear feet). The screen showed "Width is below the
  minimum 24" for 2" Margins, so it is priced from 24"", so left and right (12" wide) were priced as 24". $93.60 / 2 lf
  = $46.80 per linear foot = the $26 cell (beta's 8" Bevel Polish cell) x 1.8, which fits a finishing markup of 1.8
  (inferred, not read). The four sides are chosen with check boxes (Front, Back, Left, Right offered for this group);
  all four are on by default. **For the build:** send the sides the builder means, and expect a per-group minimum
  length; never compute square or linear feet in the add-on (section 6 stands). Owner question 7 is answered for
  production: not $0.
- **Services: price x quantity, no markup seen** ($3 x 10 = $30).
- **Bench Top is an item type on production** (the Item Type list: Base, Tablet, Slant, Bevel, Flush, Bench Top, and
  more below; only Custom shows before a granite is chosen). Owner question 8 is answered: yes on production, so the
  builder's Bench Top can map by name there.
- Granite list on production starts Balmoral, Canadian Pink, Coffee Brown, Egyptian Pink, Import Pink, Limestone;
  "Georgia" matches Dark Georgia Grey, Georgia Grey and Import Grey (Georgia). Match granite names exactly, not by
  "contains".
- The New Quote screen's own buttons are **Save quote** and **Save and send**. The add-on must only ever do what Save
  quote does; "Save and send" e-mails the client.

Not proven on production (still beta only): the create call and its 409/201 answers, the change call, archive, and how a saved design becomes a quote (the screen has Attachments / Upload Document under the line items; not used). These
need the owner's OK in the chat for a production write in Test org, then one Save quote on the screen above.

## 14. Proven on beta from the add-on's own requests (2026-12-07)

Owner: "Test Send to Quote on beta". The shipped add-on still points at production (`DeepCarveSession.ApiBase`); that
was not changed. A scratch harness (outside the project: it loads the built `DeepCarve.dll` and calls the add-on's own
pure code, `SbSiteBook.Items`, `Totals`, `CopyLineIds`, `WeightFormula`, `SbPricing.ThicknessAxis` and
`CertainItemTypes`) printed the exact paths and bodies for canned stones, using beta's own price book (item types,
Price Matrix columns and Georgia Grey's price cells, read on beta first). Those bodies were sent unchanged from the
owner's signed-in beta tab (`https://api-beta.deepcarve.online`, only the host differs from production) with `fetch`
and the page's own sign-in; the token stayed in the page and was removed from it afterwards. The client fields were the
test ones (reference "DeepCarve test (CorelDRAW add-on, safe to delete)", client "DeepCarve test", an example.com
e-mail); the add-on itself fills "Order <number>, <stone> (Shape Builder)", the order's family name and the account's
own e-mail. Never called: send, confirm, decline, delete, new version, refresh. No production page or call.

**Sign-in and Admin (Q11).** `GET {web}/api/auth/session` on beta: `user.role` = `admin`,
`user.permissions.item_type_configuration.update` = true, so the add-on's rule (`ShapeBuilderTools.AdminFrom`) gives
Admin for this account. `user` also has `org_type`, `org_type_name`, `business_type_name`, `parent_org_id`,
`fk_organization_id`, `template_id`, `permissions` (no new field the add-on needs).

**Price book shapes found on beta (and what was wrong):**
- `GET /api/pricing/price-matrix` answers **20 colors a page** (`pagination: { hasMore, limit, offset, page, pageCount,
  total }`, 65 colors in 4 pages); `?limit=100` gives all 65 (`?limit=500` is refused with 422). Every page has all 26
  columns, so the size brackets were right, but the preferred supplier of a color past page 1 was never seen.
  **Fixed:** Send to Quote reads every page (`SbPricing.MatrixAllAsync`, 100 a page).
- A Price Matrix row's `stoneId` is one item type's stone (Georgia Grey: 2004); the stone of each item type is in
  `stoneIds` (2004 to 2009; Bevel's is 2008). The add-on matched the preferred supplier by `stoneId` only, so it never
  matched. **Fixed:** `stoneIds` count too. (No color has two suppliers on beta, so beta's prices were not affected.)
- Slant bracket labels are written `10" × 16" Slant` (with ×) or `10" x 12" Slant`; the add-on reads both.
- Georgia Grey on beta: Base 2005, Tablet 2006, Slant 2007, **Bevel 2008** (the same id as production, section 13),
  Flush 2009; one supplier (`isOwn` false, `isPreferred` true).
- `/api/item-types` gives `weight_formula` as tokens (`variable` length/width/height, `operator` × ÷, `number`,
  `paren`); beta has one for Bevel (`L×W×H÷1728×200×0.95`) and Slant (`L×(W×H)÷1728×200×0.75`) only.

**What was sent and what came back** (Georgia Grey, every line granite only; the Shape Builder price is what the
price lines show today: the price book part, `SbSiteFormulas.GraniteFromBuilder`):

| Case | Sent (path, bracket, cell) | Beta answered | Shape Builder shows | Site formula check |
|---|---|---|---|---|
| Base 36 x 6 x 24 (as asked) | nothing: refused by the add-on, "DeepCarve has no Base size bracket for 24" (DeepCarve's: 4", 6", 8", 10", 12")" | - | Request for quote | a base is priced by its height bracket; 24" is not one |
| Base 36 x 14 x 8 (added) | `POST /api/quoting`, 8" Base (75), cell 65 ($45), total -1, no weight | **409**, stone **$1,019.30**, nothing saved | $157.50 | (242.67 + 24.54 + 157.50) x 2.40 = 1,019.30 |
| Bevel 24 x 10 x 12 | `POST`, 12" Bevel (86), cell 56 ($67.50), total -1, weight 316.67 | **409**, **$1,277.69**; then the same body with it: **201**, Q-0002-26-2077 | $112.50 | (120 + 173.33 + 126.54 + 112.50) x 2.40 = 1,277.69 |
| Tablet 36 x 6 x 24, Polish front and back | `POST`, 6" Tablet (72), cell 59 ($49), total -1, granite only (finishing is never sent from here: added on the site) | **409**, **$2,964.82** | $294.00 | (312 + 604.80 + 294 + 24.54) x 2.40 = 2,964.82 |
| Slant 24 x 10 x 16 | `POST`, 10" × 16" Slant (103), cell 57 ($110), total -1, weight 333.33 | **409**, **$1,786.68** | $220.00 | (231.11 + 220 + 24.54 + 268.80) x 2.40 = 1,786.68 |
| Bench (builder Bench Top 48 x 14 x 4) | nothing: "DeepCarve has no Bench Top item type" (beta has none; production has one, section 13) | - | - | - |
| Bench Legs 14 x 6 x 16 | nothing: not a certain mapping ("Bench Legs is not a DeepCarve item type"; the beta run said "A bench legs is", since fixed) | - | - | - |
| Base 36 x 14 x 8 with a Starburst finish | the same body as the plain Base (granite only) | **409**, $1,019.30 | granite $157.50; the Starburst line stays **Request for quote** (no site finish type) | - |
| Update Quote: the Bevel made 30 x 10 x 12 | `GET /api/quoting/Q-0002-26-2077` (status `draft`), `GET .../versions/1` (1 line, line id 134, no finishing or services), then `PUT .../versions/1` with only `{ items, total_weight: 395.83, net_price, list_price }`, the line id copied, total -1 | **409** $1,521.19, then **200** "Quote version updated successfully" | $140.63 | 633.83 x 2.40 = 1,521.19 (the server rounds the base to cents first) |

After the change: still **Q-0002-26-2077**, one version (`current_version` 1), status draft, one line, length 30, list
price 1521.19, weight 395.83; the list showed no second quote. Each PUT replaces the line (its id changed 131 to 132
on the first trial quote): harmless, because Update Quote reads the version's line ids every time.

**The 409 price check saves nothing:** the "DeepCarve test" quote count was the same before and after every 409 (and
-1, 0 and 1 all got 409). A PUT whose totals already match saves at once (200, no 409), as section 5 warned.

**Other answers recorded for the self-tests (scrubbed):** 201 `{ data: { quote_no, version }, message: "Quote created
successfully", statusCode: 200 }`; quote head `{ data: { quote_no, status, current_version, versions: [ { ver,
status } ] … } }`; version `{ data: { ver, status, list_price: "1277.69" (text), net_price, total_weight, items: [ {
order_line_item_id, … pricing_source: "engine", markup_amount, applied_multiplier: "2.4000", finishing, service } ] } }`
(no `line_item_no` on read lines); 400 `{ message: "Validation Error", errors: [ { field, message:
"\"items[0].granite_total_price\" is required" } ] }`; 404 `{ message: "Quote Q-… not found.", type: "DATA_NOT_FOUND" }`;
archive `PATCH .../status { action: "archive", version: 1, versions: [1] }` → 200, quote and version `archived` (an
archived quote is refused by Update Quote: only `draft` is changed). The server prices by the bracket sent, not by the
height (a 12" bevel sent with the 8" bracket was priced $1,207.70), so the add-on's exact-bracket rule matters.

**Fixed in the add-on from this test** (self-tests in `SbQuoteSelfTest`, "quote on beta (2026-12-07)", with these
answers):
1. The price check total is **-1** (`SbQuote.CheckTotal`), proven to always get 409; 1 could save a quote if a line
   ever cost $1.
2. **Weight:** quotes made from the add-on had weight 0 and no line weight, unlike the site's own; each line now
   carries `granite_weight` from the item type's `weight_formula` (`SbSiteBook.Formula`), `total_weight` is their sum,
   and Update Quote sends the weight at the new size (it sent the old size's weight before). Proven: 316.67 saved for
   the 24 x 10 x 12 bevel, 395.83 after the change.
3. **Preferred supplier:** read from every Price Matrix page and matched by `stoneIds`.
4. **Refusals:** a 400 now names the field (`errors[0].message`); a second 409 (prices changed between the check and
   the save) says nothing was saved and to press again; a "no size bracket" refusal lists DeepCarve's sizes.
5. The lines are built by one pure function (`SbSiteBook.Items`) used by both Send to Quote and the harness.

**Not fixed (written in docs\Later.md):** the price lines show only the price book part (Bevel: $112.50 against the
quote's $1,277.69); the full price needs the item type's price formula and the markup from `/api/pricing/config`.

**Test quotes left on beta:** Q-0002-26-2076 (a first trial with hand-built bodies of the same shape, made, changed to
30 long and given a weight by hand) and Q-0002-26-2077 (the add-on's exact bodies, made and changed), both named
"DeepCarve test (CorelDRAW add-on, safe to delete)", both **archived**, not deleted. No other quote, order, price,
setting, user or role was opened for change.

## 15. Starburst service, production lists and change requests (2026-12-07 afternoon)

**Starburst service, added with the owner's OK** ($120, $200 minimum, all item types, supplier Gemstone Memorials).
- Made through the site's own Pricing > Services > Add service screen. On beta it covers the 8 item types; on
  production it covers the 12 granite ones. The two Metal Vase types were left out on production: Starburst is a
  granite finish.
- **Pricing basis is Per piece (rate × quantity), not Square feet.** The site's "Square feet" basis prices the
  piece's L × W area, not the area the Starburst covers. So the add-on sends **quantity = the measured square feet**,
  and the site prices it at $120 × quantity, with at least $200.
- Read back through `services/for-line-item`: name "Starburst", `pricingType: "per_piece"`, `minimumCharge: 200`,
  supplierId 62 (Gemstone Memorials), one cell with `bracketId: null` and `price: 120` (beta cell id 3714).

**Changed 2026-12-08 (owner answer 6):** the Starburst service is now Per piece, one cell (bracketId null) at **350**,
minimum charge **350**, on both sites (description "Starburst anywhere in the design: one flat price per piece that has
it (quantity 1)"). The add-on no longer sends square feet: each piece (quote line) with any Starburst on its face pages
gets one Starburst row at quantity 1 (round 8, batch sp; docs\Later.md). The square-feet notes above are history.

**Production lists (read only, owner's OK).**
- Item types: Base 12, Tablet 13, Slant 14, Bevel 15, Flush 16, Pet Marker 11, Custom 9, VA Marker 33, Backer 35,
  Bench Leg 36, Bench Top 37, Corner Post 38, Granite Vase 39, Metal Vase (Above Ground) 40, Metal Vase (In-Ground) 41.
- The price matrix's rows are in `entries`; it also has `itemTypes`, `columns`, `suppliers` and `pagination`. There
  were 92 colors, all on one page at `limit=100`.
- Georgia Grey stoneIds: Base 2005, Tablet 2006, Slant 2007, Bevel 2008, Flush 2009, Bench Top 3490, Corner Post 3491,
  Granite Vase 3670 (the same as beta for 12-16).
- Finishing groups are the same as beta's (FinishingMatch section 7). Production also has "Etched" (Polish, each) and
  "Sandblast Design" (Dusted, each) on every item type; both have $0 cells. Bench Top and Corner Post have only those
  two groups. Granite Vase has none.

**Change request (owner: order list > Actions > Change Request).** The site opens
`/admin/orders/order-list/edit/<order>?mode=modify` (Addition Request uses `mode=addition`). The page is the order's
edit form, with a "Change Summary" panel and a required "Reason for Change". Its "Submit Change Request" button sends:

`POST {api}/api/order-requests`, with this body:
`{ order_id, order_number, type: "Change" | "Addition", reason, family_name, customer_email, fk_org_id, payload, diffs, snapshot_x1, snapshot_x2 }`

- `payload` is the same body the order's own save sends (`PUT /v1/order/{id}`).
- `diffs` is a list of `{ label, old, new }`.
- `snapshot_x1` is the order before the edit, and `snapshot_x2` the order after it. Removed items carry `_removed: true`.
- The page refuses an empty reason and a change with no diffs (an addition must add an item).

Other calls:
- `GET /api/order-requests` lists requests; one row has `id`, `request_number` (ORR-YYYYMMDD-NNNNN), `fk_order_id`,
  `order_number`, `type`, `status` (for example Pending), `reason`, `admin_note`, `price_adjustments`,
  `customer_response`, `created_at` and `updated_at`.
- `GET /api/order-requests/{id}` reads one.
- An admin call sets `status`, `admin_note`, `price_adjustments` and `retail_message`.

Nothing was submitted: the form was opened and read only.

## 16. Quote customer: the site's New Quote lists (read on beta, 2026-12-07 evening)

The New Quote screen (`/admin/quotes/new-quote`) loads these calls. Read only; nothing was saved.
- `GET {api}/api/admin/organizations` returns `{ message, data: [ ... ] }`. There were 76 on beta. Each row has
  `organization_id`, `organization_name`, `email_id`, `address`, `city`, `state`, `zipcode`, `is_active`,
  `parent_org_id`, `discount`, `organization_representative_*`, and more. These are the funeral homes and retailers.
- `GET {api}/api/user/byOrganizationParentId?parent_org_id=<the shop's org id>&page=1&limit=50` returns
  `{ ..., page, limit, count, data: [ ... ] }`. Each row has `organization_id`, `organization_name`, `org_user_id`,
  `fname`, `lname`, `email`, `is_external`, `role_id` and `role_name`. These are the contacts at those organizations.
  The shop's org id is `user.fk_organization_id` in the session.

Map the pick onto the quote's create body (section 3):
- `fk_organization_id` = the organization's `organization_id`;
- `fk_client_org_user_id` = the contact's `org_user_id`;
- `client_name` = "fname lname";
- `client_email` = the contact's `email`, or failing that the organization's `email_id`. It is required, so refuse
  when there is none.

Show only active organizations (`is_active`), and page through contacts 50 at a time. Never write their names or
e-mails to disk or logs. Remember only the picked ids, for each order on this PC.

## 17. Beta change request capture (2026-12-08, owner OK'd)
Made with the site's own screen (Order List > Actions > Change Request), reason "DeepCarve test (CorelDRAW add-on,
safe to delete)". Names, e-mails and addresses were not saved.

- **Which orders take a change request.** The menu shows Change Request for every status, but the server decides:
  - 2243-26-0107, **Ready to Deliver**: refused, `409`, "This order has left production for Delivery or Shipping, so
    changes can no longer be requested." Nothing was created. (Ready to Ship and Delivered are very likely refused
    the same way; not tried.)
  - 2243-26-0075, **Production**, Flush 24 x 12 x 4, length changed 24 -> 25: accepted, `201`,
    **ORR-20261208-29140** (id 30). Then **denied** on the site (Order > Change Request > the request > Deny Request,
    note "Test only, made by the CorelDRAW add-on team"). The order itself was not changed.
- **POST /api/order-requests** body: exactly the 11 keys we expected: `order_id` (number, the order's id),
  `order_number`, `type` "Change", `reason`, `family_name`, `customer_email`, `fk_org_id`, `payload`, `diffs`,
  `snapshot_x1`, `snapshot_x2`.
  - `payload` (the order PUT body): `first_name, last_name, family_name, email, phone, customer_latitude,
    customer_longitude, customer{organization_name, firstName, lastName, familyName, email, phone, street, city, state,
    zip, organizationName}, organization_name, cemetery{cemetry_id, cemeteryName, street, city, state, zip, county,
    latitude, longitude}, delivery_address_line_1, delivery_city, delivery_state, delivery_county, delivery_zip_code,
    latitude, longitude, items[], materialFinish[], decedent_info{names_date_format, wedding_date_format, decedents[],
    epitaphs[], weddings[], inscription_note}, designId, order_transaction_id, payment_method, order_taken_from,
    fk_org_id, fk_cemetry_id, ref_file_url, street_address, city, state, zip_code, memorial_cost (string), foundation,
    fk_foundation_id, foundation_cost (string), total_amount (number, the OLD total), doc_type`.
  - Each `items[]` / `materialFinish[]` row: `order_line_item_id, stone_color_name, fk_stone_color_pricing_id (null),
    fk_supplier_id, supplier_name, item_type, fk_item_type_id, granite_length, granite_width, granite_height,
    granite_quantity, granite_total_price, granite_weight, total_finishing_price, total_service_price, specs[],
    fk_ps_stone_id, fk_bracket_id, size_limits_applied, markup_amount, applied_multiplier, applied_fixed_fee,
    finishing[], service[]` with the NEW size and the site's NEW price.
  - `snapshot_x1` (before) and `snapshot_x2` (after): `{doc_type, customer{...}, cemetery{cemeteryId,...},
    foundation{foundation_id, foundation_cost, foundation_name}, lineItems[] (x1: full old rows incl.
    fk_stone_color_pricing_id, fk_ps_stone_price_id, pricing_source "engine", line_item_no, fk_quote_id, markup_amount
    and applied_multiplier as strings), materialFinish{items[]} (x2 only, new rows incl. shape_id,
    granite_base_price), totalPrice, totalWeight (x2), decedentInfo{namesDateFormat, weddingDateFormat, decedents[],
    epitaphs[], weddings[], inscriptionNote}, costs{memorialCost, foundationCost, total}, files[], meta{id,
    orderNumber, fk_org_id, designId, isQuoteConverted, isDesignLinked, orderStatus}}`.
  - **`diffs`: the site lists only money**, not the size: `[{"label":"Memorial Cost","old":"1236.4","new":"1264.57"},
    {"label":"Item 1 Granite Price","old":"$1236.40","new":"$1264.57"}]`. The reviewer sees the size in the
    Original / Proposed panels built from the snapshots.
  - Quirks: the site re-prices the line from today's price matrix (a height change on 0107 made the price go DOWN on
    beta); `payload.items[].fk_supplier_id` was 62 while the snapshot row had 22.
- **201 answer**: `{success:true, message:"Change request created successfully.", data:{id, request_number
  "ORR-YYYYMMDD-NNNNN", fk_order_id, order_number, type, status "Pending", reason, submitted_by, family_name,
  customer_email, fk_org_id, payload, ...}}`.
- **Deny**: `PATCH /api/order-requests/{id}/status` with `{"status":"Denied","admin_note":"..."}` -> 200. (Approve is
  the same call with another status; never used.) The request page also offers "Send to Customer".
- Whether an e-mail went out: not visible from the site; the test order's customer address is a test inbox.

## 18. Beta test quote, funeral home customer + Starburst $350 (2026-12-08, owner OK'd)
Made by hand in a beta browser tab with exactly the calls and body the round 8 add-on makes
(scratchpad beta-quote-test.md, built from SbQuote.cs / SbSiteBook.cs / SbServices.cs / SbCustomers.cs).
- Customer: "ZZ TP3 Carrier Funeral Home" (org 2244) and its one contact (org_user_id 133). Every test funeral home
  on beta has a contact, so the no-contact case (b) could not be tried on beta.
- Line: Bevel (item type 15), Georgia Grey (stoneId 2008, Central Granite Company, supplier 37, legacyId 1249),
  24 x 10 x 12, bracket 86, stone cell 56; Starburst service id 177, cell 3712 (beta), quantity 1.
- `POST /api/quoting` with every total -1: **409 PRICING_CHANGED**, nothing saved. `currentLines[0]`: stoneTotal
  1277.69, `services:[{ref:0,total:350}]`, `changes[]` lists component "stone" and "service".
- Same body with those totals (net = list = 1627.69): **201**, answer `{quote_no:"Q-2244-26-0014", version:1}` only.
- On the site: customer "from organisation record" = the funeral home, client name and e-mail = the contact's,
  Bevel 24" x 10" x 12", granite $1,277.69, Services: Starburst x 1 $350.00, item total and retail $1,627.69,
  weight 317 lbs. Status Draft, nothing sent.
- Archived by hand (status menu > Archived > Archive version): `GET /api/quoting/Q-2244-26-0014` now gives status
  "archived", version 1 archived. The trash button on the quote panel is labeled Delete, so it was not used.
- Side note: the beta access token ran out during the test (401 "Unauthorized!"); the add-on already re-reads the
  sign-in once on a 401.
