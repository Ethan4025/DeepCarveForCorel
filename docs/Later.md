# Later: owner requests set aside

## Panels, emblems and library (owner answer 9, 2026-12-08: later, not now)
- The owner: "We also need to work on building the panels emblems and library portion later on." Nothing built for it.
- The plan for tools to templatize monuments and emblems, and how they work with the library we will build (the
  owner's "if you feel inclined"): **docs\Templates-Plan.md** (round 11). To go over with the owner before building.
- The round 11 beta checks (owner answer 1) are in docs\Beta-2026-12-08.md. Found there and still open: a change
  request with a new price is refused by DeepCarve (see Order change request below); a quote made with no contact cannot
  be edited or given a new version on DeepCarve's own screen until a contact is added; the add-on has no true new
  version call (`POST /api/quoting/{q}/versions` with `clone_source_version` worked on beta); a Design Proof upload does
  not by itself set the status to Design uploaded.
- The owner's short note for the morning: docs\Morning-2026-12-08.md.
- Design numbers (Night-Queue question 7, 2026-12-09): "they are mostly all Flexi files and I will send them later".
  When they come, the shop library will likely need to import Flexi files: start from the Flexi / sign files converter
  (Documents\Sign Files Converted: Flexi .fs/.plt, EPS, CASmate .scv to DXF/SVG). Nothing built yet.
- Templates resize rule (Night-Queue question 4): emblems grow only when the stone gets both wider and taller, by the
  smaller growth: **OK** (owner, 2026-12-09).

## Emblem editor: open after round 4 (2026-12-09; docs\Emblem-Editor-Plan.md section 11)
- Nothing of rounds 1-4 is tried in CorelDRAW yet. `EmblemProbe.Run(Document)` (Tools\Library\EmblemProbe.cs) runs the
  plan 6.2 checks on a new blank drawing it closes unsaved, but no menu or Settings button starts it yet: hook it to the
  developer checks (Settings > Shop > DeepCarve window checks) or call it by hand on a test PC.
- Live checks still to do (plan 6.2 steps 7, 9c, 9d, 11): save and reopen a compounded piece, then Uncompound; whether
  CorelDRAW's own DXF / PDF export, Align, snapping and the group's box see the hidden emblems; Silhouette, a Fills tool
  and Blastable on a compounded piece; the time and the size question on 3,000+ traced lines. Note the answers in the plan.
- Whether CorelDRAW lets the hidden emblems come back changed by an envelope, perspective or distortion on the piece: the
  question before Uncompound says "may come back changed" for those, and "will be lost" for a drop shadow, inner shadow,
  lens, contour, blend, extrude or bevel (review 2026-12-09). Check both in CorelDRAW.
- The edit check before Uncompound counts nodes (a text part counts its letters), parts and, once round 5 writes the
  paint, line colours. It can't see nodes that were only dragged or a fill colour changed; the help page says so. If the
  owner wants those caught too, store each part's box relative to the piece and compare it.
- The DeepCarve window has no "Mark as emblem" link yet (plan 5.2 asks for one on a hand-drawn panel); the toolbar marks.
- Round 5 (paint, finish inside, paint packet, `PaintCount.cs`) and round 6 (panel rebuild, sunk panel) were built later the same day (code only, not yet tried in CorelDRAW).

## My buttons, text tools and dates (owner answer 4, 2026-12-08; round 11 batch btn built, code only, not yet tried)
- Built: `Tools\MyButtons.cs` (the list of every DeepCarve menu entry that can be a button: every drop-down tool that runs
  or opens a panel, plus Shape Builder, 3D Proof, DeepCarve Orders, DeepCarve Files) and `Workspace\MyButtonsWindow.cs`
  (the My buttons window: tick boxes by drop-down, Find, Usual buttons, Cancel, Save). The chosen buttons show on the
  DeepCarve Tools toolbar after the drop-downs (`ToolsToolbarHost.FillMine`), still one row, at most 6 (was 10; lowered
  after review until one-row width is checked on a usual screen). Kept per PC in
  tools.json, key `toolbar.my-buttons` (not a setting, never shared). Defaults: Family name text, Names and dates text,
  Epitaph text (the existing Add lettering tools; their menu words are unchanged).
- Built: `Tools\Lettering\DateText.cs` (date recognition and 8 formats), Names and dates writes typed dates in the format
  picked in its window (kept as this PC's default, except 2026, year only), new tool **Format dates** (Lettering > Add
  lettering), new per-PC setting `lettering.role-date-format` (Settings > Lettering, group *Family name, names, dates
  and epitaph*, under Dates, since batch set). Self-test `DateTextSelfTest`.
- Open: whether CorelDRAW lets the toolbar's hosted control grow at once after Save (it is measured again; if not, a
  restart of CorelDRAW shows the new buttons). Whether the owner wants a separate "My buttons" toolbar instead (needs
  the workspace script and would be a second row; not done because the owner said one row).
- Open (asked in batch review): is 6 buttons enough (3 picks after the three text buttons), or should the limit follow
  the measured width of the toolbar row on the owner's screen? Left at 6 until the owner says.
- Open: button order is the order ticked (no drag to reorder yet). No icons per tool (text buttons); a glyph per tool
  would make them narrower.
- Open: "Sep." vs "Sept." and "May" with no period are choices made without the owner (DeepCarve's own short months are
  three letters). Since batch review, restyling selected text with Names and dates also writes its dates in this PC's
  format (owner answer 4), except text placed by Place inscription (it keeps the order's format).
- After review (btn-fix): Format dates changes only texts marked Names or Dates (an unmarked text only when it is the one
  text selected); number groups after LOT, SEC, SECTION, ROW, SPACE, GRAVE, BLOCK, PLOT, NO. or # are never dates; the
  Names and dates window says which dates it rewrote; year only is never saved as the default from that window.
- Open: two date systems. Place inscription writes dates in the order form's format (`Month D, YYYY`, `Mon. DD, YYYY`
  "Feb. 03, 1931", `MM/DD/YYYY`, `YYYY`; see the order inscription item below). Format dates run on that lettering
  rewrites it into this PC's format, dropping the customer's choice. `Mon. DD, YYYY` ("Feb. 03") is not one of the 8
  formats. Ask the owner: should it be a 9th format, and should Format dates skip lettering Place inscription made?
- **Answered (owner, 2026-12-09):** short September is **SEPT.** everywhere dates are written: the date formats
  (SEPT. / Sept.), Names and dates, Format dates (DateText.Short) and Place inscription's `Mon. DD, YYYY`
  ("Sept. 03, 1931", OrderInscription.FormatDate). **Format dates does not skip** lettering Place inscription made: it
  is marked names or dates, so it is formatted like the rest (LetteringRoleTools.FormatDatesTakes; help
  ui\help\my-buttons.md and orders.md say so). The 9th format (`Oct. 08, 2026`) was added on 2026-12-08. Self-tests:
  DateTextSelfTest (every month in every format reads back, leap days) and InscriptionSelfTest. Still open: Place
  inscription writes "May. 03, 1931" (the site's letters) while the add-on's formats write "May 03"; Names and dates
  text still leaves Place inscription's dates alone when it restyles them (only Format dates was asked about).
- Open: whether CorelDRAW counts story characters from 0 (FormatDatesIn tries a few places and checks the words first);
  try multi-line paragraph and artistic text.
- To try in CorelDRAW: see docs\Afternoon-2026-12-07.md, Round 11, batch btn.

## Sandblast and etching on the quote (owner answer 5, 2026-12-08; round 11 batch price built, code only, not yet tried)
- Built: `ShapeBuilder\SbArt.cs` (Mark for the quote, Panels > Special panels; tag `DeepCarveQuoteArt`), read at
  Request Quote on the face pages; quantities only, DeepCarve prices. Self-tests `SbArtSelfTest`.
- Open: DeepCarve has no per-square-inch sandblast service. The add-on sends sandblast on faces other than the front to
  the placeholder name "Sandblast - Additional Face" (Settings), so today it is left off and the note says so. The owner
  (or DeepCarve) adds a per piece / per instance service whose quantity is square inches and types its name in Settings.
  Service 97 "Sandblast" (Peerless, square foot) is not used: a square-foot service prices the piece's size, not the art.
- Open: "Laser Etching - Custom Scene" (148) is $0 on DeepCarve and priced per scene. Since batch review custom etching
  sends the **number** of custom etchings there (one per marked etching) and puts the square inches in the message
  (before, the square inches were the quantity, which would multiply a per-scene price). The owner's "per custom square
  inch" was a maybe: if DeepCarve adds a per-square-inch etching service, the add-on can send square inches to it.
  ~~Question: should "Laser Etching - Custom Corner" (147, $0) be used for anything (it is not used now)?~~ **Answered
  2026-12-09:** used once per piece with an etching ($350), and (Night-Queue question 3) it replaces Corner Artwork for a
  corner etching; renamed **"Custom Corner etching"** in the add-on (DeepCarve's old name still found). OwnerAnswers, last section.
- Open: since batch review the message gives each piece's sandblast square inches on the front (included) and on other
  faces. They reach DeepCarve only as the message the user reads. Question: a per-square-inch service, or a note on the
  quote (DeepCarve's field for it is not known; nothing new is sent to production without trying it)?
- Open: sizes are each marked shape's bounding box (width x height), not the carved area. Unmarked designs are not
  found: only marked shapes count. Marks inside a PowerClip, or hidden, are not counted; since the review the note
  says so. A corner etching or scene made of loose shapes must be grouped before marking (the tool refuses otherwise).
  Open: whether the tool should group them itself (it does not, so it never changes the drawing's structure).
- Open: which face is "the front" (included): Tablet front and wings, Slant face, Bevel / Flush / Pet Marker / VA
  Marker top. A Base's top is not the front. Owner to confirm.
- To try in CorelDRAW: mark shapes on face pages, Request Quote on beta, read the note and the quote lines.

## Import Monu-Cad (owner, 2026-12-08; round 10, batches mc1, mc2 and mc3 built, code only, not yet tried in CorelDRAW)
- Built in mc1: the Monu-Cad reader inside the add-on (copy of the converter's Core plus `Prim.Item`), the drawing
  helpers (`Tools\Library\MonuCadDraw.cs`) and `Pieces.RunQuiet`.
- Built in mc2: the plan (`MonuCadPlan.cs`: pieces, open outlines to close, art, lettering blocks, emblems), the import
  tool (`MonuCadImport.Run`: file pick, fonts folder, one undo step, closing open die/base outlines along a shared edge
  and marking them, the message), and counting imported lettering in Letter count and the proof info bar
  (`MonuCadWords.cs`; the words tag plus `DeepCarveMonuCadHeights` for the family name / names guess).
- Built in mc3: the Library tab button (`library.importMonuCad` in WebBridge), the Library drop-down entry
  (`LibraryTools.cs`) and toolbar tip, the "Monu-Cad fonts folder" setting (Settings > Shop > Folders on this PC, this
  PC only, only read: never made, no test file written, refused without Mcfonts.lst), the help page `monu-cad`, and
  `MonuCadSelfTest` in the build check. The import's message now says "Settings > Shop > Folders on this PC".
- To try in CorelDRAW (the owner's step): import Demo_SM02, Demo_DD01, Demo_DD02, Demo_FE01 and one .mcc from the
  Library tab and from the Library drop-down; check one Ctrl+Z takes it all back, joint lines, art and lettering moving
  with their piece, the hidden locked LETTERING_TEXT layer, the message box and the tab's words, Letter count and the
  proof info bar, and the "monucad: ... ms=" line in the DeepCarve log. Also: the file picker and message box opened
  from the Library tab must not freeze the DeepCarve Orders docker (if they do, run the tool after the bridge answers).
- Open with the owner: the message box shows even when the import starts from the Library tab, so the words are shown
  twice (box and tab). Kept so the lettering warning cannot be missed; say if the tab alone is enough.
- After mc2-fix: pieces are left unnamed (a name would be the piece's label on proofs and in Letter count); the counted
  words are in capitals as cut; each emblem is one group; the hidden words sit over left- or right-justified lines.
- Not counted yet: the DeepCarve window's own lettering figures (WindowPageCache, WindowRead) still count text only.
- Demo drawing DD01: its base is drawn as an emblem in Monu-Cad, so it comes in as an emblem, not a piece (the message
  says an emblem lies outside the granite pieces). Its two side lines end on that emblem, so they are not closed.
- To keep in mind: the converter's own Core does not have `Prim.Item`. If the converter is updated, copy its files over
  again and put the Item addition back (see the header of the add-on's Geometry.cs).
- After the review fixes (2026-12-08): imported lettering really counts in Letter count now (it was skipped there);
  a frame whose font is missing comes in as a line and is not counted; a drawing with no closed outline closes only the
  open lines near its edge (DD02: die, base, base top line). In CorelDRAW, also check: DD02's pieces and message, and a
  new drawing (no drawing open) of DD01, FE01 and FE02 sitting fully on its page.
- To watch in CorelDRAW: an open die or base line that overshoots its corner may stay as a second line over the edge of
  the piece it helped close (listed as "stays open"); if it shows up, drop such leftover lines when every point lies on a
  closed piece's edge.
- Not done: overlapping letters in one block (script or tight letters) would come out as holes, since a block's letters
  are one curve filled odd-even. None of the 14 demo drawings has overlapping letters; if one shows up, draw one curve per
  letter for that block or weld them.
- Not changed: a short all-capital epitaph line ("IN GOD'S CARE") at the names' height may be guessed as names, the same
  as typed capital text; Monu-Cad's text has no capitals to go by.
- Not planned: bulk import of a whole folder (stays in the converter); Monu-Cad fonts or demo files in the setup (never).

## Import Flexi (owner, 2026-12-12; built, code only, not yet tried in CorelDRAW)

- Built: Library tab button **Import Flexi** next to Import Monu-Cad (`library.importFlexi` in WebBridge), the Library
  drop-down entry (`library.import-flexi`), `Tools\Library\FlexiImport.cs`, the readers in `src\DeepCarveForCorel\SignFiles\`
  (ported from Documents\Sign Files Converted\Converter; keep the two the same in what they read), help page `ui\help\flexi.md`.
- To try in CorelDRAW: a .fs from 1-Designs\2026 with no drawing open (new page sized round it), one with a drawing open,
  one with a granite piece selected (centered on it), a CASmate .scv from yDesigns\Books\CD1 with live text (words listed),
  a .plt and an .eps; Ctrl+Z takes each back in one step.
- Not done: Gerber OMEGA job files (.gsp, none found; OMEGA EPS exports work), EnRoute .enr (owner: skip).

## Order change request (owner answer 5; round 7 batch cr, built 2026-12-07 night, code only, SENDING SWITCHED OFF)
**Beta check, round 11 (2026-12-08, docs\Beta-2026-12-08.md section 1): keep sending OFF.** The add-on's own body for a
size change was answered **409 PRICING_CHANGED** by beta: the server checks the prices in a change request, as the quote
module does, so the round 9 rule "keep the order's prices, DeepCarve sets the new price" cannot be sent. With beta's
price put in, the same body was taken (ORR-20261208-51958, then Denied; the order did not change). To do before sending
can be offered: (1) send once with -1 totals, read `currentLines`, put DeepCarve's prices in and send again, with the
real new price in the money diffs; (2) the new weight at the new size (`SbSiteBook.Formula`) and `snapshot_x2.totalWeight`;
(3) read the 409's `code`: PRICING_CHANGED is not a refusal, only "left production" is; (4) a granite change stays
Copy-only until its stone, supplier, bracket and cell ids are sent; (5) one more beta run with the fixed body.

**Round 9, batch cr2 (2026-12-08, code only, sending still switched off by default):** rebuilt from the beta capture
(QuoteIntegration section 17); steps 1 to 3 below are done in code, step 4 (a test build pointed at beta) and step 5 are left.
- Body: the 11 keys. `payload` = OrderChange.Payload: the capture's 37 keys in order (OrderChange.PayloadKeys), built from the
  order details the add-on already reads (GET /v1/order/{n}), with the new sizes and granite; items[] and materialFinish[] are
  the same rows with the capture's 24 keys (OrderChange.RowKeys; fk_stone_color_pricing_id null as the site sends it; specs,
  finishing, service as the order has them). Customer block from first_name, last_name, family_name, email, phone,
  street_address, city, state, zip_code, organization_name; cemetery block from the order's `cemetry` object (name,
  physical_address / city / state / zip / county, latitude, longitude; id from cemetry_id, else id, else fk_cemetry_id).
  memorial_cost text (the order's own when it has one, else the sum of its lines as read), foundation_cost text (null stays
  null), total_amount a number = the OLD total.
- **Not in the order details, so null unless the order carries them under that name (never made up):** customer_latitude,
  customer_longitude, order_transaction_id, payment_method, order_taken_from (OrderChange.NotReadKeys). Also:
  `ref_file_url` is the order's `ref_file_url` when present, else its `ref_file_urls` list; `organization_name` is the
  order's own (it was null in the layout file; the `organization` object is not used for it); snapshot meta
  `isQuoteConverted` (any line with a fk_quote_id) and `isDesignLinked` (a designId on the order) are worked out, not read.
  The order's `organization_name`, `delivery_county` and the cemetery county are read by these names; the layout file hides
  a few key names (#key), so check them on beta (step 4).
- Snapshots (OrderChange.Snapshot): { doc_type, customer, cemetery { cemeteryId, ... }, foundation { foundation_id,
  foundation_cost, foundation_name }, lineItems (the order's full rows), materialFinish { items } (x2 only, with shape_id and
  granite_base_price, null when the order has none), totalPrice, totalWeight (x2 only), decedentInfo, costs, files, meta }.
- **Prices (choice made without the owner, the safest):** the add-on never works out or sends a new price. Payload rows,
  memorial_cost, total_amount, totalPrice and totalWeight stay the order's own (weights too; since cr2-fix
  snapshot_x2's totalWeight is null when a size changed, see below). The sent diffs are the add-on's own rows (size, granite, Starburst) plus, built from the order read just before
  sending, "Item N Type: granite price" $old to "Price to be set by DeepCarve" for each changed piece and "Memorial Cost" the
  same way (OrderChange.PriceDiffs). Not used: the quote price check (POST /api/quoting with -1 totals) prices for the
  signed-in shop's quote, not for the order's organization and markup, and would be one more call to production at send
  time; DeepCarve re-prices from its own matrix (the capture: the site's page re-priced the line itself).
- Finishing is still not diffed (the builder's finishing match is not proven against order lines); the window says nothing
  about it and the help says to change it in DeepCarve. Starburst: the diff says Yes / None; no Starburst service row is
  added to or taken off the payload.
- Statuses: Ready to Ship, Ready to Deliver, Delivered, and any other status word speaking of shipping, delivery,
  installing, completing or closing, are refused before any window ("This order has left production, so DeepCarve won't
  take a change request."); the proof question is only asked for Confirmed and Production (Offer returns `refused` for the
  others and the Orders docker shows the words). A 409 answer shows DeepCarve's own message plus "Nothing was sent.".
- Owner answer 7, built: after Copy Change Request copies, the add-on opens
  `{DeepCarveSession.WebBase}/admin/orders/order-list/edit/<order number>?mode=modify` in the default browser (production in
  the shipped add-on; only an https host and an order number of letters, digits and dashes). Words: "Copied. DeepCarve's
  Change Request page is opening: paste the reason there." The copied text now starts with the reason. With sending on,
  the navy button stays Send and no page opens.
- The deny / approve call (PATCH /api/order-requests/{id}/status) is never made by the add-on.
- **Round 9 review fixes (batch cr2-fix, 2026-12-08, code only):**
  - Granite: payload items[] / materialFinish[] and snapshot_x2 now keep the order's own granite (stone_color_name and its
    ids: fk_supplier_id, supplier_name, fk_ps_stone_id, fk_bracket_id) and change only the sizes. A new granite is listed
    only in the diffs ("Item 1 Bevel: granite" old -> new, then "Price to be set by DeepCarve"). Before, the new granite
    name went out with the OLD granite's ids, which would make an inconsistent order row if DeepCarve applies the payload on
    Approve. (Supersedes "with the new sizes and granite" above.)
  - snapshot_x2 `totalWeight` is null when any size changed (the add-on keeps the old weights and never works out new
    ones); it stays the order's own total when no size changed.
  - The status is read from `order_status`, else `status` (as OrderWatch.StatusOf reads the details), for the
    left-production refusal and for snapshot meta.orderStatus.
  - `order_id` and `fk_org_id` go as whole numbers when the details give them as text.
  - The page opens once per window: pressing Copy again after a failed copy opens no second browser tab. When neither the
    copy nor the page works, the words are: "The reason could not be copied and DeepCarve's Change Request page could not be
    opened. Copy the reason from this window; in DeepCarve, open the order list > Actions > Change Request and paste it
    there."
  - **Money rows, choice made without the owner: kept in the sent diffs, CHECK AT STEP 4.** The site's own money diffs hold
    numbers as text ("1264.57", "$1264.57") and the label "Item 1 Granite Price"; the add-on's rows are "Item 1 Bevel:
    granite price" and "Memorial Cost" with "Price to be set by DeepCarve" as `new`. Sending is off, so nothing reads them
    yet. At step 4, look at the request on beta's review screen: if it shows NaN, an error, or approval breaks, take the
    money rows out of the diffs (OrderChange.PriceDiffs, used only at send) before the switch is ever turned on. The
    money rows are added only at send: they are not in the window's list or the copied text (the help says so).
- **Round 9 second review (batch review, 2026-12-08, code only):**
  - Proof note: for an order that left production, the refusal words are added to the end of the proof's saved and
    uploaded note (its color kept) instead of replacing it (ui\app.js offerChange).
  - Copy failed: the add-on no longer opens the page in the same press. The window tries its own copy first (a browser
    taking the focus makes a WebView2 clipboard write fail), then calls the new open action (changeRequest.open /
    change.open -> OrderChange.OpenPage { id, copied }), still once per window. Self-test checks it.
  - Words: "Copied. DeepCarve's Change Request page is opening: paste the reason there, make the same changes, then press
    Submit Change Request." (DeepCarve builds its request from the edits made on its page). The not-copied and not-opened
    words say "make the same changes" too. The Shape Builder tooltip no longer says the page opened.
  - Money rows: "granite price" only for a line with a size or granite change; a Starburst change adds "Item N Type:
    services price" (from total_service_price) instead. Memorial Cost as before.
  - A 409 with no words of DeepCarve's own now reads "DeepCarve refused the change request (409). Nothing was sent."
    (not "left production"; a 409 may be another conflict).
  - **RISK, CHECK AT STEP 4 before an Admin ever turns sending on (not a confirmed bug):** since cr2-fix, `payload` keeps
    the order's OLD granite and OLD prices with the NEW sizes. If DeepCarve applies `payload` as the order's PUT body when a
    request is approved, approval would set the new size at the old price and quietly drop a granite change. On beta: send
    one size + granite change, approve it there (test order only), and read the order back. If the payload is applied as
    is, either the payload must carry the new granite and prices from DeepCarve's own price check, or granite changes must
    be left to the site's own page.
- Still to do: step 4 below on beta with a test build (compare its POST with the site's capture through
  GET /api/order-requests/{id}, then have it denied on the site), then the owner decides about production.

Built: Connection\OrderChange.cs (+ OrderChangeSelfTest.cs, run by tools\check-build.ps1), ShapeBuilder\SbOrderChange.cs,
ui\common\change-request.js (the shared window). Offered from the Shape Builder (Request Change on an order's stone; SbHost
change.compare / change.draft / change.send / change.cancel) and from the Orders docker after a new proof v2+ on an order in
Confirmed / Production (Ready to Ship / Ready to Deliver dropped: superseded by Round 9, batch cr2) (WebBridge submitProof returns `change`; changeRequest.draft / send /
cancel). The body is the 11 keys of QuoteIntegration section 15. The POST is made only when the per-PC setting
`orders.change-requests` ("Send change requests to DeepCarve", Settings > Shop > DeepCarve orders, listed and turned on for
an Admin account only) is on. It is OFF by default; while off, the window's navy button is Copy Change Request (reason and
changes to the clipboard, nothing sent; the old words "send it from DeepCarve's order list > Actions > Change Request" are
superseded by Round 9, batch cr2: the window now says Copy Change Request copies the reason and opens the order's Change
Request page).
- Stores (this PC only, in ShopSetupFile.NotSetup): `orders.requests` (per order: id, ORR number, changes fingerprint, status
  Pending / Unknown, site, at; at most 20 per order, 500 orders), `shapebuilder.orderLines` ("ORDER|stone|part" ->
  order_line_item_id, at most 2,000), `orders.change-requests` (the switch).
- (Superseded by Round 9, batch cr2 and cr2-fix, see the block at the top: payload, snapshots and granite are now built
  from the capture; what is still unproven is checked at step 4.) NOT PROVEN, to settle with the beta capture before the switch is ever turned on: `payload` was a plain copy of
  snapshot_x2 (OrderChange.Payload), not the site's own PUT /v1/order/{id} key list; `order_id` is sent as `data.id`;
  snapshot_x2 changes only the matched lines' granite_length / width / height (text stays text) and stone_color_name, keeps the
  old granite ids and price totals (DeepCarve is expected to reprice; unknown), adds no Starburst row, never `_removed`;
  the diff labels are the add-on's ("Item 1 Bevel: size"), not yet the site's own format; whether the server applies the
  payload as sent, and whether `customer_email` gets an e-mail, is unknown.
- Choices made without the owner: the switch is per PC and Admin-only to turn on (anyone may turn it off); the off window
  copies only (superseded by Round 9, batch cr2: owner answer 7 asked for it, so it now also opens the order's Change Request
  page); the proof offer is not made for an upload retried later (OrderActions uploadProof) or from DeepCarve Files (no
  window there); the Shape Builder button's navy state compares sizes and granite only, from the kept order list (no call;
  Starburst is looked for only at the press; round 8: present or not, no measuring); finishing is never diffed; a piece whose order item is not clear is asked
  ("Which order item is this stone?") and remembered per stone and part; a reply with no ORR number is noted as "Unknown"
  so the same changes are not sent again without a look.
- Owner answer 7 (2026-12-08): yes, Copy Change Request should also open the order's Change Request page in the browser
  (`{web}/admin/orders/order-list/edit/<order number>?mode=modify`), so the user only has to paste. Not built in round 8; built in Round 9, batch cr2 (see the block at the top).
- Beta test steps (owner's beta tab and OK; production stays untouched; the shipped add-on keeps pointing at production).
  Steps 1 to 3 are DONE (superseded by Round 9, batch cr2: the capture is QuoteIntegration section 17, and the diff labels
  stay the add-on's own, since the site's diffs list only money). Steps 4 and 5 are the open steps.
  1. (Done.) Read only, beta: open the order edit chunk (`9788-*.js`, as in QuoteIntegration section 10) and write down (key names
     only): the function that builds `PUT /v1/order/{id}` (its key list; whether `{id}` is `data.id` or the order number), and
     the Submit Change Request handler (how it builds snapshot_x1 / snapshot_x2 / diffs, its label words, its service rows).
     On the order list, note which statuses offer Change Request.
  2. (Done, ORR-20261208-29140, denied on the site.) With the owner's OK, beta only: on one beta test order, use the site's own order list > Actions > Change Request: change
     the height by 1", reason "DeepCarve test (CorelDRAW add-on, safe to delete)", Submit Change Request. Capture the POST body
     in the network panel, take out the names and e-mails, and save it as the canned body of OrderChangeSelfTest. Ask an admin
     to set it to declined (never approved). Note whether any e-mail went out.
  3. (Done in code, Round 9, batch cr2.) Change OrderChange.Payload to build the payload as a whitelist from that capture; change the diff labels to the site's
     own words; make snapshot_x2 match the capture (Starburst row, totals). Update the self-test to the captured body.
  4. Test build pointed at beta (never the shipped add-on): an Admin turns on Send change requests to DeepCarve on that PC,
     makes one Request Change on the same beta order (height + 1"), Send. Compare it with step 2 through
     `GET /api/order-requests/{id}`; also look at the request on the site's review screen: the money rows ("Price to be set
     by DeepCarve") must show as plain words, and the Proposed panel must show the new size with the old granite and no
     total weight; then have it declined. Check the add-on log: only "change request: ORR-... sent (n
     changes)".
  5. In CorelDRAW with the production add-on (switch off): put an order's stone in, change its height, Update in CorelDRAW:
     Request Change turns navy; press it: the window lists one size change; Cancel sends nothing; press again, Copy Change
     Request: the clipboard has the reason and the change. Save proof v2 on a Confirmed order: the question comes; Not now
     does nothing.
  6. Production: the switch stays off until the owner says so in chat (memory rule: no production writes without the
     owner's OK).
- Review fixes (round 7, batch cr-fix): the switch is listed for an Admin account AND for any account while it is on, so
  whoever is signed in can turn it off. The switch is per PC, not per account: once an Admin turns it on, any account signed
  in on that PC sends (SendOn does not look at the account, so the self-test stays free of the account). Copy and Send are
  one action (changeRequest.send / change.send) and stay behind the subscription lock like every DeepCarve tool: a shop
  whose subscription lapsed cannot copy either (it gets the usual lock message). Request Change in the Shape Builder now
  checks "in CorelDRAW" and the lock first, as Request Quote does. The proof window passes "Which order item" answers on.
  The clipboard lines read "- Item 1 Bevel: size 24 x 10 x 12 → 30 x 10 x 12" (no double colon).
- Review fixes (round 7, batch r7-review, code only): the window keeps the mode it opened with (Draft.Send): a Copy window
  only copies even if the switch is turned on while it is open. A request noted "Unknown" (answer not read, timeout, or now
  also a 502 / 503 / 504, which used to say "Nothing was sent") no longer refuses the same changes for good: the window opens
  and Send asks "Send another one?" first. Still refused for good: the same changes noted "Pending" with an ORR number
  (this PC never reads the request's status, so one DeepCarve declined stays "Pending"; to settle with the beta test, step 4:
  read GET /api/order-requests/{id} and allow a resend after "Rejected"). A piece with no face page read gets no Starburst
  answer (SbServices.Found.Parts, PagedParts; round 8), so no false "Starburst Yes → None"; the window says why.
- Pre-existing, seen while building (not changed here): `shapebuilder.quotes` (this PC's quote links, round 6) is not in
  ShopSetupFile.NotSetup, so Save shop setup may copy it to another PC.

## Changed in DeepCarve (owner answer 5; round 7 batch on, built 2026-12-07 night, code only, not yet tried)
Built: Connection\OrderWatch.cs (+ OrderWatchSelfTest.cs, run by tools\check-build.ps1). After each order list read
(SessionBridgeClient.RealOrdersAsync) the pieces of each order opened on this PC are compared with what this PC last saw;
a change sets OrderSummary.ChangedInDeepCarve (plain words), shown as "Changed in DeepCarve" (amber) on the row. The
order details read on open (WebBridge getInscription) compare the pieces and an inscription hash, return `changed`, and
save the order as seen; the page action `orderSeen` saves the list state as seen when a flagged row is opened. The
Shape Builder's order (SbHost.OrderInfo.changed) comes from the kept list, no call.
- Store: ToolSettings key `orders.seen` (this PC only: listed in ShopSetupFile.NotSetup after the check found that
  "Save shop setup" copied it): per order `l` (list) and `d` (details) each `{ h, sum }`, `d.ins` (SHA-256 of the
  inscription fields; no salt, since a salt would sit in the same file), `d.rev`, `d.upd` (kept, never compared),
  `site` (an entry for another site counts as not seen), `at`. At most 500 orders, oldest `at` dropped. No names,
  dates, e-mails or prices. A list read from an earlier sign-in (generation changed) is not compared.
- Choices made without the owner: opening the order clears the notice (OK only hides the words); OK is an outline
  button (Make proof stays the one navy button); no "Open in DeepCarve" button (the order page's address was never
  recorded); status changes not compared (changed in round 8, batch st: compared, see below); DeepCarve Files keeps no notices (OrderWatch.On is set by the Orders docker
  only, so the two programs never write the settings file for this at once); list and details compared separately.
- Still to do: check on beta (read only) whether list rows carry `finishing`, `service`, `revision` and `updated_at`
  (key names only); the beta test of a real change (owner's OK); the Shape Builder chip updates only when the order
  drawing comes to the front or the page says hello, not right after a Refresh; "This may be your change request"
  waits for the change request batch (cr).
- Review fix (round 7, batch r7-review): a change first seen in the details on open is no longer told again at the next
  list read. When the details moved (or first sight), the kept list disagrees with them and has not moved itself, that list
  is kept as `lwait` (its hash) instead of `l`: the same list again says nothing (CompareList and Acknowledge save nothing),
  a newer list is saved silently as the first list sight. Cost, chosen: a list change made between that open and the next
  list read is not told on the row (the details tell it at the next open).
- Not changed (review, lower confidence): Lines numbers a row with no or a repeated `line_item_no` by its position, so a
  site that returns such rows in another order would raise a false notice. Not seen on beta; sorting by
  `order_line_item_id` instead would change every stored fingerprint once (a false notice on each order at the update).
  Check on beta whether `line_item_no` is ever missing.
- **Status changes (owner answer 4, 2026-12-08; round 8 batch st, code only, self-tests pass, not yet tried):** the order's
  status is compared too. Words: "Status: Production to Ready to Ship" (DeepCarveMapper.SiteStatus names; the list's
  `status`, the details' `order_status`; a non-text value is ignored). One status per order in the entry: `st` (the word)
  and `sat` (UTC start of the read that gave it). The list tells it on the row until the order is opened (as the pieces);
  the details tell it on open and save it; Acknowledge saves the list's status only when that list read started after
  `sat`; a list read that started before `sat` (SessionBridgeClient passes the read's start time) says and saves nothing.
  First sight of a status (every order opened before round 8) is saved without a notice.
  - This PC's own actions: the only one known to move an order's status is a proof upload into Design Proof (round 7 note:
    "this PC's own proof upload changes it"; never confirmed on beta). A move to **Design uploaded** after this PC's last
    proof upload (ProofService.LastProofUpload: `UploadedAt` of uploaded, non-sample proofs in proofs.json, read only, so an
    upload from DeepCarve Files counts too) newer than `sat` is saved silently; any other move is told. Not treated as own:
    Cut File and picture uploads, order notes (time tracker) and quotes (none is known to move a status); a sent change
    request (sending is switched off; whether DeepCarve moves the order's status when it takes or approves a request is
    to be checked with the beta capture, QuoteIntegration section 17).
  - Still to check on beta (read only): which status an order gets after a Design Proof upload (if it is not "Design
    uploaded", OrderWatch.OwnUploadStatus must change), and whether an upload on an order already in Design uploaded or
    later moves it at all.
  - Cost, chosen: proofs.json keeps `UploadedAt` in local time with no zone, so a daylight-saving or time zone change
    right around an upload can put the match off by an hour (one wrong notice, or one missed, at most). An upload made
    while a list read was running may count as before or after it.
  - Round 8 review fixes: (1) a proof upload counts from the moment it starts (ProofService.NoteProofUploadStart, called
    by ProofUploader just before the Design Proof is sent; memory only, this program only), because `UploadedAt` is
    written only once the upload has finished; (2) an own upload up to 2 minutes (OrderWatch.OwnUploadMargin) before the
    status was last read still counts, because `UploadedAt` is whole seconds; (3) Acknowledge saves the list's status even
    when the list waits (`lwait`), so an order whose details could not be read on open does not tell the same status
    again. Cost, chosen: a proof upload still running in DeepCarve Files is not seen by the docker until it finishes (two
    programs, no shared memory); and an upload by someone else within those 2 minutes of this PC's own would go untold
    (only a proof upload moves an order to Design uploaded, so this is taken as rare).

## 3D Proof docker (owner, 2026-12-07; batches p3a, p3b and p3c built, code only, not yet tried in CorelDRAW)
Built: the docker, DeepCarve > 3D Proof, Window > Dockers > 3D Proof, every Shape Builder stone shown in 3D,
stacked (docs\Proof3D.md); p3b: each face page's design on its matching side of every stone; p3c: Save Picture and
Make AR file. Open points:
- p3b, chosen without the owner, to check: the designs are read only on Load Again or DeepCarve > 3D Proof (a docker
  CorelDRAW opens by itself shows the stones plain, with a note to click Load Again); a design reaching past its face is
  cut off at the face; recessed additions are covered by the design at the face level (holes stay open); a design on
  rock pitch or the narrow faces round a shaped edge is left off with a note; at most 48 face pictures at once; the
  autosave hold (ArtboardService.Hold) is not used (no shared instance is reachable from the docker; the export runs
  in one go on CorelDRAW's thread, so autosave cannot run in the middle). To try in CorelDRAW: making the temporary
  copy of a face page that is not the page in front, and the orientation of each face (front, back, both ends, top).
- p3b fixes after review, chosen without the owner, to check in CorelDRAW: front wing faces of a winged upright now
  carry their page's design (set in from the front, as the stone is); the wing backs carry nothing (the Shape Builder
  makes no page for them; the back page's design covers only the main back); a design on a rock pitch face is left off
  with a note; CorelDRAW's events and the automatic face link are held while the pictures are made (check: no face
  link, nothing on the undo list, the order timer does not count each temporary copy, the other dockers are fine
  afterwards); a notch reaching past a face edge no longer leaves the design off.
- p3c built (code only). Chosen without the owner, to check: the picture is a whole-order proof (every piece of the
  order), notes "3D proof", "send" off (no proof e-mail), named like any proof (<order>-v<n>.png, no "-3d" in the name,
  ProofService not changed); the new version is one more than the highest of this PC's saved proofs and DeepCarve's
  proof version (as DeepCarve Orders numbers Make proof); the same steps as Make proof run (OrderTimer.ProofSubmitted,
  so order time from then on counts as Revisions; RecordProofAsync; the upload as a Design Proof); the order's pieces
  come from the order DeepCarve Orders last read, else from DeepCarve (refused with "Open the order in DeepCarve Orders
  first" when neither gives pieces). Picture: the view 2400 x 1800 on white, as turned on screen, with a caption band
  under it (2400 x 1881 in all).
  AR files: "<order> 3D.usdz" / ".glb", then "(2)", "(3)" (one number for the pair), no copy in the local documents
  folder, not in proofs.json; Make AR file needs a drawing saved from its order but not a sign-in; the builder's own
  finish tint is kept as an emissive color (the library granite pictures have none); every material is two-sided as in
  the Shape Builder; meshes are not merged. To try: the .usdz on an iPhone/iPad (Quick Look), the .glb on an Android
  phone and in Windows, Save Picture's upload on a real order, the caption's font, that the docker stays usable while
  the upload runs.
- p3c fixes after review (code only, chosen without the owner): the button is named "Make AR file", the owner's own
  words (the other buttons stay "Save Picture", "Load Again", "Reset View"); the AR colors are no longer darkened a
  second time (three.js r128 colors are already linear), so to check: a stone colored by its finish alone looks the same
  on the phone as in the docker; when DeepCarve cannot record the picture's proof on the order, nothing is uploaded, as
  in Make proof (the proof stays saved, status "Saved here"); a failed Make AR file never leaves a .usdz without its
  .glb; a see-through face picture keeps its see-through amount in the .usdz (none are today).
- Chosen without the owner, to check: stacking rule (bases at the bottom, dies and other upright pieces centered on
  them, a set with its own base, ledgers and benches on the ground 12 in to the right, 4 in between stones in a row);
  a die is centered front to back on its base (not set to the back); at most 8 stones; the docker opens docked where
  CorelDRAW puts it (the Shape Builder's float-and-make-large code was not copied); the stones load by themselves when
  the docker opens (no start button); the granite now in the drawing (if changed after Put in CorelDRAW) is not noted yet.
- Ledgers in front of the monument instead of beside it, if the owner wants that.
- p3a fixes (checked in code, not in CorelDRAW): a shop's own base item type (named or id'd "base" or "sub-base") now
  goes under the die (chosen without the owner: the word in the item type's name decides; a shop base named otherwise,
  e.g. "Serp Foot", still stands beside the die in the top row); the backup way of starting the hidden Shape Builder
  now runs (untried); stones wait for their granite library pictures; the shared folder is read as the Shape Builder
  reads it, without making it; a refused Load Again clears the old stones from the view.
- Review fixes, round 5 (code only, chosen without the owner, to check in CorelDRAW): Save Picture and Make AR file
  compare a mark of each stone's tags and each face page's design (shape count, ids, boxes and text) with the one taken
  at Load, and refuse with "The drawing changed since it was shown. Click Load Again." (to check: that making the face
  pictures does not itself change the mark, and that a long design reads fast enough; at most 4000 shapes a face page
  count). A sub-base (item type or name says Sub-base) is stacked under the other bases; two bases with no sub-base
  still stand side by side (the "wider and longer" rule was not used: a companion base would match it). The builder
  waits while the docker is off screen (status Waiting) and stops with "does not match" when no build comes within
  3 s on screen; a PC with no 3D gets the graphics card words, not "tell support".

## Shape Builder to the quote module (owner, 2026-12-06; researched 2026-12-07)
Owner: "We need to fully integrate the design tool with the quote module." Mapped on beta:
docs\QuoteIntegration-2026-12-07.md.

**Built 2026-12-07 evening (round 6, batch q1), code only, build check passed, not yet tried in CorelDRAW:**
Request Quote replaces Send to Quote and the background price check (owner answers 4, 5 and 10, OwnerAnswers-2026-12-07).
- No price is asked while the user works (the old `pricing` call answers every line unpriced with no call). Lines say
  Request Quote / Checking / Sign in for price / On order / Locked until the navy Request Quote button at the end of the
  steps is pressed; then each granite line shows DeepCarve's own stone total from the quote's 409 answer, and
  finishing lines show DeepCarve's price, Priced together, or Add in DeepCarve when not sent (batch q2). Any change to the stone brings Request Quote back. This closes "Shown price vs
  quote price" and "the first Price Matrix page only" below (the shown price IS the quote's price now).
- `SbSiteBook.FillTotals` matches DeepCarve's answer by `lineRef` (in order only when no entry has one); a half-read
  answer fills nothing. Locked shows alone (no "Prices failed" any more).
- A stone in an order's drawing makes no quote ("This stone is on order N; no quote needed."; round 7 batch cr: now Request Change). Any other stone put in
  CorelDRAW gets one quote kept by its stone id; pressed again, the same draft is revised (the proven PUT).
- Price lists are kept in memory with the time read; read again at every sign-in (and read at once then) and when a week
  old (`SbPricing.ListsDue`), never in the middle of a flow.
- A guard refuses the first call unless every line carries -1 and no finishing or service (`SbQuote.SafeCheckBody`), so
  a $0 line or copied totals can never save a quote by accident.
- **Chosen without the owner (to confirm):** the quote's client is "Customer to be chosen" with the account's own e-mail
  (the funeral home or retailer is picked on the site; no picker in the add-on yet) **Superseded by round 7, batch cp (below).**; the reference is the stone's name
  plus the first 8 characters of its stone id, e.g. "Bevel (Shape Builder a1b2c3d4)", so same-named stones never match;
  "revise" is the proven change of the same draft version, not a new version (`POST .../versions` is not proven); a
  revision is still refused when the quote has finishing, services or adjustments added on the site (owner answer 5
  says ask each time: needs a beta test of sending them back); finish rates and services are not read at sign-in
  (they are per color and item type; they follow the same week rule when read); the page needs the stone put in
  CorelDRAW first (as before); the drawing's stored quote total is null until the design was quoted.
- **Check FIRST, before the first production Request Quote:** `SbSiteBook.FillTotals` (and `SbQuote.ChangeAsync`)
  assume DeepCarve's `lineRef` equals the line's `line_item_no` (1, 2, 3...). Beta never showed a real `lineRef`. If it
  is a 0-based index or an id, every Request Quote fails safely with "could not be read" (nothing is saved) but the
  feature does not work. Look at one real 409 answer's `lineRef` values first.
- **Client to confirm with the owner** (docs\Afternoon-2026-12-07.md): "Customer to be chosen" is saved on a real quote
  as its client; owner answer 4 says the client is the funeral home or retailer. **Superseded by round 7, batch cp (below).**
- **Quote customer picker: BUILT in round 7, batch cp (2026-12-07 night), code only, self-tests pass, never tried on any
  DeepCarve site or in CorelDRAW.** The two list calls were read on beta (QuoteIntegration section 16), so the picker was
  built from them: `SbCustomers.cs` (lists, pick, client fields), `SbCustomersSelfTest.cs` (canned JSON), `quote.customers`
  in `SbHost`, the "Who is this quote for?" window in `sb-corel.js` (`pickCustomer`), styles in `sb-theme.css`.
  - Shown only for a NEW quote (no link on this PC for the stone). A revision never asks and never changes the customer
    (the proven PUT body has no client fields).
  - Organizations: `GET /api/admin/organizations`, active only (`is_active` true, 1, "1", "true", "yes", "active"; a row with
    no `is_active` counts as not active), sorted by name, searchable by name or town. Contacts: `GET
    /api/user/byOrganizationParentId?parent_org_id=<user.fk_organization_id>&page=N&limit=50`, every page until a short
    page or `count` is reached, at most 40 pages (2,000 contacts; the window says so if it stopped there), filtered to the
    chosen organization.
  - Body: `fk_organization_id` and `fk_client_org_user_id` sent as numbers when they read as whole numbers, `client_name`
    "fname lname" (the organization's name if the contact has none), `client_email` the contact's, else the organization's
    `email_id`; neither: refused plainly (Use stays off with the reason). An organization with no contact cannot be used
    (no org-only quote: never proven). **Changed in round 8, batch nc (owner answer 3, 2026-12-08):** an organization with
    no contact in the lists read IS usable. Its Contact menu shows only "No contact (use the funeral home)"; the body gets
    `fk_organization_id` set, `fk_client_org_user_id: null` (kept in the body as null, the form the proven create body
    sent; not left out, not 0), `client_name` = the organization's name, `client_email` = its `email_id`; no e-mail at
    all: refused. An organization WITH contacts still needs one (no no-contact choice there). The pick is kept as
    `{ org, contact: null }` (ids only). **Chosen without the owner:** when the contact list stopped at 40 pages
    (`capped`), no contact is refused for an organization that shows none (its contacts may be unread); make that quote
    on the site. **Still to prove on beta (owner's OK, Save quote only, archive after):** one quote for a funeral home
    with no contact: that the server takes `fk_client_org_user_id: null` with an organization id, keeps the client name
    and e-mail, and shows the customer on the site.
  - Privacy: names and e-mails stay in memory only while one call runs (dropped after `quote.customers` answers and after
    the make, `SbCustomers.Forget`; Use reads both lists again, and skips a contact id already read); the page
    gets names and only whether there is an e-mail; nothing about a customer is logged. This PC keeps ids only in
    `shapebuilder.quoteCustomers`: per stone (the quote link's key) and `last`.
  - **Chosen without the owner:** "remember per order" became per stone plus the last pick (a stone on an order makes no
    quote, and a stone with a quote never asks again, so a per-stone pick alone would almost never be reused; the last pick
    is shown chosen, and you still press Use). The account's own e-mail is no longer used as a fallback.
  - **To prove on beta before production (owner's OK, Save quote only, archive after):** one `POST /api/quoting` with a real
    `fk_organization_id` and `fk_client_org_user_id` (who becomes the sales rep, whether the server keeps the client name and
    e-mail sent, whether it wants the ids as numbers). Until then the first real Request Quote is that proof.
  - Review fix: if the stone, its design or the order in front changes while the window is open, Use sends nothing
    ("The stone changed while the window was open..."); the body uses the stone and name captured at the press.
  - Review fixes (round 7, batch r7-review): the contacts answer's `count` is trusted as the total only when it is larger
    than the rows on that page (a count of 50 with 50 rows reads on, until a short, empty or repeated page). **Check on
    beta (read only):** is `count` the total or the page's rows? The closed window's names are cleared from the page.
- **Quote customer picker (round 6, batch q3, 2026-12-07): NOT built then (see round 7 above); kept for the record.** The picker (choose the
  funeral home or retailer and its contact the way the site's New Quote screen does, remember the last pick on this PC)
  needs calls that were never recorded. Missing, exactly:
  1. The call the New Quote screen uses to list the organizations a quote can be for (address, query names such as
     search or page, and the answer: each organization's id as `fk_organization_id` expects it, its name, its type).
  2. The call that lists one organization's contacts (address, and each contact's id as `fk_client_org_user_id` expects
     it, name and e-mail). The site needs a client e-mail; for a retailer it is presumably the contact's.
  3. One beta proof that `POST /api/quoting` with a real `fk_organization_id` and `fk_client_org_user_id` saves the quote
     under that organization (who becomes the sales rep, whether `client_name` and `client_email` must be the contact's
     or are filled in by the server). Only `fk_organization_id: null` (direct customer of the signed-in shop) was ever
     proven (QuoteIntegration sections 3 and 4).
  The orders list does carry `fk_org_id` and `org_name` (DeepCarve_API_Map, Orders), but whether that id is the one
  `fk_organization_id` takes, and which contact to use, is not known, so it was not used. To record on beta (owner's
  OK): open Quoting > Active Quotes > + Add Quote, pick an organization and a contact, and note the two list calls and
  the create body (Save quote only, archive it after).
  **Chosen without the owner:** no picker and no new call; nothing about the quote body changed (`fk_organization_id`
  null, client "Customer to be chosen", the account's own e-mail). "Remember the last pick per order" has nothing to
  remember yet; when built it should be kept per stone (the quote link key, `shapebuilder.quotes`), since a stone on an
  order makes no quote. The quote link stays per PC (no link in the .cdr, owner answer 6), and the existing look-up on
  the site by reference before a new quote (`SbQuote.MakeAsync`, GET /api/quoting?search=) is kept as it was.
- Review fixes (q1-fix, chosen without the owner): Request Quote is an outline once the stone is quoted and unchanged
  (a press then still revises the same draft); a failed request's reason is shown only while the stone is unchanged;
  On order is said before Sign in; a piece the quote gave no price says On the quote; the page outside CorelDRAW says
  Not in CorelDRAW (was also "In CorelDRAW only"); the finishing type choice "Request for quote" is now "Priced in
  DeepCarve" (label only: its saved value, an empty id, is unchanged, so saved pieces load as before).
- **Still to do:** a true new revision; the change request for an ORDER's design change (owner answer 5). Starburst on
  the quote: built in batch s1 (below).

**Starburst flat price per piece (round 8, batch sp, 2026-12-08), code only, self-tests pass, never tried against any
site or in CorelDRAW. This REPLACES the measuring in the s1 and sb notes below (kept for the record):** owner answer 6 of
2026-12-08: no measuring, $350 per instance covering any Starburst design. DeepCarve's "Starburst" service is now per
piece, one cell (bracketId null) at 350, minimum charge 350, on both sites (set by the owner's OK, OwnerAnswers 2026-12-08).
- `SbServices.Find` (was Measure) only looks whether the Starburst fill shows on each piece's face pages: any shape whose
  fill reads as Starburst (FillsGranite.FinishOf, the same reading as before), Starburst lettering included (a text shape
  always counts; it was counted only by its outline before), the face's own outline when it is Starburst. **Changed
  2026-12-09 (owner: "there is no such thing as Starburst lettering"):** lettering (a text, or a shape tagged with a
  lettering role) never counts as Starburst; it is measured only as sandblast. Kept from round
  7: only visible, printable, non-master layers ("Notes" never), newest page per face, never the stone's own page, a
  shop finish that Looks Like Starburst counts, an open line (no fill) does not count, a shape inside a PowerClip is not
  counted. New: a shape whose outline cannot be read counts (its fill was read as Starburst).
- Each piece (quote line) with any Starburst gets ONE Starburst row at quantity 1 (`SbServices.PerPiece`), total -1 on the
  price check; the price is DeepCarve's 409 answer, never worked out. Notes: "Starburst is on the quote." before the
  answer, then "Starburst: $350.00 (DeepCarve's price)." or, with several pieces, "Starburst on Die: $350.00 (DeepCarve's
  price)." The page's `services` rows now carry `quantity` (1) instead of `sqft`.
- Removed: SquareFeet, Feet, Surface (the measuring-fault check), UnionArea, Measured.Areas / Unread, every "sq ft",
  "area" and "could not be measured" sentence. Still refused: a Starburst service that is not exactly per_piece (square
  foot, linear foot, per instance, flat, unknown), a services list that could not be read, no Starburst service.
- PowerClip: said only when that piece has no Starburst outside a PowerClip ("The Starburst on Base is inside a PowerClip,
  so it is not on the quote: ..."); a piece whose only Starburst is clipped is not said twice by the "none was found
  there" sentence. A face page of no piece (several pieces) is said without a size.
- Revisions (`SbServices.TakeOwn`): the add-on's own row is matched on name + quantity 1 when the link holds
  "svc|starburst|1". A Starburst row whose quantity is not 1 (changed on the site) or that was added by hand is asked
  about (Keep / Replace) as in round 7; for a changed one, the add-on's own quantity-1 row is also listed as removed in
  DeepCarve, so Keep keeps the site's row and Replace sends quantity 1. **Old quote links** saved before round 8 hold a
  square-feet signature (e.g. "svc|starburst|3.47"): that row is still matched by name only, so the next Request Quote
  replaces it with quantity 1 WITHOUT asking (choice made without the owner, as the batch was told).
- Change request (SbOrderChange / OrderChange): Starburst is compared as present or not (`PieceNow.Starburst` is now
  bool?): "Item 1 Bevel: Starburst" None to Yes, or Yes to None. An order line holding an old square-feet Starburst counts
  as Yes, so it makes no diff. Changed in DeepCarve (OrderWatch) words Starburst like any other service ("Item 1 Bevel:
  Starburst added", "Starburst x 3.25 → x 1"), no square feet.
- **Try first (beta, owner's OK, Save quote only, then archive):** one Request Quote with Starburst on one face page of
  a Die and Base: expect one Starburst row on the Die's line at quantity 1 and DeepCarve's 409 total 350 (or 350 times
  the markup), none on the Base. Then add Starburst lettering on the Base's face page and press again: the Base gets one
  row, the Die keeps its one. Change the Die's row to 2 on the site, press again: Keep / Replace is asked.

**Built 2026-12-07 night (round 6, batch s1), code only, self-tests pass, not yet tried in CorelDRAW or against any site:**
Starburst as a service at Request Quote (owner answer 3; QuoteIntegration section 15). Superseded by round 8 (above).
- Starburst stays a look in the Shape Builder: a face in Starburst makes no price line and is not sent as finishing; its
  face panel says "Starburst service, added at Request Quote" (no Bill it there).
- At the Request Quote press (UI thread, read only, no undo step), `SbServices.Measure` reads the stone's face pages (the
  newest page per face; never the stone's own page, whose linked copies would count the design twice). Every shape in the
  Starburst fill (by the same finish reading as the Granite tools, `FillsGranite.FinishOf`), the face's own outline too,
  counts by its real outline (`DisplayCurve`), the shapes of one page welded together so an overlap counts once (if
  CorelDRAW refuses the weld, their areas are added and it is logged). Pages are added up per piece (the face page's link
  part) and rounded UP to 0.01 sq ft. That piece's quote line gets DeepCarve's service named exactly "Starburst" (found by
  name in the services list for its granite and item type), quantity = the square feet, total -1 on the price check, in
  the same make or revise as the rest of the quote. Fill-to-service table: `SbServices.Table` (only Starburst for now).
- No Starburst service on the site (beta had none before the owner's add): not sent, and the note says "DeepCarve has no
  Starburst service yet, so the Starburst (N sq ft) is not on the quote: add it on the quote in DeepCarve." The quote
  still goes. The same for a services list that could not be read.
- **Chosen without the owner (to confirm):**
  - "When the design is uploaded" = the Request Quote press: it is the only path that puts a Shape Builder stone on a quote
    (design files are uploaded to ORDERS' documents only; no quote documents upload exists in the add-on).
  - "New quote revision" = what Request Quote already does when pressed again: it revises the same draft version (the proven
    PUT). The true new version (`POST /api/quoting/{quote}/versions`) is still not proven, so it is not used.
  - The task said "priced square_foot"; the service the owner added on the site is priced **per piece** (rate x quantity,
    $120, $200 minimum; section 15), because DeepCarve's square-foot basis prices the piece's own L x W. So the add-on sends
    quantity = the measured square feet and refuses a Starburst service priced by square or linear foot (it would not price
    the measured area): not sent, and said.
  - The whole visible face counts when the face itself is Starburst; shapes in other fills laid ON TOP of Starburst
    (lettering, a polished panel) are NOT taken out of the area. Open lines (no fill shows) are not counted. A Starburst
    shape whose outline CorelDRAW gives no curve for (possibly live text) is not counted and the note says how many.
  - A face page of a piece the stone no longer has goes to the only piece of a one-piece stone; with several pieces it is
    not counted and the note says so.
  - (s1 review fixes) A piece whose Shape Builder faces show Starburst but whose face pages hold no Starburst (never
    imported, or deleted): the page sends `parts[].services` = ["Starburst"] with quote.send, and the note says "The
    Starburst ... is measured on the stone's face pages and none was found there, so it is not on the quote: press Import
    All Faces, then Request Quote again, or add it on the quote in DeepCarve." The quote still goes (same as the other
    not-sent cases), rather than stopping with nothing sent.
  - (s1 review fixes) A shop finish that Looks Like Starburst is the Starburst service too: CorelDRAW fills it with the
    Starburst picture and the measuring reads the fill, so the page gives it no price line and does not send it as
    finishing (it would otherwise be billed twice). The help says so.
  - (s1 review fixes) Only visible, printable, non-master layers of a face page are measured ("Notes" never). A Starburst
    shape inside a PowerClip is not counted (CorelDRAW's Curve has no intersect, so it cannot be trimmed to its container
    without changing the drawing) and the note says how many; take it out of the PowerClip to count it.
  - The service row sends `group_name` and `service_type_name` = "Starburst", `service_group_name` null and the adjustment
    fields null/false (the recorded shape; their values on a real quote were never read). If DeepCarve refuses them it
    answers 400 and nothing is saved.
  - Revisions: the add-on's own Starburst rows are remembered per line with the quote link (`shapebuilder.quotes` "svc",
    name + quantity), so they are not asked about at the next revision; they are measured and sent again. A Starburst added
    on the site by hand is asked about (Keep / Replace); Keep leaves it off when this stone sends its own Starburst on that
    line (never billed twice), and the note says so.
  - **Round 6 review fixes (2026-12-07, code only, self-tests pass, never tried against any site):** Keep no longer
    counts kept site rows as the add-on's own (the line gets a copy of the builder's finishing list; signatures, price
    lines and counts use the builder's own row count). Chosen without the owner, to check: a site finishing row with the
    same group and finish as one sent now is "the same" (left off) only when its sides are all among the sides sent and its
    quantity is no larger; one that also has other sides is kept with only those other sides on (at -1, priced again);
    one with no other sides but a larger quantity is kept whole as its own row and the note asks for a check on the site
    (it may bill the sent quantity twice: merging it into the add-on's row was not done, because the add-on would then
    treat the larger number as its own and drop it at the next revision). Rows this PC sent that are gone from the
    quote (deleted on the site) are listed in the Keep / Replace window as "removed in DeepCarve", but only when this
    revision would put the same group and finish (or the same service name) back; Keep leaves them off (the page's line
    says Add in DeepCarve with the reason) and keeps their old signatures with the link so the next revision asks again;
    Replace sends them. A failed save of the quote link after a revision is now said in the note.
- **Stone on an ORDER:** Request Quote makes no quote for it (owner answer 4), so its Starburst never touches a quote. An
  order's design change (Starburst included) needs DeepCarve's change request (`POST /api/order-requests`, read on the
  site 2026-12-07, QuoteIntegration section 15, never sent). Not built: the add-on has no change-request call yet, and its
  payload (the order's whole save body, diffs, before and after snapshots) has never been tried.
- **Try first (beta, owner's OK, Save quote only):** one Request Quote with a Starburst panel on a face page; check the
  409 answer prices the Starburst row (services ref and total) and the saved quote shows Starburst x the square feet at
  $120, at least $200. Then press again after changing the panel: the old Starburst row must be replaced, not asked about.

**Starburst on the quote (round 7, batch sb, 2026-12-07 night; superseded by round 8 above: no measuring, quantity 1 per
piece, $350), code only, self-tests pass, never tried against any site or in CorelDRAW:** batch s1's Starburst brought in line with QuoteIntegration section 15 (service "Starburst",
`pricingType: per_piece`, one cell with no bracket, $120, minimum charge 200).
- Quantity = the measured square feet to 2 decimals, a half rounded away from zero, in decimal (3.255 is 3.26; 3.4604 is
  3.46). Batch s1 rounded UP (3.4604 was 3.47). Under 0.01 sq ft: no row.
- Only a `per_piece` Starburst is sent (the site's own type, letters only, must be exactly "perpiece"). Any other type
  (square foot, linear foot, per instance, flat, unknown) is refused:
  "DeepCarve's Starburst service is not priced per piece, so the Starburst (N sq ft) is not on the quote: add it on
  the quote in DeepCarve." (s1 refused only square and linear foot.)
- The row's total is -1 on the price check; DeepCarve's 409 answer fills it. The add-on never works out $120 x q or the
  $200 minimum. After the 409 the note says "Starburst 3.47 sq ft: $416.40 (DeepCarve's price)." and the answer's
  `services` rows carry DeepCarve's `total` (null when saved without the check).
- The add-on's own Starburst row is told from a site row by its service name only, not its quantity
  (`SbServices.TakeOwn`, used by `SiteExtras` and `SiteRemoved`), and any of the row's three name fields counts. So it is
  never asked about in Keep / Replace, even if DeepCarve stores another quantity or fills another name field.
  Review fix: a line's rows are matched first by exact signature (name and quantity, `SbServices.OwnRows`), then by name
  only, so a Starburst added by hand in DeepCarve that is read back before the add-on's own row is still the one asked
  about. With two or more pieces the notes read "Starburst on Die, 3.47 sq ft: $416.40 (DeepCarve's price)." and "The
  Starburst area on Base could not be measured (...)".
- The service cell: the stone's bracket cell, else the cell with no bracket, else the only cell.
- A Shape Builder face in Starburst sent by an older page as finishing is now skipped (no "Add in DeepCarve" line).
- Review fixes (round 7, batch r7-review): each row's "is on the quote" sentence is kept with it (`Plan.Added.Said`), so
  TakeOff and SayPrices find it by exact text (two pieces with the same square feet no longer swap sentences or prices). A
  Starburst left off with Keep is kept in the link as `svc-off|name|qty` (`SbServices.OffSig`): still asked about as removed,
  never taken for a row now on the line, so a Starburst added by hand afterwards is asked about (links saved before this
  keep the old `svc|` form until their next Keep). A revision whose services list could not be read for a line where the
  link holds the add-on's Starburst is refused before any call ("Nothing was changed"; `SbServices.WouldDrop`). The Request
  Quote tooltip says Starburst changed on a face page is not seen (the up-to-date check is the Shape Builder design only;
  counting face-page changes would need COM reads, left for later).
- **Chosen without the owner (to confirm):**
  - Rounding "away from zero" read as the usual 2-decimal rounding with halves going up (the plan's examples), not as
    always rounding up.
  - A Starburst quantity edited by hand on the DeepCarve site is replaced by the new measurement at the next revision,
    without asking (the add-on's own row is matched by name only).
  - A measured area larger than the piece's whole box surface (2 x (LW + LH + WH)) plus 1 percent is a measuring fault:
    the Starburst is left off and the note says so. The plan's per-face check against the Shape Builder face area was not
    built, since s1 measures only the face pages and the C# side has no builder face areas.
  - Not built from the plan (s1 had already chosen otherwise and it works the same for the quote): the page-side Starburst
    area of Shape Builder faces (`sbStarburstArea`) and its node test; per face "the larger of the face and its shapes"
    (s1 welds the shapes of each face page, the face outline included when it is Starburst, so an overlap counts once);
    the "Starburst lettering is not measured" note (s1 counts Starburst text by its outline when CorelDRAW gives one, and
    otherwise says how many shapes could not be measured).
  - The words "DeepCarve has no Starburst service yet" are kept from s1 (the plan's "for Bevel" was not added).
- **Try first (beta, owner's OK):** the price check with a Starburst row of 1.00, 3.47 and 0.50 sq ft (expect 409
  services totals 200, 416.40, 200, or 2.40 x those with markup). Stop and ask if 1.00 answers 120 (no minimum), 3.47
  answers 120 (flat), decimals get a 400, or -1 on a service gets a 400 instead of a 409. Record the real
  `service_group_name` and `service_type_name` read back.

**Built 2026-12-07 evening (round 6, batch q2), code only, self-tests pass, not yet tried against any site:** finishing on
the quote (FinishingMatch, with section 7's real group names), the Keep / Replace question, copied stones.
- Billed faces, edges and additions go on each piece's line as DeepCarve finishing groups (SbFinishing.cs), found by exact
  name in the piece's finish-rates list; no group, finish or side = Add in DeepCarve on the page (not sent). Never feet,
  and no size on the finishing entry (DeepCarve works it out from the stone and the sides, QuoteIntegration section 5).
- **Chosen without the owner (to confirm):** Tablet "Rooftop (Gable)" = Gable Top (DeepCarve also has Roof Top); a shop's
  own top shape is matched by its name or its name + " Top"; tapered, convex and concave ends are not sent (Add in
  DeepCarve; FinishingMatch question 4); bottoms and wing faces are not sent either; a Bevel with an oval top sends Oval Top in
  place of Face (question 7), never both, and Oval Bevel Tops is not used; the Bevel Top face is side "top" (question 6);
  a Slant's top nosing is the top's group (Flat Top unless shaped); slant 2" margins only on the slant face's end edges;
  a name chamfer is Chamfers along the top (linear foot, side top); notch center/end/deep = Notch (up to 3"), End Notch,
  Deep Notch; spot joint and dowel holes use the builder's Sawn (the only finish those groups offer); a finish a shop
  added is matched by its own name; when a rate lists no allowed sides, any side is sent (Face, Slant margins, Flush
  Straight Side list none on beta); a square-foot group never gets two faces on one entry (the engine prices it by the
  piece's size, not by its sides); "Straight Sides" (Slant, per piece) is one entry for both ends; the line word for a
  finishing line not sent is **Add in DeepCarve**, in red (batch q2 fix: "Request for Quote" in amber read almost like the
  Request Quote button and its amber not-asked-yet state, the clash the Priced in DeepCarve rename had removed); the
  revision buttons are **Keep** and **Replace** (they read right for one row or many); once every piece is priced the
  docker's total is the quote's own total from DeepCarve, so rows kept from the site are in it.
- **Left out until a beta check proves them (batch q2 fix):** the finishing entry's `length`, `width`, `height` (not in
  the proven line shape; DeepCarve works out the feet itself, and an unknown field could make every quote with finishing
  fail), and `fk_finish_service_name` / `fk_finish_service_type_name` (the q2 build guessed the group's `finishNameId`
  and the finish type id; the price check does not check these ids, so a wrong guess **would be saved on a real quote's
  finishing row with no error**). If DeepCarve requires them it answers 400 and nothing is saved; then read their real
  values from a finishing row made on the beta site (with the owner's OK) and add them back.
- **Not proven (check on beta first, canned answers only so far):** whether DeepCarve takes a finishing entry without
  those two ids; whether DeepCarve takes -1 as a finishing total on the price check (as it does for the stone); the 409's finishing
  `ref` (read by its order, so 0-based, 1-based or counted with other rows all work; anything else fails safely with
  "could not be read", nothing saved).
- Revisions: rows the add-on did not send (finishing not matching the signatures kept with the quote link in
  `shapebuilder.quotes` "sent", every service and adjustment) are listed in a small window each time: Keep sends
  them back as DeepCarve gave them with -1 totals (never proven: if DeepCarve refuses them, nothing is saved and the
  reason is shown), Replace leaves them off, Cancel changes nothing. Keep never adds a site finishing row with the same
  group and finish as one this stone sends now on that line (it may be the add-on's own row read back in another form,
  and would be billed twice); the note says how many were left off. A row the user really added twice in DeepCarve with
  the same group and finish is left off too (add it again there). Adjustments read in a list of their own are
  refused for Keep (their sent shape is unknown). A quote made before batch q2 has no signatures, so all its finishing is
  asked about.
- Copied stones: Request Quote gives each copy on the stone's page its own new id first (one undo step; the note says so
  even when the Keep / Replace question comes next, and when it is canceled), by stacking
  order (the back-most parts keep the id; a duplicate goes in front). Not done: the copy's linked face-page views keep
  the first stone's id (they were copied with it); check in CorelDRAW what Import Engravable Faces does for the copy.
- Production's extra groups "Etched" and "Sandblast Design" ($0 cells): since round 11 (batch price) they are put on a
  piece that has a marked etching (Etched, Polish) or sandblast design (Sandblast Design, Dusted) when the piece's
  finish-rates list has them (production only; beta has neither). Setting "Etched and Sandblast Design finishing".

**Built 2026-12-07 (sitebuild), code only, not yet tried against the site from CorelDRAW:**
- Prices: SbPricing reads the recorded addresses (stones/for-line-item with no query, the Price Matrix's columns as
  size brackets, finish-rates and services with `stoneId` and `itemTypeId`) and sums them with DeepCarve's formulas
  (SbSiteFormulas, Calculation_Formulas.pdf, self-tested with its worked examples). Polish, not Polished. Shown prices
  leave out the shop's fixed parts and markup (their stored form was not read): the tip of Signed in says so.
- Send to Quote: an outline button of the price lines (SbQuote): make with POST + the 409 price check (totals of -1
  since the beta test of 2026-12-07, QuoteIntegration section 14), change with PUT of only `{ items, total_weight, net_price, list_price }`, only a draft quote.
  Granite lines only. Only for a stone already put in CorelDRAW (kept by order + stone id). Update Quote is refused
  when the quote has finishing, services or adjustments added on the site (they could be lost; owner to decide if the
  add-on should send them back, which needs a beta test first).
- Review fixes, round 5 (code only, chosen without the owner): Update Quote refuses when the quote's current_version is
  not the version this PC made or that version is not active; quote links are never dropped for space, and a link
  tools.json could not save is said in the result; before a new quote, GET /api/quoting?search=Order N is read and a
  quote (not archived) with the same reference name refuses the make (when the list cannot be read the quote is made as
  before; the search field DeepCarve matches is not proven); Send to Quote needs the stone in the drawing in front and
  refuses a stone duplicated on its page; the page stops editing when another order's drawing comes to the front,
  refuses while the stone has changes not in CorelDRAW, and shows a late answer only on the stone it was for; the shown
  granite price reads every Price Matrix page (cached), as the quote does.
  **Not done, owner to decide:** keeping the quote link in the stone's own tag in the drawing (so it travels with the
  shared file to another PC): it writes to the drawing from a quote button (an undo step and a changed file) and the
  tag is also read by Put in CorelDRAW and the 3D Proof's mark. Also not done: giving a copied stone its own new id
  (the copy is refused for quotes instead).
- Q3: the order list shows the site's order status (DeepCarveMapper.SiteStatus) as a word and color.
- Q11 (rule changed 2026-12-07, batch u1; see the Q11 item below): Admin = account role "admin" or the pricing
  settings permission true; anyone else, or signed out, is not Admin. The PC switch ("Developer checks on this PC")
  only opens the DeepCarve window checks and gives no Shape Builder rights.

**Still open (not proven, left out):** finishing, edges and additions on the quote (which builder face is which site
side and group is not proven); services on the quote (the lettering count); the shop's fixed parts and markup in the
shown price (or the 409 price check in the background: owner question 1, a create call that saves when every total
matches); the client to use (owner question 4: now the order's family name and the signed-in account's own e-mail; superseded: round 7, batch cp, the quote customer picker);
"add to an existing quote" as a new version; minimumCharge and per-group minimum lengths; Starburst's finish type (none:
Starburst is a service, put on the quote by Request Quote since batch s1);
production's create, change and Save quote (only beta's were proven); Admin by role vs by the
`item_type_configuration.update` permission (owner question 5: either one gives Admin for now, after review; the owner may want only one).
**Tested on beta 2026-12-07 (quotebeta, QuoteIntegration section 14):** the add-on's own bodies for Base, Bevel,
Tablet and Slant were priced (409, nothing saved), one Bevel quote was made and changed in place (Q-0002-26-2077, then
archived). Fixed then: the price check total is -1; the quote now carries the weight from the item type's weight
formula; the preferred supplier is read from the whole Price Matrix (20 colors a page) by its `stoneIds`; a refused
quote names the field. After review: a stone that mixes item types with and without a weight formula gets the
weight of the pieces that have one (it got none before); an odd error answer (not a JSON object) gives a plain
refusal instead of an error; a piece with no DeepCarve item type is named as "Bench Legs is not a DeepCarve item
type". Left for later:
- **Closed 2026-12-07 (round 6, q1):** the price lines now show the quote's own price. Was: **Shown price vs quote price:** the price lines show only the price book part (Bevel 24 x 10 x 12 Georgia Grey:
  $112.50) while DeepCarve's quote is $1,277.69 (the item type's fixed parts, the volume part and the 2.40 markup).
  The site's `item_price_formula` tokens can now be read by `SbSiteBook.Formula` (variables length, width, height
  only today; the price formula also uses `unitPrice` and, for VA Marker, `wholesaleMarkUp`), and the markup chain is
  in `/api/pricing/config` (not read by the add-on yet). Showing the full price needs both, and the server rounds the
  base to cents before the markup (30 x 10 x 12 Bevel: $1,521.19, not $1,521.20). Owner question 2 decides.
- **Closed 2026-12-07 (round 6, q1):** the price lines no longer read the Price Matrix themselves (that code was
  deleted); prices come from the quote's answer. Was: the price lines read only the first Price Matrix page for the
  preferred supplier.
- Bench Top is not an item type on beta, so a builder Bench Top is refused there ("DeepCarve has no Bench Top item
  type"); Bench Legs and Bench Pedestal are not certain mappings and are refused everywhere.
Done 2026-12-07 (wintodo): the DeepCarve window's Order tab shows the same status words and colors as the order list
(DeepCarveWindow_Integration_Todo section 17); to see once in CorelDRAW on a signed-in order.

The original plan, for reference:
- **Prices:** SbPricing.cs gets no granite or finishing rate from the site today (its rows are price cells per size
  bracket, not per-square-foot rates; finish and service lists need `stoneId` and `itemTypeId`; the site says
  Polish, not Polished). Replace it with the site's own price: the quote body sent to `POST /api/quoting` answers
  `409 PRICING_CHANGED` with every line's price and saves nothing. Warning: if every sent total already matches,
  it saves a quote (`201`); a price check must always send an impossible total (for example -1 on the stone line),
  treat a 201 as an error, and never price Custom lines this way. Run it in the background after the user pauses,
  never in a CorelDRAW event callback.
- **Send to quote:** one Shape Builder stone = one quote line item (item type, granite and bracket, sizes,
  finishing by face and sides, services), `POST /api/quoting`; change with `PUT .../versions/{n}` sending only
  `{ items, total_weight, net_price, list_price }` (a full-body change lost a test quote). Proven on beta.
- **Q3, real order status:** show the site's order status instead of Draft (DeepCarveMapper.MapOrder).
- **Q11, Admin from the account: built 2026-12-07 (batch u1), code only.** Owner's rule: only an Admin (role
  "admin") saves new shapes; an account whose permissions include the pricing settings edits shapes and makes new
  ones; everyone else does not see the shape Save and edit controls (hidden, not grayed). ShapeBuilderTools.AdminFrom
  and SbStore.RequireAdmin now follow the account only; the PC switch (now "Developer checks on this PC") only shows
  the DeepCarve window checks. Chosen without the owner, to check: (1) the site's exact permission area for "pricing
  settings" was never recorded, so the add-on reads `update` of `pricing_settings`, else of `price_matrix`
  (only `price_matrix` was seen on beta; a plain `pricing` area is not read, since it could mean something else); look at a non-admin role on the site and name the
  right area. (2) Admin and the pricing-settings account get the same rights in the Shape Builder (save, edit, delete
  shapes, and the Admin lists: item types, finishing types, engraving rules, colors), because the owner's two lines
  both allow making new shapes; say if deleting or the lists should stay Admin only. (3) Signed out, nobody can save
  to the shared folder any more (before, the PC switch allowed it). (4) The item-type permission no longer gives
  Admin.
- Before connecting: one read-only look at the same calls on production, with the owner's OK. Partly done
  2026-12-07: the production New Quote screen in Test org showed the same pricing addresses and query names;
  2" Margins Polish is $93.60 per side on production, not beta's $0; Bench Top exists there. Still needed: the
  full price lists and one Save quote in Test org (QuoteIntegration section 13).

## Inscription import from DeepCarve orders (built 2026-12-07, to try on the real PC)
The owner ran Check order layout on 2026-12-07 (Documents\DeepCarve\Support\order-layout-0010-26-2044.json: field names
and types only). Built from it, code only, not yet run in CorelDRAW or against the site:
- **Read:** Connection\OrderInscription.cs reads GET /v1/order/{order_number} (SessionBridgeClient.GetOrderDetailAsync,
  the same signed-in GET as the order list) when a signed-in order is opened in the Orders docker, and again when
  Place inscription is clicked. Only counts are logged; nothing of the order is written to disk.
- **Place inscription** (Orders docker, the order's Inscription box, an outline button: the order already has its
  navy Make proof button, and the docker is where the order and its inscription are shown; the DeepCarve window's
  page view has no order of its own, so it was left out): Tools\Lettering\InscriptionPlace.cs makes the texts with
  LetteringRoleTools.Make (role fonts, heights, DeepCarveLetterRole tags, the shop's color table), rows top to bottom,
  on the selected stone or the page, one undo step. Refused in plain words: signed out, another order's drawing in
  front, no drawing, no inscription, lettering selected, font missing, subscription closed.
- **Choices made overnight, for the owner to confirm** (Place inscription: replaced 2026-12-07 afternoon by "Three
  texts per person" below; the name line and dates line are still used by the Orders docker's Inscription box): the family name is the order's `family_name` (a family name
  alone is not an inscription); name line = first, middle (one letter gets a period), maiden name in parentheses,
  last name only when it is not the family name; dates "February 3, 1931 - November 21, 2019" on one line, a living
  person "February 3, 1931 -" (plain hyphen: some MLC fonts may lack the en dash); no format or one without a year =
  "Month D, YYYY"; a wedding line "Married June 18, 1955"; two people side by side ("left"/"right" name_placement
  honored), more in equal columns; inactive entries skipped; inscription notes and per-person notes are not placed;
  text is left as typed on the order (no capitals forced). Epitaph and wedding element shapes come from beta
  (docs\QuoteIntegration-2026-12-07.md section 10): the layout file's order had none.
- **Done 2026-12-07 (day, code only, not yet tried in CorelDRAW):**
  - Placing twice: each text is tagged `DeepCarveInscription` = the order number. When this order's tagged lettering
    is already on the selected stone (its middle inside the stone's box) or, with nothing selected, on the page,
    "Place inscription again?" asks first: **Leave it** (first, navy) or **Place another copy**; Cancel or closing =
    nothing placed, and a gray "Not placed: ..." line shows under the button. Lettering placed before this change has
    no tag and is not found.
  - Date formats: exactly the order form's four (section 10 of QuoteIntegration-2026-12-07): `Month D, YYYY`
    "February 3, 1931", `Mon. DD, YYYY` "Feb. 03, 1931", `MM/DD/YYYY` "02/03/1931", `YYYY (year only)` "1931"
    (also `YYYY` alone); upper/lower case and spaces do not matter. Anything else is written `Month D, YYYY` and its
    words are logged once per session. The older free-pattern reading (MMMM, Do, YY ...) was dropped: the site
    never stores those.
  - Epitaph `placement`: Top = above the names (under the family name); Bottom = centered at the bottom of the stone
    or page, two row gaps up (1.8" with the default 1.5" names; never less than 0.5" or more than a sixth of the
    stone's height) (or one stack in the middle when there is not room); none, Left, Right or the shop's own
    words = below the names and the wedding lines (as before).
- **Choices made without the owner (2026-12-07 day):** "Mon. DD, YYYY" keeps the site's letters, so May reads
  "May. 05"; Left and Right epitaphs are not put to a side; a decedent's `name_placement` on the site is Front, Back
  or Base (which face), so it does not move anyone (only "left"/"right" would).
- **Three texts per person (owner Q16, 2026-12-07 afternoon, code only, batch u2):** until the Library menu has name
  templates, each person is placed as three separate plain texts in that person's column: the first name, the last
  name, and date 1 (birth) over date 2 (death) as one text of two lines. All first names make one row, the last names
  the next, the dates the next; a column is as wide as the person's widest text. Still one undo step, every text
  tagged with the order. The Inscription box in the Orders docker is unchanged (name line and dates line).
  **Choices made without the owner:** the first name text holds the first and middle names (a middle initial gets a
  period) and the maiden name in parentheses; the last name text is placed even when it is the family name (the old
  rule left it off; three boxes were asked for); a living person's dates text is the birth date alone (no dash); no
  birth date = the death date alone; the dates text has the Dates role, the two name texts the Names role.
  **Later:** replace this with the Library templates when they exist.
- **Not done:** Left/Right epitaph placement to a side; using a decedent's Front/Back/Base to pick a face page;
  finding older untagged lettering.
- **Check order layout** (DeepCarve Files > More; owner, Q10, 2026-12-06): no longer needed once the owner confirms
  the import works on a real order (TechDebtReview-2026-12-06 Q10). Then remove the menu item, OrderLayoutProbe.cs,
  its page script, src\Shared\OrderLayout.cs and its self-test (the import does not use them) and
  docs\OrderLayout_Probe.md. Not removed tonight.

## DeepCarve Files: own top bar and wave icon, to try on the real PC (2026-12-07)
Built without running the program (tests may not reach production, and it signs in). For the owner to try once:
drag the top bar to move and to snap to an edge; double-click it; resize from each edge and corner; maximize on the
main screen and on a second screen (the taskbar must stay visible) at 100, 150 and 200% scaling; Pin, Minimize, Exit
and Alt+F4; More shows Signed in / Signed out and Settings. Choices made overnight, easy to change: the window keeps a
thin gray edge with a 4-pixel band inside it for resizing (the page itself cannot resize the window); Exit turns red
when pointed at, like Windows; the word "Files" in navy follows the DeepCarve logo in the bar; clicking the sign-in
item opens Settings, DeepCarve account. Shortcuts made by an older setup show the new icon once setup runs again.
After review: a maximized window is also held to the work area while Windows places it (WM_WINDOWPOSCHANGING), for
a second screen bigger than the main one; try that case first. The startup error page has no close button (Alt+F4,
or right-click on the taskbar > Close window); a small Close button there is easy to add if wanted.

## Lettering styles (owner answer 6, 2026-12-08; replaces "outward contour"; round 11 batch style built, code only, not yet tried)
Was (owner, 2026-12-05): the outline styles (outline letters, double outline, frost edge, polished edge, the Engraving
outline tools) should cut an **outward contour** instead of the inward one. Owner answer 6 replaced this with a
**lettering style tool**: the owner builds styles in CorelDRAW, the tool saves a style and puts it on other lettering.
- Built: `Tools\Lettering\LetteringStyle.cs` (the style data, the style files, the merge geometry),
  `Tools\Lettering\LetteringStyleTools.cs` (Save lettering style, Apply lettering style, Check for merged letters,
  Lettering styles; Lettering > Styles), the Lettering styles list on the Lettering tab (Save from selection, Check for
  merged letters, Apply / Rename / Delete per style), self-test `LetteringStyleSelfTest`. Styles: one JSON file each in
  Documents\DeepCarve\Lettering styles (Deleted\ keeps replaced and deleted ones). Apply makes **outward** outlines from
  the letters' shape (what the old item asked for), keeps text as text, groups it, one Ctrl+Z; then the merge check
  (Space the letters out and remake, up to 4 tries, or Leave it as is).
- The cut presets and Steeled / Dusted outline are **unchanged** (their inward bands stay as they were); once the
  owner's styles are tuned, the presets can be remade as saved styles if wanted.
- **Next, with the owner:** the owner will build sample styles in CorelDRAW (granite in the letters, the outline or
  contour, the bevel or shading) and save them with Save lettering style. We then inspect what he built (the style
  files and the samples: what was read, the "Not kept" list) and tune the tool: how outlines and their corners are read,
  CorelDRAW's Bevel effect (not readable from the add-on; since batch review Save asks: leave the bevel out, or use the
  shop's Chisel bevel in its place), fountain or texture fills,
  the spacing step, and where the list belongs (the DeepCarve window could get it too).
- Choices made without the owner: see docs\Afternoon-2026-12-07.md, Round 11, batch style.

## Typed sizes (answered 2026-12-07)
Owner (Q4 / B36): every length or size box takes whole numbers and decimals only, like 12 or 1.5, in inches; no
fractions, feet, cm or mm. Built 2026-12-07 (Tools\LengthText.cs and ui\common\length.js). The one exception (owner
Q12): the Shape Builder's granite size boxes also take fractions and feet and inches (LengthText.Granite and
DCLength.parseGranite). Both questions below are answered and built:
- **Panels Units (in / mm): answered (owner Q12), built 2026-12-07 (batch u1).** Panels is inches only; the mm
  choice is gone and a saved mm choice reads as inches (the values were always kept in inches).
- **Shape Builder "Shown In: Ft-in": answered (owner Q13), built 2026-12-07 (batch u1).** Kept, shown in Settings as a
  toggle, **Inches** / **Ft - Inch** (same saved setting, shapebuilder.unit). Granite size boxes now also take
  fractions and feet and inches (owner Q12: `1' - 6"`, `1'6"`, `1' 6`, `1-8`, `2-6`, `3-4`, `36 1/2`), replacing the
  rule that refused `3'6`. Chosen without the owner, to check: the boxes still show the size in inches after typing
  (the toggle changes the size words and measurements, as before); every Shape Builder size box takes the new forms
  (overall sizes and feature sizes alike); the inches after feet must be under 12 (`1-12` is refused, not 2'); decimal
  feet are taken only alone (`2.5'`); a dash before a fraction alone (`1-1/2`) is refused, since it could mean 1 1/2"
  or 1' 1/2". Every other size box in DeepCarve keeps the whole-numbers-and-decimals rule.
- Not changed on purpose (they read files or saved lists, not typed boxes): the window's page size presets
  ("Letter 8.5 x 11 in", rows in mm still read), the Shape Builder's DXF/SVG import units, and the Shape Builder
  admin's member size list ("2x4", already decimals only).

## Owner decisions on the tech debt review (2026-12-05)
Groups A, C and D of docs\TechDebtReview-2026-12-05.md approved and being cleaned up. Settings: build **design B**
(tabs by what is being set up, search box; owner chose B over A on 2026-12-05). Fix first what its checker found:
search badges overflow the tabs at 300 px; search results need the sub-heading in each label; keep DeepCarve
Files' Ready / Can't save here word on the shared files folder; mark "shop's own engraving types: Whole shop" as
a change; add hints to rows that lost their (?) help; draw folder and out-of-range error states; Reset on every
row; the "the shop's own" separator must not be pickable; say what DeepCarve Files keeps (its own sign-in). Answers to the "needs your decision" items:
- **Dusted.** MemorialDESIGNER's "frosted" is **Dusted** in DeepCarve. Rename the cut types Frost edge, Frosted,
  Outline frosted and Frost inlaid to Dusted edge, Dusted, Outline dusted and Dusted inlaid (keep the old names
  understood in old drawings and proofs.json). Dusted is its **own finish with its own gray**, separate from
  Steeled (K10).
- **Tool dialog values** (molding height, column height, band box, etc.) change only on the PC where they are
  typed. Add an **export of the shop's configuration to DeepCarve for the organization**, so a new user is set up
  with all the settings automatically.
- **Proof sheet footer:** "Approve through email or sign and return to your local dealer. Ask for changes with the
  buttons in the proof email, or contact us at {retailer email}." The retailer email is a new setting.
- **Proof info bar:** add a settings place to change the info bar's settings **for each piece**.
- **Follow-up answers (2026-12-06):**
  - *Shop setup for new users:* the company file the shop downloads from the DeepCarve site will include a
    document with all the settings and configuration; running the setup .exe applies it. Our end: a "Save shop
    setup" file from Settings, and DeepCarveSetup.exe applies such a file when one comes with it. The site side
    (putting the shop's file in the download) is DeepCarve's.
  - *Proof info bar per piece:* mostly the **layout and wording of the signature (approval) line**, plus the
    other info bar settings; and **all the granite information together in one table**. The owner will attach a
    document with the table layout. Wait for it before building this.
    Table the owner sent (2026-12-06, picture in chat): a navy header row with white small-caps headings
    **COLOR | SIZE (IN) · ITEM | FINISHING & SERVICES**, then one row per piece, alternating white and light blue:
    granite color ("Jet Black"); size in inches width × thickness × height ("24 × 8 × 24") with the piece name in
    bold under it ("Tablet"); the piece's finishes and services, one per line ("Serp Top – Polish (Top)",
    "Laser Etching – Corner Artwork"); blank when the piece has none (e.g. "30 × 14 × 8 / Base").
    Approval block (owner, 2026-12-06): ONE for the whole shop (not per piece type). Changeable in Settings: the
    heading and the approval sentence; the lines to sign (add, remove, rename: Signature, Printed name, Date,
    Dealer…); the footer sentence ("Approve through email or sign and return to your local dealer…", no
    retailer email); and where the block sits on the proof. Today: "CUSTOMER APPROVAL" / "Please check spelling,
    dates, sizes and layout. Sign to approve this proof as shown." / Signature / Date (ProofInfoBar.ApprovalColumn).
  - *Retailer email:* dropped ("forget about this"). No retailer email setting.
  - *Finish shades (item 71):* make the finish shades a **muted blue grayscale** in the brand's navy family
    (dull, not bright blue), **on the stone too** (drawings, proofs, printouts) as well as the docker's dots. Old
    drawings with the gray shades must still be recognized. If the owner doesn't like it, go back to gray. Granite
    drop-down and Granite tab: same short words (being done). Panel guess (TaggedRoleIn): removed; PanelsKind
    already reads the family name / names / dates / epitaph tags.
  - *Setup check at sign-in and subscription lock (owner said build it, switched off until the site is ready):*
    the shop setup's fingerprint is checked at sign-in and a changed setup is downloaded, signature-checked, backed
    up and applied; without an active DeepCarve subscription the DeepCarve tools are turned off (CorelDRAW and the
    drawings untouched). Offline days: owner is fine with 14 or 30; build 14 as the starting number, and let
    DeepCarve's signed answer say a different number.
- The "piece-kind rule" question (item 1) was unclear to the owner. Nothing writes the newer piece tag today, so
  making the four copies share one rule changes nothing visible; do it with group E.

## Remove MemorialDESIGNER from DeepCarve (owner, 2026-12-05; after the A/C/D cleanup)
Remove every MemorialDESIGNER reference from the design tools, menus, help, docs and code. Owner's answers:
- **Granite pictures and color swatches:** copy them ONCE into their own folder under Documents\DeepCarve that
  holds nothing else (so they can be replaced later), then never read Documents\MemorialDESIGNER again.
- **Vases:** first copied over, then (same day) the owner had the copied vase files deleted; the owner will make the shop's own vase.cdr (and vase-ctrl / vase-shift / vase-ctrlshift) in Documents\DeepCarve\Inserts. **Backgrounds, portrait frames, DoD templates:** drop.
- **Open a design by number:** first limited to DeepCarve's own Artwork folder, then (same day) the owner had the tool removed altogether, with its Artwork folder setting.
- **MLC fonts:** keep shipping them (licensed), but take them from a DeepCarve folder, not MemorialDESIGNER's.
- **Old drawings** (granite name/finish notes stored in the .cdr, and the "Edit a MemorialDESIGNER stone" tool):
  **remove both** (owner, 2026-12-05). Granite is still assigned with the Granite tab on any shape; old drawings
  are treated like any other CorelDRAW drawing.
- The protection that refuses to write into the old MemorialDESIGNER folder can go once nothing reads it.

## Next, after the documents upload works (owner, 2026-12-05)

The documents upload was tested live by the owner on 2026-12-05 and works: proofs go into Design Proof,
plot files into Cut File.
1. **Tech debt review and cleanup** of what was built this round (Shape Builder, linked face pages, Settings
   docker, engraving by color, Files storage/drag/upload), by a separate review team, before new features.
2. **Shape Builder docker UI/UX:** hard to use in a narrow docker; too many buttons and links. Copy and save
   functions are not needed (stones go on the artboard, not saved locally): remove them. The owner wants the
   Shape Builder to **open large, about 3/4 of the screen**, while the stone is being built, then be put back
   away (docked/small) once the stone is on the artboard.
   Owner, 2026-12-06: the three main menus to clean up are **Granite, Finishing and Engraving**; the owner does
   **not like the big circles used as buttons**. Make design mockups first for the owner to choose from.
   Owner, same day: **clean up the other Shape Builder menus too** (Library, Admin, parts, faces, additions…).
   Owner, 2026-12-06: picked **mockup B, steps across the top** (docs\previews\shape-builder-b.html).
   **Remove Save Designed Faces** too. The mockup's "+ Add a part" (Tablet and Base built together) would be
   new: not built unless the owner asks. Letter count carry-over (one "Marks that count" choice): owner OK.
   **Done 2026-12-06:** the page follows mockup B (step bar, one panel per step, Finishing tabs, Pick a face,
   price lines from the total); Save This Piece, Saved Pieces, Save All as ZIP, the per-face Save / Copy / SVG
   text and Save Designed Faces are gone (with the add-on's saveFile and saveDesignedFaces); open large / put away
   works through the page's dockMode message (Bridge 3.13). Limit: CorelDRAW cannot float, size or re-dock a
   docked docker from an add-on, so only a floating docker changes size; a docked one only changes its view.
6. **Workspace menus review (owner, 2026-12-06):** a team reviews every toolbar/menu item and its use, to make
   menus shorter and navigation easier with more buttons or groups of buttons; answer which CorelDRAW button
   types are available (workspace only, not dockers). Proposal in docs\MenuReview-2026-12-06.md (in progress).
   The Shapes › Insert › Vase button and the Inserts folder setting were removed (2026-12-06), and the
   "paths.inserts" row was dropped from ui\settings.js.
7. **DeepCarve window (was "Selection window"), owner's mockup changes (2026-12-06):**
   **Floats only since 2026-12-07** (owner: "It should just float"): no longer a docker but the add-on's own
   floating window (Docker\WindowFloat.cs; docs\DeepCarveWindow_Integration_Todo.md "Float only"). To do once: run
   tools\make-workspace.ps1 -Update on the shop's workspaces (CorelDRAW closed) to take the old docker out; owner
   checks listed there (never docks, check marks, C2, C3, dialogs, two screens).
   **BUILT and hooked in (2026-12-06; change log entry "DeepCarve window").** The DeepCarve window docker (Window >
   Dockers > DeepCarve, DeepCarve > Show DeepCarve window, Arrange > Edit artboard, and an on/off button after the
   cog on the DeepCarve Tools toolbar) shows and changes the selection with every round-5 mockup change below; the
   main docker is now "DeepCarve Orders" (same guid); tools\make-workspace.ps1 -Update adds the window's entries and
   the new captions to existing workspaces; DocumentEvents.ShapeChanged / PageChanged, ToolKit.Running and
   ToolCatalog.Active are in; WindowSelfTest and a node syntax check of ui\window are in tools\check-build.ps1.
   Still open: the owner's walk-through against the round-5 mockup, and the CorelDRAW checks C1-C18
   (docs\DeepCarveWindow_Integration_Todo.md section 16; code checks: Settings > Shop > CorelDRAW >
   DeepCarve window checks, shown while Developer checks on this PC is on). Optional:
   move the window's no-dialog tool versions next to their tools (todo section 11), the C3 keyboard fallback
   (only if C3 fails) and "Open in Settings" links (todo section 17). All three still open on 2026-12-07 (wintodo
   left them: the first is an optional move across shared files, the other two wait on the owner).
   The mockup changes, as asked: no header line; granite list keeps the grouping
   with search on top; no Not a piece / swaps; Style drop-down lists only the font's styles; "Letter Size" (not
   Cap height); no Apply buttons (fields, drop-downs and radios apply at once); Letter count block (Family Name,
   Name and Dates, Epitaph) turns orange-yellow over the limit; no advisor, outline band, Set cut, Take paint off;
   add Round/Square raised with the granite fill; panel: auto check, "Margin", scallop box only when scalloped,
   scale from the middle, finish lock (locked = whole panel, unlocked = one section); Select open lines beside
   the open-count pill. Round 2: gap boxes for Space across/down; Chisel bevel out of the Cut tab (find it a
   home later); panel "Line Width"; "Outline" for stroke width; one "Contour" field (minus shrinks) with an
   "Include holes" option (P: outside and the hole); "Stroke to shape" (was Outline to shape). Contour corners: one square button showing a little drawing of
   the current corner (square, round, bevel); clicking it opens the other two; it starts on the last one used,
   or Square if none. Granite tab: remove "Granite per piece…" and "Which granite?"; picking a granite puts it on
   the selected piece, or on every selected piece when several are selected (Apply granite goes too). Page tab (nothing selected): remove "Name with today's
   date" and "Square page". Round 4 (Page tab): "Granite to grayscale" button renamed "Set Grayscale" (owner wrote
   "Greyscale"; US spelling used); remove the titles "This drawing", "Granite", "Shown pictures on"; "Fit page to
   artwork" becomes an entry in the page preset drop-down. Also: remove the hint lines under controls in the
   window (e.g. "Puts the finish on the selected piece…"); where an explanation is really needed, put it
   behind a small ? help button instead. Lines tab: rename "Outline" to "Stroke"; the stroke color can be any
   color (full color picker, not a short list). Keep the Contour help wording (minus sign shrinks, Include holes
   explained) but move it into a tooltip on the Contour controls. Round 5: Contour starts at the last size
   used, else the shop's line width setting; node types and Join / Break / Make straight as picture buttons;
   size, position, rotate and flip on every selection type, applying as you type (no Apply size), with a lock
   (not a chain) for keep proportions; Paint second in the Cut tab; no "Set" label under Font set; "Space
   between points" (snaps to a nearby line or node); Space across / down renamed Horizontal / Vertical.
   Toolbar cleanup (owner, 2026-12-06, round 1 done 2026-12-06; answered in round 2: Set piece type, Mark, Not a piece and Insert moved to Granite > Pieces; there is no Columbarium tool (only a Shape Builder pattern); Sundial stays flat in Shapes): finishes, swaps, Finishes tab link, Which granite and
   Granite per piece off the Granite menu; piece tools and Insert moved to Granite > Pieces in round 2; new Paint menu (paint/leaf,
   leaf colors, Take the paint off); V sunk and Sandblast sunk merged as "V sunk"; Double outline (dusted
   letter); Column, Canopy, Buttress and Acanthus removed; vases/benches/columbarium flat in Shapes; new Design
   menu (band tools) and empty Library menu; Bolder/Thinner replaced by Contour…; real captions renamed to
   match the selection window (Horizontal, Vertical, Space between points, Stroke to shape, Set Grayscale…).
   Toolbar round 2 (queued until round 1 finishes): "Stroke to Shape" (capital S); Gray design from outlines
   and Make cuttable move to the Plot menu; Remove effects is replaced by a Show effects / Hide effects toggle
   (hide the shadows, bevels, lenses and see-through so the bare drawing shows, then bring them back exactly;
   Make cuttable still flattens for cutting). Also: remove Knock out lettering (Lines), Box around lettering
   line (Plot), Outline that fits the spot and Steeled outline (Lettering); rename Arc through 3 circles ->
   "Three circle arc", Fix letters with loose holes -> "Weld letters", Edit outline letter words -> "Edit
   Outlined Letters"; new Effects menu with Chisel bevel (V-cut look), plus Remove bevels and the Show / Hide
   effects toggle. Set piece type stays as is. CHANGED by owner: do NOT remove Steeled outline; keep it and
   add a "Dusted outline" (dusted shade inside, black outline band); move Steeled outline and Shadow lettering
   up one section, and rename Shadow lettering -> "Shadow outline".
   More for round 2 (owner, same day): remove the "…" from every menu caption (e.g. "Quick print…" -> "Quick
   print"); remove the "with die marks" Ctrl option of Make plot page; remove Invert selection; remove the PAGES
   section (Revision page, Name page with today's date, Fit page to artwork, Square page) and put an "Edit
   artboard" item there that opens the floating DeepCarve window (once built; until then it can open nothing
   or be added with the window); "Scale to stroke line" -> "Scale to line"; "Smallest size per font…" -> "Font
   Sizes"; "Add Gemstone granites" goes (shop setup does it); "Add swatches" -> "Add a granite" (defines a new
   granite swatch); check every menu item and button name for consistency; the toolbar's blue "DeepCarve"
   wordmark gets the DeepCarve logo on its left. Piece tools (Set piece type, Mark as granite piece, Not a
   piece, Insert in another granite) belong in the Granite menu (owner sees them as Granite).
   **Toolbar round 2 DONE (2026-12-06).** All of the above is in (change log entry "Toolbar round 2"). Left over:
   - **Edit artboard** (owner): DONE 2026-12-06, Arrange > Page > Edit artboard opens the DeepCarve
     window. ArrangePages.FitToArtwork is kept for the window's page preset (the hidden id macros.page-fit was removed 2026-12-06, T1).
   - ~~**Dusted shade:** there is no Dusted finish/shade of its own yet, so Dusted outline uses the shade of the
     Dusted outline letter band (Frost, K10) and looks the same as Steeled outline. When Dusted gets its own
     gray (owner's tech-debt decision above), change TextTools.DustedFinish.~~ Done 2026-12-06 (overnight
     cleanup): `TextTools.DustedFinish` is `GraniteFinish.Dusted`, its own shade (docs\Morning-2026-12-06.md).
   - **Hide effects does not cover** lenses, CorelDRAW's own Bevel effect, other extrusions, and graded /
     pattern / texture / frozen see-through (they cannot be read back or made again exactly through the API),
     so they stay on. Ask the owner whether that is enough, or whether lenses should be hidden another way.
   - **Wordmark:** there was no blue "DeepCarve" wordmark on the toolbar, so the toolbar now starts with the wave
     mark and the wordmark together (vector, from ui\assets). Check the size and spacing in CorelDRAW at 100%,
     150% and 200%.
   - tools\make-workspace.ps1 step 2e2 never worked (its regexes had lost their backslashes); fixed while adding
     Effects. Run it once on the shop's workspaces so existing copies of the DeepCarve menu get Paint, Effects,
     Design and Library.
   - Granite tab buttons now use the drop-down's words (To grayscale -> Set Grayscale, Bring back -> Bring back
     granite, Forget -> Forget granite); the "Apply a font set…" button of Check lettering is "Apply font set".
   - Review fixes (2026-12-06): Mark open shapes -> Mark open lines (the layer keeps its name "Open shapes", so
     old drawings and the plot filter still find it), Check the layout -> Check layout (setting "Check layout
     before a proof"), Deselect text -> Deselect lettering, Split text into lines -> Split lettering into lines,
     Plot tab "Add plot border" -> "Add corner brackets", Panels tab Swap buttons use the menu names. Hide / Show
     effects no longer loses records on Undo (Show keeps them marked "on"; the next click mends an Undo of Hide
     or Show and resyncs the caption), failed records can be forgotten, locked parent groups are handled, and
     Make cuttable / Remove bevels forget hidden effects of what they change. Kept on purpose: the Granite menu
     heading "Pieces" (owner's word) next to Shapes > "Granite pieces" (snapping tools).
   - ~~Hide / Show effects caption: still read from the document mark only, so after pasting hidden objects
     from another drawing it is right only after the first click (which asks). Could be resynced on document
     open/activate later (DocumentEvents).~~ See the 2026-12-07 bugs batch entry in ui\index.html.
   - Build check: round 2's code builds and its self-tests pass; on 2026-12-06 05:10 the full check-build failed only
     on the paused DeepCarve window job's half-written Docker\Window*.cs (WindowDocker not written yet). That job
     finishes those files when it resumes; run tools\check-build.ps1 again after it. After the review fixes (later on 2026-12-06) the full check-build -Name tb2 passed (check build OK, self-tests OK).
   - Not tried in CorelDRAW yet: Hide / Show effects on real drawings (shadow perspective, chisel bevel lights,
     undo of each), Make cuttable's new first step, the Effects menu entry in an existing workspace, the logo.
   Toolbar round 3 (queued until round 2 finishes): remove Weed border (Plot) and its settings/help; check
   that every toolbar name matches the DeepCarve window mockup's names (owner: the toolbar and the window must
   use the same words).
   **Toolbar round 3 DONE (2026-12-06).** Change log entry "Toolbar round 3".
   - Weed border is gone from the Plot menu (Marks), with its code, its "Weed border margin" setting, its
     help and its doc lines. A margin saved before is simply ignored.
   - Names now match the DeepCarve window: "Snap pieces together: On / Off" -> "Snap together: On / Off";
     "Split lettering into lines" -> "Split into lines"; Panels tab styles "Steeled line" -> "Steeled panel
     only" and "Single line with steeled band" -> "Single line and steeled band" (saved values unchanged);
     the outer band width box "Steeled line" -> "Steeled band".
     Tips and notes that said "Build a panel" now say "Build panel", like the button.
   - The window mockup was changed where the toolbar name is the owner's: "Stroke to shape" -> "Stroke to
     Shape", "Isometric proof view…" -> "Isometric proof view", and "Contour…" / "Granite per piece…" lost
     their "…" (listed in docs\DeepCarveWindow_Build_Plan.md, "Name changes from toolbar round 3").
   - Already matching: Horizontal, Vertical, Space between points, Set Grayscale, Set Letter Size / Letter
     Size, Contour, Set stroke width, Stroke to Shape, Font Sizes, Edit Outlined Letters, Make proof, Size and
     area, Redraw joint lines, Fit panel to names, Check lettering, Mirror copy, Remove extra nodes, Select
     open lines, Remove stacked duplicates, Family name / Names and dates / Epitaph, the finishes.
   - ~~Ask the owner: window "Rebuild panel" vs toolbar "Build panel" (the toolbar one also makes new panels);
     window "Open in Shape Builder" vs the menu's "Shape Builder"; the Settings row is still called "Snap
     pieces together"; the window's own letter count says "Name and Dates" but its roles say "Names and dates".~~
     **Answered and done 2026-12-07:** the toolbar keeps "Build panel" and the menu keeps "Shape Builder"; in the
     DeepCarve window "Rebuild panel" is now **Edit Panel** (its undo step is "Edit Panel") and "Open in Shape
     Builder" is now **Edit Shape**. The Settings row is now **Snap together** (saved key `shapes.pieces-snap`
     kept; the find box still finds "snap pieces together"). The window's letter count already used the role
     names ("Names and dates", from `WindowCounts.Labels`); the old mockup `docs\previews\selection-window.html`
     now says "Family name" and "Names and dates" too (2026-12-07, wintodo).
   Shape Builder Admin (owner, 2026-12-06): every item in EVERY Admin category must be editable and
   updatable in place: Top Shapes, Side Shapes, Corners, Edges, Extras, Shapes, Colors, Finishing Types,
   Finishes, Additions, Item Types, Engraving Rules. After the admin-edit build, check each category one by
   one and fill any gap.
   Selection window: owner said build it. Its name is "DeepCarve" (title bar and toolbar toggle button that
   shows/hides it); the current main docker "DeepCarve" is renamed "DeepCarve Orders". Build after toolbar
   round 2, from docs\previews\selection-window.html (round 5). DONE 2026-12-06 (see the top of item 7).
   Menu toolbar questions (two toolbars? regroupings?) still unanswered (2026-12-09: the owner will look at the 7
   questions in docs\Toolbar-Plan.md later).
   **Selection window (owner, 2026-12-06):** a floating window that can dock (changed 2026-12-07: floats only, never docks) and remembers its place, changing
   with the selection like Flexi's DesignCentral (our own design). First version: granite piece (color/texture,
   finish, size, piece type), text/lettering (font, real sizes, alignment, kerning, spacing, role), panel
   (reassign kind, auto size), lines and shapes (outline, contour, nodes, size/position); nothing selected =
   page size and the current order. Mockup first (docs\previews\selection-window.html).
3. **Linked face pages** (owner's cases, 2026-12-05, in their own CorelDRAW):
   - A name typed on a linked face page did not show up on the main artboard.
   - On the main page, only the front of the stone had a granite fill; the other sides where the faces come
     together (the views of back, top, ends...) had none, while the face pages themselves were granite.
   - To do: give the main-page face views granite in each face's finish, and find why the name did not
     reach the main page (ask the owner which face and which build).
4. **Settings docker UI/UX** cleanup. **Round 11 pass done 2026-12-08 (batch set, owner answer 8), code only, not tried
   in CorelDRAW:** the settings that had no place (DeepCarve window page sizes, letter limits) and the round 11 settings
   (Date format, Quote: sandblast and etching) got groups of their own; every group has a ?; no one-character three dots on the page; no saved
   key changed. Every move is in the Round 11 change log line and in docs\Afternoon-2026-12-07.md, batch set. The list of
   the floating DeepCarve window's parts and what to select for each: docs\DeepCarve-Window-Menus.md. Still open: the
   owner looks at the docker and says what else feels wrong.
   Left for a C# or window batch (found in the batch set review, 2026-12-08; not changed so batch set stayed on the
   Settings page and touched no C#):
   - One-character three dots still shown: "Loading DeepCarve Settings" while the Settings page loads
     (src\DeepCarveForCorel\Docker\SettingsDocker.cs:53), the *Find a granite* box placeholder
     (ui\window\views\piece.js) and the gray **Checking** word (ui\window\status.js).
   - ShapeBuilder\SbArt.cs: the host's own labels and ? still say "Premade scene size limit" and "the scene size limit"
     (the docker now shows *Small scene up to*, and its rows for Premade scene, small and large have their own ?), and
     a code comment gave the old Settings place of the quote names ("Shape Builder > Quote: sandblast and etching";
     changed to Stones > Quote: sandblast and etching in batch review). The saved keys must stay as they are.
5. **Save ceramic photos and etchings** (owner, 2026-12-05). When a photo or other raster picture is brought
   into the Files docker (and DeepCarve Files), ask in a dropdown whether it is a **Ceramic** or an
   **Etching**, then what kind: **Production**, **Proof** or **Original**. Save it in the order's folder
   (and the local documents folder) and upload it to the matching slot in the order's Documents.
   The website may not accept these file formats yet: build our end anyway, and when the site refuses a
   file, keep it as "Saved here only" with an Upload button, the same as plot files.
   Matching slots seen on the site (confirm with the owner when building):
   - Ceramic: Production → Production Ceramic (186); Proof → Ceramic Design (194); Original → Original Photo.
   - Etching: Production → Production Etching (185); Proof → Etching (167); Original → Original Photo.
   - Original Photo is in Customer Documents (166; ids 183, 184 and 191 are also there, names to check).
   - **Built 2026-12-06, not yet live-tested** (no upload was made to production while building). The one table is
     `PictureSlots.Table` in src\DeepCarveForCorel\Proofs\PictureService.cs; uploads go by slot id
     (`IDeepCarveClient.UploadOrderDocumentToSlotAsync`), so the two slots named "Etching"/"Original Photo" cannot be
     mixed up. Pictures are saved as `<order> Ceramic Proof.jpg` (numbered, never replaced) in the order's `pictures`
     folder and in the local documents folder (`Whole order`), listed in %LOCALAPPDATA%\DeepCarveForCorel\pictures\pictures.json.
     Every refusal or failure is "Saved here only" with Upload (not signed in and sample orders are not). Also added:
     "Other / just save it" (the old proof path in DeepCarve Files; else saved only), Ctrl+V paste, + Add picture,
     drops in the CorelDRAW docker. Self-test: PictureSelfTest (tools\check-build.ps1). Help: ui\help\pictures.md.
     Still to confirm with the owner: the slot ids/names (166 "Original Photo" above all), and a first live upload.
   - **Round 11 (overnight 2026-12-08), owner answer 2, built (code only, not yet tried in CorelDRAW or on a site):**
     which file goes where is now in the table too (`PictureSlot.What`): Ceramic Original = the photo; Production
     Ceramic = the print file, the cropped photo masked by a vector shape, as a PDF; Ceramic Design = a light PNG of it.
     Etching Original = the color picture; Etching (proof) = the design copy, a black-and-white 1-bit BMP; Production
     Etching = the processed copy from PhotoGrave (added by the user with + Add picture). New in the DeepCarve Orders docker,
     order view, "Selection" row: **Make ceramic files** (PDF + PNG of the selection) and **Make etching BMP** (1-bit BMP,
     300 dpi default, 150-600 in the list, 100-1200 and 8000 px kept by the host), src\DeepCarveForCorel\Proofs\PictureMake.cs.
     After review: both refuse another order's drawing in front and a waiting DeepCarve tool; the BMP dots are made off
     CorelDRAW's thread with two rows of error. Still to check in CorelDRAW: whether the PDF page is the selection's size.
     Saved through PictureService.Save (numbered, never replacing), uploaded like Save picture. To try in CorelDRAW:
     see docs\Afternoon-2026-12-07.md, Round 11, batch pic. Still open: whether DeepCarve takes PDF and BMP in these slots.
     Question (batch review): Make etching BMP makes its own dot pattern (Floyd-Steinberg) from CorelDRAW's gray
     picture; CorelDRAW can also write a 1-bit BMP itself, and the etching is made from the PhotoGrave copy, so the proof
     dots can differ from both. Should the Etching proof BMP be (a) as now, (b) CorelDRAW's own 1-bit export, or (c) the
     PhotoGrave design copy added by hand? Not switched until the owner says (CorelDRAW's export was not tried).
     **Answered (owner, 2026-12-09, answer 1 "b"):** the picture the add-on makes itself from the photo (Make etching
     BMP, as now) goes in the Etching proof slot; that stays the default. A PhotoGrave proof can still be brought in by
     hand (+ Add picture: Etching, Proof). Slot words, help (ui\help\pictures.md) and PictureSelfTest updated.

## Assemblies (owner, 2026-12-08; round 14 built, code only, not yet tried in CorelDRAW)
Built: one stone with several pieces (dies on a base, a base on a sub-base), one quote with a line per piece
(docs\Assemblies-Plan.md, docs\ShapeBuilder_Bridge.md section 12). Set aside, to ask or do later:
- **Setback: answered.** Measured from the FRONT edge of the piece below (owner, 2026-12-08). Blank = centred.
- **Designs on rounded or ogee edges.** The 3D Proof puts a design only on a straight chamfer strip (`exact`); a rounded
  or ogee edge, or a widened strip, shows plain granite with a note. Mapping a design around a curved edge is later.
- **Adding or taking away lines on a quote already sent.** Update Quote refuses when a piece was added or removed
  ("A piece was added or removed ...", nothing changed); the change has to be made on the DeepCarve site. Doing it from
  here needs DeepCarve's add-line / remove-line calls, tried on beta first.
- **Separate stones as an option (option B).** Today an assembly is always one stone with one quote. Drawing the pieces
  as separate stones, each with its own quote, could be offered later if the owner wants it.
- **Not tried in CorelDRAW:** the drawing of an assembly (die lifted when a base is added under it), the face views of
  dies whose end is hidden (`noEnd`), the end view's setback side (round 14 review: sent as minus z, front on the left),
  and the 3D Proof's automatic reload while editing (watch for slow pauses on face pages with traced art).
- **Pieces on the ground** stand side by side 6 in apart (round 14 review). Ask the owner whether a die and a separate
  base on the ground should be offered at all, or whether "+ Add piece" should only offer a die once a base exists.

## Panel rebuild in the DeepCarve window (emblem plan 11.7, round 6, 2026-12-09; code only, not yet tried in CorelDRAW)
Built: the Panel tab's Rebuild block (Lines with Sunk panel, Line width, Steeled band / Bar, Corners, Make rectangle,
Cut as, Rebuild panel, Save as shop standard), the `DeepCarvePanelBuild` tag, the sunk panel's light shadow (owner Q10-2)
and square corners (owner Q10-3). The window no longer changes the shop's saved panel options except by Save as shop
standard. Left for later or to check live:
- **A panel inside a group** (grouped with its lettering) is refused with "Ungroup it first". Rebuilding inside the group
  (as Fit panel to names does with `PanelsModel.Place`) could come later.
- **An outline-only panel's "Emblem granite" shape** keeps its link (the panel keeps its id) but is not refitted by the
  rebuild; the Emblem tab then offers Refit. A leaf paint on a cutting outline gets its leaf overlay again, loose in
  front of the outline and tagged with its panel id (`EmblemColours.KeepOverlays`), so the panel is never grouped and
  can be rebuilt again.
- **The Panels tab of the DeepCarve Tools docker** has its own style list; it now offers Sunk panel too (Build panel on the toolbar can make one).
- **A sunk panel's shadow** stands for its panel when it is clicked (Panel tab, Panel kind, Finish), and is cut again
  when the panel is stretched or moved by hand (`DeepCarveShadowFor` keeps the box it was cut for; review, 2026-12-09).
- **To try live:** stretching a sunk panel by its handle (the shadow follows), the shadow cut (`Shape.Trim`) on scalloped and arched panels, Make rectangle on an arched panel,
  Ctrl+Z after Rebuild panel (one step), and that the shadow stays just in front of the steeled piece after Fit panel to
  names.
- **Owner's earlier name:** the button was "Edit Panel" on the Size tab (owner, 2026-12-07). Plan 9.5 / 11.7 call it
  **Rebuild panel** on the Panel tab, so it is "Rebuild panel" now; ~~ask the owner if he wants "Edit Panel" back~~
  **answered 2026-12-09: keep "Rebuild panel"** (the paint area estimate is OK too).
  **Rebuild panel** on the Panel tab, so it is "Rebuild panel" now; ask the owner if he wants "Edit Panel" back.

## The engraving carved in 3D: real cut geometry (owner, 2026-12-09)
- Today (approach b) the lettering and panels are carved by maps on the design's overlay (normal, occlusion, leaf),
  docs\Proof3D.md "The engraving carved in 3D". The stone's mesh is not cut, so a deep sunk panel or a high relief has no
  real wall against the light at a grazing angle, and its outline against the sky stays flat.
- Later (approach a): cut the height field into the face's mesh (a displaced grid on the face, welded to the stone's
  edges), or for AR only with a parallax/height map where the viewers read one. Keep the export's 0 inward faces.
- The depths in Settings > Proofs > 3D carving are guesses for the owner to confirm (the table in docs\Proof3D.md).
- Not tried in CorelDRAW yet: the mask's recolour on real designs (PowerClips, text with several colours, bitmaps,
  symbols) and the 0 x 0 fix (temporary copy, page put in front for a moment, DisplayCurve).

## Shape Builder: still open after the border and edge fixes (2026-12-10, branch faces-shell)
- **Shell Rock along the top only + an edge on the side arrises + OG corners.** The corner piece carries the side's edge,
  and its legs go from the band's width (at the top) to the edge's width (at the side), leg by leg (`insetRing`). An OG
  corner turns in on itself within its 2", so moved in by a band wider than that, or next to a Margin (1/16" wide), its
  inner line folds over; the runs that fold are closed up one after another round the ring, which is not the same on the
  left and on the right. Measured on a 36 x 8 x 24 tablet, band 2" and 5", Bevel 1", Round-Over 1" and Margin on both
  side arrises, flat and serpentine top: 6 of 12 OG stones export with 3 to 5 open edges and the band, edges and panel
  cover the front to within 0.1 sq in, not exactly (flat: Bevel 5", Margin 2" and 5", Round-Over 5"; serpentine: Margin
  2" and 5"); the edge strip on the left and on the right differ (27.70 and 32.25 sq in). All 36 with sharp, round and
  check corners tile the front exactly and export closed (self-test). The way to do it right: end a top-only band where
  its inner line meets the inner line of the corner's and the side's edge (as `bandEnds` does against a plain side's
  outline), so the corner keeps the side's edge at its own width; that needs the panel to follow a different line from
  the edge strips there (`bandInner`, the flat faces, the drawing's `bandsFor`).
  Since branch borders-2026-12-10: those 6 OG stones export closed (the fold was closed up 8 runs at a time and left
  folded; `insetRing` now takes 40 passes, self-test). Whether they tile the front exactly, and the same left and right,
  was not measured again.
- **A Scalloped border under a Ridge or Apex top** is cut down the sides only (the owner has not been asked; the other
  choice was to scallop the eaves of the slopes). `borderOutline`, the note under Border.
- The export's sealing step (`splitTJunctions` in ui\proof3d\p3-mesh.js) now stops at 12 splits of one triangle. A
  stone that reaches it has points within 0.0008" of one line but not in it; it is left with those few edges open rather
  than run to the time limit.
- Second review (2026-12-10), measured after the fixes. **Closed since** (task C, 2026-12-10, each with a self-test in the
  "edge, border and model builder" block of ui\shapebuilder\sb-selftest.js; code only, not yet tried in CorelDRAW):
  - Apex top, sharp corners, a Margin down both side arrises (24 x 6 x 18, 48 x 10 x 30): the sealing step no longer
    splits an edge at a point 0.0007" beside it near its end (`inLine` in `splitTJunctions`, ui\proof3d\p3-mesh.js).
  - Serpentine, 2" OG corners, the same Margin (24 x 6 x 18): the OG corner's first leg, 0.0002" wide, has none, so the
    Margin's mitre no longer folds the strip (`insetRing`; only a true hair, under 1/50 of the edge: a 0.003" leg on a
    Gable or Oval top is left, as taking it away folded the strip there).
  - Shell Rock on Serpentine or Oval tops with OG corners, and the Serpentine with 4" round corners (all 5 listed):
    inner-line points under 0.004" apart are made one (`insetRing`), and a band end within 0.03" of a point of the
    corner moves that point instead of adding one beside it (`bandEnds`).
  - The four-slope top with a side-profile point 0.0024 from the edge under a curved front (rise 0.5" and 1", 24 x 4):
    side-profile points within 0.02" of its ends are left out (`crownOf`); none of the curved, ridge or three-point
    fronts at rise 0.5", 1" and 4" in five sizes is open now.
  - Export 3D and Make AR file now say when a stone is not closed: "<stone> is not quite closed: N small gap(s) in its
    surface. The file was made anyway; ..." (`P3Export.gaps`). Faces left out on purpose (a tablet's bottom on its base)
    are listed by `dropHidden` and their open edges are not counted (`stats`: `leftOut`, `gaps` = places).
- Sweep (2026-12-10, after task C): tops flat, serp, oval, gable, ridge, apex x corners sharp, round 2"/6", check 2",
  OG 2"/6" x borders none, Scalloped top/all with and without margin, Shell Rock top/all x edges none, Margin both side
  arrises, 1" bevel top and sides, Bevel Front on a base, a 1" bevel along part of an edge; 24 x 6 x 18 (rise 3), 36 x 8
  x 24 (rise 4), 48 x 10 x 30 (rise 5). 3,780 stones, 3,736 closed (s 1,250, m 1,248, l 1,238 of 1,260). Failing, by
  top (s / m / l of 210): flat 0/1/5, serp 0/0/6, oval 0/0/1, gable 0/1/0, ridge 5/5/5, apex 5/5/5. All 44 fail the
  same way on the code before task C (abdef2c + 7149352); the first sweep of task C found 9 more (Margin, 2" OG
  corners, Gable or Oval top), made by the first form of the hair-leg rule and fixed before the commit. **Still open:**
  - **A bevel along part of an edge with 2" OG corners** (28 stones): 3 to 11 open edges, 1 to 3 gaps. Ridge and Apex
    (part of the left side, 2" to 0.4 of the height; 4 borders each, all three sizes), flat 36 and 48 and gable 36 and
    oval 48 with no border (part of the top, middle half).
  - **A bevel along part of the top with no-margin Scalloped and 6" round or OG corners, 48 x 10 x 30** (4 stones): 0
    open, 1 edge on four triangles.
  - **Ridge or Apex top, sharp corners, Shell Rock along the top, a Margin down both side arrises** (6 stones, all
    sizes): 0 open, 8 edges on more than two triangles, 2 places.
  - **Serpentine top, sharp corners, Scalloped all round, 48 x 10 x 30** (6 stones, whatever the edge, with margin; and
    no margin with 1" bevels): 13 open edges in 2 places, where the band's inner line folds back at the top corner
    (the panel's outline runs down to 19.9" and back up to 22.1" at x = -22.9).
  - **Third review sweep** (2026-12-10, the reviewers' 2,160 stones: tops flat, serp, ridge, apex, oval, gable x corners
    sharp, round, check, OG x borders none, Scalloped top/all, Shell Rock top x six edges x three sizes): 2,045 closed
    (2,032 before), none that was closed is now open, 13 open ones now closed (Scalloped all round with an Ogee top and
    OG corners, oval with check corners and a Round-Over top, a large Serpentine with three bevels). Still not closed: 46
    with open edges, all with a 2" Ogee on the top (68 before); 69 with only edges on more than two triangles (an Ogee
    meets the top on 2; Shell Rock with Margins on a Ridge or Apex, 6 stones with 8; Scalloped all round with check
    corners and a Round-Over top on serp or gable, 5 stones with 2 to 7). Since then an edge that three faces share is no
    longer called a gap in Export 3D's note.
  - Owner to confirm: (1) both lines of a four-slope top count as drawn, the Height stays as typed and the shoulder
    moves (the reviewers expected the shoulder to stay); (2) dragging the peak in the 2D view scales the side profile
    with it; (3) the Top gets its earlier finish back when a Ridge or Apex top is taken off; (4) on a corner that runs
    into a plain side, an edge narrower than 0.03" (or a sixth of its width) ends in a point (`insetRing`, `least`).

## Scalloped border's bevelled margin (owner, 2026-12-10; branch borders-2026-12-10, code only, not yet tried in CorelDRAW)
- **Default sizes:** the owner said "Later". Kept: scallops 4" x 3/4", Shell Rock band 2". Chosen for the margin: a 1"
  Bevel or Chamfer (in on the face) with a 1/2" drop, Polished. To confirm with the owner against photo 2.
- **Exact 3D:** the margin is not cut in the exact solid. OpenCascade's chamfer refuses it at the low points between the
  scallops and the sweep along them failed inside OpenCascade (memory access out of bounds). The stone keeps the standard
  mesh with a note; Save STEP has the scalloped stone without the margin and says so (`OccSpec.partSpec`). The way to do
  it: a ruled loft between the outline at the drop and the margin's inner line on the face, fused to the prism.
- **Top and end views** (2D) do not show the margin's drop on the top or the ends: `edgeGet` gives no edge there while a
  border is on (it would put the margin on the quote twice as an edge). The front view, the 3D view and the face pages have it.
- **No screen for a type's own margin.** A copy of Scalloped keeps its margin; another profile, width, drop or finish is
  only set in the type's file (`margin: {w, d, profile, finish}`). For the Builder screen (plan step 4).
- **DeepCarve:** since the third review the margin is not sent (`PricingMapDefaults.WithBorder`, left off quietly as a
  no-charge row): it was a second full Scalloped Border entry and DeepCarve billed the border twice. A shop that bills it
  apart can match its Pricing docker row (border:scallop:margin). The owner to say whether DeepCarve has (or should have)
  its own margin group.
- **Third review (2026-12-10):** the margin's inner line crossed itself round scallops close together and went off the
  stone (the front laid flat 39 x 26 on a 36 x 24 stone); `insetRing` now closes up where the line crosses itself
  further round (up to 8 passes), and `borderOf` keeps the margin to at most half the pitch (owner to confirm). Still
  open: scallops as deep as half their pitch or deeper (for example 2" apart and 1" or 1 1/2" deep, 3" apart and 1 1/2"
  deep) export with 1 to 10 edges on more than two triangles and no open edge, with or without the margin, as on main.

## Edges that run part of their side, and a finish per segment (2026-12-10; branch borders-2026-12-10, code only, not yet tried in CorelDRAW)
- **Where a part run is offered:** only the edges round the front and the back of an upright piece with no wings (not
  the top under a Ridge or Apex top). The long edges of a base or slant are cut into its end profile along the whole
  length (`cutProfile`); a part run there needs that cut made per stretch. Wings: `edgeRunOf` says no. A Diminishing
  Chamfer has its own run-out and takes no part run.
- **Square end:** the edge comes up to full size over 0.02" (`SIDE_RUN`; 0.01" left the back-face run open on export).
  The small end of the cut is not on the edge's face page (the page is the length it runs, square-ended).
- **Exact 3D:** a part run is not cut in the exact solid. As the margin, the stone keeps the standard mesh with a note and
  Save STEP has it without that edge. The way to do it: sweep the profile along the run only and cut it from the prism,
  a square end as a planar cut, a run-out as a loft to nothing.
- **DeepCarve's feet:** SbFinishing sends no length; DeepCarve works the feet out from the stone and the sides. Since the
  third review a part run is not sent (Add in DeepCarve, with where it runs), and a segment in another finish is not sent
  when its edge is already on the quote (an edge all in other finishes is sent once, as its first segment). A run that
  reaches the corner at both ends is the whole edge and is sent as one. When DeepCarve takes a length per entry, send
  the run's feet and each segment's share instead. The Shape Builder's own quote has the true lengths.
- **Face pages per segment:** since the third review a segment in another finish has a face page of its own
  (`<edge>#n`, in its finish); the segments in the edge's finish stay on the edge's page. The 2D drawing and the artboard
  still draw the edge in its own finish.
- **Runs off the side (third review):** `edgeRunOf` holds a run to its side: one not on the side at all makes no edge; one
  that starts at or before the start of the side, or stops at or past its end, goes on to the corner (owner to confirm).
- **Still open after the third review** (measured 2026-12-10 on the reviewers' run sweep, 270 stones: tops flat, serp and
  oval x corners sharp, round 2", OG 2" x a 1" Bevel and a 2" Ogee x five runs x three sizes; 64 bad before, 27
  now). The bad ones: a 2" Ogee from a corner to the middle of the top, sharp corners, every top and size (27 stones: no
  open edge, 1 edge on more than two triangles). Also: a 2" Ogee on the top with 1" Bevels on the sides has 4 such edges
  whole (as on main), 4 with a second segment in another finish and 16 when it runs part of the top; a back top Bevel run
  under a no-margin Scalloped front has 1. None has an open edge.
- **Two edges on one side:** a side has one edge (one entry per side); two runs of different edges on one side are not
  offered.

## 3D files to the PDM (owner, 2026-12-10; branch save-3d, code only, not yet tried in CorelDRAW)
Owner: "make a place for the 3D shape/object to be saved for each order, so that when we push the export 3D or Save STEP
it can go into the PDM (It will only be able to save local for now). Also add the option in the Save STEP to only include
the shape and no lettering."
- Built (local only): every order's folder has a **3D** folder (`<order's folder>\3D`, `Proof3D\Order3D.cs`). The Shape
  Builder's Export 3D (.glb, .usdz) and Save STEP (.step) save there when the drawing in front is an order's drawing,
  as `<order> <stone> <date>[ v2][ shape only]`, never over an older file. The note has Open folder and Save somewhere
  else; Shift+click asks where from the start. No order: Windows' Save window, starting in the DeepCarve folder.
  DeepCarve Files lists the folder in the order's Order folder list (each file's `kind` is "3d", shown as "3D file").
- Review fixes (2026-12-10, second commit): **whose file it is.** The page sends the order it showed at the click and
  whether the stone is one of that order's drawing (`order`, `linked`; sb-corel.js `order3dOf`, `ST.stoneOrder`); the
  add-on uses the order's folder only when that order's drawing is still in front at the save (`Order3D.Plan`). Anything
  else (another order came to the front, a library or new stone not yet in the drawing) gets Windows' Save window, a name
  without an order number, `Order` null in the record, and a sentence saying why. The files are written off the window's
  thread (`Order3D.SaveInOrder` in `Task.Run`); an order folder that is not reachable, or too long a path, falls back to
  the Save window. The stone's name is cut so the path fits 259 characters. The Save window's start folder is no longer
  made (it starts in `<DeepCarve folder>\3D` only when that exists, else the DeepCarve folder). Shape only is remembered
  after a file is saved. No file name, order number or folder goes to the log.
- **The PDM upload hooks in at `Order3D.OnSaved`.** Every save makes one `Order3D.Saved` record: `Path` (the .step, or
  the .glb of the pair), `Files`, `Kind` ("3d"), `Format`, `Order` (null outside an order), `InOrderFolder`,
  `ShapeOnly`, `When`. Nothing listens today and nothing is uploaded. Later: a listener that uploads the record's files
  to the order's PDM documents (needs the platform's endpoint and document type for 3D files; ask the owner), with
  "Saved here only" / "Uploaded" shown in DeepCarve Files as for proofs and plot files, and an Upload button for files
  saved before the upload existed (no index file is kept today: the 3D folder itself is the list).
- **Shape only (no lettering)** on Save STEP: `OccSpec.shapeOnly` takes `spec.pockets` and `spec.lettering` out of each
  part. The Shape Builder puts neither in a spec yet (the engraving is carved by maps, see the section above), so today a
  STEP file is the shape only either way and only the name differs. When the lettering is cut into the solid, put the
  cuts in `spec.pockets` (or `spec.lettering`) and the option works with no other change.
- Not done: proofs and plot files also get a copy in the local documents folder (`LocalFiles.Keep`); 3D files do not.
  Ask the owner whether they should.
- The 3D Proof's **Make AR file** still saves in `proofs\3D` under its old name `<order> 3D (2)`. Ask the owner whether it
  should move to the 3D folder too. Files in `proofs\3D` are already marked "3D file" in the Order folder list.
- To try live: Export 3D and Save STEP in an order's drawing (files land in `3D`, v2 on the second save, Open folder,
  Save somewhere else, Shift+click), with no order (Save window starts in `Documents\DeepCarve`), switching to another
  order's drawing with a stone still open (Save window, with the reason), a new stone before Put in CorelDRAW, the checkbox
  remembered after CorelDRAW restarts, and the "3D file" mark in DeepCarve Files.
