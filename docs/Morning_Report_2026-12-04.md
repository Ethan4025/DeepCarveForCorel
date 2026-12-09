# Morning report â€” 2026-12-04

## Done overnight

- **Installer:** `dist\DeepCarveSetup.exe` (built 2:14 AM, 5.4 MB) holds the add-on (205 files) and all 91 MLC files (89 fonts and 2 license papers). The setup installs the fonts for the signed-in user.
- **EGA DXFs** (EGA-713, B-1753): repaired with Lines â†’ Repair DXF and saved to the library. Repair DXF now also closes pieces that share an edge with a neighbor; before, those pieces stayed as open lines.
- **Shape Builder:** has its own large docker. The old Shapes tab is retired, and Gemstone granites (44) replace the MemorialDESIGNER swatches inside the builder.
  - Tested in CorelDRAW: "Put in CorelDRAW" draws the tablet at true size (36 x 24 in, with an 8 x 24 in end view) with granite. One Ctrl+Z removes it.
  - Tested in CorelDRAW: engraving faces go on new pages at true size, with the non-engravable area locked. One Ctrl+Z removes them.
- **CM items built:**
  - Band builder (follow the top shape, or a straight strip).
  - Revisions with time per revision (export only).
  - Lithichrome paints, plus Gold, Silver and Copper leaf gradients.
  - MLC font sets for review, and a smallest size per font in Settings.
  - Panels keep their line width when stretched; "Check panel proportions"; "Fit panel to names".
  - Letter count, lot number tool, layout check, proof info bar, piece types, moldings, 3-D view, cremation bench and sundial.
- **Crash fixed:** CorelDRAW could close when you closed a drawing and made a new one right away. "Keep panel line width" was the cause. It now waits until CorelDRAW is idle.
- **Settings page:** the "Offer to save in grayscale" switch now saves correctly, and the (?) icons stay on the same line.
- **Workspace script:** it no longer reads any MemorialDESIGNER add-on files. This also means it no longer removes the MD menu entries from the workspace.

## Not tested

- Plot â†’ Print. The test script runs outside CorelDRAW, and CorelDRAW refused its print-settings call, so nothing was printed.
- Shape Builder pricing on beta. The query parameter names and the Price Matrix address are guesses, so until they are confirmed most lines will show "Request for Quote". "Send to DeepCarve" saves an order note, because DeepCarve has no quote-write call yet.
- Font install on a clean PC or user account.
- Several tools were only run by the test script, not looked at on screen: band, moldings, 3-D view, leaf on a proof, and stretching a panel by hand.
- The Shape Builder docker opens docked, not floating.

## For you to decide

**Shape Builder**
1. Item types: confirm the unmapped ones in `docs\ShapeBuilder_ItemType_Mapping.md`. The proposals are Bench Legs â†’ Bench Leg, Vase â†’ Granite Vase, Footstone â†’ Flat Marker or Flush; Bench Pedestal, Ledger, Cross, Coping, Pedestal and Columbarium are unknown.
2. The Unit Price / Piece Price box was removed, because DeepCarve prices every piece. Is that OK?
3. Shape surcharges (Gothic top, hearts, Latin cross) are sent to DeepCarve on each line. Does DeepCarve have rates for them?
4. Stones made with the old Shapes tab open as a tablet only, so their base and vases must be made again. Is that OK?
5. Who should see the Admin tools? The add-on can't read your DeepCarve role yet.

**Fonts and lettering**
6. Font sets: four questions in `docs\Font_Sets_For_Review.md`.
7. Smallest sizes per font and per cut type are guesses, for example V sunk 0.75 in and outline 1.0 in.
8. Letter count leaves out spaces, commas and periods. Text already turned to curves is not counted.
9. Lot number: MLC Commercial Gothic SS, 0.375 in tall, bottom right, 0.5 in from the edges.

**Panels**
10. Proportion ranges: family name 60â€“88% wide and 35â€“75% tall; names and dates 50â€“88% wide and 45â€“85% tall.
11. "Fit panel to names" margins: 1 in at each end and 0.5 in top and bottom.

**Paints**
12. Should the metallic paints be their own "Metallic paint" type?
13. Please check how the leaf gradient looks on a proof.
14. Etching: the "too light to etch" limit is 35%. Should a light stone get a black insert automatically?

**Shapes**
15. Keep the five extra piece types (Column, Canopy, Buttress, Bench leg, Sundial dial)?
16. 3-D view default: true isometric, or front face kept true?
17. Please check the note sizes for vases, benches and sundials, for example the dowel sizes.

**Checks**
18. Layout-check limits are a first guess: crowded above 60%, sparse below 10%, 1.5 in side margins.
19. The letter count is off on the proof info bar by default. Should it be on?
20. The info bar shows sizes as W x T x H. Is that the order you want?
21. Revisions are flagged from the fifth proof on.

**Still to discuss (from the CM review)**
- Same-day dates.
- Curated A/B/C options.
- The bevel look.
- Whether joint lines should show on proof PDFs by default.
- Fonts are also copied into Program Files\â€¦\DeepCarve\Fonts\MLC. Is that OK?

Every agent's question, with more detail, is in `docs\Round3_Questions.md`.

