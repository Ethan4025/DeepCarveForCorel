## sb-ui
- I removed the builder's Unit Price / Piece Price box (manual and per-piece items), because DeepCarve now prices every piece. Is that right?
- Shape surcharges (Gothic top, hearts, Latin cross) are now sent to DeepCarve on each price line in the `shape` field instead of coming from a local table. Does DeepCarve have rates for them?
- When a stone made with the old Shapes tab is opened, only its die comes over (as a tablet). Its base and vases have to be made as separate pieces. Is that acceptable?
- The Admin switch follows DeepCarve's admin/owner role, which the host reports in `hello` and `signin`. Should anyone else see it?
- Please confirm the unmapped item types: Bench Legsâ†’Bench Leg, Vaseâ†’Granite Vase, Footstoneâ†’Flat Marker or Flush, Bench Pedestal/Ledger/Cross/Coping/Pedestal/Columbariumâ†’unknown, and Customâ†’Request for Quote. Also, are the sample orders' 'Bevel Marker' and 'Flat Marker' the same item types as Bevel and Flush?
- Until a DeepCarve quote-write call is confirmed, 'Send to DeepCarve' saves the finish grid as an order note. Is a note acceptable for now? **Resolved 2026-12-05:** sendQuote (Send to DeepCarve) was removed from the add-on in the cleanup round, because the page no longer calls it.
unfinished:
  - The pieces sent with `insert` include their outline, edge runs and face finish areas, but additions (core holes and similar marks) are not drawn as areas yet.
  - Deciding which face pages "carry a design" (`saveDesignedFaces`) is host logic I have not written; the page only calls the action. **2026-12-06:** removed with Save Designed Faces (owner's request); nothing calls `saveDesignedFaces` now.
  - The Help button opens the article 'shape-builder', which does not exist yet; help articles were out of scope.
  - The line under the total still shows the builder's own price book name ("DeepCarve pricing"), not the `priceBook` value the host returns.
## sb-host
- The Shape Builder folder is a text SettingDef: SettingDef has no Kind field, so the default is written as text to make the Settings page show a text box. Should a FolderDef {Key "paths.shapebuilder", Sub "Shape Builder", Group "Shapes"} be added to ToolPaths.Folders in ToolKit.cs (not my file) to get a real folder picker?
- shapebuilder.unit is a text box ("in" or "ft") because SettingDef has no choice kind. Is that acceptable, or should SettingsBridge gain an Options list?
- Can the add-on get the DeepCarve user role (for hello.admin)? For now the Admin tools are always hidden.
- Who confirms the for-line-item query parameter names, the answer fields, and the Price Matrix address on beta?
- Saving sendQuote's handoff JSON into the order folder (Shape Builder\Quote <date>.json) as well as the note: keep it? **Resolved 2026-12-05:** sendQuote (Send to DeepCarve) was removed from the add-on in the cleanup round, because the page no longer calls it.
- Deleted designs go to the Recycle Bin, or to <collection>\Deleted when the folder has no Recycle Bin (network shares). Is that OK? **2026-12-06:** saved designs are gone from the page (Save This Piece and Saved Pieces were taken out); deleting shapes and lists works the same way.
- Should the first-time float and resize be retried on each new workspace? Today it runs once per PC (setting shapebuilder.placed). **2026-12-06:** while the docker floats it is now also made large while a stone is built and small after Put in CorelDRAW (Bridge 3.13); a docked docker is never resized.
unfinished:
  - The pricing query parameters (item_type_id, itemTypeId, item_type) and the field names of the for-line-item answers are guesses. Until they are confirmed against the beta API, most lines will probably come back as Request for Quote; the code never makes up a figure. The matching is in SbPricing.RateOf, RowName and ItemQuery.
  - The Price Matrix address is not confirmed: /api/pricing/price-matrix, /api/pricing/matrix and /api/price-matrix are tried in turn, and only a 404 moves to the next.
  - There is no quote write call in DeepCarve yet, so sendQuote always answers "note" (an order note), never "quote". **Resolved 2026-12-05:** sendQuote (Send to DeepCarve) was removed from the add-on in the cleanup round, because the page no longer calls it.
  - hello always answers admin:false: the DeepCarve role is not available to the add-on (AccountInfo has only Name and Email), so the page's Admin tools stay hidden.
  - Areas (wings, zones, recesses, surface extras) are not drawn. The bridge doc allows skipping them.
  - Floating the docker uses late-bound FrameWork calls (FrameWindows, ViewHosts, Views, CreateFrameWindowForView) that have not been tested in CorelDRAW 2026. If they fail, the docker opens docked and the reason is logged.
  - UserUI.xslt is applied only once per workspace, so a workspace that already exists will not get the new Window > Dockers entry. The DeepCarve menu entry and the toolbar tool still open the docker.
  - The order's line number and family name: line is always null, and family is filled only when DeepCarve answers within 3 s while signed in.
  - Nothing has been run inside CorelDRAW; only the build check passed.
## panels
- Default proportion ranges (percent of the panel's inside size): family name 60â€“88% wide and 35â€“75% tall; names and dates 50â€“88% wide and 45â€“85% tall. Do these match what the shop considers crowded or lost?
- When a panel has no kind mark, one line of lettering is treated as a family-name panel and more lines as names and dates. Is that right, or should panels always be marked by hand?
- Fit panel to names margins default to 1 in at each end and 0.5 in top and bottom, shared by both panel kinds (the proportion ranges then widen or narrow them). Should family-name panels have their own margins?
- Swap polish and frost leaves the lines around the panel (the hard line and the outer frost band) as they are. Should the outer frost band swap with the panel?
- When nothing is selected, 'Check panel proportions' checks the whole page without asking, because it only reads the drawing. Is that OK?
unfinished:
  - Not tried in a running CorelDRAW (no CorelDRAW was touched). Worth checking by hand: stretch a built panel, check that one Ctrl+Z / Ctrl+Y does what you expect, and see how SetSizeEx and the rectangle radius properties behave.
  - Redo (Ctrl+Y) of a stretch fixes the lines again as a new undo step, which clears the redo history. The result is right, but there is no undo/redo detection like Pieces has.
  - Lines inside a group are not remade after a stretch (only their outline width is restored). Fit panel to names refuses built panels inside a group.
  - Lettering turned to curves without an engraving tag is not seen by the check, fit or swap.
  - The 'Check panel proportions' tool checks the whole page without asking when nothing is selected. It only reads the drawing and changes the selection.
  - No buttons were added to the Panels tab of the DeepCarve Tools docker (ui\tools\panels.js); the new tools are on the Panels drop-down and DeepCarve menu only.
  - ToolKit.cs's list of tags needs the new tag names added; that file is not mine (names under Entry points).
  - No help article written (the integrator does that).
## lettering
- Shop minimum letter heights per cut type are my guesses: Skin cut 0.375, U sunk 0.5, V sunk 0.75, Sandblast sunk 0.5, Dusted letter in polish 0.375, Polish letter in panel 0.5, outline letters 1.0, Double outline 1.5, Polished edge / Frost edge / Polished inlaid 1.0, anything else 0.375 in. Please correct.
- Letter count: spaces, commas and periods are off by default; every other mark (- & ' digits) counts. Is that how the shop prices lettering?
- The per-font smallest sizes in ui\data\font-minimums.json are guesses (Vermarco/Elbreco 0.375, Old English/Lombardic/Uncial/Script 0.75, shadow/art/outline 1.0, broad/triple outline 1.5). Size-range fonts use the low end of their range.
- Lot number defaults: font MLC Commercial Gothic SS, 0.375 in tall, 0.5 in from the edges, bottom right, aligned toward the corner, no paint (shown in the lettering gray). Right choices?
- The font-mix limit counts the size, Outlined, Shadow and Bold versions of one MLC design as one family. Should they count separately?
- Cut-type advisor: granite with a Polish-picture brightness under 33% counts as dark and over 58% as light, falling back to the name (black, jet, gray, barre, ...). The advisor only warns on light granite for cuts that read light, so medium granites like reds get no warning. OK?
- The four questions in docs\Font_Sets_For_Review.md: one Vermarco version for every set, the dates font, keeping the script and sans sets, and the size-range rule.
unfinished:
  - Not tried in a running CorelDRAW (not allowed): text-run reading (EnumRanges), glyph measuring, panel detection, preset recoloring and lot number placement all still need a real test.
  - Help articles for the new tools (left to the integrator).
  - Neither preflight hook is wired up yet: ProofPreflight.Check should add LetteringCheck.Check(shapes, forPlot), and ProofInfoBar can show LetteringCount.Summary(doc, page). Both files belong to other owners, so I did not edit them.
  - EngravingTypes.IsOutline does not know the new outline presets (Double outline, Polished edge, Frost edge, Polished inlaid). So the existing 'Edit outline letter words' and 'Clear engraving type' treat them as ordinary tagged groups: Clear only removes the tag and leaves the band. Running the preset again does rebuild them. Fix: the EngravingTypes owner adds these names to IsOutline / BuiltIn.
  - The text settings (lot number font, corner, alignment, paint) show as text boxes only because default text values are saved to tools.json when the catalog loads. After 'Reset' on one of them, the Settings page shows a number box until CorelDRAW restarts. Fix: give SettingDef the fields Kind, Options and DefaultText (SettingsBridge already reads them by reflection), then declare those four settings as choice/text.
  - Lettering in curves is not measured, counted or font-checked (only live text).
## paints
- Piece names: Granite per piece reads a role tag called 'DeepCarvePieceRole' first. That name was my guess; the agent building named piece types should write that tag, or FillsPerPiece.RoleTag should be changed to whatever tag they use. Without it, pieces are named from the stone shape builder part, the Object Manager name, or where they sit (Base, Die, Top piece).
- A finish swatch replaces the shape's fill. It keeps the shape's granite tag inside its own tag, so the granite tools leave it alone until the swatch is taken off. Whole granite pieces are skipped, so they don't stop being pieces. Is it OK that rock pitch and frost faces must be drawn as their own shapes?
- Metallic paints (Silver, Gold, SF 80 Gold, Bronze) are listed as engraving type 'Lithichrome paint', and the paint name is shown in PaintsIn. Should they be a separate type, such as 'Metallic paint'?
- Leaf is a 45Â° linear gradient, not conical, because it reads better across lettering. Please review how it looks on proofs.
- The etching preview is drawn on a black panel even when the stone is light; in that case the tool only warns. Should a light stone automatically get a black granite insert instead?
- The 'Too light to etch above' default is 35% lightness, measured from the granite's Polish picture. Please confirm it against real stones.
unfinished:
  - Nothing was tried in a running CorelDRAW. These calls are untested: the leaf gradient stops (FountainColors.Add), uniform transparency on duplicated groups (it falls back to each part), ExportBitmap of the selected photo, Layer.Import of the etching picture, and whether CorelDRAW opens the XML palette file.
  - The overall build fails only on another agent's file, ShapeBuilder\ShapeBuilderTools.cs ('ShapeBuilderDocker' and 'SbGranites' not found). My files compile.
  - The proof info bar does not yet call FillsPerPiece.Lines/Mixed, EngravingTypes.PaintsIn or FillsFinishes.In. ProofInfoBar.cs is not mine, so the integrator needs to wire these in. Plain paint type names already show through EngravingTypes.In.
  - The paints and finish swatches are not shown as swatches in the DeepCarve Tools docker's Granite tab, because ui\tools\fills.js and FillsPanel.cs are not mine. FillsFinishes.EnsureAll() and FillsPaints.All are ready for that.
  - No help articles and no Dev-notes entry were written; the integrator does both.
## shapes
- I added five piece types beyond the owner's list: Column (also used for pilasters), Canopy, Buttress, Bench leg and Sundial dial. Should these be kept or renamed?
- Stacking levels: sub-base 0, first/second/third base 1â€“3, plinth and pedestal 4, tablet/screen/wings/post/vase/ledger/slant/bevel/flat marker/column/buttress/bench leg 5, cap/bench/canopy 6, dial 7. Band and Insert are not stacked. Is this the right order?
- Fills chosen: carved molding parts are K100 (cut) and raised parts K30 (polish). Ogee/scotia shading and the flutes on round columns are proof-only and never plotted; flutes on pilasters are K100 cuts. New pieces are K30 so the Granite tools can fill them. Should any of that change?
- The 3-D view defaults to true isometric, which slants the front face. The other choice keeps the front face true (oblique). Which should be the default?
- Band defaults: centered on, follow the top shape on, mirror the left half off, inset 1 in, gap 0, section box 3 x 1.5 in. One-way bands leave the leftover space at the right end. Is that right?
- The note wording, typical sizes and dowel/pin sizes in the vase, bench, cremation bench and sundial notes are my own defaults (e.g. a 1/2" drain hole, 3/8" x 3" dowels). The shop should check them.
unfinished:
  - Nothing has been tried in a running CorelDRAW. Calls to check there: GetPointPositionAt with a 0-to-1 offset across a whole sub-path, ShapeRange.Duplicate + Group + Flip + RotateEx in the band builder, Fill.CopyAssign plus uniform transparency on the 3-D faces, and the even-odd fill used to make holes in combined curves.
  - The 3-D view draws only each piece's outline: lettering and art on the front face are not carried into it.
  - Moldings run all the way around a sharp-cornered panel round the corners slightly. On an open line, egg-and-dart has a dart at the start and none at the end.
  - "Setting notes" is not in PlotDraw.NonArtLayers. Its shapes are kept off plots by their DeepCarvePlot="omit" tags; the owner of PlotDraw may want to add the layer name so the plot panel does not list them.
  - No help articles or docs\tools notes were written (the integrator's job). Suggested topics: piece types, band builder, borders and moldings, columns, vases and benches, 3-D view, inserts.
  - Granite on inserts and on the new pieces is put on with the existing Granite tools; there is no per-piece granite picker here.
## checks
- The many-revisions flag counts revised proofs after the first one (proofs minus 1) and flags at 4 or more by default, so it shows on the fifth proof. Should it count every proof instead?
- The layout defaults are a first guess: crowded above 60%, sparse below 10%, family name 6-25% of the face height with its middle at 50-90% of the height, side margin 1.5 in, top/bottom margin 1 in, off center 0.75 in, left/right difference 35%. Please review them.
- The layout check runs before every proof by default and only warns; the proof can still be saved. Is that right?
- The letter count on the info bar is off by default, because the proof goes to the customer. Should it be on?
- Pieces are named from a role tag, then the Shape Builder part (Die becomes Tablet), then the shape's name, then where it sits (Base / Tablet / Piece). Should these names come from the pieces agent's role list once that exists?
- The info bar now prints the order's line-item sizes as W x T x H (before it was W x H x T), to match the new per-piece sizes. Is that the order the shop wants?
- The lettering agent's letter count only covers live text; text that has been turned into curves is not counted. Is that acceptable, or should those letters be counted another way?
unfinished:
  - The full build check does not pass yet; the only error is in ShapeBuilder/ShapeBuilderTools.cs (another agent's file). My files compile.
  - Nothing has been tried in a running CorelDRAW: the speed of IsOnShape sampling, the layout numbers on real stones and the info bar layout are not checked.
  - Piece thickness only appears once the pieces or Shape Builder agents write it. Keys read: DeepCarvePiece JSON {thickness, role}, DeepCarveThickness tag (inches), or Shape Builder settings dieThickness / baseThickness / vaseThickness / thickness.
  - No help article (left to the integrator); app.css not touched (the existing status/dot and tt-entries styles are reused).
  - The browser preview's mockTimer has no rounds data, so the per-round list does not show in the preview.
## fonts
- I read 'same family already present system-wide' as the same full font name (family plus style, for example 'MLC Modern Roman SKS Regular') registered for the whole machine, or the same file name and size in C:\Windows\Fonts. Matching on family name alone would wrongly skip the other styles of a family once one style is installed. Is that what you meant?
- The font checkbox is on by default. If the add-on copy fails (for example, administrator rights are refused), setup stops before the fonts, just as it already does for the workspace and shortcuts. Should fonts install anyway in that case, since they don't need admin rights?
- The fonts and license papers also end up in Program Files\...\Addons\DeepCarve\Fonts\MLC, because the whole add-on folder is copied there. Is that OK, or should the fonts live only in the setup payload?
- If make-setup.ps1 finds no MLC folder, it warns and builds a setup without fonts instead of failing. Should a missing font folder stop the build instead?
unfinished:
  - make-setup.ps1 has not been run end to end. The main session needs to run it, then check that dist\DeepCarve\Fonts\MLC holds 91 files and that DeepCarveSetup.exe shows the font checkbox as on.
  - The font install has not been tried on a real PC (I avoided writing to this user's registry and fonts folder). Before release, run the built setup once on a test PC or user account and check the 'Fonts: X installed, Y already on this PC' line and that the fonts appear in CorelDRAW.
  - README.md (not mine) could get one line about Fonts\MLC and docs\Fonts.md; that is left to the integrator.
## integrator
- Shape Builder: is it right to remove the Unit Price / Piece Price box (manual and per-piece items), since DeepCarve now prices every piece?
- Shape Builder: shape surcharges (Gothic top, hearts, Latin cross) are sent to DeepCarve in each price line's 'shape' field. Does DeepCarve have rates for them?
- Shape Builder: a stone made with the old Shapes tab (or converted from MemorialDESIGNER) opens as a tablet, and only its die is replaced. Its base and vases must be made as separate pieces. Is that acceptable?
- Shape Builder: the Admin tools follow the Settings switch 'Shape Builder admin tools' (per PC) until DeepCarve reports the user's role. Can the add-on get the DeepCarve role (owner/admin), and who else should see Admin?
- Shape Builder item types: please confirm the unmapped ones in docs\ShapeBuilder_ItemType_Mapping.md. The proposals are Bench Legsâ†’Bench Leg, Vaseâ†’Granite Vase, Footstoneâ†’Flat Marker or Flush, Bench Pedestal/Ledger/Cross/Coping/Pedestal/Columbariumâ†’unknown, and Customâ†’Request for Quote. Also, are 'Bevel Marker' and 'Flat Marker' the same as Bevel and Flush?
- Shape Builder: until a DeepCarve quote-write call exists, Send to DeepCarve posts an order note. Is a note OK for now? Should the handoff JSON also be kept in <order folder>\Shape Builder\Quote <date>.json? **Resolved 2026-12-05:** sendQuote (Send to DeepCarve) was removed from the add-on in the cleanup round, because the page no longer calls it.
- Shape Builder: who confirms, on beta, the for-line-item query parameter names, the answer fields and the Price Matrix address? Until then most lines will show Request for Quote.
- Shape Builder: deleted designs go to the Recycle Bin, or to <collection>\Deleted on network shares. Is that OK? **2026-12-06:** saved designs are gone from the page (Save This Piece and Saved Pieces were taken out); deleting shapes and lists works the same way. Should the first-time float and resize be retried on each new workspace (today it runs once per PC)?
- Shape Builder folder setting: keep it as a text box, or add a FolderDef (paths.shapebuilder) for a real folder picker?
- Old stone shape builder (die, base and vases from the old Shapes tab): its panel is no longer reachable now that the tab is gone. The Shape Builder covers new stones. Should the old builder get a drop-down entry until the Shape Builder covers bases and vases on one stone?
- Panels: are the default proportion ranges right? Family name 60â€“88% wide and 35â€“75% tall; names and dates 50â€“88% wide and 45â€“85% tall.
- Panels: an unmarked panel with one line counts as a family-name panel and more lines as names and dates. Is that right, or should panels always be marked by hand?
- Panels: Fit panel to names margins are 1 in at each end and 0.5 in top and bottom for both kinds. Should family-name panels have their own? Should the outer frost band swap with the panel in Swap polish and frost?
- Lettering: the shop minimum letter heights per cut type are guesses. They are skin cut 0.375, U sunk 0.5, V sunk 0.75, sandblast sunk 0.5, dusted letter in polish 0.375, polish letter in panel 0.5, outline letters 1.0, double outline 1.5, polished edge, frost edge and polished inlaid 1.0, and anything else 0.375 in. Please correct them, and also the per-font minimums in ui\data\font-minimums.json (size-range fonts use the low end).
- Lettering: letter count leaves out spaces, commas and periods by default; every other mark counts. Is that how the shop prices lettering? Text already turned into curves is not counted. Is that acceptable?
- Lettering: lot number defaults are MLC Commercial Gothic SS, 0.375 in tall, 0.5 in from the edges, bottom right, toward the corner, no paint. Right?
- Lettering: the font-mix limit counts sizes, Outlined, Shadow and Bold versions of one MLC design as one family. Should they count separately?
- Lettering: the cut-type advisor treats a Polish-picture brightness under 33% as dark and over 58% as light, so medium granites like reds get no warning. OK? Please also see the four questions in docs\Font_Sets_For_Review.md.
- Lettering: the new outline presets (Double outline, Polished edge, Frost edge, Polished inlaid) are not treated as outline letters by Edit outline letter words or Clear engraving type: Clear removes only the tag and leaves the band. Should EngravingTypes.IsOutline include them? This changes what Set engraving type does with those types, so it was left as is.
- Paints: Granite per piece reads the DeepCarvePieceRole tag that Set piece type writes. Is it OK that rock pitch and frost faces must be drawn as their own shapes for a finish swatch?
- Paints: the metallic paints are listed as 'Lithichrome paint'. Should they be a separate 'Metallic paint' type? Leaf is a 45Â° linear gradient; please review it on a proof.
- Paints: the etched panel preview is always black, even on light stone (it only warns). Should a light stone automatically get a black granite insert? Please confirm the 'Too light to etch above' default of 35%.
- Shapes: keep or rename the five extra piece types (Column, Canopy, Buttress, Bench leg, Sundial dial)? Is the stacking order right? It is sub-base 0, bases 1â€“3, plinth and pedestal 4, tablet and most others 5, cap, bench and canopy 6, dial 7.
- Shapes: carved molding parts are K100 and raised parts K30, and ogee/scotia shading and round-column flutes are proof only. Is that right? Should the isometric view default to true isometric or front-true oblique? Are the band defaults right (centered, follow the top, no mirror, inset 1 in, gap 0, box 3 x 1.5 in)? Please also check the note wording and the dowel/drain sizes in the vase, bench, cremation bench and sundial notes.
- Checks: the many-revisions flag counts proofs after the first and flags at 4 by default, so it first shows on the fifth proof. Should it count every proof instead?
- Checks: the layout defaults are a first guess. Crowded is above 60%, sparse below 10%, the family name 6â€“25% of the face height with its middle at 50â€“90%, side margin 1.5 in, top and bottom margin 1 in, off center 0.75 in, left/right difference 35%. Should the layout check run before every proof and only warn?
- Checks: the letter count on the info bar is off by default (the proof goes to the customer). Should it be on? The info bar now prints sizes as W x T x H, both for order lines and measured pieces. Is that the order the shop wants?
- Fonts: a font is skipped when its full name (family plus style) is already registered for the machine, or the same file is already on the PC. Is that what you meant by 'already installed'? Should fonts also live in Program Files\...\Addons\DeepCarve\Fonts\MLC, and should a missing MLC folder stop the setup build instead of only warning?
