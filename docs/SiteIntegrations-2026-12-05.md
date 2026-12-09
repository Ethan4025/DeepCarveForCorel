# DeepCarve site: what else to bring into CorelDRAW and DeepCarve Files (2026-12-05)

From a read-only review of the code and docs\DeepCarve_API_Map.md. Nothing built yet.

## Order notes, reading them (GET /api/orders/{id}/notes)
Value High · effort Small · where: Both

**Now:** Write only: the time tracker's Send to DeepCarve posts a note (SessionBridgeClient.AddOrderNoteAsync). Notes are never shown.

**Proposal:** Show the order's notes, newest first, on the order card in the docker and in DeepCarve Files, so change requests from sales or the family ('change the date to …') are visible while drawing. Optionally add a free-text 'Add note' that uses the existing POST, for example 'Revision 2 sent, changed spelling'.

**Blockers:** The read path was seen on production and the write path is confirmed. Check that the notes answer shape matches what the site shows. Adding notes from tests needs the owner's OK (production writes).

## Family Approval (19)
Value High · effort Medium · where: Both

**Now:** Not supported. Nothing uploads to it or reads it. The proof e-mail is not sent either (no call; README 'Not connected yet').

**Proposal:** Two parts. (1) DeepCarve Files: 'Add signed approval', where a scan, photo or PDF of the signed proof is dropped on the order and uploaded to Family Approval. (2) CorelDRAW: when a plot file is saved, read the slot's file count and warn 'No family approval on DeepCarve for this order' (a warning, not a block). This prevents cutting a stone before the family signs off.

**Blockers:** Reading the approval needs the files[] shape (see Design Proof). Ask the owner whether approvals are also signed on the site itself (clientConfirmation), which this slot might not reflect.

## Order Documents status panel (GET /api/order-detail/{order}/documents)
Value High · effort Medium · where: Both

**Now:** The call is already made, but only to find a slot id by name (SessionBridgeClient.SlotIdAsync, OrderDocuments.FindTypeId). Nothing shows what is on the site.

**Proposal:** One read-only 'On DeepCarve' section on the order card in the docker and in DeepCarve Files: each group with its slots, file counts, the required flag, and a tick or dash. Design Proof, Cut File, Family Approval and Original Photo go first. This is the base for the approval warning, the customer-file download and the generic upload picker.

**Blockers:** The files[] shape needs one read-only production check with the owner's OK. The answer can be cached with the order list's two-minute rule.

## Order detail: decedents, epitaphs, weddings, inscription_notes, decedent_info.names_date_format (GET /v1/order/{order_number})
Value High · effort Large · where: CorelDRAW

**Now:** Not read. GetOrderAsync uses the list only. OrderSummary.Inscription (Models\OrderSummary.cs) is filled for sample orders only, and README says 'Names and dates of the inscription are not read from DeepCarve yet.' ui\app.js already shows an Inscription section when it has data.

**Proposal:** Read the order detail when an order is opened and map it to Inscription (names, dates in the order's date format, epitaph, wedding date, inscription notes). In CorelDRAW, add 'Place inscription' that types the lines onto the active face using the shop's font set (Tools\Lettering\LetteringData.cs), tagging roles directly instead of guessing them (LetteringRoles.cs). This removes retyping names and dates, the main source of spelling and date errors on stones.

**Blockers:** The element shapes of decedents, epitaphs and weddings were not recorded. It needs one read-only GET of a production order with the owner's OK. The date-format tokens from the site need mapping.

## Original Photo (166), download and upload
Value High · effort Medium · where: Both

**Now:** Nothing either way. Later.md plans the upload direction only (the 'Original' choice). Nothing reads customer files from the site. DeepCarve Files' orderFiles (Program.cs OrderFiles) lists local order folders only.

**Proposal:** The main gain is the download direction. Add 'Get customer files' on the order card: read GET .../documents and download the files in Customer Documents (Original Photo and others) into the order folder, where they can be dragged onto the artboard with the existing FileDrag. The etching or ceramic artist then gets the customer's photo without opening the website. Keep the upload direction as planned in Later.md.

**Blockers:** The download URL and auth (signed URL or Bearer) for a document file are unknown. It needs a read-only check of files[] on one production order, with the owner's OK. No downloads in tests without that OK.

## Design Proof (slot 20)
Value High · effort Small · where: Both

**Now:** Supported in both apps. A saved proof (PDF/PNG/JPG) is uploaded after the save: Proofs\ProofUploader.cs -> SessionBridgeClient.UploadOrderDocumentAsync -> OrderDocuments.cs (DesignProof, fallback id 20). Upload retry via 'uploadProof' in Docker\WebBridge.cs and src\DeepCarveFiles\Program.cs. Owner tested it live 2026-12-05 (docs\Later.md).

**Proposal:** Keep it as is. One small addition: GET .../documents already returns files[] for each slot (read today only to find the slot id in SlotIdAsync). Show 'Design Proof: 3 files on DeepCarve' on the order card, so a designer can see that a proof made on another PC or on the web is already there.

**Blockers:** The shape of files[] items (name, date, url) is not written down yet. It needs one read-only look at a production order's documents answer, with the owner's OK.

## Etching (167) and Production Etching (185)
Value High · effort Medium · where: Both

**Now:** Built 2026-12-06 (docs\Later.md item 5), not yet live-tested: a picture brought into an order (dropped, pasted, + Add picture, Use for order) in the docker or DeepCarve Files asks Ceramic or Etching, then Production / Proof / Original, saves to the order folder (`pictures`) and the local documents folder, and uploads by slot id (Etching Proof -> 167, Etching Production -> 185, Original -> 166) from the one table PictureSlots.Table (Proofs\PictureService.cs). Any refusal or failure becomes 'Saved here only' with Upload.

**Proposal:** Build Later.md item 5 on the existing pieces: OrderDocuments.FindTypeId already finds any slot by name, and UploadOrderDocumentAsync already takes a slotName. Add the names 'Etching' and 'Production Etching' plus known ids 167/185 to OrderDocuments.KnownId, a picture record next to proofs.json/plots.json, and the two dropdowns in ui\app.js. In CorelDRAW also offer 'Save etching picture' for a selected bitmap (export PNG at full resolution).

**Blockers:** The owner must confirm the slot mapping. Etching TIFF/BMP/PSD files are not on the site's list (PDF, DOC, DOCX, TXT, JPG, PNG, GIF, WebP, SVG, DXF), so they need converting to PNG/JPG first, and large etching files can go over 25 MB.

## Ceramic Design (194) and Production Ceramic (186)
Value High · effort Medium · where: Both

**Now:** Built 2026-12-06 with Etching above, not yet live-tested (Ceramic: Proof -> 194 Ceramic Design, Production -> 186 Production Ceramic, Original -> 166 Original Photo).

**Proposal:** Same build as Etching: one 'Save picture' flow with Kind = Ceramic/Etching and Stage = Proof/Production/Original, mapped to slot names and found by name at runtime. Ceramic proofs are usually small JPG/PNG, so uploads should mostly succeed.

**Blockers:** The owner must confirm the mapping. Same format and size limits as Etching.

## Order status (Revise, DesignUploaded, Confirmed, Production, Ready to Ship/Deliver, Delivered)
Value Medium · effort Small · where: Both

**Now:** Read and kept as DeepCarveStatus and mapped to a production stage (DeepCarveMapper.ProductionStage). The page's own proof status is Draft for real orders, because designs-management is not read.

**Proposal:** Use the real site status for the work list: badges and a filter such as 'Revise' and 'Confirmed, no Cut File yet' at the top of the Orders tab. Drop or relabel the Draft proof status for real orders so it does not look like information.

**Blockers:** None. The data is already in the order list.

## Order reference files (ref_file_urls, the order Edit screen's 'File Upload', 10 MB each)
Value Medium · effort Small · where: Both

**Now:** Not used (API map: 'Not used by the add-on').

**Proposal:** Download them with the customer documents into the order folder ('Reference' subfolder), so sketches and photos the salesperson attached reach the designer in CorelDRAW and DeepCarve Files.

**Blockers:** Unknown whether the URLs are public, signed or need the Bearer token, and whether they are in the list answer or only in the detail.

## Line items (item_type, granite dimensions, stone color, finishing, services)
Value Medium · effort Small · where: CorelDRAW

**Now:** Mapped to LineItem (DeepCarveMapper.MapOrder) and already used by the Shape Builder (ShapeBuilder\SbDraw.cs, SbFaces.cs), the proof info bar, the fills and PieceSurvey. The finishing/service element shapes are guessed.

**Proposal:** Mostly done. Finish the item_type -> Shape Builder mapping in docs\ShapeBuilder_ItemType_Mapping.md, and once one real order with finishing/services is seen, replace the name-guessing with the real field.

**Blockers:** The finishing/service shapes are unknown (one read-only look).

## Designs Misc (188) and Approvals Misc (190)
Value Medium · effort Small · where: DeepCarve Files

**Now:** Not supported. Only Design Proof and Cut File are reachable.

**Proposal:** Add a generic 'Upload to DeepCarve…' action on any file row in DeepCarve Files (order folder or Files tab), with a slot dropdown filled from the live GET .../documents list (group > slot name). Misc goes first for files that fit nowhere else. Reuse UploadOrderDocumentAsync(orderId, slotName, path) unchanged and the same 'Saved here only' handling.

**Blockers:** None. The slot list call and the upload already work.

## Cemetery Approval (107)
Value Medium · effort Small · where: Both

**Now:** Not supported.

**Proposal:** Upload it through the generic 'Upload to DeepCarve…' picker (see Designs Misc). In CorelDRAW, show 'Cemetery approval: on file / missing' on the order card next to the Family Approval status. Downloading it into the order folder lets the designer check the cemetery's size or style rules.

**Blockers:** The same files[] and download unknowns. Small once the documents status panel exists.

## Cut File (slot 4)
Value Medium · effort Small · where: Both

**Now:** Supported in both apps. A saved plot file is uploaded to Cut File (ProofUploader.UploadPlotAsync, fallback id 4). SVGs go up as a cleaned copy (OrderDocuments.cs). The plot formats offered are SVG/PDF/DXF/PLT/EPS (ui\app.js). The site takes only PDF/SVG/DXF of those, so a PLT or EPS ends up as 'Saved here only'.

**Proposal:** When the plot format is PLT or EPS, also save a PDF or DXF copy and upload that copy to Cut File, keeping the PLT/EPS on this PC for the plotter. Alternatively, say in the format dropdown which formats go to DeepCarve.

**Blockers:** None technical. Ask the owner whether the shop wants the plotter file or a viewable copy on the site.

## Proof e-mail to the customer, plot queue, commands pushed from DeepCarve
Value Medium · effort Large · where: Not worth it

**Now:** Stubbed: RecordProofAsync sends nothing, GetPlotQueueAsync is empty, PollCommandsAsync is empty (SessionBridgeClient.cs). No site calls were found for these.

**Proposal:** Do not build until DeepCarve exposes calls. The Documents status panel (a proof uploaded, a family approval present, a cut file present) gives most of the queue view meanwhile.

**Blockers:** No API on the site for these.

## Media upload to a design version (POST /v1/media/upload)
Value Low · effort Small · where: Not worth it

**Now:** Retired 2026-12-05. It was replaced by the order Documents upload. Old MediaUrl values are still used to download older proofs (README).

**Proposal:** Keep only the existing read-back of old MediaUrl. No new work.

**Blockers:** It needs a site design, which most orders lack. PDF is refused.

## Order group, site-generated documents (174-179, keys such as order_ack)
Value Low · effort Small · where: Not worth it

**Now:** Not supported. These are generated by the site (generated/generatable), not uploads.

**Proposal:** Do not generate or upload. At most, list them read-only in the status panel with an 'Open on DeepCarve' link. The order acknowledgement is office paperwork, not design input.

**Blockers:** Generation calls are unknown and should stay on the site.

## Quote calculator and pricing APIs (/api/quoting, /api/pricing/*, /api/item-types)
Value Low · effort Medium · where: Not worth it

**Now:** Not used. The add-on has its own local lettering price (Tools\Lettering\LetteringPrice.cs).

**Proposal:** Not in CorelDRAW or Files: quoting happens in sales before design. The one exception worth considering later is GET /api/item-types as the official item-type list for the Shape Builder mapping.

**Blockers:** Query parameters were not recorded. It is a sales workflow, not design.

## Slots 183, 184, 191 (names unknown)
Value Low · effort Small · where: DeepCarve Files

**Now:** Not supported. Their names are not known.

**Proposal:** No dedicated work. Show them in the generic upload picker and the documents status panel by their live names from GET .../documents, so they appear with the right label once read.

**Blockers:** Names unknown until one documents answer is read.

## Forms and Cemetery document groups (slot ids not recorded)
Value Low · effort Small · where: Not worth it

**Now:** Not supported. The groups were seen in the API map, but their slots were not recorded.

**Proposal:** No dedicated feature. These are office paperwork (cemetery permits, forms). The generic picker and the status panel cover them by live name.

**Blockers:** Unknown slot names. Unclear whether the design room ever handles them.

## Design Management, designs and versions, reviewStatus/clientConfirmation (GET /v1/designs-management, /v1/designs/{id})
Value Low · effort Large · where: Not worth it

**Now:** Deliberately not read. On beta the list is about 100 MB with pictures inline, search finds nothing, and /designs/{id} returns 404 for other users' designs. Only 7 of 348 beta orders had a real DeepCarve design.

**Proposal:** Leave it out. Proof status comes from the Documents slots (a Design Proof file present, a Family Approval present) instead of the site editor's review status.

**Blockers:** No light endpoint. Most orders have no site design.

