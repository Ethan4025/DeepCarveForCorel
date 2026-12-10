# DeepCarve API map (mapped on beta; the add-on now uses production) — what the add-on uses

Observed on 2026-12-03 from the signed-in web app at `https://beta.deepcarve.online` (Next.js +
NextAuth). There is no official API contract: these are the calls the web app itself makes. Every
call the add-on makes goes through `IDeepCarveClient` (`Connection\SessionBridgeClient.cs`), so a
change in DeepCarve touches one file.

| | Beta (no longer used) | Production (used since 2026-12-05) |
|---|---|---|
| Web app (sign-in) | `https://beta.deepcarve.online` | `https://deepcarve.online` (confirmed 2026-12-05, read-only: /login 200, /api/auth/session `{}` signed out) |
| API | `https://api-beta.deepcarve.online/v1` | `https://api.deepcarve.online/v1` (confirmed 2026-12-05, read-only: GET /order 401 "No Token provided" without a sign-in, as beta) |

**Since 2026-12-05 the add-on and DeepCarve Files use production only.** The observations below were made on beta.

## Sign-in and the token

- The web app signs in with NextAuth. The session is an **httpOnly cookie** on the web app's host;
  nothing useful is in localStorage.
- `GET https://beta.deepcarve.online/api/auth/session` (with that cookie) returns
  `{ user: { email, fname, lname, role, id, fk_organization_id, org_type, permissions… }, expires, accessToken }`.
  Signed out it returns `{}`.
- Every API call carries `Authorization: Bearer <accessToken>` and `Accept: application/json`.
  No cookies are sent to the API host. The token is never written to disk or to the log.

## Orders

- `GET /v1/order?page=1&limit=50&search=<text>` → `{ success, data: [order], pagination: { total, page, limit, pages } }`
  (`exclude_status=` is also accepted). 547 orders on beta.
  Order (list): `order_number` ("2243-26-0075"), `family_name`, `org_name`, `fk_org_id`, `email`,
  `color`, `total_amount`, `status`, `created_at`, `type`, `design` ("Available" | "N/A"),
  `design_id` (number or null), `design_number` ("0002-26-0356" or null), `ref_design_id`,
  `lineItemList: [{ line_item_no, order_line_item_id, item_type, granite_length, granite_width,
  granite_height, granite_quantity, stone_color_name, finishing: [], service: [] … }]`.
- Order `status` values seen: `Revise`, `DesignUploaded`, `Confirmed`, `Production`, `Ready to Ship`,
  `Ready to Deliver`, `Delivered`.
- `GET /v1/order/<order_number>` → `{ success, data: { …, order_status, family_name, last_name,
  first_name, design: { id, design_number, design_name }, decedents: [], epitaphs: [], weddings: [],
  inscription_notes: [], decedent_info: { names_date_format, … }, lineItemList, organization: {
  organization_name … } } }`.

## Designs (the proof side)

- A design is a canvas made in DeepCarve's own editor, with versions. An order with a
  `design_number` points at one (see "An order's design is usually only a reference number").
- `GET /v1/designs-management?page=&limit=&search=` → `{ success, summary: { total, statusCount },
  data: [{ id, name, design_number, designUrl, category, updatedAt, computed_status,
  organization: { organization_id, organization_name }, versions: [{ id, parentId, designVersion,
  reviewStatus, clientConfirmation, designUrl, updatedAt }] }], pagination }`.
- `GET /v1/designs/<id>` → `{ success, data: [{ id, name, design_number, designVersion, parentId,
  reviewStatus, clientConfirmation, designUrl, width, height, canvasData … }] }`.
- `reviewStatus` values: `DRAFT`, `PENDING`, `CHANGES REQUESTED`, `APPROVED` (the Design Management
  screen also shows Proof in Process and Rejected). `clientConfirmation`: `NOT SHARED`, …

## Order documents (where proofs and plot files go since 2026-12-05)

Observed live on production (`https://api.deepcarve.online`), 2026-12-05, from the site's own Documents panel of an
order; same Bearer sign-in as the order-notes calls. The order number is the one the add-on shows (for example
`0000-0002-26-0064`). Works for every real order, with or without a DeepCarve design.

- `GET {API host}/api/order-detail/{order number}/documents` →
  `{ "documents": { "groups": [ { "category": "Designs", "types": [ { "id": 20, "name": "Design Proof", "key": null,
  "generated": false, "generatable": …, "required": false, "multiple": true, "files": [ … ], "versions": [] }, … ] }, … ] } }`.
  Groups seen: Order (generated documents, with keys like `order_ack`), Designs (Design Proof 20, Family Approval 19,
  Cut File 4, Etching 167, Designs Misc 188, Ceramic Design 194), Approvals, Customer Documents, Production
  (Production Etching 185, …), Forms, Cemetery. Upload slots have `key: null`, so they are found **by name**.
- `POST {API host}/api/order-detail/{order number}/documents/files`, `multipart/form-data` with `typeId=<id>` and then
  `file=<the file>` (file name and content type as a browser sends them).
  - Success: `201 {"file":{"id":927,"name":"….dxf"}}`.
  - Refusal: `422 {"error":true,"code":"FILE_NOT_ALLOWED","message":"The SVG contains scripts, embedded content or external links, which are not allowed."}`.
  - The site's upload box says it takes PDF, DOC, DOCX, TXT, JPG, PNG, GIF, WebP, SVG or DXF, up to 25 MB.

**How the add-on uses them** (`Connection\OrderDocuments.cs`, `SessionBridgeClient.UploadOrderDocumentAsync`,
`Proofs\ProofUploader.cs`): a saved proof (the PDF, PNG or JPG itself) goes into **Design Proof**, a saved plot file
into **Cut File**, after the save and with Upload to try again. The slot id is looked up by name (case does not
matter; the Designs group first, then any group) and kept for the sign-in; when the list cannot be read or has no
such name, 20 (Design Proof) or 4 (Cut File) is used. An SVG goes up as a clean copy made for the upload only:
`<script>`, `<foreignObject>`, `<image>` (CorelDRAW's export links its bitmaps from a `…_Images\` folder or embeds
them as `data:`), `on…` attributes, any `href` that is not a `#id` in the same file and CSS `url(…)` pointing
outside it are taken out; the saved SVG is not changed, and the message says when pictures were left out. 201 is
uploaded (the file id is kept as `MediaId`); 422 `FILE_NOT_ALLOWED`, 415, or a 400/422 naming the format is
"Saved here only"; 413 too large; 404 order not found; a run-out sign-in, no connection and time-outs are said as
such. Sample orders (signed out) never upload. Not tried by the add-on against the site yet (built and checked
offline).

## Upload to a design (no longer used since 2026-12-05)

Proofs went here until 2026-12-05; it needs a design made in DeepCarve, which most orders do not have. Kept for reference.

- `POST /v1/media/upload`, `multipart/form-data` with `file` (the file) and `designId` (the design
  **version** id, the number shown as "Version ID" in Design Management) → `201 { success, data: {
  id, name, fileName, url, thumbnailUrl, mimeType, size, width, height, designId, type … } }`.
- Accepted: PNG, JPEG (the web app's own file picker), SVG (tested). **PDF is refused** (500
  "Something went wrong in dataset."). A PDF proof was uploaded as a PNG picture of its first page.
- This is the call behind Design Management > version > Upload ("Upload Image for"). It attaches
  the picture to the design; it does not change the design's review status.
- Not found yet: a call that creates a design for an order that has none, and the calls that move
  a design through Pending / Approved from outside the editor. An order without a `design_number`
  cannot take an upload.

## How the add-on uses these calls (2026-12-03) and what is still assumed

Nothing below was learned from DeepCarve: it is what `Connection\SessionBridgeClient.cs` and
`Connection\DeepCarveMapper.cs` do with the calls above, and where they guess.

- Orders: `GET /order?page=N&limit=100`, page 1 and then the rest four at a time (until
  `pagination.pages`, or a short page when that is missing), kept for two minutes. Measured in
  DeepCarve Files on beta: 547 orders in about 5 seconds.
- **`GET /designs-management` is not read.** On beta the whole list is about 100 MB, because every
  design carries its pictures inline (`limit=100`: 164 s and 101 MB; one page of 10: 0.9 s to 48 s
  and up to 25 MB). `search=` gave no rows for a design number or a name, and `GET /designs/<id>`
  answers only for the signed-in user's own designs (404 for others). So there is no light way to
  get a design's versions or review status: every order with a DeepCarve design shows Draft.
- (Until 2026-12-05) the upload sent the order's `design_id` (the design's first version) as `designId`, and an
  order with no `design_number` could not take one. Since 2026-12-05 proofs and plot files go into the order's
  Documents instead (see **Order documents**), which needs no design.
- `limit=100` works for orders on beta (547 orders in 6 pages).
- `finishing` / `service` element shapes are unknown: text is used as it is, and from an object the
  first of `name`, `finishing_name`, `service_name`, `finish_name`, `title`, `label`, `description`,
  `type`, `value`, then any field with "name" in it.

## An order's "design" is usually only a reference number

Checked on beta, 2026-12-03:

- On most real orders `design_id` is a **string equal to `ref_design_id`** (for example "26795") and
  `design_number` is null. It is the "Design Id — Reference design ID for this order" box of the
  order's Edit screen: a number a person typed, not a design in Design Management
  (`GET /v1/designs/26795` is 404). 341 of the 348 orders "with a design" are of this kind.
- Only an order with a `design_number` ("0002-26-0356") has a design made in DeepCarve's editor.
  On beta those are 7 test orders. The add-on uploaded only to these until 2026-12-05; it now uses the order's Documents (see **Order documents**).
- In `designs-management` a design's `id` is the id of its first version; later versions have their
  own `id` and `parentId` = the first.
- "Start Creating Design" (Design Management) makes an empty design and opens `/editor/<id>`. No
  call was found that makes a design *for an order* or links an existing order to a design, and
  the order's View and Edit screens offer none.
- The order's Edit screen has a "File Upload" for design reference files (10 MB each, "locked and
  cannot be removed"); the order then lists them in `ref_file_urls`. Not used by the add-on.

So a proof for a real order had no place to go in DeepCarve, until the order's Documents were found
(2026-12-05, see **Order documents** above): proofs and plot files now go there.

## Test data left on beta

Design 0002-26-0373 "Untitled design" (version id 362) holds three test uploads from the mapping
session: `dc-upload-test.png` and `dc-upload-test.svg` (and a refused `.pdf`).

Design id 363 is an empty design made while looking at "Start Creating Design".

Test from DeepCarve Files (2026-12-03, 18:02): a one-page test PDF saved on order 2243-26-0075
"ZZ DLV Diaz" was drawn as a PNG and uploaded to its design 0002-26-0356 (version id 361);
DeepCarve answered with media id 13460. Neither Design Management's Assets column nor the Upload
panel lists uploaded pictures, and no call that reads a media record back was found
(`GET /v1/media/<id>` and similar are 404), so the upload can only be confirmed by that answer.

## Quotes, pricing and order notes (explored read-only on deepcarve.online, 2026-12-03)

Production site: web `https://deepcarve.online`, API host `https://api.deepcarve.online` (paths under `/api/...` and `/v1/...`). Nothing was saved or sent while exploring.

**Order notes** (where the time tracker's totals go):
- Order List > an order > Details > **Notes** ("Add a new note…" + **Add note**).
- Read: `GET /api/orders/{orderId}/notes` (e.g. `0068-26-0015`). Order itself: `GET /v1/order/{orderId}`.
- Write: the Add note button. Confirmed on beta, see **Order note write** below; the add-on now uses it.

**Quote calculator** (Quoting > Active Quotes > + Add Quote, `/admin/quotes/new-quote`):
- Per item: granite color, item type (Base, Tablet, Slant, Bevel, Flush, Bench Top, …), length, width, height (e.g. 4"–12" base), plus Finishing and Service add-ons; totals: granite items, finishing, services, subtotal, retail price, total weight.
- The price is worked out in the page from: `GET /api/item-types`, `GET /api/pricing/config`, `GET /api/pricing/adjustment-types`, `GET /api/pricing/stones/for-line-item`, `GET /api/pricing/finish-rates/for-line-item`, `GET /api/pricing/services/for-line-item` (query parameters not recorded).
- Example: Balmoral Base 48 × 14 × 8 in = $3,277.03, 622.22 lb.
- Quotes: `GET /api/quoting`, `/api/quoting/{quoteId}/versions/{n}`, `/notes`, `/audit-log`.
- **Mapped in full on beta on 2026-12-07** (create, change, price check, line item shape, pricing lists, session role
  and permissions): see `docs\QuoteIntegration-2026-12-07.md`.
- Price rules are set under Pricing: Item Type, Freight, Supplier, Price Matrix, Finish Types, Finishing, Services, Price Markup, Price Adjustment.

**Order note write: CONFIRMED on beta (2026-12-03).** On test order 2243-26-0075 "ZZ DLV Diaz", the Add note button sent
`POST https://api-beta.deepcarve.online/api/order-detail/{orderId}/notes` with JSON body `{"text": "<note>"}` (same Bearer sign-in as the other calls);
the note then showed under Notes with the user's name and time. One test note was left there ("TEST from DeepCarve for CorelDRAW (time tracker note format check)…").
Production read path seen earlier was `GET /api/orders/{orderId}/notes`; beta's order dialog uses `/api/order-detail/{orderId}/...`. The add-on POSTs to `/api/order-detail/{orderId}/notes` on the configured API host and, on 404, falls back to `/api/orders/{orderId}/notes`.

**Used by the add-on (2026-12-03): the time tracker's Send to DeepCarve.** The **Send to DeepCarve** button on an order's Design time card
(docker page → `timer.sendToDeepCarve` → `OrdersOrderTimer.SendAsync` → `IDeepCarveClient.AddOrderNoteAsync`, in `ConnectionSessionBridgeClient.cs`) posts the totals as one order note:
- `POST {API host}/api/order-detail/{orderId}/notes`, body `{"text": "<note>"}`, with the signed-in Bearer token. The API host is the `/v1` base without its path
  (`https://api-beta.deepcarve.online` on beta). Only a 404 tries the second address, `POST {API host}/api/orders/{orderId}/notes`.
- A 2xx answer counts as sent unless its body says `"success": false`. The time of sending and the text are kept in `time	ime.json` (`sentAt`, `sentText`).
- Note text, for example: `Design time: first design 1 h 20 min, revisions 35 min, added 10 min (15 min customer call; -5 min forgot to pause), total 2 h 05 min`.
- Not sent when signed out (sample orders), when DeepCarve does not find the order, refuses it, or cannot be reached: the card then shows the text with a Copy button so it can be pasted into the order's notes by hand.
  A time-out says to check the order's notes before sending again (the note may have arrived). The log records only that a note was or was not added, never the text, the token or the account.
- Every press sends a new note; DeepCarve keeps them all.

## Production (beta only, 2026-12-09)

Used by the stage tabs (Production\StageBridge.cs, Connection\ProductionApi.cs, ProductionParse.cs). Only
beta.deepcarve.online has the production Kanban; deepcarve.online answers these paths with a 404 page ("Cannot GET"),
which the add-on shows as "DeepCarve (deepcarve.online) does not have the production Kanban yet". The calls go to the
API host of the site chosen in Settings > Stage tabs (api-beta.deepcarve.online for beta) with that site's own sign-in
(a separate DeepCarveSession, SiteProfile.Beta, sharing the docker's browser; beta's sign-out deletes only cookies of
beta.deepcarve.online). Read from beta's public bundles; not yet called signed in from the add-on.

- **Steps**: `GET /api/production/steps` -> `{ entries: [{ id, kind ("rts" | "step" | "batching" ...), name, displayOrder, requireSignoff, defaultTime, isAnchor }] }`
  (a Kanban answer with `cards: [{ kind, step: {...} }]` is read too). Batching cards are left out. Kept 5 minutes.
- **Line items at a step**: `GET /api/production/stages/{stepId}?page=N&limit=50` -> `{ step, facets, entries: [{ id, version, lineItemNumber,
  orderNumber, orderLineItemId, familyName, organization: { name }, itemType: { name }, dimensions: { length, width, height }, stoneColor,
  blockers: [], currentStepId, ... }], pagination }`. Read page after page (see Paging below). *Guessed*: the date the line item reached
  the step (enteredStepAt, stepEnteredAt, atStepSince ...); without one the days count from updatedAt and say so.
- **An order's documents**: `GET /api/order-detail/{order}/documents` -> `documents.groups[{ category, types[{ id, name, key, files[...] }] }]`.
  *Guessed*: the file fields (id, name or fileName, url or downloadUrl or mediaUrl, size, createdAt); a generated type's `versions` are used when `files` is empty.
- **Upload**: `POST /api/order-detail/{order}/documents/files`, multipart `typeId` + `file` (the same call as the proofs and plot files, see Order documents above), 25 MB at most.
- **Advance (Next)**: `POST /api/production/execution/{id}/next` with JSON `{ "version": <entry.version> }` and the bearer token
  (read from beta's JS bundle, 2026-12-10; **not yet tried against DeepCarve from the add-on**). `{id}` is the stage-list entry's own `id`
  (for example "19"; not `orderLineItemId`, not `lineItemNumber`), URL-escaped; `version` is the entry's `version` number from the stage
  list (an optimistic lock). The bundle can also send `"holdMinutes": n`; the add-on never does. ProductionParse.AdvancePath and
  BuildAdvanceBody build it, ProductionApi.AdvanceAsync sends it once (never again by itself), and ProductionApi.CanAdvance is true.
  An entry without an id or a whole-number version sends nothing. The next step is never worked out by the add-on: entries carry
  their own `workflow`, so DeepCarve chooses it.
  - Errors are JSON with `status`, `code`, `errors`, `details` (a "Production API error"). A stale version gives a conflict: a 409
    (also a 412, or a code naming a conflict or the version) is shown as "This item was changed by someone else. The list was
    refreshed; try again." and the list is read again. Any other refusal (a step that needs a sign-off or a QA pass, a blocker) is
    shown with DeepCarve's own words and "Move it on the Kanban in DeepCarve" (ProductionParse.AdvanceRefusal).
  - Before sending, the host refuses when Settings names another site than the list shown ("switched"), when the row is no longer in
    the tab's last list, when the version the page shows is not the last one listed (a conflict), and while a Next for the same
    line item is still out. It needs the subscription, like uploads (StageBridge.Locked).
  - **In the same root, not used by the add-on**: `/api/production/execution/{id}/qa/pass` (multipart `version` + an optional photo, for
    Quality Check steps), `/send-back` (`{ version, toPosition, reason }`), `/hold/skip`, `/undo-complete`. These stay on the Kanban.
- **Paging of stage lists**: the add-on asks `limit=50` and follows the answer's `pagination` (pages, total or hasMore); with none,
  it reads until a page brings nothing new (beta's own page asks `limit=20`; the cap is not known). At most 50 pages.
- **File downloads**: tried plain first; a 401/403 is tried once more with the site's token, only for the site's own web or API host, over https, no redirects followed with the token.
