# Afternoon and evening, 2026-12-07: Request Quote, Starburst, size typing

## Round 11 (overnight 2026-12-08)

Owner's answers: docs\OwnerAnswers-2026-12-07.md, "2026-12-08 night, answers to \"what next\"". Built while the owner
slept, without questions; code only: the add-on was not tried in CorelDRAW or against a DeepCarve site (the beta
checks below were made on beta's own pages, not from the add-on in CorelDRAW).

**Also tonight:** the beta checks (answer 1) are in **docs\Beta-2026-12-08.md**; the plan for templates of monuments and
emblems and how they work with the library (answer 9, "if inclined") is in **docs\Templates-Plan.md**. The owner's short
morning note is **docs\Morning-2026-12-08.md**.

### Final check (in short)
- Answer by answer: 1 beta checks, done (docs\Beta-2026-12-08.md); 2 pictures, batch pic; 3 linked face pages, nothing
  to build (the owner says it works); 4 My buttons and dates, batch btn; 5 sandblast and etching on the quote, batch
  price; 6 lettering styles, batch style; 7 Shape Builder Admin, nothing to build (the owner checks every category);
  8 Settings cleanup and the window list, batch set and set-fix (docs\DeepCarve-Window-Menus.md); 9 panels, emblems and
  library later, plan only (docs\Templates-Plan.md). Then one review batch (below) for all of them.
- **Build check r11-final:** check build OK; DeepCarve Files and Setup build OK; self-tests OK; window page OK; shape
  builder ids OK; 3D Proof page OK; workspace script OK (7 of 7).
- node --check: ui\app.js, ui\preview-mock.js, ui\settings-layout.js, ui\settings.js, ui\tools\lettering.js all OK.
  ui\help\index.json is valid JSON.
- tools\make-setup.ps1 (built, not installed): "Made ...\dist\DeepCarveSetup.exe with 270 add-on files". The new help
  page my-buttons.md and the changed ui files are in dist\DeepCarve; the new C# files are inside DeepCarve.dll.
- Docs mended in the final check: docs\Later.md now lists the beta findings (change request refused with 409
  PRICING_CHANGED, keep sending off; no-contact quotes cannot be edited on DeepCarve's screen; the true new version call;
  a proof upload does not set Design uploaded). Backups: round11-backup\final.

### Batch review: fixes from the three Round 11 reviews (2026-12-08)
Three reviews (code, owner intent, UI and docs) were checked against the code. What held up was fixed; two points are
left as questions for the owner. Backups: round11-backup\review.

**Fixed in code.**
- **Make ceramic files** (Proofs\PictureService.cs, `SaveMadeAsync`): when one file cannot be saved (for example the
  print PDF, with the order's picture folder locked), the other (the PNG proof) is still saved and uploaded; every
  problem is said; the temp files are still deleted.
- **Sandblast square inches** (ShapeBuilder\SbArt.cs, new `SandblastWords`): every piece with sandblast designs gets a
  sentence in the Request Quote message with the square inches on the front (included) and on other faces, so the front
  figure is never thrown away. Still nothing is sent to DeepCarve for the front: DeepCarve's quote has no field we know
  of for a note, and adding one to a production quote without trying it is not safe (question below).
- **Custom etching** (SbArt.cs): now sent as the **number** of custom etchings (one per marked etching) on Laser Etching
  - Custom Scene, a per-scene service; the square inches are in the message ("1 custom etching, 120 sq in"). Before, a
  10 x 12 in etching went on as 120 custom scenes, which would have been 120 times the scene price once DeepCarve gives
  it one. Because each marked shape is now one etching, Mark for the quote also asks for a custom etching made of
  loose shapes to be grouped first, as for corner etchings and scenes.
- **Names and dates text on selected text** (Tools\Lettering\LetteringRoleTools.cs, `Restyle`): now also writes the
  dates it finds in this PC's date format (owner answer 4: it "recognizes typed dates and changes the format"), in the
  same undo step as the fonts, and lists every date changed. Text placed by Place inscription keeps the order's date
  format (Format dates still changes it when asked). Before, only new lettering got its dates rewritten.
- **CorelDRAW's Bevel effect in a style sample** (Tools\Lettering\LetteringStyleTools.cs, LetteringStyle.cs): no longer
  turned quietly into the add-on's chisel bevel. Save now asks, only when the sample has that effect: **Leave the bevel
  out** (first) or **Use the shop's Chisel bevel** (0.03 in, 45 degrees) in its place; the note says which. A Chisel
  bevel (Effects) on the sample is read as before (it is an extrude the add-on can read).
- **Apply lettering style again** on a styled group that cannot take the new outline (no area to outline): the message
  now says the old outline was taken off and that Ctrl+Z puts it back (it said only "left without the outline").
- **Check for merged letters**: a saved drawing stays marked as saved after the check (it only reads). The empty undo
  entry stays (it comes from the temporary copy).
- DateText.cs comment: the owner gave three formats (OCTOBER 08, 2026; OCT. 8, 2026; year only), not five.
- Self-tests: SbArtSelfTest (custom etching count and words, the sandblast sentence, front only, custom counted per
  shape), LetteringStyleSelfTest (the bevel choice both ways, a read bevel never changed).

**Fixed in docs and help.** The three-dots character in batch set-fix below is now written as the escape's text. The
quote settings are named in their real place (Stones > Quote: sandblast and etching) everywhere; the Date format
setting in its real place (Lettering, group *Family name, names, dates and epitaph*, under Dates) with "except 2026,
year only"; "3 of 6 chosen"; lettering style choice 3 (outward by default, a sample's inward layer kept on top) and
choice 5 (the bevel question); custom etching and sandblast lines in batch price; help: Shape Builder, Panels, My
buttons and dates, Lettering tools. Change log: one line added, &rsaquo; used, the settings sentence mended, the Touches
list without repeats and with the two docs.

**Not changed, for the owner (also in docs\Later.md).**
1. **Etching BMP dots.** Make etching BMP makes its own dot pattern (Floyd-Steinberg) from CorelDRAW's gray picture.
   CorelDRAW can also write a 1-bit BMP itself, and the etching itself is made from the PhotoGrave copy, so the proof
   dots can differ from both. Not switched tonight: CorelDRAW's own 1-bit export could not be tried (no CorelDRAW runs
   in these batches) and would not match PhotoGrave either. Question: should the Etching proof BMP be (a) as now,
   (b) CorelDRAW's own 1-bit export, or (c) the PhotoGrave design copy brought in by hand?
2. **My buttons limit.** At most 6 buttons (3 picks after the three text buttons). Question: is 6 enough, or should the
   limit follow the width of the toolbar row on your screen?
3. **Sandblast square inches to DeepCarve.** Where should DeepCarve get them: a per-square-inch service (then type its
   name in Settings), or a note on the quote (needs DeepCarve's field for it)? Today they are in the add-on's message only.

**Build check r11-review:** all 7 OK lines. No new file ships with the add-on.

**To try in CorelDRAW.**
1. Make ceramic files with the order's picture folder read-only: the message names the problem; unlock it and try again.
2. Mark a 10 x 12 in custom etching and a front sandblast design; Request Quote on beta: Laser Etching - Custom Scene at
   quantity 1 with "1 custom etching, 120 sq in", and "Sandblast design: ... sq in on the front (included)".
3. Type "JOHN SMITH" and "10-8-26" with the Text tool, select it, Names and dates text: the date reads OCTOBER 08, 2026
   (or this PC's format), the note lists it, one Ctrl+Z puts fonts and date back.
4. Save lettering style from a sample with CorelDRAW's Bevel effect: the save window asks about the bevel.

### Batch pic: ceramic and etching pictures (answer 2)
**What was built.**
- The one slot table (`PictureSlots.Table`, src\DeepCarveForCorel\Proofs\PictureService.cs) now also says what each slot
  gets: Ceramic Original = the photo; Production Ceramic (186) = the print file, the cropped photo masked by a vector
  shape, as a PDF; Ceramic Design (194) = a light PNG of it. Etching Original = the color picture; Etching (167, the
  etching proof) = the black-and-white BMP; Production Etching (185) = the processed copy from PhotoGrave. The ids and
  names did not change, so pictures saved before read and upload as before. Production Ceramic is the only slot that
  also takes a PDF.
- DeepCarve Orders docker, on the order, a new **Selection** row under + Add picture (not in DeepCarve Files, which has no
  CorelDRAW): **Make ceramic files**, **Make etching BMP** and the BMP resolution (150, 200, 300, 400, 600 dpi; 300 unless
  changed; remembered on this PC). New file src\DeepCarveForCorel\Proofs\PictureMake.cs.
  - Make ceramic files: a PDF of just the selection (text as curves, photos finer than 300 dpi brought down to 300 dpi)
    and a PNG (at most 150 dpi and 1600 px, see-through around the shape). Saved as `<order> Ceramic Production.pdf` and
    `<order> Ceramic Proof.png` in the order's pictures folder (numbered when taken), then uploaded into 186 and 194.
  - Make etching BMP: CorelDRAW draws the selection in grays on white at the chosen resolution; the add-on turns the
    grays into black and white dots (Floyd-Steinberg error diffusion) and writes a 1-bit BMP, `<order> Etching Proof.bmp`,
    uploaded into 167.
  - Both: selection only; nothing is drawn, moved or reselected, so there is no undo step; the drawing's PDF settings
    are put back and its "changed" mark is kept; not design time; a refused upload is "Saved here only" with Upload.
- The picture question's "Which kind?" ? says what each kind is for Ceramic and Etching (the line under it was left as
  before after review: it could say "as a PDF" for a JPG).
- Self-tests (PictureSelfTest): the slot words, PDF only for Production Ceramic, numbered PDF names, the made files
  saved/uploaded to 186/194/167 and their temp folder deleted, the BMP (header, 1 bit, 300 dpi, pixels where they belong,
  read back by Windows), the resolution limits, and an old pictures.json read as before.

**Choices made without the owner.**
1. The BMP's black and white come from error diffusion (dots), not a plain cut at middle gray, so photo shading shows.
   CorelDRAW only draws the grays; if PhotoGrave or the site wants CorelDRAW's own 1-bit export or a plain cut, say so.
2. Black stays black and white stays white in the BMP (not turned around for dark granite).
3. Etching BMP resolution: 300 dpi by default; the list offers 150 to 600; the add-on keeps 100 to 1200 dpi and at most
   8000 pixels on the long side (lowered from 12000 after review, for memory; a lower resolution is used and the
   message says why).
4. Ceramic PDF: photos finer than 300 dpi are brought down to 300 dpi to keep the file under DeepCarve's 25 MB; the
   PDF's picture compression is the drawing's own PDF setting (not changed).
5. Ceramic PNG proof: 150 dpi, at most 1600 px long side, see-through outside the shape.
6. With no PowerClip holding a picture in the selection, Make ceramic files still makes the files from the picture's
   own edges and says so (a picture cropped with the Shape tool cannot be told apart from an uncropped one). With no
   picture at all it stops and says how to place the photo in a shape.
7. Make ceramic files and Make etching BMP are in the DeepCarve Orders docker only; the PhotoGrave copy and a ready-made PDF
   are not made there: the PhotoGrave copy goes in with + Add picture (Etching, Production). + Add picture still takes
   pictures only (a PDF cannot be added by hand yet).

**To try in CorelDRAW.**
1. Open an order's drawing; place a photo inside an oval (PowerClip); select the oval; Make ceramic files. Check the
   PDF shows only the oval with the photo (no other artwork), the PNG looks right, both are listed under Pictures,
   and Ctrl+Z does nothing new (the drawing was not changed; the "changed" star is as before).
2. Make ceramic files with nothing selected, and with only a rectangle selected: plain messages, nothing saved.
3. Select an etching picture; pick 300 dpi; Make etching BMP. Open the BMP: black and white only, the right size.
   Try 600 dpi on a large selection: the message says the resolution used.
4. Signed in on beta only (production writes need the owner's OK): see whether DeepCarve takes the PDF (186), PNG
   (194) and BMP (167); a refusal must show "Saved here only" with Upload.
5. Add a PhotoGrave copy with + Add picture as Etching, Production.
6. Run each twice: the second files are numbered (2), nothing replaced.
7. Open the ceramic PDF in a PDF reader and check its page size: it should be the size of the shape. If it is the
   size of the drawing's page with the oval on it, tell us (the PDF page then needs to be set to the selection).
8. With order A open in the docker and order B's drawing in front, press either button: a message says to open order
   A's drawing first, nothing saved. Start a DeepCarve tool that waits for clicks, then press a button: the "busy"
   message, nothing made.
9. Make etching BMP on a large selection (for example 36 in long at 300 dpi): CorelDRAW stays usable while the dots are
   made, and the message says the resolution was lowered to keep 8000 pixels on the long side.

**After review (fixes, 2026-12-08).** Both buttons now refuse another order's drawing in front (as Place inscription
does) and a DeepCarve tool still waiting with its undo step open. The etching BMP is made in two parts: CorelDRAW writes
the grays (autosave held), then the dots and BMP are made off CorelDRAW's thread, a band of rows at a time with two rows
of error (no picture-sized float buffer); the long side is kept to 8000 px. The resolution message says when the size
lowered it. Each PDF setting is put back in its own try. The line under the picture question no longer adds the slot
description; the help says the buttons are in the DeepCarve Orders docker only. Not changed in code: the PDF page size
(cannot be checked without CorelDRAW; step 7 above).

### Batch price: sandblast and etching on the quote (answer 5)
**Source.** The services price menu as read (GET only) on 2026-12-08 by the site agent (scratchpad r11-prices.md). No
service has a per-face setting or a per-square-inch basis. Etching: 146 Laser Etching - Corner Artwork ($300 per
instance), 147 Custom Corner and 148 Custom Scene ($0 per instance), 149 Full Scene (30" or Less) $550 and 150 Full Scene
(32" or More) $750 (per piece), 151 Photo Portrait. Sandblast: 97 Sandblast (Peerless, square foot), 163-166 Sandblast
corner artwork / full scene (per instance). Finishing "Etched" (Polish) and "Sandblast Design" (Dusted), $0, production
only. Service ids differ between sites, so everything is found by name, never by id.

**What was built.**
- New `ShapeBuilder\SbArt.cs`: the tool **Mark for the quote** (Panels > Special panels; one undo step) puts the shape
  tag `DeepCarveQuoteArt` on the selected shapes: `sandblast`, `etch-corner`, `etch-scene`, `etch-custom`, or takes it off.
- `SbServices.Find` (already read at the Request Quote press, read only) now also collects the marked shapes on each face
  page: piece, face (page key after the dot), kind, bounding box. An etched portrait panel (FillsEtch) with no mark is
  collected as unmarked (said, not sent).
- `SbQuote.ServicesAsync` reads the services list for a piece that has marks, then `SbArt.Put` adds one service row per
  need after the Starburst rows (same plan: signatures, Keep / Replace, DeepCarve's price in the note):
  sandblast on faces other than the front = square inches (sum of width x height); corner etchings = count; premade
  scenes = count, small or large by the longer side (31" limit, Settings); custom etching = square inches (count since
  batch review). Totals -1 on
  the price check; DeepCarve's 409 answer prices them. Only per piece / per instance services are used (rate x quantity);
  square or linear foot is refused with words. Two kinds set to the same name add up.
- `SbQuote.FinishingAsync` adds DeepCarve's $0 "Etched" / "Sandblast Design" finishing for a piece with marks, only when
  the piece's finish-rates list has the group (so nothing is said on beta, which has neither).
- `SbServices.Rows` now gives each row's own quantity (was always 1).
- Settings (Stones > Quote: sandblast and etching, its own group since batch set): the five service names, the scene size limit, the $0
  finishing switch. Help: ui\help\shape-builder.md, Request Quote.
- Self-tests: `SbArtSelfTest` (run from SbQuoteSelfTest): fronts per item type, needs, rows and ids, the Starburst row
  kept first, signatures and own rows, the price in the note, refusals, unread lists, unmarked panels, the markers.

**Choices made without the owner.**
- Front-face sandblast sends no line at all (no $0 included line): nothing in the services menu needs one.
- The sandblast extra-face service name is a placeholder ("Sandblast - Additional Face"): DeepCarve has no service that
  takes square inches. So today extra-face sandblast is left off the quote with a plain sentence. Not mapped to 97
  "Sandblast" (square foot prices the piece's own size, and it is another supplier's).
- Custom etching goes to 148 "Laser Etching - Custom Scene" ($0 today) with square inches as the quantity. (Changed in
  batch review: the count, one per etching, with the square inches in the message.)
- Premade scene small or large by the scene's longer side, 31" limit (between the site's 30" and 32").
- The front (included) face: Tablet front and wings, Slant face, the top of Bevel, Flush, Pet Marker and VA Marker. A
  face page whose face cannot be told is not billed and is said.
- Sizes are bounding boxes; only marked shapes count (no guessing which shapes are designs); marks inside a PowerClip
  are not counted (said in the note since the review).
- The marker finishing has no sides (all six false), the same shape as Dowel Hole or Spot Joint already sent.

**After review (price-fix).**
- Mark for the quote refuses more than one top-level shape as a corner etching or premade scene ("group the design
  first"): each marked shape counts as one, so 5 loose shapes would have been 5 corner etchings. Chosen over grouping for
  the user, so the tool never changes the drawing's structure. Measured kinds (sandblast, custom) still take many shapes
  (custom etching is counted per shape since batch review, so it now asks for grouping too).
- Mark for the quote refuses off a stone's face page (no SbLinks mark with a stone, or a linked copy page).
- Marks and etched panels inside a PowerClip, or hidden, are not counted and the note says so (`SbArt.Skipped`).
- `SbServices.TakeOwn`: a sandblast or etching row (not a service fill) is the add-on's own only at the quantity sent
  (within 0.01); a number changed on the site is asked about, as Starburst at 1. Starburst keeps its old rules.
- `SbQuote.KeepExtras`: with Keep, a site row of the same sandblast or etching service with a larger number is kept and
  said ("check it is not billed twice"); the same or smaller is left off. Starburst unchanged. "(Starburst)" taken out
  of the "same service" sentence.
- The unmarked-panel note says "Panels > Special panels"; help and change log name the placeholder service and the
  Settings path (Stones > Quote: sandblast and etching, since batch set); Panels help and docs\tools\panels.md list the tool.

**To try in CorelDRAW.** Import faces of a tablet, mark a design on the back and one on the front, two corner etchings,
a scene, and a custom etching; check one Ctrl+Z takes a mark off; Request Quote on beta: the note lists the corner,
scene and custom rows with DeepCarve's prices and says the sandblast service is missing; the quote lines on the site show
the quantities. On production (only with the owner's OK): check Etched / Sandblast Design come on as $0 rows.

### Batch btn: My buttons, text tools and dates (answer 4)
**What was built.**
- **My buttons.** src\DeepCarveForCorel\Tools\MyButtons.cs (new) lists every DeepCarve menu entry that can be a button:
  every tool of the eleven drop-downs that runs or opens a panel (from ToolCatalog), plus Shape Builder, 3D Proof,
  DeepCarve Orders and DeepCarve Files (Help, Settings and the DeepCarve window already have buttons at the toolbar's end).
  src\DeepCarveForCorel\Workspace\MyButtonsWindow.cs (new) is the **My buttons** window: a tick box per entry under its
  drop-down's name, a Find box, a count ("3 of 6 chosen"), **Usual buttons**, Cancel and **Save** (navy).
  Workspace\ToolsToolbarHost.cs: after the drop-downs, the chosen buttons (text buttons, same look as the drop-downs,
  the tool's tooltip), then the My buttons button (four squares with a plus); right-click on the toolbar gives "Choose
  my buttons". After Save the buttons are drawn again and the toolbar measured again. The toolbar stays one row.
- **Text tools.** The three existing Add lettering tools are the "Family name text", "Names and dates text" and "Epitaph
  text" buttons (the default set). They already make new lettering centered on the selected piece/panel or the page, in
  the role's font and letter height from Settings > Lettering, tagged with the role, in one undo step; with text
  selected they restyle it. Their menu words did not change.
- **Dates.** src\DeepCarveForCorel\Tools\Lettering\DateText.cs (new): finds dates typed as 10-8-26, 10/8/2026, 10.08.26,
  2026-10-08, Oct 8 2026, Oct. 8, 2026, October 8, 2026, Oct 8th, 2026, 8 Oct 2026, 8th of October, 2026, Oct 8 '26, and
  writes them as one of 8 formats: OCTOBER 08, 2026; OCT. 8, 2026; October 8, 2026; 10-08-2026; 2026 (year only); and
  three more: OCTOBER 8, 2026; Oct. 8, 2026; 10/08/2026. Names and dates (new lettering) has a Date format drop-down
  in its window and writes the dates that way. New **Format dates** (Lettering > Add lettering) rewrites the dates of
  the selected lettering in this PC's format (Ctrl: pick another), in one undo step, replacing only the date's
  characters (font and size kept; the text's aligned side kept in place), and lists every change. New setting
  **Date format** (this PC only; since batch set in Settings > Lettering, group *Family name, names, dates and
  epitaph*, under **Dates**).
- Self-tests: DateTextSelfTest (in tools\check-build.ps1): every typed form, every format, two-digit years, month first
  and day first, what is never changed (a year alone, 1940 - 2020, phone numbers, Feb 30, words like Mayor or
  Octopus), ranges and several lines with the right places, the setting and tool, and the My buttons list rules.

**Choices made without the owner.**
1. The picker is a small window of its own, not a Settings section: my buttons are each person's own (Settings are
   mostly the shop's) and the list is long (Find box, scrolling). It opens from the toolbar.
2. The buttons go on the existing DeepCarve Tools toolbar (the owner said one row), not a new toolbar: a new CorelDRAW
   toolbar would need the workspace script and would be a second row. Up to 6 buttons (10 before review); text buttons, no new icons.
3. Kept per PC in %LOCALAPPDATA%\DeepCarveForCorel\tools.json (key `toolbar.my-buttons`), never in the shop file.
   Buttons show in the order ticked. An unknown id (a tool removed later) drops out quietly.
4. Two-digit years: up to this year's two digits are 20xx, above are 19xx (in 2026: 26 = 2026, 27 = 1927; 00 = 2000).
5. Month first (US) whenever the first number can be a month (3-4-2020 = March 4). Only when the first number is over 12
   and the second is not (25-12-2026) is it read day first, and Format dates says so. Two numbers over 12, or a day the
   month does not have, is not a date and is not changed.
6. Not changed: a year alone, a month and year with no day, a month and day with no year (there is nothing to fill in).
7. Short months are three letters and a period (SEP., not SEPT., as DeepCarve's own short format); MAY has no period.
8. The default format is OCTOBER 08, 2026 (the owner's first example). The format picked in the Names and dates window
   becomes this PC's default (it is a per-PC setting anyway), except 2026 (year only), since btn-fix.
9. Format dates leaves family name and epitaph lettering (by their role tag), locked text and linked frames alone.
   Each date's characters are checked in CorelDRAW before they are replaced; one that does not match is listed as not
   changed. Restyling selected text with Names and dates did not change its dates (Format dates did); since batch
   review it does, in this PC's format, except text placed by Place inscription.
10. The 3 text tools keep their menu words (Family name, Names and dates, Epitaph); only the buttons say "... text".

**To try in CorelDRAW.**
1. Open CorelDRAW: the DeepCarve Tools toolbar shows Family name text, Names and dates text, Epitaph text after Arrange,
   then the My buttons button, then (?), cog and window button, on one row. Each button does what the menu entry does.
2. My buttons: tick 2 more (e.g. Format dates, Shape Builder), Save: the toolbar grows at once (if not, restart CorelDRAW
   and say so). Tick a 7th: refused with a message. Usual buttons + Save: back to the three. Right-click the toolbar:
   Choose my buttons. Check another Windows user or PC does not get these buttons.
3. Names and dates text with nothing selected: type "JOHN SMITH", "10-8-26", "Oct 8 1940 - 3/4/2020", pick OCT. 8, 2026:
   the lines read OCT. 8, 2026 and OCT. 8, 1940 - MAR. 4, 2020, the dates lines in the dates font. One Ctrl+Z.
4. Select that lettering, Format dates: everything to the Settings format, the text stays put (centered text keeps its
   center), the note lists each change. Ctrl+Z puts every date back in one step. Hold Ctrl: pick a format first.
5. Format dates on a family name or epitaph text: refused with a plain message; on locked text: left alone.
6. Format dates on paragraph text with several lines and on artistic text with several lines (the character places).
7. Settings > Lettering, group *Family name, names, dates and epitaph*, under **Dates**: *Date format* shown as a
   drop-down, marked this PC only.

**After review (btn-fix).** Two checkers read the batch; what was real was fixed, nothing was rejected.
- Format dates now changes only lettering marked Names or Dates. A text with no mark is changed only when it is the one
  text selected, so Select All never rewrites a proof note, lot number or order stamp; the note counts the texts left
  alone. (LetteringRoleTools.FormatDates.)
- A number group right after LOT, SEC, SECT, SECTION, ROW, SPACE, GRAVE, BLOCK, BLK, PLOT, TIER, SITE, NO., NUMBER,
  CRYPT, NICHE or "#" is never a date ("LOT 12-3-45", "SEC 4.5.21" stay). Month-word dates are not affected by this.
  (DateText.AfterPlotLabel; self-tests added.)
- The Names and dates window now shows a short note of the dates it rewrote after placing; its hint sentence about
  dates is gone (the Date format drop-down speaks for itself, the tool's tip says the rest). Picking 2026 (year only)
  there is used for that lettering but never kept as this PC's default; both notes say when year only took the month
  and day out.
- My buttons: at most 6 (was 10) until the one-row width is checked on a usual screen; the window's hint line moved
  into tooltips (Find box, count); Save is no longer the Enter button (Enter in Find ticks the one tool found, else does
  nothing); a save error now reads in plain words.
- Change log: the Round 11 "Touches:" lost its space in batch btn; put back.
- Open (also in Later.md): Place inscription writes dates in the order form's format; Format dates on that lettering
  rewrites them into this PC's format, and the order form's "Feb. 03, 1931" style is not one of the 8 formats.

**To try after the fix.** Select All on a page with a proof note "12/8/2026" and names and dates lettering, Format
dates: only the names and dates lettering changes, the note says how many texts were left alone. Select only that
proof note: it changes. Names and dates text with "JOHN SMITH LOT 12-3-45" and "10-8-26": the lot number stays, the note
lists one date. In My buttons type "dates" in Find and press Enter: the window stays open. Tick a 7th: refused.

### Batch style: lettering styles (answer 6)
**What was built.**
- New Lettering > **Styles** section (src\DeepCarveForCorel\Tools\Lettering\LetteringStyleTools.cs, registered in
  Tools\ToolCatalog.cs): **Save lettering style**, **Apply lettering style** (asks which style, last used first),
  **Check for merged letters**, **Lettering styles** (opens the Lettering tab).
- The Lettering tab of the DeepCarve Tools docker has a **Lettering styles** section (ui\tools\lettering.js, actions in
  Tools\Lettering\LetteringPanel.cs): Save from selection, Check for merged letters, and each saved style with Apply,
  Rename (in place, Enter saves, Esc cancels) and Delete (a CorelDRAW-style confirm box). Point at a style for what it holds.
- Save reads the selected sample (Tools\Lettering\LetteringStyleTools.cs, Read): the lettering is the first visible text
  (else the add-on's outline band, Monu-Cad letters, or the curves with the most outlines). Its fill: a library granite
  and finish (the picture it shows; Dusted kept when the tag says so), a finish shade (with the granite its tag
  remembers), a plain color, or no fill; other fills are kept as "left as it is" and listed. Its outline pen. Every other
  shape over the letters: an even outline (same reach on all four sides of the box) becomes an outline layer (behind:
  outward; on top and smaller: inward); a shape even at left and top but reaching down and right becomes the shadow;
  uneven ones, same-size copies, shapes away from the letters, pictures, pieces and panels are left out and listed.
  CorelDRAW effects on the letters: a contour becomes one layer per step (its own corners and last color); an extrude
  with a bevel becomes the bevel (depth, angle, first light, shading color); a drop shadow, CorelDRAW's Bevel effect
  (it cannot be read: the chisel bevel 0.03 in, 45 degrees stands in) and other effects are listed. The save note lists
  everything not kept.
- Files (Tools\Lettering\LetteringStyle.cs, LetteringStyleStore): one JSON file per style in Documents\DeepCarve\Lettering
  styles (the DeepCarve folder setting is followed), name cleaned for a file name (60 characters); a taken name is only
  replaced after **Replace**; replaced, deleted and renamed-over files are never lost (replaced and deleted ones move to
  Lettering styles\Deleted with a free name). A file is read tidied: unknown fill kinds become "left as it is", unusable
  offsets (0, beyond 2 in), pens wider than 1 in, shadows and bevels with bad sizes are dropped, at most 8 layers; a file
  from a newer add-on or a broken file is not listed (its name is shown under the list).
- Apply (one undo step per click): for each lettering in the selection (the presets' rules: never pieces, panels,
  pictures, the info bar or lot numbers; locked ones counted), a style group is taken apart and remade, an outline letter
  of the cut presets is taken apart first (its words come back). The letters get the fill and pen (granite with the
  granite tag, as the finish picker writes it; a granite with no picture for the finish gets the shade and the note
  says so), CorelDRAW contours and extrudes on them are taken off, the outline layers are made from the letters' shape
  (read from a temporary copy in curves, as Steeled outline does; text is never converted): outward ones behind (the
  largest at the back), inward ones on top, the shadow behind all; then one group tagged DeepCarveLetteringStyle = the
  style's name (parts tagged DeepCarveStylePart), then the chisel bevel on the letters. Text keeps its words and role tag,
  so Letter count, Format dates and the proof info bar read it as before.
- Merge check (LetterMerge, plain geometry): the letters' outlines and the outermost outline layer's outlines become
  points (48 along each); the letters' islands (holes left out; islands over each other, like the dot of an i, are one
  letter) are matched to the outline's islands; an outline island holding two letters of one line is one place where
  letters ran together; letters of two lines in one island are a "lines ran together" place (said, with more line
  spacing as the fix). After Apply, when letters ran together: **Space the letters out and remake** or **Leave it as
  is** (the box's Cancel is the same as Leave it). Space out adds character spacing (a step about the outline's reach:
  100 x reach / a quarter of the font size, 2 to 50 percent, at most 500 percent in all), remakes the style and checks
  again, up to 4 tries per lettering, all in one undo step; lettering in curves is not spaced (said).
- Check for merged letters: style groups use their outermost layer and can be spaced out and remade (when all are of
  one saved style); other lettering uses the largest shape around it, else an outside CorelDRAW contour, else half its
  outline pen, and is only reported. It runs as one undo step that changes nothing (the temporary copies of text).
- Self-test LetteringStyleSelfTest (tools\check-build.ps1): colors as text, names, a style written and read back, a messy
  file tidied, refusals (no name, newer version, not JSON), the 8-layer limit, the store in a new temp folder (save,
  never replaced without asking, replace keeps the old one, list and a broken file, rename and refused rename,
  capitals-only rename, delete to Deleted, no temp files left), and the merge geometry (holes, the i dot, apart /
  merged / all merged, an outline's own hole, two lines, script lettering, empty input, a non-box outline, spacing steps).
- Help: Lettering tools (ui\help\lettering.md, index.json keywords). Later.md item rewritten (the owner builds sample
  styles; we inspect them and tune the tool).

**Choices made without the owner.**
1. The list lives on the Lettering tab of the DeepCarve Tools docker (not the DeepCarve window); the toolbar entries
   are in a new Lettering > Styles section.
2. Text stays text; the outlines are separate curves grouped with it (not CorelDRAW live contours), so they do not
   follow later edits of the words: Apply again on the group remakes them.
3. Outlines are made **outward** from the letters by default (the old item); a sample's inward layer is kept on top; the cut presets and Steeled / Dusted outline
   were not changed.
4. Outline layers read from shapes get **round** corners (the corners of a drawn shape cannot be read); a CorelDRAW
   contour keeps its corners. A multi-step contour gives every step the contour's last color.
5. The bevel is always the add-on's chisel bevel (a bevel-only extrude) with the sample's depth, angle and first light;
   an extrude's depth is not kept. CorelDRAW's Bevel effect cannot be read or made from the add-on. (Since batch
   review, Save asks when the sample has that effect: leave the bevel out, or use the shop's Chisel bevel in its place.)
6. Apply takes CorelDRAW contour and extrude effects off the letters before it puts the style on (the style replaces
   the look); envelopes, text on a path and other effects are left alone.
7. Shadows: only a solid shadow drawn as a shape is kept; a CorelDRAW drop shadow is listed as not kept.
8. Merge check: "same letter" = islands overlapping across by half the narrower one with a small gap up or down;
   "same line" = sharing half the shorter letter's height. The Choose box also has Cancel (= Leave it as is).
9. Space out: up to 4 tries; the step comes from the outline's reach and the font size; CorelDRAW's character spacing
   is capped at 500 percent.
10. Deleting or replacing a style moves its file to Lettering styles\Deleted (not removed); Rename refuses a name
    another style has.
11. The last applied style is remembered on this PC (lettering.style-last, per-PC, not a Settings entry); the name box
    in Save starts with the last saved name.

**To try in CorelDRAW.**
1. Type SMITH, give it a granite (Granite tab), make a black band behind it (Steeled outline, or draw one with
   CorelDRAW's Contour and Break apart), add Chisel bevel. Select it all, Lettering > Save lettering style: check what
   it read (granite and finish, the outline offset about 0.08 in, the bevel) and the Not kept list. Look at the file in
   Documents\DeepCarve\Lettering styles.
2. Try a sample with a live CorelDRAW contour (outside, 2 steps) and one with CorelDRAW's Bevel effect: the contour
   gives two layers, the Bevel effect is listed as not readable.
3. Type JONES, Apply lettering style (toolbar and the Lettering tab's Apply): one Ctrl+Z takes it all back; the text
   is still editable text; Letter count counts JONES once; the outline is outward with the right reach.
4. Apply again on the group (another style): the old outlines go, the new ones come; no extra bevels or contours stay.
5. Apply on a Double outline (polished letter) group and on letters in curves (a Monu-Cad import): the first is taken
   apart first; curves get the outline but cannot be spaced.
6. Use a wide outline (Ctrl+click Steeled outline at 0.2 in on the sample) on tightly spaced text: the merge question
   comes; Space the letters out and remake: the spacing grows until the outlines part (or the 4-try note); one Ctrl+Z
   takes the spacing and remake back; Leave it as is keeps it. Check for merged letters says the same on its own.
7. Two lines close together with a wide outline: the "lines ran together" note, no spacing offered for it.
8. Rename and Delete in the list (Delete asks; the file goes to Deleted). Save a second sample under a used name:
   Replace is asked; the old file is in Deleted.
9. Watch for: the group made when the text sat inside another group (the grouping may pull it out; a note says if it
   failed), the extrude bevel on text inside the new group, and the time Apply takes on a long epitaph.

**After review (style-fix).** Fixed:
- Merge check (LetterMerge.SameLetter): two islands are one letter only when a small one (under half the other's height,
  or both under half the usual letter height, as a colon) sits just above the other without overlapping it up and down.
  Before, a kerned o under the bar of a T, or a letter in a tight next line, was joined to its neighbor, so the merges
  most likely to happen were missed. Self-tests added: kerned T and o, two tight lines (apart, lines merged, letters
  merged), a colon.
- Check for merged letters checks each lettering block on its own (each text that is not a thick-pen copy of another;
  else the letters in curves) and adds up the results. Granite pieces and panels are never read as the outline, and a
  shape around the letters must reach no more than 2 in past them on every side (so the die is never the outline).
- Check offers Space out only when every checked group is a style group of one style name that still loads; with two
  names, loose lettering, or a renamed or deleted style it says why instead (before, a group could be remade with
  another group's style).
- Save reads a copy of the words with a thicker outline pen (the usual CorelDRAW way of drawing an outline) as an outward
  layer: half its pen width, filled with the pen's color, corners from its line join. The text with the thinnest pen is
  the lettering. Other texts are listed as left out. Check uses such a copy as the outline too.
- Space out: when the style could not be grouped, the outlines of the last try are taken off before the next one (they
  stacked before).
- Rename moves the file first, then writes the new name inside through a temp file (File.Replace); a failure in the
  second step only leaves the old name inside, which the list does not use. A damaged file and a locked file give plain
  messages; Save, Rename and Delete keep Windows' error text in the log only.
- Style names CON, PRN, AUX, NUL, COM1-9, LPT1-9 get a "_" added (self-test added).
- A style group with no lettering left in it keeps its outlines (the lettering is found before anything is deleted).
- The merge check reads 16 points per node along each outline (48 to 800), so an outline running around a long word
  keeps the notches between letters.
- Wording: "letterings" is now "lettering blocks". Help: the Lettering tab line now names Lettering > Styles > Lettering
  styles; Check for merged letters says it only offers spacing for a style group of one saved style, and that it shows
  once in Edit > Undo without changing anything; how dots and kerned letters are counted.

Left as they were, and why:
- The merge question still has a Cancel button (ToolDialogs.Choose always adds one, shared by many tools); Cancel and
  closing the box do the same as Leave it as is.
- Check for merged letters still makes one empty undo step: reading the shape of live text needs a temporary copy in
  curves, and without the undo group each copy would leave its own undo steps. The help says so.
- Rename does not change the style name stored on groups already drawn; Check now says that style is no longer saved.

To try (in addition to the list above):
10. Type "To" with tight kerning and a wide outline: Apply should ask about merged letters.
11. Two lines with tight line spacing and an outline that keeps letters apart: no merge reported; with the lines
    touching: only the "lines ran together" note.
12. Select the die with a lettering and its outline shape, then Check for merged letters: the die is not used as the
    outline. Select two lines of lettering, each with its own contour: both are checked (the letter count adds up).
13. Build a sample as a copy of the text behind it with a thick black pen: Save lists an outline of half the pen width.
14. Rename a style, then Check a group made with it: the note says the style is no longer saved, no Space out.

### Batch set: Settings docker cleanup and the DeepCarve window list (answer 8)
**What was built.** Page and help only; no C# changed and no saved key changed, so every setting reads and saves as
before (a key only decides where a row is drawn, in ui\settings-layout.js).
- Moves and renames (all in the Settings docker):
  - New group **Shop > DeepCarve window**: *Page sizes* (window.page-presets; was "DeepCarve window page sizes" under
    Plot > More settings), a link to the letter limits, and *DeepCarve window checks* (developer PCs only; moved from
    Shop > CorelDRAW).
  - New group **Lettering > Letter limits**: *Family name*, *Names and dates*, *Epitaph* (lettering.limit-family, -names,
    -epitaph; were "Letter limit: ..." under Lettering > More settings).
  - *Date format* (lettering.role-date-format, new in round 11) moved under the **Dates** heading of *Family name, names,
    dates and epitaph* (it was the last row of the group, after *Use preferred height*).
  - New group **Stones > Quote: sandblast and etching** (right after Shape Builder): the seven shapebuilder.quote-*
    settings, which were mixed into the Shape Builder group with no heading. *Etched and Sandblast Design finishing* on
    top, then a **DeepCarve services** heading: *Sandblast, other faces*, *Corner etching*, *Premade scene, small*,
    *Premade scene, large*, *Small scene up to* (was "Premade scene size limit"), *Custom etching*. The long names
    ("...: DeepCarve service") are still found by the find box and shown on the pointer.
  - Groups with no ? got one: CorelDRAW, Resizing panels, Bas-relief, Order drawings and plot files.
  - New section names other dockers can open: window, deepcarve-window, page-sizes, limits, letter-limits, dates,
    date-format, quote, request-quote, sandblast.
  - The one-character three dots are gone from the page: "Reading the settings." and a cut-short ? line ends in "...".
- Checked and left as they were: no setting was named twice and every named key exists in the add-on (scripted check);
  the find box already searches the short name, the long name, the ? text, the group and the tab, so the new groups
  are found by their words; the one navy button (Apply the shop setup) only shows while a loaded setup is being
  confirmed; the links to other places (Shape Builder folder, Exports folder, Smallest letter sizes, Folders) are links,
  not second copies of a setting.
- Help: Settings (Shop: DeepCarve window and DeepCarve orders; Lettering: Date format and Letter limits; Stones: Quote),
  Shape Builder (the quote names are now in Stones > Quote: sandblast and etching) and DeepCarve window (where page
  sizes and letter limits are set). The Shop folders line no longer lists Inserts (that folder setting was removed
  earlier). Settings help keywords got the new words.
- Self-test: the build check's window page step now also runs a Settings layout check (problems only, so a good layout
  keeps "window page OK"): every tab and group has a name, no setting is named twice, aliases, section names and
  "tab:" links go to a tab or group that exists, the twelve round 11 settings above have a place of their own, and the
  Settings page files have no one-character three dots. Tried both ways: it is quiet on the real files and names the
  problems on a broken copy. (Correction from the review: the three-dots part never fired, because Windows PowerShell
  misread the character; fixed in batch set-fix below.)
- For the owner: **docs\DeepCarve-Window-Menus.md**, every part of the floating DeepCarve window with a table each, what
  must be selected to see it, and the differences from the old mockup, read from the code.

**Choices made without the owner.**
1. Page sizes went to the Shop tab (next to CorelDRAW), not the Plot tab: they belong to the DeepCarve window, not to
   plotting. The letter limits went to the Lettering tab, because the window's help already sent people there.
2. The quote settings stayed on the Stones tab, as their own group after Shape Builder (Request Quote is a Shape
   Builder tool), not on the Proofs tab.
3. Kept the nine tabs and every group name the owner has seen; only new groups were added.
4. Left the two one-character three dots in the DeepCarve window itself (Find a granite box, Checking word) for a window
   batch; they are noted at the end of docs\DeepCarve-Window-Menus.md.
5. The code comment in ShapeBuilder\SbArt.cs still said "Shape Builder > Quote: sandblast and etching" (no C# was
   changed in this batch); batch review changed it to Stones > Quote: sandblast and etching.

**Build check r11-set:** check build OK; DeepCarve Files and Setup build OK; self-tests OK; window page OK; shape builder
ids OK; 3D Proof page OK; workspace script OK. node --check settings-layout.js and settings.js: OK. ui\help\index.json
is valid JSON. No new file ships with the add-on (the new doc is under docs).

**To try in CorelDRAW (Settings docker):**
1. Shop tab: *DeepCarve window* shows *Page sizes* with the three sizes; change it, then select nothing and check the
   DeepCarve window's Preset list. *Letter limits* link opens Lettering > Letter limits.
2. Lettering tab: Dates has Font, Letter height and Date format (tagged This PC); Letter limits shows three rows at 0.
3. Stones tab: Quote: sandblast and etching under Shape Builder, with the ? and the DeepCarve services heading; the
   Shape Builder group no longer lists them. Plot and Lettering have no More settings group for these.
4. Find box: type quote, sandblast, date format, letter limit, page sizes: each finds its row.
5. Shape Builder cog still opens Stones > Shape Builder; the DeepCarve Tools cogs still open their tabs.
6. With the developer switch on (Stones > Shape Builder > Developer checks on this PC), *DeepCarve window checks* shows
   under Shop > DeepCarve window.

### Batch set-fix: review fixes for batch set (2026-12-08)

Two reviews were checked against the code. All points were real; all were fixed or listed for later. No C# changed and
no saved setting key changed. Backups: round11-backup\set-fix.

- **Build check, three dots test** (tools\check-build.ps1, $settingsLayout): the character is now written as the JS
  escape `\u2026` (the escape for the three-dots character), so Windows PowerShell can no longer misread it. Tried on the exact file the build check writes: quiet on
  the real files, and on a copy with a three-dots character in settings.html it names it.
- **New build check line**: a catch-all row that can never get its settings (a shorter catch-all earlier in the layout
  takes them first) is named. On the old layout it named shapebuilder.quote- vs shapebuilder.; quiet now.
- **Shape Builder catch-all** (ui\settings-layout.js): it now skips shapebuilder.quote- settings (new "except" in
  ui\settings.js), so a future quote setting lands in Quote: sandblast and etching, not in Shape Builder.
- **Quote group**: *Small scene up to* moved below Custom etching, out from under the *DeepCarve services* heading (it is
  a size, not a service name). *Premade scene, small* and *large* got their own ? that name *Small scene up to* (the
  host's own ? still says "the scene size limit").
- **Shop > DeepCarve orders** got a ? ("How Request Change works on this PC (Admin only)."), so every group now has one.
- **Help** (ui\help\shape-builder.md): names *Sandblast, other faces* with its place and *Small scene up to* (was
  Premade scene size limit).
- **Change log** (ui\index.html): the batch price part now gives the new place (Stones > Quote: sandblast and etching)
  and label (Sandblast, other faces); a "Settings docker cleanup, after review" line was added.
- **Window list** (docs\DeepCarve-Window-Menus.md): only a selected picture, PowerClip or OLE object makes it Mixed (a
  group with one inside shows Lines and shapes); a panel with any lettering (its own or not) shows the Panel part;
  Locked still lets this PC's contour and spacing choices change; Edit artboard only opens the window.
- **Listed in docs\Later.md** (C# or window batch): the three-dots in "Loading DeepCarve Settings" (SettingsDocker.cs:53)
  and the two in the window; SbArt.cs labels, ? text and comment that still use the old names.

**Build check r11-set-fix:** all 7 OK lines. node --check settings-layout.js and settings.js: OK.

**To try in CorelDRAW:** Stones > Quote: sandblast and etching shows Etched and Sandblast Design finishing, then the
DeepCarve services heading with the five service names, then *Small scene up to* on its own below them; the ? on
Premade scene, small and large names Small scene up to. Shop > DeepCarve orders (Admin) has a ?.

## Round 10: Monu-Cad import

Owner's decisions: docs\OwnerAnswers-2026-12-07.md, "2026-12-08, Monu-Cad import", with its follow-up answers. Plan:
docs\MonuCad-Import-Plan.md (a copy of the merged plan; the owner's answers win where they differ). Code only so far; nothing tried in CorelDRAW yet.

### In short (final check, 2026-12-08)
**What was built.** One navy **Import Monu-Cad** button on the Library tab of the DeepCarve Orders docker (also in the
Library drop-down). It opens one Monu-Cad file: a drawing (.mcd) comes in as a monument, an emblem (.mcc) as one group.
The Monu-Cad reader from your converter is inside the add-on (DeepCarve.dll), so no DXF or SVG step. In one undo step:
- the outermost closed outlines become granite pieces (no piece type, unnamed), filled with the polished shade;
- open die and base outlines are closed along the shared edge and marked as granite pieces too, and listed in the message;
- each lettering block is filled like cut lettering (the shop's Lettering shade, letter holes kept), grouped, and counts
  in Letter count and the proof info bar by its words; the words also go on the hidden, locked LETTERING_TEXT layer
  (never counted twice, never printed);
- art rides on the piece it lies on; each emblem is one group;
- the message always starts with the lettering warning (spacing may have shifted, check before cutting), then the
  reader's warnings (missing font, letter or emblem; no fonts folder), then what was closed, what stays open, and what came in.
The Monu-Cad fonts are read from the customer's own folder (next to the file, the "Monu-Cad fonts folder" setting in
Settings > Shop > Folders on this PC, or the Monu-Cad install); they are never copied or shipped. Help page: Import Monu-Cad.

**Choices made without you.**
1. The letters of one lettering block are one curve (fast to draw); break it apart to edit one letter. Overlapping
   letters would come out as holes; none of the 14 demo drawings has them.
2. A lettering frame stays a line (a filled frame would turn its letters into holes). A frame alone (font missing) is a line, not counted.
3. Emblem files (.mcc) get no lettering warning, since they have no lettering.
4. An emblem file goes on the selected shape only when that shape is a granite piece; otherwise on the page's middle.
5. With no closed outline at all (DD02), only open lines near the drawing's edge are closed into pieces; the rest is art.
6. Demo DD01's base is drawn as an emblem in Monu-Cad, so it comes in as an emblem, not a piece (the message says so).
7. The message box shows even when started from the Library tab, and the same words stay on the tab.
8. The fonts folder setting is under Shop > Folders on this PC, is only read (never made, no test file), and refuses a
   folder without Mcfonts.lst.
9. Counted words are in capitals, as Monu-Cad cuts them.
10. The DeepCarve window's own letter figures still count text only (Letter count and the proof info bar do count it).

**To try in CorelDRAW with the demo files** (C:\MONU-CAD_Win'95\Mcd and \Mcc; sizes are the whole drawing; "lettering"
is the number of lettering blocks with letters, with the Fonts folder found):
1. No drawing open, Library tab > Import Monu-Cad > Demo_SM02.mcd: a new drawing 28 x 16 in (24 x 12 in plus 2 in each
   side), 1 granite piece 24 x 12 in in the polished shade, 2 lettering blocks filled in the Lettering shade, the
   lettering warning first in the message. Ctrl+Z once takes it all back.
2. Demo_SM01: 24 x 12 in, 1 piece, 1 lettering block. Check Letter count and the proof info bar count its letters.
3. Demo_SD01 and SD02: 18 x 24.63 in, 1 piece, 2 emblems each; lettering 3 (SD01) and 1 (SD02). Check the family name
   and the names and dates are told apart in Letter count.
4. Demo_SSL01 (30 x 18 in) and SSL02 (26 x 15.25 in): 1 piece and 1 lettering block each.
5. Demo_DSL01: 36 x 14 in, 1 piece, 3 lettering blocks (2 framed: the frames are lines, not filled). Demo_DSL02:
   36 x 18.85 in, 1 piece, 3 lettering blocks, 12 emblems.
6. Demo_DF01 (48 x 12 in) and DF02 (36 x 12 in): 1 piece, 3 lettering blocks, 1 emblem each.
7. Demo_DD01: 50.2 x 29.28 in, 1 piece, 4 lettering blocks, 1 emblem (its base); the message says an emblem lies outside
   the granite pieces. In a new drawing it sits fully on its page.
8. Demo_FE01: 108 x 42 in, 2 closed pieces plus 4 open die/base outlines to close; Demo_FE02: 90.51 x 40.04 in, 2 plus 4.
   1 lettering block each. Check the message lists each outline closed and marked as a piece (and any that stay open),
   that joint lines show between the pieces, and that no leftover open line sits over a piece's edge.
9. Demo_DD02: 46.27 x 31.26 in, no closed outline; 3 open lines near the edge (die, base, base top line) are closed into
   pieces; 3 lettering blocks, 3 emblems; the rose panel lines and top arcs stay art.
10. Select a granite piece, then import an emblem, e.g. MASONIC.mcc (1.64 x 1.73 in) or FAMRIB.mcc (24.52 x 5.64 in):
    one group centered on that piece, no piece made, no lettering warning.
11. Settings > Shop > Folders on this PC > Monu-Cad fonts folder: an empty folder must be refused; C:\MONU-CAD_Win'95\Fonts
    must show Read only (nothing is written there).
12. Check the hidden, locked LETTERING_TEXT layer holds the words and is left off a print or plot, the "monucad: ... ms="
    line in the DeepCarve log, and that the Orders docker does not freeze while the file picker and message are open.

**Final check (2026-12-08):** build check r10-final: 7 OK lines; node --check app.js, preview-mock.js,
settings-layout.js: OK; help index.json valid; tools\make-setup.ps1 made dist\DeepCarveSetup.exe with 269 add-on files
(ui\help\monu-cad.md in it; no .fnt, Mcfonts.lst, .mcd, .mcc or demo file in dist). Not installed. Sizes and counts above
were read from the demo files with the built add-on's own reader and plan (read only, nothing written there).

### Batch mc1 (2026-12-08): the reader and the drawing part
- **Reader copied in:** `src\DeepCarveForCorel\MonuCad\` holds McdFile.cs, Geometry.cs, Chainer.cs, FontLibrary.cs and
  Converter.cs from the owner's converter (Documents\Monu-Cad Converted\...\MonuCad.Core), namespace `MonuCad`, compiled
  into DeepCarve.dll. Writers.cs is left out (not used). The converter's own files were not changed (this round's rule).
- **One addition, only in the add-on's copy:** `Prim.Item` (the drawing item a line came from: an emblem placement or a
  lettering block; -1 for the stone's own lines) and `Geom.Join` joining per layer and item. Checked on all 14 demo
  drawings and 12 emblems (read only): every file converts, and the joined counts match the converter's (SM02 24 x 12 in,
  67 closed / 160 open; DD01 50.2 x 29.28 in, 170 closed / 53 open).
- **`Tools\Library\MonuCadDraw.cs` (new):** outlines node by node through `ShapesPath` / `ToCurve` (the Shape Builder's
  route; no temporary SVG or DXF, no import dialog, no curve arrays). A closed outline whose closing side is an arc starts
  after a straight side when it has one, so no node is doubled. Helpers for the drawing layer (never locked, hidden, master,
  joint lines, info bar, preview or LETTERING_TEXT), the hidden LETTERING_TEXT layer (opened while drawing, then hidden,
  locked and kept off print), a new drawing's page (the drawing plus 2 in each side) and centering on the page or a shape.
  Looks: pieces in the polished shade (`ToolKit.Shade(FillsFinish.K(GraniteFinish.Polish))`) with the cutting outline,
  tagged as granite pieces ("1", no piece type), never named after a piece role; each lettering block's closed letters as
  ONE curve in the Lettering shade (CorelDRAW fills odd-even, so letter holes stay holes), its frame and open bits as
  cutting lines, grouped, named "Lettering: words" and tagged `DeepCarveMonuCadWords` with the words (for counting later);
  art and emblems as one cutting-line curve each; the words as Arial text on LETTERING_TEXT, tagged to stay off plots.
- **`Pieces.RunQuiet` (Pieces.cs):** one undo step (`ToolKit.Run`: inches, events off, optimization on), the piece watcher
  quiet while it draws, joint lines redrawn inside the step, the watcher told once afterwards (same pattern as Mark).
- **Measured without CorelDRAW:** all 14 demo drawings come to about 29,200 path steps in all (DD01 about 3,900); none
  gave a bad number. The lettering frame test found exactly the framed blocks (DD01 1, DD02 1, DSL01 2).
- **Choices made without you:** lettering frames stay a line (a filled frame would turn its letters into holes); the
  letters of one block are one curve (much quicker to draw than one curve per letter; break it apart to edit a letter);
  emblems and art are one curve each for the same reason; the hidden words are centered on the block's middle in Arial.
- **Not in this batch:** the Import Monu-Cad button, file picker, fonts folder setting, pieces and open-outline closing,
  warnings, Letter count and proof info bar counting, help page and self-test (later batches).
- **Checks:** build check r10-mc1: 7 OK lines.
- **Fixes after the check (mc1-fix):** a lettering block with no words is named "Lettering" (no stray colon); the message
  when no layer can take drawing now says so plainly; US spelling in these notes; the plan copied to
  docs\MonuCad-Import-Plan.md. Left for mc2: a failed import must close the LETTERING_TEXT layer again (hide, lock, no
  print) or delete it when the import made it.

### Batch mc2 (2026-12-08): monument and emblem, pieces, warnings, counting
- **`Tools\Library\MonuCadPlan.cs` (new, no CorelDRAW):** what each outline becomes. Pieces: closed outlines of the
  stone's own lines that are not inside a larger one, at least 1 sq in and 1% of the drawing's box. Open outlines to
  close: open lines spanning a quarter of the drawing's width or height that reach outside every piece. Everything else on
  the stone is art. Lettering and emblems: one block per Monu-Cad item, with the block's words and line heights. An
  emblem file (.mcc): everything is one emblem, no piece. Checked read-only on the demo files: SM01/02, SD01/02,
  SSL01/02, DSL01/02, DF01/02, DD01 1 piece and nothing to close; FE01 2 pieces (1944 and 73 sq in) and 4 open outlines;
  FE02 2 pieces (1612 and 262 sq in) and 4; DD02 no closed piece and 10 open outlines; every .mcc one emblem.
- **`Tools\Library\MonuCadImport.cs` (new):** `Run` picks one .mcd or .mcc (a .fnt is refused in plain words), finds the
  fonts (a Fonts folder next to the file or above it, else the Monu-Cad fonts folder setting, else a Monu-Cad install;
  never copied), reads the file before CorelDRAW is touched, opens a new drawing when none is open (page = drawing plus
  2 in each side), and draws it all in ONE undo step (`Pieces.RunQuiet`): pieces in the polished shade marked as granite
  pieces with no piece type (left unnamed after mc2-fix); open die/base outlines closed along the shared edge with the
  existing `LinesGeometry.CloseSharedEdges` (Repair a DXF import's route) and marked as pieces too (owner: yes), those
  that stay open kept as "Monu-Cad open outline"; art as one curve per piece it lies on (so it rides on that piece);
  each emblem one curve (one group after mc2-fix); each lettering block filled like cut lettering with its words and line heights on it; the words
  on the hidden, locked LETTERING_TEXT layer. Centered on the page (an emblem on the one selected shape, if one is
  selected); everything selected afterwards. A failed import deletes what it made and closes LETTERING_TEXT again
  (deleted when the import made it). The time is logged ("monucad: ... ms=").
- **The message, always:** for every drawing the lettering warning ("Check the lettering before cutting: Monu-Cad's letter
  spacing may have shifted ..."), then the reader's warnings in plain words (a missing font, a missing letter, a missing
  emblem, no fonts folder found), then the outlines that were closed and marked (listed by name), any that stay open, no
  piece found, lines or emblems outside the pieces, and what came in. (Closed outlines are listed by size after mc2-fix.) Kept in `MonuCadImport.LastResult` for the Library
  tab (mc3).
- **Counting (owner: imported lettering counts):** `Tools\Library\MonuCadWords.cs` (new) reads a block's words and line
  heights. Letter count (`StonePage.Outlined`, `StonePage.Counted`, used by `LetteringCount.PerPiece` and
  `LetteringParts.Count`), the proof info bar (`LetteringCount.ForPiece`), and the family name / names and dates guess
  (`LetteringRoles.LinesOf`) take Monu-Cad lettering by its words. Its parts are never taken for panels, and it is not
  reported as "lettering in curves that cannot be counted". The lettering checks still check text only. The hidden
  LETTERING_TEXT words are never counted (hidden layer, left off plots), so nothing counts twice.
- **Choices made without you:** an emblem file comes in as one curve, which differs from the plan's and your "one group"
  (changed to one group in mc2-fix below); the lettering
  warning is shown for every drawing, not for emblem files (they have no lettering); a Monu-Cad drawing whose base is an
  emblem (DD01) gets its base as an emblem, not a piece, and the message says an emblem lies outside the pieces; with no
  fonts folder at all one line says so instead of one line per font. The plan's guess of 7 open outlines for FE01 came out
  as 4 here: the other long open lines lie inside the die (straight lines across it), so they stay art.
- **Not in this batch:** the Library tab button, bridge, catalog entry and toolbar tip, the fonts folder on the Settings
  page, help page, self-test (mc3). The DeepCarve window's own letter figures still count text only.
- **Checks:** build check r10-mc2: 7 OK lines; no compiler warnings in the changed files.
- **Fixes after the check (mc2-fix):**
  - Pieces are no longer named "Monu-Cad piece N": the proof info bar and Letter count use a piece's name as its label,
    so the proof would have read "Monu-Cad piece 1  57 letters". Unnamed, they say Base / Tablet / Piece and the size, as
    for any piece. The message now names the closed outlines by size ("the 24 x 8 in piece").
  - The words for counting are in capitals. Monu-Cad keeps its text in lowercase but always cuts capitals, and the
    family name / names and dates guess reads capitals as names (with lowercase it missed the family name on SSL01, SSL02
    and SD02, and took "beloved mother" on SD01 for an epitaph). The hidden LETTERING_TEXT words are in capitals too, as
    the converter does.
  - Each emblem is now ONE GROUP of its outlines, as you asked (mc2 had made it one curve). A one-outline emblem stays a
    single shape.
  - The hidden words of a left- or right-justified line sit over that line's letters (they were centered on the line's
    left or right end).
  - Message: "The words are on the hidden LETTERING_TEXT layer" only when there are words; "No granite pieces marked"
    instead of "0 granite pieces marked (use Not a granite piece ...)"; one spelling, "Monu-Cad fonts folder"; when a
    font or the fonts folder is missing it now also says that lettering not drawn is not counted in Letter count or the
    proof info bar until you import again with the fonts.
- **Choices made without you (still open):** emblem files (.mcc) get no lettering warning, since they have no lettering
  (you said "always"; say if you want it on emblems too). The message points to Settings > Files & storage for the
  Monu-Cad fonts folder: mc3 must put the setting there under that name. (Done differently in mc3: the setting is in
  Settings > Shop > Folders on this PC, where every folder on this PC is, and the message now says that.)

### Batch mc3 (2026-12-08): the Library tab button, fonts folder setting, help, self-test
- **Library tab** (DeepCarve Orders docker, `ui\index.html` mod-library, `ui\app.js` importMonuCad): the "Coming soon"
  text is gone; one navy **Import Monu-Cad** button (its tooltip says what .mcd and .mcc become), the import's message
  kept on the tab in its own box (the lettering warning first; a refusal in red; nothing when the pick is cancelled),
  and two links: **How it works** (Help, Import Monu-Cad) and **Monu-Cad fonts folder** (Settings, Folders on this PC).
  Styles in `ui\app.css` (`.lib-msg`; the tab scrolls when the message is long). Browser preview: a made-up answer in
  `ui\preview-mock.js`.
- **Bridge** (`Docker\WebBridge.cs`): `library.importMonuCad` is a subscription-locked action, holds autosave, answers
  "Wait: DeepCarve is busy" while a tool is running, runs the tool through `ToolCatalog.RunForWindow` (refusals come
  back as words) and answers `{ ok, message }` with `MonuCadImport.LastResult`.
- **Library drop-down** (`Tools\Library\LibraryTools.cs`, new; `ToolCatalog.cs` adds it as "library"): Import Monu-Cad,
  section Import. Toolbar tip: "Library: import a Monu-Cad drawing (.mcd) or emblem (.mcc)." The DeepCarve menu's
  Library opens the same list.
- **Monu-Cad fonts folder** setting (`library.monucad-fonts`, this PC only via `ToolSettings.PerPcKeys`; row in
  `ui\settings-layout.js`, Shop > Folders on this PC): the customer's Monu-Cad folder is only read, so this row never
  makes the folder and never writes a test file in it (the other folder rows do both; `SettingsBridge.Shop.cs`
  `MonuCadFontsState`, and `SettingsBridge.cs` leaves it out of the folder look-ahead). It says Read only when
  Mcfonts.lst is there; another folder is refused with plain words. Empty shows the Monu-Cad install's Fonts folder as
  the usual folder.
- **Help:** new page `ui\help\monu-cad.md` (Import Monu-Cad, Design tools), plus lines in getting-started.md (the
  Library is no longer "coming" or empty), settings.md, shapes.md (the Library drop-down) and stone-pieces.md.
- **Self-test** (`Tools\Library\MonuCadSelfTest.cs`, new, in `tools\check-build.ps1`): made-up outlines (a square is
  1 piece; a square in a square 1 piece and 1 art; two touching squares 2 pieces; a tiny closed curve is art and a long
  open U an outline to close; a point on an outline counts as inside; a half circle is 2 Beziers ending on the point; a
  closed square is M, 3 L and Z; an emblem is 1 group and no piece; lettering words in capitals; the warnings in plain
  words). On a PC with C:\MONU-CAD_Win'95 (read only, nothing copied): all 14 drawings and 12 emblems convert; SM02
  24 x 12 in, 67 closed / 160 open; DD01 50.2 x 29.28 in, 170 / 53, its emblem base outside the piece; joining per
  item gives the converter's counts on every drawing; each emblem 1 group, no piece. Takes about 0.2 s.
- **Piece counts, adjusted to your answer:** the self-test counts the closed pieces the plan finds before CorelDRAW:
  1 for SM01/02, SD01/02, SSL01/02, DSL01/02, DF01/02 and DD01; FE01 and FE02 2 each with 4 open outlines to close;
  DD02 0 with 10. Those open die/base outlines are then closed along the shared edge and marked as granite pieces inside
  CorelDRAW (your follow-up answer), which a test without CorelDRAW cannot do, so the final piece counts for FE01, FE02
  and DD02 are only seen in CorelDRAW.
- **Setup** (`tools\make-setup.ps1`): nothing new to add (the reader is in DeepCarve.dll, the help page ships with the
  ui folder); the build now stops if a Monu-Cad font (.fnt), font list (Mcfonts.lst), drawing (.mcd) or emblem (.mcc)
  would go into the setup.
- **Choices made without you:** the message box still shows when the import starts from the Library tab, and the same
  words stay on the tab (so the lettering warning cannot be missed); the fonts folder setting is under Shop > Folders on
  this PC (not a Files & storage section); a folder without Mcfonts.lst is refused rather than saved with a warning; the
  tab has no line of explanation under the heading (house style: the button's tooltip says it).
- **Checks:** build check r10-mc3: 7 OK lines (self-tests OK, MonuCadSelfTest included). node --check on app.js,
  preview-mock.js and settings-layout.js; help index.json is valid JSON.
- **To try in CorelDRAW:** see docs\Later.md, Import Monu-Cad.

### Review fixes (2026-12-08): two code reviews checked against the code
Each finding was read against the code first; the demo drawings were only read (from C:\MONU-CAD_Win'95, nothing written
there), with the built add-on's own plan code. No CorelDRAW.
- **Fixed: Monu-Cad lettering was not counted in Letter count.** `StonePage.Read` (LetteringPlace.cs) looked for it only
  when `PieceKinds.KindOf` was null, which happens only for a Shape Builder stone preview, so it never looked. Now every
  top-level shape but a preview is looked at (only a tag read; groups are opened). Letter count and the proof info bar
  now agree, and its letter curves can no longer be taken for a panel.
- **Fixed: a frame with no letters was a solid cut-lettering box.** The reader draws a block's frame even when its font is
  missing; alone in its block it was not taken for a frame, so it was filled with the Lettering shade and counted (DSL01,
  DD01, DD02 with no fonts folder). A lone straight four-sided outline taller than the block's lines together is now a
  frame (`MonuCadPlan.Frame`, used by the drawing and by the word placing), the words tag goes on only when letters were
  filled, and the message's lettering count only counts those blocks.
- **Fixed: a line whose font is missing was counted when the rest of its block was drawn.** Each letter outline now goes
  to the nearest line of its block; only lines that get letters are in the block's words and heights. Checked: with the
  fonts, the words of all 30 lettering blocks of the demo are the same as before; with no fonts, none counts.
- **Fixed: with no closed outline, panel lines turned into granite pieces.** With no closed piece every long open line
  counted as reaching outside, so in Demo_DD02 the rose panel lines and the four double top arcs were closed into a face
  panel and thin strips. With no closed piece, only open lines that come within 0.5 in (or 2 % of the drawing's size) of
  the drawing's edge are closed now: DD02 has 3 (die, base, base top line) instead of 10; the rest is art.
- **Fixed: a new drawing could fall off its page.** The page is sized round the whole drawing but was centered on the
  pieces (DD01 1.6 in off, FE01 2 in, FE02 2.6 in). A new drawing now centers the whole drawing; an open page still gets
  the pieces on its middle.
- **Fixed (small):** an emblem file goes on the selected shape only when it is a granite piece (marked, Shape Builder or
  with granite); the emblem message says "one shape" (one outline is not grouped); the help page names unnamed pieces as
  Letter count does (Piece 1, Piece 2 and the size), and says what happens with no closed outline and with a frame alone.
- **Not changed, and why:** short all-capital epitaph lines ("IN GOD'S CARE") may be guessed as names: the same as any
  capital text typed in CorelDRAW today, and Monu-Cad keeps its text in lowercase, so the file has no case to keep.
  Overlapping letters coming out as holes (one curve, odd-even fill): none of the 14 demo drawings has overlapping
  letters; put in docs\Later.md. Leftover open lines over a closed edge: needs CorelDRAW to see; in docs\Later.md.
- **Choices made without you:** a frame alone with no margin (exactly as tall as its lines) is still filled, since it
  cannot be told from a one-letter line; no demo frame is like that (they are 1.5 in or more taller than their lines).
- **Checks:** build check r10-review: 7 OK lines (self-tests OK; MonuCadSelfTest has new checks for a frame alone, a
  line with a missing font, an open line inside the stone with no closed piece, and every demo drawing with no fonts).

## Round 9 (2026-12-08): change requests match DeepCarve's own

### Final check (in short)
- **What was built:** the change request the add-on would send now has the same layout as the one DeepCarve's own
  Change Request page sent on beta. Orders in Ready to Ship, Ready to Deliver, Delivered or later are refused before any
  window. Copy Change Request copies the reason and opens that order's Change Request page in your browser, once per
  window. The add-on never sets a price, never approves or denies a request.
- **Still off:** "Send change requests to DeepCarve" stays switched off by default (Settings, Admin, this PC). The shipped
  add-on points at production. Nothing was sent to any DeepCarve site; all tests use made-up canned answers.
- **Choices made without you:** listed below under "Choices made without you" and in each batch (prices left to
  DeepCarve, unreadable fields sent empty, finishing not listed, the page opens even when the copy failed).
- **What to try:** below under "What to try in CorelDRAW" first; beta only later, with your OK.
- **Checks:** build check r9-final: 7 OK lines (first run: only the workspace script failed, file in use; rerun r9-final2
  all OK). node --check passed for ui\app.js, ui\common\change-request.js, ui\shapebuilder\sb-corel.js,
  ui\settings-layout.js. tools\make-setup.ps1 made dist\DeepCarveSetup.exe with 268 add-on files (not installed).

### Batch review (second review of round 9; code only; sending still off by default; nothing sent anywhere)
A second review raised 6 points and 1 risk. Each was checked against the code; all 6 were real and are fixed:
- **Proof note kept:** a new proof on a Ready to Ship, Ready to Deliver or Delivered order no longer replaces the green
  "Proof v3 saved ... Uploaded to DeepCarve" note with the amber refusal; the refusal words are added to the end of it.
- **Copy failed:** the browser page is no longer opened in the same press when the add-on's copy fails. The window tries
  its own copy first, while it still has the focus, then asks the add-on to open the page (new open action, once per window).
- **Words:** "Copied. DeepCarve's Change Request page is opening: paste the reason there, make the same changes, then press
  Submit Change Request." The other copy words say "make the same changes" too.
- **Starburst only:** the sent money rows say "services price", never "granite price", for a Starburst-only change.
- **409 with no words:** "DeepCarve refused the change request (409). Nothing was sent." instead of "left production".
- **Shape Builder tooltip:** "The change request for this design was copied for DeepCarve's Change Request page."
- **Risk, written down, not changed:** the payload keeps the old granite and prices with the new sizes. If DeepCarve applies
  the payload as the order when a request is approved, a granite change would be dropped and the old price kept. To check
  on beta at step 4 before sending is ever turned on (docs\Later.md, "Round 9 second review").
- Choice made without you: the refusal after a proof is added to the proof note rather than leaving it out, so you still
  learn why no question came.
- Backups: scratchpad round9-backup\review. Build check r9-review2: 7 OK lines (r9-review: only the workspace script failed,
  file in use). node --check passed for ui\app.js, ui\common\change-request.js, ui\shapebuilder\sb-corel.js.

### Batch cr2-fix (review fixes; code only; sending still off by default; nothing sent anywhere)
Two reviews of batch cr2 raised 12 points; each was checked in the code. 11 were real and are fixed; the price lines point
was a possible problem only and is kept, written down (last item). Fixed:
- **Granite:** the request no longer puts a new granite name on the order row next to the old granite's numbers
  (supplier, stone, bracket). The order rows in the request keep the order's own granite; a new granite is listed only as
  a change, with "Price to be set by DeepCarve". Self-test checks it.
- **Status:** the order's status is read under "order_status" or "status", so an order that left production is always
  refused before the window, and the request's orderStatus is never empty for that reason.
- **Weight:** after a size change the "after" total weight is left empty (the add-on keeps the old weights).
- **Numbers:** order_id and fk_org_id go as whole numbers even when the order details give them as text.
- **Browser page:** opens once per window (pressing Copy again opens no second tab). When neither the copy nor the page
  works, the words say to copy the reason and go to the order list > Actions > Change Request.
- **Words:** the Settings help for "Send change requests to DeepCarve" (ui\settings-layout.js and Docker\SettingsBridge.cs)
  and the Shape Builder tooltip and Request Quote help (ui\shapebuilder\sb-corel.js) now say the order's Change Request
  page opens; old code comments in ui\app.js and sb-corel.js updated; the change log and ui\help\orders.md now say the
  price lines are added only when sent and are not shown in the window; docs\Later.md marks the older text superseded
  and leaves steps 4 and 5 open.
- **Price lines, choice made without you:** kept in the sent request (sending is off, so nothing reads them yet). DeepCarve's
  own price lines hold numbers; ours say "Price to be set by DeepCarve" and use other labels. Step 4 on beta must look at
  the request's review screen; if it shows NaN or approval breaks, the price lines come out before sending is ever on.
- Backups: scratchpad round9-backup\cr2-fix. Build check r9-cr2-fix2: 7 OK lines (the self-test now also checks the
  granite, weight, number, status and page-once fixes); node --check passed for the changed .js files.

### Batch cr2 (code only; sending stays switched off by default; nothing sent to any DeepCarve site)
What was built (details: docs\Later.md, "Order change request", Round 9 block):
- The change request the add-on would send now has the layout of the beta capture (QuoteIntegration section 17): the 11
  keys; `payload` is the order's own save body with the capture's 37 keys, built from the order details the add-on already
  reads, with the new sizes and granite; customer and cemetery copied from the order; snapshot_x1 / snapshot_x2 in the
  capture's shape (Connection\OrderChange.cs: Payload, PayloadRow, Snapshot, PriceDiffs, Body).
- Orders in Ready to Ship, Ready to Deliver, Delivered (or a later status) are refused before any window: "This order has
  left production, so DeepCarve won't take a change request." The proof question is asked only for Confirmed and
  Production; for the others the Orders docker shows those words. A 409 shows DeepCarve's own words.
- Copy Change Request also opens the order's Change Request page in the default browser (owner answer 7):
  "Copied. DeepCarve's Change Request page is opening: paste the reason there." The copied text starts with the reason.
- The add-on never approves or denies a request. Self-test: canned JSON shaped like section 17 (made-up names), run by
  tools\check-build.ps1 (r9-cr2: 7 OK lines).

### Choices made without you
1. **Prices:** the add-on keeps the order's own prices and weights and never sends a new price. The request lists each
   changed piece's price and the Memorial Cost as "$old" to "Price to be set by DeepCarve"; DeepCarve re-prices from its
   own price matrix. The quote price check was not used: it prices for this shop's quote, not the order's organization.
2. **Fields the add-on cannot read** from the order details are sent as null (customer_latitude, customer_longitude,
   order_transaction_id, payment_method, order_taken_from), never made up. ref_file_url falls back to the order's
   ref_file_urls list; isQuoteConverted and isDesignLinked are worked out from the lines and the design id.
3. **Finishing** is still not in the list of changes: the builder's finishing is not proven to match order lines.
4. **Left production** also covers any status word about shipping, delivery, installing, completing or closing (DeepCarve
   refused Ready to Deliver on beta; Ready to Ship and Delivered were not tried).
5. **The page opens** even when the add-on could not copy (since the second review: after the window tried its own copy;
   if that fails too, it asks you to copy the reason from it). Only an
   https DeepCarve address and an order number of letters, digits and dashes are ever opened.

### What to try in CorelDRAW (production add-on, sending off)
- Put an order's stone in CorelDRAW, change its height, Update: Request Change turns navy. Press it, then Copy Change
  Request: the note says "Copied. DeepCarve's Change Request page is opening: paste the reason there, make the same
  changes, then press Submit Change Request." and the browser opens that order's Change Request page; paste into Reason
  for Change. Press Cancel on the site (nothing to submit).
- An order in Ready to Deliver: Request Change is an outline button; pressing it says the order has left production.
- Proof v2 on a Ready to Ship order: no question; the green saved and uploaded note stays, with the plain words added at its end. On a Confirmed order the question still comes.

### What to try on beta (test build only, with your OK)
- Step 4 of docs\Later.md: a test build pointed at beta, an Admin turns on "Send change requests to DeepCarve" on that PC,
  one Request Change (height + 1") on a Production test order, Send. Compare GET /api/order-requests/{id} with the site's own
  ORR-20261208-29140; check the five null fields and the price rows; have it denied on the site. The shipped add-on keeps
  pointing at production and the switch stays off there.

### Questions for you
- Is "Price to be set by DeepCarve" (keeping the old price on the request) what you want, or should the add-on ask
  DeepCarve for the new price first?
- Should finishing changes ever be listed, or always be changed on the DeepCarve site?

## Round 8 (2026-12-08): Starburst flat price, funeral homes without contacts, status notices

Built from your answers to the round 7 questions. Built in the code only: nothing installed, nothing tried in CorelDRAW,
nothing sent to deepcarve.online or beta (every check used made-up DeepCarve answers). The shipped add-on still points at
production. Change requests are still switched off. The details of each batch are in the "Round 8" sections below.

What was built:
- **Starburst is one flat price per piece** (your answer 6). Request Quote no longer measures Starburst. It only looks
  whether Starburst shows anywhere on each piece's face pages (a shape in the Starburst fill, Starburst lettering, or a
  whole face in Starburst). Each piece that has any gets DeepCarve's Starburst service once, at quantity 1, however many
  Starburst designs it has. The price is DeepCarve's own ($350 on both sites): "Starburst on Die: $350.00 (DeepCarve's
  price)." Square feet are gone from the messages, the tooltips and the help.
- **A funeral home with no contacts can be used** (your answer 3). In "Who is this quote for?" its Contact menu shows
  **No contact (use the funeral home)**, and the quote gets the funeral home's own name and e-mail. A funeral home that has
  contacts still needs one chosen.
- **Changed in DeepCarve also covers the status** (your answer 4). An order you opened on this PC that moved to another
  status shows the notice, for example "Status: Production to Ready to Ship". A move to Design uploaded after this PC
  uploaded a proof to that order is your own doing and gives no notice. No new call and no timer.
- **Not built in round 8:** your answer 7 (Copy Change Request also opens the order's Change Request page in the browser).
  It is written down in docs\Later.md and goes with the change request rebuild from the beta test (QuoteIntegration
  section 17).

Choices made without you (please check):
1. A quote made before today that holds the Starburst at a square-feet number (for example 3.47) gets quantity 1 at the
   next Request Quote without asking.
2. A Starburst whose number was changed on the site to anything but 1, or one added by hand, is still asked about (Keep /
   Replace), and the window shows its number (for example "Starburst x 0.5").
3. Starburst inside a PowerClip is still not counted, and the message says so when it is the piece's only Starburst.
4. With no contact, the quote's contact field is sent empty (null), the same way the first quotes were saved.
5. If DeepCarve has more than 2,000 contacts, "No contact" is refused (a missing contact may just be unread): make that
   quote on the DeepCarve site.
6. Only a move to "Design uploaded" counts as caused by a proof upload from this PC. An upload up to 2 minutes before the
   status was read still counts as your own; an upload that failed, or went to the other site (beta or production), does
   not.
7. The first time the add-on sees an order's status there is no notice, so the update itself gives no flood of notices.

What to try in CorelDRAW (after the next setup, with CorelDRAW closed while it installs; beta first; Save quote only,
then archive the test quote on the site):
1. Make a one-piece Bevel in the Shape Builder and put it in CorelDRAW. Put a Starburst square on its face page, press
   Request Quote, and choose a funeral home that has contacts and one of them: the quote on the site has one Starburst at
   quantity 1, and the message says "Starburst: $350.00 (DeepCarve's price)."
2. Add a second Starburst shape on the same face page and press Request Quote again: still one Starburst on the quote.
3. Make a Die and Base, Starburst on the Die only: the Die's line gets one Starburst, the Base none.
4. Make a new stone and press Request Quote; choose a funeral home with no contacts: the Contact menu says "No contact (use
   the funeral home)" and Use is on. Press Use: the quote on the site shows that funeral home with its own name and e-mail.
5. Choose a funeral home with contacts: Use stays off until a contact is chosen.
6. In the Orders docker, open a beta test order (no notice the first time). Have its status changed on the site, press
   Refresh: the row says Changed in DeepCarve, with "Status: (old) to (new)". Open it, Refresh again: no notice.
7. On a beta order in Revise, save and upload a proof, then Refresh: if it moved to Design uploaded, no notice. If it moved
   to another status, tell us which.

Final check:
- Build check (`-Name r8-final`): all 7 OK (check build, DeepCarve Files and Setup, self-tests, window page, shape builder
  ids, 3D Proof page, workspace script).
- `tools\make-setup.ps1`: made `dist\DeepCarveSetup.exe` with 268 add-on files (the same as round 7: no file was added).
  Not installed.
- `node --check` passes on app.js, sb-app.js and sb-corel.js; every `<script src>` in the pages exists;
  `ui\help\index.json` reads as valid JSON.
- Doc fix: docs\Later.md now notes your answer 7 under the order change request.

## Round 8 review (2026-12-08): fixes after reading the three batches again

Built in the code only: nothing installed, nothing tried in CorelDRAW, nothing sent to deepcarve.online or beta.

Fixed:
- Status notices: a proof upload from this PC that failed or was refused no longer counts as this PC's own. Before, it
  could hide a later "Status: Revise to Design uploaded" made by someone else until the program restarted.
- Status notices: an own upload must also be newer than the last Refresh that still showed the old status (kept in
  memory only, so Refresh still writes nothing). Before, an upload days after the status was saved hid a later move.
- Status notices: each uploaded proof now keeps the DeepCarve site it went to. A proof uploaded to beta from a test build
  no longer hides a move of the production order with the same number. Proofs uploaded before this count for
  production only.
- Keep / Replace: a Starburst's number is shown whenever it is not 1 (for example "Starburst x 0.5"), so it is plain that
  the number is what changed on the site.
- Change request: a piece whose Starburst is only inside a PowerClip is no longer listed as "Starburst: Yes to None". Its
  Starburst is not compared with the order, as Request Quote skips it; the note now says so.

Choice made without you (written down, code unchanged):
- A quote saved before round 8 holds the add-on's Starburst at a square-feet number. At the next Request Quote that
  Starburst gets quantity 1 without asking, whatever number DeepCarve now shows for it, also when someone changed that
  number on the site. Reason: DeepCarve may have stored the square-feet number its own way, and your answer was one
  $350 Starburst per piece. A quote made from today on asks about any number other than 1 (Keep / Replace).

Still possible: when this PC uploads a proof and, before the next Refresh, the order goes back to Revise and someone
else uploads one again, that second move is not told. Nothing between two Refreshes can be seen.

Build check (`-Name r8-review`): all 7 OK (a new self-test check covers the PowerClip case). No page script changed.

## Round 8, batch st (2026-12-08): "Changed in DeepCarve" also covers the status

Your answer 4: yes. Built in the code only: nothing installed, nothing tried in CorelDRAW, nothing sent to deepcarve.online
or beta (the checks use made-up DeepCarve answers).

What changed:
- When an order you opened on this PC has moved to another status in DeepCarve since this PC last saw it, its row shows
  **Changed in DeepCarve**, and the words say, for example, "Status: Production to Ready to Ship", in the same words
  the order list shows (Revise, Design uploaded, Confirmed, Production, Ready to Ship, Ready to Deliver, Delivered).
- Still no new call and no timer: the order list (sign-in, docker load, Refresh) and the order details read when you
  open an order.
- The first time the add-on sees an order's status there is no notice. This is also true for every order you opened
  before this change, so the update itself gives no flood of notices.
- Opening the order saves the status as seen, as for the pieces. A list read that started before you opened the order
  never brings back the older status as a notice.
- This PC's own doing: the only action of the add-on known to move an order's status is uploading a proof (Design
  Proof). When this PC (the Orders docker or DeepCarve Files) uploaded a proof to an order and the order then moves to
  **Design uploaded**, there is no notice. Any other status change after an upload is still told.
- The help (Orders > Changed in DeepCarve) and the notice's tooltip say this.

Choices made without you:
- Only a move to "Design uploaded" counts as caused by a proof upload. That a proof upload moves the order there was
  noted in round 7 but never seen on beta; if DeepCarve uses another status, it is one word to change.
- Cut File and picture uploads, order notes and quotes are not treated as moving the status (none is known to). A sent
  change request is not either: sending is switched off, and what DeepCarve does to the status is to be seen in the
  beta test you OK'd (answer 2).
- When the status and the pieces both changed, the status is listed first.
- This PC now also keeps each watched order's status word (no names, e-mails or prices); Save shop setup still leaves
  the list out.

Build check (`-Name r8-st`): all 7 OK. `node --check` passes on app.js; `ui\help\index.json` is valid JSON.

What to try (beta first, read only on the site's side except the status change itself):
1. Open a beta test order in the Orders docker (no notice the first time). Have its status changed on the site (for
   example Confirmed to Production), press Refresh: the row says Changed in DeepCarve, pointing at it shows "Status:
   Confirmed to Production". Open it: the words are at the top; Refresh again: no notice.
2. Change the status again on the site, then open the order without pressing Refresh: the words show once; Refresh
   afterwards gives no notice.
3. On a beta order in Revise, save and upload a proof from this PC, then Refresh: if it moved to Design uploaded, no
   notice. Note which status it moved to (if another, tell us: the add-on must learn that word).

Fixed after review (build check `-Name r8-st-fix`):
- A proof upload now counts as this PC's own from the moment it starts, not only once it has finished. Before, opening
  the order while the upload was still running could show a false "Status: Revise to Design uploaded".
- An upload up to 2 minutes before the status was last read still counts as your own (upload times are kept to the
  whole second). The cost: if someone else uploads a proof to the same order within those 2 minutes, that move is not
  told.
- Opening an order now always saves its status as seen, even when its details could not be read. Before, the row could
  tell the same status change again at the next Refresh.
- A proof upload still running in DeepCarve Files is not seen by the Orders docker until it finishes (they are two
  programs).
4. While a proof upload to a beta order in Revise is still running, open that order in the Orders docker: there should
   be no status notice.

## Round 8, batch nc (2026-12-08): a funeral home with no contacts can be used

Your answer 3: yes. Built in the code only: nothing installed, nothing tried in CorelDRAW, nothing sent to deepcarve.online
or beta (the checks use made-up DeepCarve answers).

What changed:
- In **Who is this quote for?**, a funeral home or retailer with no contact in DeepCarve can now be chosen. Its Contact
  menu shows one plain choice, **No contact (use the funeral home)**, and **Use** makes the quote with the funeral home's
  own name and e-mail.
- A funeral home that has contacts works as before: one of its contacts must be chosen (no "No contact" choice there).
- Use stays off only when there is no e-mail at all (not for the contact, not for the funeral home), with the reason.
- This PC still remembers only the ids picked for the stone (the funeral home, and no contact), never a name or e-mail.

Choices made without you:
- On the quote, the contact field DeepCarve keeps (`fk_client_org_user_id`) is sent as empty (null), the same way the
  add-on's first quotes were saved before there was a customer window. It is not left out and not set to 0.
- If DeepCarve has more contacts than the add-on reads (over 2,000), a funeral home that shows none might really have
  some, so "No contact" is refused there and the window says to make that quote on the DeepCarve site. Its Contact
  menu then reads "No contact read" (not "No contact (use the funeral home)"), so it does not offer a choice that Use
  refuses. The help page says this too.

Build check (`-Name r8-nc`): all 7 OK. `node --check` passes on sb-corel.js; `ui\help\index.json` is valid JSON.

What to try (on beta, with the OK you gave in answer 1; Save quote only, then archive it):
1. Press Request Quote for a new stone, choose a funeral home with no contacts: the Contact menu says "No contact (use
   the funeral home)" and Use is on. Press Use: the quote on the site shows that funeral home as the customer, with its
   own name and e-mail.
2. Choose a funeral home that has contacts: the Contact menu asks for a contact and Use is off until one is chosen.
3. Press Request Quote for another new stone: the window opens with the funeral home from step 1 chosen.

## Round 8, batch sp (2026-12-08): Starburst is a flat $350 per piece

Your answer 6: no measuring; $350 per instance covers any Starburst design. DeepCarve's Starburst service is already set
to Per piece, 350, minimum 350 on both sites. Built in the code only: nothing installed, nothing tried in CorelDRAW, nothing
sent to deepcarve.online or beta (the checks use made-up DeepCarve answers with 350 / 350).

What changed:
- Request Quote no longer measures Starburst. It only looks whether Starburst shows anywhere on each piece's face pages
  (a shape in the Starburst fill, Starburst lettering, or a whole face in Starburst). Each piece that has any gets
  DeepCarve's Starburst service once, at quantity 1, however many Starburst designs it has.
- The price still comes only from DeepCarve's answer. The message reads, for example, "Starburst on Die: $350.00
  (DeepCarve's price)." (one piece: "Starburst: $350.00 (DeepCarve's price).").
- Gone: square feet, the rounding, "could not be measured" and the check for an area larger than the piece, in the
  messages, tooltips and help.
- Still left off with a plain message: a Starburst service that is not priced per piece, no Starburst service, a service
  list that could not be read.
- The change request window shows Starburst as Yes or None for each piece; the Changed in DeepCarve words show
  "Starburst added", with no square feet.

Choices made without you:
- A quote made before today that holds the Starburst at a square-feet number (for example 3.47) gets quantity 1 at the
  next Request Quote without asking.
- A Starburst whose number was changed to anything but 1 on the site, or one added by hand, is still asked about with
  Keep / Replace. For a changed one, the window also lists this stone's own Starburst as removed in DeepCarve: Keep keeps
  the number set on the site, Replace puts back quantity 1.
- Starburst lettering now counts (before, only by its outline). A shape whose outline CorelDRAW cannot read counts when
  its fill reads as Starburst.
- Starburst inside a PowerClip is still not counted (as in round 7). The message names it only when that piece has no
  other Starburst; a piece with Starburst elsewhere is on the quote once anyway.
- On an order, a line that already holds a Starburst at any number counts as Yes, so it is not listed as a change.
- After the review: a Starburst inside a PowerClip on a face page that belongs to no piece of a stone with several pieces
  is now named as inside a PowerClip (before, the message only said it belongs to no piece). Two code comments were
  corrected; nothing else changed.

Build check (`-Name r8-sp`): all 7 OK. `node --check` passes on sb-app.js and sb-corel.js; `ui\help\index.json` is valid
JSON.

What to try in CorelDRAW (after the next setup, with CorelDRAW closed while it installs):
1. Import the faces of a Die and Base. Put a Starburst square on the Die's front page and another on its back page.
   Request Quote (on beta, or on production with your OK): the Die's line gets one Starburst; the message says
   "Starburst on Die: $350.00 (DeepCarve's price)."; the Base gets none.
2. Fill a line of lettering on the Base's front page with Starburst and press Request Quote again: the Base gets one
   Starburst, the Die still one.
3. Put a Starburst shape inside a PowerClip on a piece with no other Starburst: the message says it is inside a
   PowerClip and it is not on the quote.
4. On the site, change the Die's Starburst to 2, then press Request Quote: Keep / Replace is asked.

## Round 7 (night of 2026-12-07): change requests, order notices, Starburst per piece, quote customer

Built in the code only. Nothing is installed, nothing was tried in CorelDRAW, and nothing was sent to deepcarve.online or
beta: every check used made-up DeepCarve answers. The shipped add-on still points at production. The details of each
batch are in the "Round 7" sections further down and in `docs\Later.md`.

Final check:
- Build check (`-Name r7-final`): all 7 OK (check build, DeepCarve Files and Setup, self-tests, window page, shape
  builder ids, 3D Proof page, workspace script).
- `tools\make-setup.ps1`: made `dist\DeepCarveSetup.exe` with 268 add-on files (one more than round 6: the new change
  request window, `ui\common\change-request.js`). Not installed.
- `node --check` passes on every page script changed today; every `<script src>` in the pages exists;
  `ui\help\index.json` reads as valid JSON.

### What was built

1. **Starburst per piece.** Request Quote measures the Starburst on the stone's face pages, rounds it to 2 decimals of a
   square foot, and puts DeepCarve's "Starburst" service on that piece's quote line. DeepCarve works out the price; the
   message shows DeepCarve's own answer, for example "Starburst 3.47 sq ft: $416.40 (DeepCarve's price)". The add-on never
   works out $120 x the square feet or the $200 minimum itself. Its own Starburst is never asked about in Keep / Replace.
2. **Who the quote is for.** The first Request Quote for a stone opens **Who is this quote for?**: DeepCarve's active
   funeral homes and retailers (search by name or town), then the contacts at the one you choose. **Use** makes the quote
   for them; Cancel makes none. "Customer to be chosen" is gone. Revising a quote never asks again.
3. **Changed in DeepCarve.** An order you opened on this PC that was later changed in DeepCarve shows **Changed in
   DeepCarve** (amber) on its row, and its details list what changed (size, granite, finishing, services, a piece added or
   removed, the inscription). No new call and no timer.
4. **Change request.** With an order's drawing in front, the Shape Builder's last button reads **Request Change**; a new
   proof (v2 or later) on an order in Confirmed or later asks "Send DeepCarve a change request?". Both open one window
   that lists What / On the order / In this drawing. **Sending is switched off**: the navy button is **Copy Change
   Request**, which copies the reason and the changes for DeepCarve's own order list > Actions > Change Request. A new
   setting, **Send change requests to DeepCarve** (Settings > Shop > DeepCarve orders, this PC only, Admin to turn on), is
   off and must stay off until the beta test below.
5. **Review fixes** from four checkers (listed in the sections below), each with a self-test.

### Choices made without you

- Starburst has no price line in the Shape Builder (your answer 3); its price shows only in the message after Request
  Quote. A Starburst quantity changed by hand on the site is replaced by the new measurement at the next Request Quote.
- Starburst is measured on the face pages only, at the press. Starburst lettering and Starburst inside a PowerClip are
  not counted. A Starburst changed on a face page is not seen until Request Quote is pressed again (the tooltip says so).
- The quote customer pick is remembered per stone and as the last pick on this PC (only which ones, never a name or an
  e-mail). Only active funeral homes and retailers are listed. A funeral home with no contact, or no e-mail anywhere, is
  refused. At most 2,000 contacts are read.
- Changed in DeepCarve: opening the order counts as seeing it; status changes give no notice; only the last 500 orders
  opened on this PC are watched; DeepCarve Files shows no notices; OK is an outline button.
- Change request: off means copy only (no browser is opened); the switch is per PC; finishing is not compared; a proof
  uploaded again later does not ask; a request DeepCarve declined still counts as "Pending" on this PC.
- What the change request would send as `payload` is a plain copy of the changed order for now. It must be rebuilt from
  the beta capture before the switch is ever turned on.

### What to try in CorelDRAW

1. Close CorelDRAW and run `dist\DeepCarveSetup.exe` (rounds 6 and 7 together, with the price change; owner answer 1).
2. Shape Builder: build a Bevel and put it in CorelDRAW. Press **Request Quote**: the **Who is this quote for?** window
   opens. Search by a town, pick a funeral home with one contact (it is chosen for you), press Cancel: no quote, and the
   message says so. (Do not press Use on production until question 1 below is answered.)
3. Import the faces, put a 12 x 12 Starburst square on a face page. With question 1 answered (on beta, or on production
   with your OK), Request Quote should show "Starburst 1.00 sq ft" and DeepCarve's price ($200, the minimum). Cut a 6 x 6
   hole in it: 0.75 sq ft.
4. Orders docker: open an order (no notice the first time). On the site, change that order's height, then press Refresh:
   the row says **Changed in DeepCarve**; open the order: the words are at the top; OK hides them.
5. Open an order's drawing, put its stone in with the Shape Builder, change the height, Update in CorelDRAW: the last
   button reads **Request Change** in navy. Press it: the window lists one size change. Cancel sends nothing. Press again,
   **Copy Change Request**, and paste into Notepad: the reason and the change are there.
6. Save a proof v2 on a Confirmed order: "Send DeepCarve a change request?" comes up; **Not now** does nothing.
7. Settings > Shop > DeepCarve orders: **Send change requests to DeepCarve** is shown to an Admin account and is off.
   Leave it off.
8. Beta change request capture (only with your OK; beta only, production stays untouched):
   1. On beta, read only: note which order statuses offer Actions > Change Request.
   2. On one beta test order, use the site's own Actions > Change Request: change the height by 1", reason "DeepCarve
      test (CorelDRAW add-on, safe to delete)", Submit Change Request. Capture the request in the browser's network
      panel and save it with the names and e-mails taken out.
   3. Ask an admin to set that request to declined (never approved). Note whether any e-mail went out.
   4. The payload, the change words and the self-test are then rebuilt from that capture (in code).
   5. A test build pointed at beta (never the shipped add-on): an Admin turns the switch on for that PC, makes one Request
      Change on the same beta order (height + 1"), Send. Compare it with step 2, then have it declined. The add-on log
      should say only "change request: ORR-... sent (n changes)".
   6. Production: the switch stays off until you say so.

### Questions for you

1. May we make one beta test quote for a funeral home (Save quote only, then archive it), to check the customer, contact
   and e-mail show on the site, and that the Starburst price comes back as 200 / 416.40 / 200 for 1.00 / 3.47 / 0.50 sq
   ft?
2. May one change request be made on beta with the site's own screen, and one from a test build, each then declined?
   They may e-mail the order's customer address.
3. Should a funeral home with no contacts be usable, with its own name and e-mail on the quote?
4. Should Changed in DeepCarve also cover status changes? (Built: no.)
5. Should a proof on an order in Confirmed or later offer a change request? (Built: yes; none for Revise and Design
   uploaded.) Should Copy Change Request also open the order's Change Request page in DeepCarve?
6. If DeepCarve refuses decimal quantities, should the Starburst be rounded up to whole square feet?

---

The rest of this file is round 6 (afternoon and evening), then the Round 7 batch notes.

Everything below is built in the code only. Nothing is installed (owner answer 1: wait, and install together with the
price change while CorelDRAW is closed). Nothing was tried in CorelDRAW or sent to deepcarve.online or beta: the tests
use made-up DeepCarve answers.

## Final check

- Build check (`-Name r6-final`): all 7 OK (check build, DeepCarve Files and Setup, self-tests, window page, shape
  builder ids, 3D Proof page, workspace script).
- `tools\make-setup.ps1`: made `dist\DeepCarveSetup.exe` with 267 add-on files (89 MLC fonts and 2 license papers,
  4 Geist fonts). Not installed.
- Every page script changed today passes `node --check` (42 files); `ui\help\index.json` reads as valid JSON.

## Is the 3D modeler up to date?

In the code, yes. The 3D Proof docker builds its stones with the Shape Builder itself, so it already has today's
Shape Builder changes (Rock Pitch chip tones on gray faces, Starburst shown as a look). The new setup file has all of
it. **The copy in your CorelDRAW is not up to date** until you run the new setup (see "What to try", step 1).

## What was built

1. **Request Quote.** The Shape Builder no longer asks DeepCarve for prices while you work. At the end of the steps a
   navy **Request Quote** button makes a draft quote in DeepCarve (one line per piece), or revises the one already made
   for that stone. The price lines then show DeepCarve's own prices. Until you press it the lines say Request Quote;
   while DeepCarve works, Checking; signed out, Sign in for price. A stone in an order's drawing makes no quote
   ("On order"). Only "Save quote" is ever done, never "Save and send": nothing is e-mailed.
2. **Finishing on the quote.** Faces you changed from the shop standard (or set to Bill it), edges and additions go on
   the piece's quote line as DeepCarve's own finishing groups and finishes, using beta's real lists. Anything DeepCarve
   has no match for says **Add in DeepCarve** (red) with the reason, and is not sent.
3. **Keep, Replace or Cancel.** Revising a quote that someone added finishing, services or discounts to on the site asks
   each time, in a small window that lists them (owner answer 5).
4. **Copied stones.** A stone copied on its page gets its own id when you press Request Quote (one undo step), so it
   gets its own quote (owner answer 7).
5. **Starburst as a service.** In the Shape Builder, Starburst stays a look with no price line. At Request Quote the
   add-on measures the Starburst on the stone's face pages in square feet and puts DeepCarve's "Starburst" service on
   that piece's quote line (owner answer 3).
6. **Who may edit shapes.** Only your DeepCarve account decides: an Admin, or an account allowed to change pricing
   settings, sees the Admin switch and the shape Save and edit buttons (Edit points too). Everyone else does not see
   them (owner answer 11). The PC switch is now called **Developer checks on this PC**.
7. **Size typing.** Granite size boxes take fractions and feet and inches, feet first: `36 1/2`, `1' - 6"`, `1'6"`,
   and with a dash `1-8`, `2-6`, `3-4` (owner answer 12). Settings has an **Inches / Ft - Inch** toggle (answer 13).
   The Panels tab is inches only.
8. **Price lists** are read again at every sign-in and at least once a week (owner answer 10).
9. **Place inscription** places three plain texts per person: first name, last name, and the two dates stacked
   (owner answer 16).
10. **Rock Pitch on gray faces** keeps its light and dark chips in the 3D view (owner answer 17).
11. **Cleanup:** five on/off settings are read the shared way (owner answer 14). Nothing changes for you.

## Choices made without you (please check)

- The quote's client is "Customer to be chosen" with the account's own e-mail; you pick the funeral home or retailer on
  the quote in DeepCarve (see question 1 below). (Replaced by round 7, batch cp below: you now choose the funeral home or retailer when you press Request Quote.)
- The quote's reference is the stone's name plus the first 8 characters of its id, for example
  "Bevel (Shape Builder a1b2c3d4)", so two stones with the same name never mix.
- Pressing Request Quote again changes the same draft. A true new revision number is not used yet, because it was
  never tried on beta.
- Starburst: the service you added is priced per piece ($120 times the quantity, $200 minimum), so the add-on sends the
  measured square feet as the quantity. Lettering or a polished panel on top of Starburst is not taken out of the area.
  Starburst inside a PowerClip is not counted (the message says how many).
- Finishing names: Tablet "Rooftop (Gable)" is sent as Gable Top; tapered, convex and concave ends, bottoms and wing
  faces are not sent (Add in DeepCarve). The full list is in `docs\Later.md`.
- "Pricing settings" permission: the add-on reads the site's `pricing_settings` area, else `price_matrix`. The exact
  name was never seen on the site. Admin and pricing-settings accounts get the same Shape Builder rights.
- Size typing: `1-12` is refused (inches after feet must be under 12), and `1-1/2` is refused because it could mean
  1 1/2" or 1' 1/2".
- Place inscription: the first name text holds the first and middle names.

## What to try in CorelDRAW

1. Close CorelDRAW and run `dist\DeepCarveSetup.exe` (today's work and the price change together, owner answer 1).
2. Open CorelDRAW. Shape Builder: build a Bevel. The price lines should say **Request Quote**, with no prices yet.
3. Type sizes into a granite size box: `1-8`, `2-6`, `1' - 6"`, `36 1/2`. Each should be taken. `1-13` should be
   refused with a message.
4. Settings > Stones > Shape Builder: flip **Inches / Ft - Inch** and check the size words change.
5. Sign in with an account that is not Admin: the Admin switch and the shape Save and edit buttons should be gone.
6. Put the stone in CorelDRAW, go to the last step and press **Request Quote** (only after question 2 below is
   answered, since this makes a real draft quote on deepcarve.online). Check the quote in DeepCarve: one line per
   piece, prices match the add-on's lines, and nothing was e-mailed.
7. Import the faces, put a Starburst panel on a face page, press Request Quote again: the quote should show Starburst
   with the square feet at $120, at least $200.
8. Copy the stone on its page (Ctrl+D) and press Request Quote with the copy selected: it should get its own quote.
9. On the site, add a finishing line to that quote, then change the stone and press Request Quote: the Keep / Replace
   / Cancel window should list it.
10. Open DeepCarve > 3D Proof: the stones should show, with Rock Pitch chips on gray faces.
11. Orders: Place inscription on an order with two names: three texts per person.
12. Panels tab: sizes in inches only.

## Not done, and why

- **Change request for an order's design change** (owner answer 5): not built. You showed the order's Change Request in
  DeepCarve's Actions menu, but the add-on has no change-request call yet: what it must send (the order's whole save,
  the before and after) was never tried, even on beta. Today a stone on an order simply makes no quote. The
  "an order changed in DeepCarve, let me know" side is not built either. (Both built in round 7, batches on and cr
  below; sending a change request is switched off until the beta test.)
- **Starburst service missing:** the add-on looks for a DeepCarve service named exactly "Starburst". The service was
  added on beta and on production this afternoon (Gemstone Memorials, $120, $200 minimum; production's two Metal Vase
  types left out, since Starburst is on granite). If a site, an item type or a granite has no Starburst service, the
  quote is made without it and the message says "DeepCarve has no Starburst service yet": add it on the quote in
  DeepCarve. The add-on never creates the service itself. No Starburst quote has been tried yet, even on beta (step 7
  above checks it).
- **Choosing the funeral home or retailer** in the add-on: not built. The site calls that list them were never recorded
  (question 1). (Built in round 7, batch cp below.)
- **A true new quote revision** (a new version number): not used, never tried on beta.
- **Lettering outward contour** (owner answer 18): still to do together.
- **3D Proof Save Picture on a completed order** (owner answer 15): needs CorelDRAW, not tried.
- **Granite fills that map to services** other than Starburst: later, as owner answer 3 says.

## Questions for you

Two things to settle before the first Request Quote on production:

1. **Who is the quote's client?** Today the add-on saves the quote with the client "Customer to be chosen" and the
   account's own e-mail, and you pick the funeral home or retailer on the quote in DeepCarve. Owner answer 4 says the
   client is the funeral home or retailer. Is the placeholder all right until a picker is added to the add-on, or should
   Request Quote wait for a picker? (Batch q3: the picker could not be built yet. The site calls that list the
   organizations and their contacts were never recorded, and a quote for a chosen organization was never tried on
   beta. What is needed is in docs\Later.md, "Quote customer picker". OK to record those on beta, Save quote only?)
   (Replaced by round 7, batch cp below: you now choose the funeral home or retailer when you press Request Quote.)
2. **First production try:** the first Request Quote will make a real draft quote on deepcarve.online. Before it, we
   need one real answer from DeepCarve to check that each line's `lineRef` is its line number (1, 2, 3...). If it is
   not, Request Quote fails safely with "could not be read" and nothing is saved. OK to make one test quote for this?

Nothing is e-mailed either way: the add-on only does what the site's "Save quote" does.

## Round 7, batch sb: Starburst per piece (night, code only)

The Starburst on the quote now follows the service you added exactly (DeepCarve stores it as Per piece: $120 times the
square feet, $200 minimum). Nothing was sent to
any DeepCarve site; the checks used saved answers in the shape beta gives.
- The square feet are rounded to 2 decimals the usual way (3.255 is 3.26, 3.4604 is 3.46). Before, they were always
  rounded up. Less than 0.01 sq ft puts no Starburst on the quote.
- DeepCarve works out the price. The add-on asks DeepCarve for the price and shows DeepCarve's answer:
  "Starburst 3.47 sq ft: $416.40 (DeepCarve's price)." It never works out $120 x the square feet or the $200 minimum.
- If the Starburst service is ever changed to anything but Per piece, the Starburst is left off and the message says so.
- If the measured area is more than the whole piece, it is treated as a measuring fault: left off, and said.
- The Starburst the add-on put on a quote is never asked about in the Keep / Replace window, even if DeepCarve shows a
  different number of square feet for it. A second Starburst someone added by hand in DeepCarve is still asked about.

Choices made without you (also in docs\Later.md):
- A Starburst quantity you change by hand on the DeepCarve site is replaced by the new measurement at the next Request
  Quote, without asking.
- No Starburst price line in the Shape Builder (your answer 3): the price shows only in the message after Request Quote.
  Is that right?

To try (beta first, with your OK): a price check with a Starburst of 1.00, 3.47 and 0.50 sq ft should answer 200, 416.40
and 200. In CorelDRAW: a 12 x 12 Starburst square on a face page should say 1.00 sq ft; with a 6 x 6 hole cut in it,
0.75.

Questions:
- If DeepCarve refuses decimal quantities, should the Starburst be rounded up to whole square feet?

## Round 7, batch cp: who the quote is for (night, code only)

This answers question 1 above. "Customer to be chosen" is gone. Nothing was sent to any DeepCarve site; the checks used
saved answers in the shape beta gives (made-up names and example.com e-mails).
- The first time you press Request Quote for a stone, a small window asks **Who is this quote for?** It lists DeepCarve's
  active funeral homes and retailers (type part of a name or town to find one) and then the contacts at the one you
  choose. These are the same lists as DeepCarve's New Quote screen. Press the navy **Use** to make the quote, or Cancel to
  make none.
- The quote gets the funeral home or retailer, the contact, the contact's name, and the contact's e-mail (or the funeral
  home's, when the contact has none). If neither has an e-mail, Use stays off and says why in red. A funeral home with no
  contact in DeepCarve cannot be used either: add the contact on the DeepCarve site.
- Revising a quote does not ask again and never changes its customer.
- This PC remembers only which ones you picked, never a name or an e-mail. The window opens with them chosen.
- Still nothing is e-mailed: only "Save quote".

Choices made without you (also in docs\Later.md):
- You asked to remember the pick "per order". A stone on an order makes no quote, so the pick is remembered per stone,
  and also as the last pick on this PC. A new stone opens the window with your last pick chosen, and you still press Use.
- Only active funeral homes and retailers are listed. One with no "active" mark at all is treated as not active.
- The add-on reads at most 2,000 contacts (40 pages of 50). If DeepCarve has more, the window says so.
- Your own account e-mail is no longer used when the contact and the funeral home have none: the quote is refused instead.

To try (beta first, with your OK, then archive the test quote): Request Quote on a new stone, pick a funeral home and a
contact, Use. On the site, check that the quote shows that funeral home, contact and e-mail, and who the sales rep is.
In CorelDRAW: search the list by a town, pick a funeral home with one contact (it is chosen for you), Cancel (no quote,
the message says so), press again (your pick is chosen), Use. Then change the stone and press again: no window.

Questions:
- A quote made for a funeral home was never tried, even on beta. OK to make one beta test quote (Save quote only, then
  archive it)?
- Should a funeral home with no contacts be usable, with its own name and e-mail on the quote?

### Batch cp, checked and fixed (night, code only)

Three things were found when the batch was checked, and fixed:
- If you opened another stone (or another order came to the front, or you changed the stone) while the "Who is this
  quote for?" window was open, Use could have sent the first stone's sizes and granite to the other stone's quote. Now
  nothing is sent and the message says: "The stone changed while the window was open. Nothing was sent. Press Request
  Quote again."
- The funeral home and contact names and e-mails were kept in memory after Cancel. Now they are dropped as soon as the
  window has its lists, and Use reads the lists again from DeepCarve (a second or two longer) and checks your pick
  against them.
- If DeepCarve sent the same page of contacts again and again, a contact could show up many times in the Contact menu.
  Now each contact shows once, and reading stops when a page has no new contact.
- Smaller: the 2,000-contacts note is gray, not red (it is a warning, Use still works).

## Round 7, batch on: "Changed in DeepCarve" (night, code only)

This is the first half of your answer 5: when an order is changed in DeepCarve, the design tool lets you know. Nothing
was sent to any DeepCarve site; the checks used saved answers in the shape of the order layout file (made-up names).
- An order you have opened on this PC that was changed in DeepCarve since then shows **Changed in DeepCarve** (amber) on
  its row in the Orders docker. Point at it to see what changed.
- Open the order: the same words are at the top of its details, for example "Item 1 Bevel: size 24 x 10 x 12 → 30 x 10
  x 12", "Item 2 Base: granite Georgia Grey → Jet Black", "Item 1 Bevel: Starburst added (3.25 sq ft)", "Item 3 Base
  added", "Item 2 removed", "The inscription was changed (names, dates or epitaph)." Opening the order saves it as seen;
  OK hides the words.
- No new call and no timer: it uses the order list (sign-in, docker load, Refresh) and the order details read when you
  open or follow an order (they were already read for the inscription).
- Compared: each piece's type, size, quantity, granite, finishing (group, finish and sides) and services (name and
  quantity). The inscription is compared only when you open the order. Not compared: notes, documents, prices, discounts,
  status, revision and the last-changed time.
- The first time you open an order on this PC there is no notice: it is what the add-on compares with next time.
- The Shape Builder shows "Changed in DeepCarve" beside the order when that order's drawing is in front.

Choices made without you (also in docs\Later.md):
- Opening the order counts as seeing the change (your words: "until the user opens the order"). The words stay in the
  details until you press OK or close CorelDRAW.
- OK is an outline button, not navy: the order's navy button stays Make proof (one navy button per view).
- No "Open in DeepCarve" button: the web address of an order's page on the site was never recorded.
- Status changes do not raise a notice (the status already shows on the row, and this PC's own proof upload changes it).
- DeepCarve Files shows no notices (it would write this PC's settings file at the same time as CorelDRAW).
- Only orders opened on this PC are watched, at most 500; the oldest drops off.
- The list and the order details are compared each with their own last copy, so a list row that carries less than the
  details (for example no finishing) never looks like a change.

To try (beta first, with your OK): open a beta test order in the Orders docker, change its height on the beta site,
press Refresh: the row says Changed in DeepCarve with the size words; open it: the words are at the top, the row loses
the notice; OK hides them; Refresh again: no notice. Then change the inscription on the site and open the order again:
"The inscription was changed". The add-on log should show no new DeepCarve call for any of this.

Questions:
- Should "Changed in DeepCarve" also cover status changes? (Proposed: no.)
- Should OK be needed to clear the notice, instead of opening the order? (Built: opening clears it.)

## Round 7, batch on, after the checks: four fixes (night, code only)

Two checkers read batch on. What was fixed:
- The list of orders this PC has opened (what "Changed in DeepCarve" compares with) went into the shop setup file when
  you pressed Save shop setup, and loading that file on another PC replaced that PC's own list. That would have shown
  wrong notices or missed real ones. Now Save shop setup leaves it out, and an older shop setup file that has it cannot
  overwrite it. The self-test checks this.
- Each order in that list now also notes which DeepCarve site it came from, so a test build on the same PC never mixes
  its orders with the shop's add-on (the same order number on two sites gave false notices). An order saved for the
  other site counts as never opened.
- An order list read that finishes after you sign out or sign in as someone else no longer changes that list.
- Pressing OK on the notice while a Refresh had found new changes for that open order saved them as seen and hid them
  for good. Now OK clears only the words you already read and shows the new ones in a fresh box.
- The help now says plainly what this PC keeps: types, sizes, quantities, granite, finishing and services of the last
  500 orders opened, and a fingerprint of the inscription (not its words). "email" spelled as the rest of the page.

Not changed: the inscription fingerprint stays a plain SHA-256. A checker proposed adding a secret salt; the salt would
sit in the same settings file as the fingerprints, so it would not stop anyone who has the file, and the file no
longer leaves the PC. The help wording was made exact instead.

## Round 7, batch cr: order change request (night, code only, sending switched off)

This is the second half of your answer 5: when an order's design changes in the design tool, it makes a change request in
DeepCarve. It is built in full, but **sending is switched off** until one beta test proves what DeepCarve's own Change
Request screen sends. Nothing was sent to any DeepCarve site; the checks used saved answers in the shape of the order
layout file (made-up names and example.com e-mails).
- **Shape Builder.** With an order's drawing in front, the last button reads **Request Change** instead of Request Quote.
  It is navy when the stone differs from its order item in the order list the add-on already read (sizes and granite), an
  outline when it matches.
- **After a new proof.** Saving proof v2 or later on an order in Confirmed, Production, Ready to Ship or Ready to Deliver
  asks "Proof v3 is on order N. Send DeepCarve a change request?" with **Request Change** (navy) and **Not now**. No
  question for Revise, Design uploaded or Delivered.
- **The window**, "Ask DeepCarve to change order N", reads the order from DeepCarve and lists What / On the order / In this
  drawing: size, granite and Starburst square feet (measured on the face pages at the press), or for a proof the proof
  version. The reason is filled in for you (DeepCarve needs one) and can be changed. When the order has two items the stone
  could be, it asks "Which order item is this stone?" first and remembers the answer on this PC.
- **While switched off** (the start), the navy button is **Copy Change Request**: it copies the reason and the changes and
  says "Change requests are not switched on yet; send it from DeepCarve's order list > Actions > Change Request". Nothing is
  sent.
- **The switch**: Settings > Shop > DeepCarve orders > **Send change requests to DeepCarve**, shown to an Admin account
  only, this PC only, off to start. Turned on, the add-on sends the same request as DeepCarve's screen (the 11 keys), once,
  no retry; it refuses when the order changed in DeepCarve while the window was open (and shows the new list), never sends
  the same changes twice, and asks before a second request while one from this PC is waiting.
- This PC keeps only the request's number, a fingerprint of the changes and which order item each piece is; no name,
  e-mail or price. None of it goes into a shop setup file. The log says only "change request: ORR-... sent (n changes)".

Choices made without you (also in docs\Later.md):
- Off means copy only: the window does not open DeepCarve's order page for you (opening a browser was not asked for).
- The switch is per PC and only an Admin account can turn it on; anyone can turn it off.
- Finishing is not compared (the finishing match is not proven on orders): change finishing on the DeepCarve site.
- A proof uploaded again later (Upload on a saved proof), and DeepCarve Files, do not ask about a change request.
- What goes in the request's `payload` (the order as DeepCarve would save it) is a plain copy of the changed order for now.
  It must be rebuilt from the beta capture before the switch is turned on. The steps are in docs\Later.md, "Order change
  request".

To try in CorelDRAW (switch off, production add-on; nothing is sent): open an order's drawing, put its stone in with the
Shape Builder, change the height, Update in CorelDRAW. Request Change should be navy. Press it: the window lists one size
change; Cancel sends nothing. Press again, Copy Change Request: paste into Notepad to see the reason and the change. Save a
proof v2 on a Confirmed order: the question comes; Not now does nothing.

Questions:
- May one change request be made on beta with the site's own screen, and one from a test build of the add-on, each then
  declined? They may e-mail the order's customer address.
- Should a proof upload on an order in Confirmed or later offer a change request? (Built: yes; none for Revise and Design
  uploaded.)
- Should the Copy button also open the order's Change Request page in DeepCarve?

## Round 7, batch cr: review fixes (night, code only)

Two checkers read batch cr. Fixed:
- Request Change in the Shape Builder now says "Quotes are requested from CorelDRAW only" / the subscription message first,
  as Request Quote does (before, it opened the window and the add-on refused later).
- Settings: the "Send change requests to DeepCarve" switch is listed for an Admin account and also for anyone while it is
  on, so whoever is signed in on that PC can turn it off. Its help text is shorter and has no developer words in it.
- The Orders docker's change request notes keep their color again (green when copied or sent, amber for a problem).
- The window's status word reads **Copy only** (it said "Not switched on" right before the same words).
- The proof question reads "Proof v3 is on order N. Send DeepCarve a change request?" with **Request Change** and **Not
  now** (the same name as the Shape Builder button).
- The copied text reads "- Item 1 Bevel: size 24 x 10 x 12 → 30 x 10 x 12" (it had a double colon).
- Small: a "Which order item" answer from the proof window is passed on; a window copied by the page itself is let go.
- Help: Orders, Proofs (a line pointing to Change request) and Settings; docs\ShapeBuilder_Bridge.md lists the four new
  Shape Builder actions.

Left as they are (choices):
- The Shape Builder's "copied" note is not changed: its plain note is already the green one.
- Copying a change request needs an active subscription, like every DeepCarve tool (copy and send are one action).
- The switch is per PC, not per account: once an Admin turns it on, anyone signed in on that PC sends.

## Round 7, last review: fixes to Starburst, the quote customer, order notices and change requests (night, code only)

Two more checkers read rounds sb, cp, on and cr. Each finding was checked against the code first. Fixed:
- Starburst on two pieces with the same square feet: the message named the wrong piece and could show a price for a
  Starburst left off the quote. Each sentence is now kept with its own row, so the right one is priced or taken off.
- A Starburst you chose to leave off (Keep) came back without a question once you added your own Starburst by hand in
  DeepCarve. It is now remembered as "left off": the next revision asks about it, and about the one you added.
- Revising a quote when DeepCarve's service list could not be read took the Starburst off the quote, with only a sentence
  to say so. Now nothing is changed and the message says to press Request Quote again.
- The contact list could stop at 50 if DeepCarve's "count" means the rows on a page rather than the total (not known yet).
  It now reads on until a short or repeated page. To check on beta.
- The customer window's names are cleared from the page when it closes.
- The Request Quote tooltip says that Starburst changed on a face page in CorelDRAW is not seen, so press it again.
- Changed in DeepCarve: a change first seen in the order's details when you open it was shown again on its row at the
  next Refresh. Now it is not.
- Change request: a window that opened as "Copy only" could send if sending was turned on while it was open. It now
  always copies.
- Change request: a stone with no face pages listed "Starburst 3.25 sq ft → None". A piece with no face page is now left
  out of the Starburst comparison, and the window says why.
- Change request: after an answer that could not be read (or a timeout), the same change could never be sent again from
  here. Now the window opens and Send asks "Send another one?" first. A 502, 503 or 504 answer is now treated the same way
  (DeepCarve may have the request), instead of saying "Nothing was sent".

Left as they are (choices):
- A request DeepCarve declined still counts as sent ("Pending"), since this PC does not read its status yet (in Later).
- Order lines with no item number are numbered by their place in the list. Changing that would raise a false notice on
  every order once, and no such line was seen (in Later, to check on beta).
- The Request Quote "up to date" check still looks at the Shape Builder only; reading the face pages for it would mean
  reading CorelDRAW while you work.

Build check: 7 OK lines. Self-tests added for each fix.
