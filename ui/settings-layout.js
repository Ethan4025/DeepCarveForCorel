/* DeepCarve Settings docker: where each setting is shown (tab > group > rows). Moved out of settings.js (2026-12-07);
   loaded before it (settings.html) and read there as DCSettings.LAYOUT, HIDDEN, SECTION_TAB and ALIAS. Data only. */
(function () {
  "use strict";
  var NS = window.DCSettings = window.DCSettings || {};

  // ---- the layout: tabs by what is being set up ---------------------------------------------------
  // A row is a key (string), { key, label, help, when: [key, value] }, { pair: [a, b], label, sep, help }, { prefix } (every
  // setting whose key starts with it and that no other row names), { sub } (a sub-heading) or { special } (drawn here).
  // label: the short name shown (the host's longer label is still found by the find box). help: the text behind the row's
  // "?" button (1-2 short sentences); "" = no "?" button; left out = the first sentences of the host's help.
  // Group help: the text behind the group's "?" button. scope: the group's tag when it has no settings of its own to
  // work it out from ("pc", "shop", "fixed").
  var LAYOUT = [
    { id: "shop", name: "Shop", title: "Shop and folders", groups: [
      { id: "shopfolder", title: "Shop settings folder", scope: "pc",
        help: "Settings marked Whole shop are read from and saved in this folder, so every PC that uses it matches.",
        rows: [{ special: "shopFolder" }, { special: "shopPush" }] },
      { id: "setup", title: "Shop setup file", scope: "shop",
        help: "One file with all of the shop's settings: to set up another PC the same way, or to keep a copy.",
        rows: [{ special: "shopSetup" }] },
      { id: "folders", title: "Folders on this PC", scope: "pc",
        help: "Where DeepCarve reads and saves files. Reset puts a folder back to the usual place.",
        rows: ["paths.deepcarve", { key: "files.local-folder", special: "filesNote", label: "Proofs and plot files folder",
                 help: "Every proof and plot file you save is also kept here, in a folder for each order and piece. DeepCarve Files uses it too, unless it has its own folder (DeepCarve Files > Settings)." },
               "paths.exports", { prefix: "paths." }, "shapebuilder.folder", { prefix: "files." },
               { key: "library.monucad-fonts", label: "Monu-Cad fonts folder", find: "monu-cad monucad fonts folder mcfonts import monu-cad library lettering",
                 help: "Your own Monu-Cad's Fonts folder (with Mcfonts.lst), for Import Monu-Cad. Only read, never copied. Empty: found next to the file or in the Monu-Cad install." }] },
      { id: "corel", title: "CorelDRAW", scope: "pc", help: "How drawings open and start in CorelDRAW, and where your DeepCarve account is set.",
        rows: [{ key: "tools.zoom-on-open", label: "Zoom to page on open" }, { prefix: "tools." },
               { key: "macros.date-new-pages", label: "Date new pages", help: "Names page 1 of a new drawing with today's date." }, { prefix: "macros." },
               { special: "link", act: "dockerSettings", label: "Account and workspace", link: "Open", find: "account sign in sign out workspace autosave DeepCarve Orders docker own settings page",
                 text: "Account and workspace: on the DeepCarve Orders docker's Settings page." }] },
      // round 11 (2026-12-08): the window's page sizes were under Plot > More settings; the developer checks were under CorelDRAW
      { id: "window", title: "DeepCarve window", help: "The floating DeepCarve window that changes with the selection (its button is on the DeepCarve Tools toolbar).",
        rows: [{ key: "window.page-presets", label: "Page sizes", find: "deepcarve window page sizes page presets preset page size nothing selected shop proof letter tabloid fit page to artwork edit artboard",
                 help: "The page sizes the window lists when nothing is selected, separated by semicolons, for example: Shop proof 11 x 8.5 in; Letter 8.5 x 11 in." },
               { prefix: "window." },
               { special: "link", act: "tab:lettering/limits", label: "Letter limits", link: "Lettering tab", find: "letter limits over by role tab letter count lettering tab", text: "Letter limits: on the Lettering tab." },
               { special: "link", act: "windowTests", devOnly: "shapebuilder.admin", label: "DeepCarve window checks", link: "Run", find: "deepcarve window checks test developer admin",
                 text: "Checks the DeepCarve window in a scratch drawing that is closed without saving. The results go to the DeepCarve log." }] },
      // round 7, batch cr: listed for an Admin DeepCarve account, and for anyone while it is on (so it can be turned off)
      { id: "orderrequests", title: "DeepCarve orders", scope: "pc", help: "How Request Change works on this PC (Admin only).",
        rows: [{ key: "orders.change-requests", label: "Send change requests to DeepCarve",
                 find: "send change requests change request order change request change reason for change admin deepcarve orders copy",
                 help: "Off: Request Change copies the change request and opens the order's Change Request page in DeepCarve, and sends nothing. On: the add-on sends it itself (Admin only, this PC only)." }] }
    ] },
    { id: "lettering", name: "Lettering", title: "Lettering", groups: [
      { id: "roles", title: "Family name, names, dates and epitaph", help: "Used by the Family name, Names and dates and Epitaph tools.",
        rows: [{ sub: "Family name" }, { key: "lettering.role-font-family", label: "Font", help: "" }, { key: "lettering.role-height-family", label: "Letter height", help: "" },
               { sub: "Names" }, { key: "lettering.role-font-names", label: "Font", help: "" }, { key: "lettering.role-height-names", label: "Letter height", help: "" },
               { sub: "Dates" }, { key: "lettering.role-font-dates", label: "Font", help: "" }, { key: "lettering.role-height-dates", label: "Letter height", help: "" },
               { key: "lettering.role-date-format", label: "Date format", find: "date format dates format dates names and dates october oct month day year two-digit year only typed dates" },
               { sub: "Epitaph" }, { key: "lettering.role-font-epitaph", label: "Font", help: "" }, { key: "lettering.role-height-epitaph", label: "Letter height", help: "" },
               { sub: "" }, { key: "lettering.role-use-height", label: "Use preferred height" }, { prefix: "lettering.role-" }] },
      { id: "count", title: "Letter count", help: "Used by the Letter count tool and the proof info bar's letter count.",
        rows: [{ key: "lettering.count-rule", find: "count letters per piece count letters how letters are counted spaces commas periods punctuation price pricing charge letter count rule" },
               { key: "lettering.count-family", find: "family name count leave out price pricing family name letters" },
               { key: "lettering.count-names", find: "names and dates count leave out price pricing names and dates letters" }, { prefix: "lettering.count-" }] },
      // round 11 (2026-12-08): were under Lettering > More settings
      { id: "limits", title: "Letter limits", help: "The DeepCarve window's Role tab counts the letters of each role and says Over by when a count is above its limit. 0: no limit.",
        rows: [{ key: "lettering.limit-family", label: "Family name", help: "", find: "letter limit family name over by deepcarve window role tab" },
               { key: "lettering.limit-names", label: "Names and dates", help: "", find: "letter limit names and dates over by deepcarve window role tab" },
               { key: "lettering.limit-epitaph", label: "Epitaph", help: "", find: "letter limit epitaph over by deepcarve window role tab" }, { prefix: "lettering.limit-" }] },
      { id: "lot", title: "Lot number", strip: /^lot number:?\s*/i, help: "What the Lot number tool starts with.",
        rows: ["lettering.lot-font", "lettering.lot-size", { key: "lettering.lot-inset", label: "Distance from the edges" }, "lettering.lot-corner", "lettering.lot-align",
               "lettering.lot-paint", { key: "lettering.lot-caps", label: "All capitals", help: "" }, { prefix: "lettering.lot-" }] },
      { id: "capheight", title: "Letter Size", help: "The sizes the Letter Size tools offer, and the letter that is measured (its capital height).",
        rows: [{ key: "text.sizes", find: "quick cap heights cap height size by cap height letter sizes" }, { key: "text.key-char", label: "Letter measured", find: "cap height letter size by cap height key character" }] },
      { id: "looks", title: "Lettering looks", help: "Used by Steeled outline, Dusted outline and Shadow outline (Lettering menu).",
        rows: [{ key: "text.frosted", label: "Steeled and dusted outline width", find: "steeled outline dusted outline frosted outline band width" },
               { key: "text.shadow-depth", find: "shadow outline shadow lettering shadow depth" }, { prefix: "text." }] },
      { id: "smallest", title: "Smallest letter sizes", strip: /^smallest lettering:?\s*/i,
        help: "Used by Check lettering and the check before a proof. A size set for one font beats these.",
        rows: [{ sub: "By cut type" }, "lettering.min-any", { prefix: "lettering.min-" },
               { sub: "By kind of font" }, { prefix: "lettering.group-min." },
               { special: "link", act: "letteringTab", label: "Font sets and size per font", link: "Open", find: "font sets font groups kinds of font font sizes smallest size per font minimum lists kept as files Lettering tab DeepCarve Tools",
                 text: "Font sets, font groups and size per font: on the Lettering tab of DeepCarve Tools." }] }
    ] },
    { id: "engraving", name: "Engraving", title: "Engraving and finishes", groups: [
      { id: "bycolor", title: "Engraving by fill color",
        help: "Shapes get the engraving type of their fill color. The checks, the info bar and the letter count read it too. A type set by hand always wins.",
        rows: ["engraving.by-color", { prefix: "engraving." }] },
      { id: "owntypes", title: "The shop's own engraving types",
        help: "Extra names listed after the built-in types, here and in Set engraving type. Names only: the look does not change.",
        rows: [{ key: "lettering.engrave-extras", label: "Own engraving types", help: "" }] },
      { id: "outline", title: "Outline letters", help: "Used by Dusted outline letter, Polish outline letter and Edit Outlined Letters.",
        rows: [{ key: "lettering.outline-band", label: "Band width", find: "edit outlined letters edit outline letter words outline letter band" }] },
      { id: "finishes", title: "Finishes", help: "Used by the finish picker and the finish swatch pictures.",
        rows: [{ key: "fills.ask-cut-finish", label: "Ask before finishing cut letters" }, { key: "fills.finish-tile", label: "Swatch tile size" }, { prefix: "fills.finish-" }] },
      { id: "relief", title: "Bas-relief", strip: /^bas-relief:?\s*/i, help: "Used by Bas-relief look.",
        rows: ["fills.relief-depth", { key: "fills.relief-shadow", label: "Shadow darkness" }, { prefix: "fills.relief-" }] },
      { id: "etching", title: "Etching", help: "Used by the etched portrait panel.",
        rows: [{ key: "fills.etch-margin", label: "Photo border" }, { key: "fills.etch-light-limit", label: "Too light to etch above" },
               { key: "fills.etch-dpi", label: "Preview detail" }, { prefix: "fills.etch-" }] },
      { id: "colors", title: "Shop colors", scope: "fixed", help: "For reference. These colors are built in.",
        rows: [{ special: "finishGrays" }, { special: "paints" }] }
    ] },
    { id: "panels", name: "Panels", title: "Panels and spacing", groups: [
      { id: "spacing", title: "Spacing tools", help: "Used by Horizontal and Vertical spacing. The Panels tab shows the same gaps.",
        rows: [{ key: "panels.space-across", label: "Horizontal gap", find: "space across gap" }, { key: "panels.space-down", label: "Vertical gap", find: "space down gap" }, { prefix: "panels.space-" }] },
      { id: "resizing", title: "Resizing panels", help: "Used when you make a panel bigger or smaller.",
        rows: [{ key: "panels.keep-line-width", label: "Keep the line width" }] },
      { id: "fit", title: "Fit panel to lettering", help: "Used by Fit to panel: the room left between the lettering and the panel.",
        rows: [{ sub: "Names and dates" }, { key: "panels.fit-side", label: "Left and right" }, { key: "panels.fit-top", label: "Top and bottom" },
               { sub: "Family name" }, { key: "panels.fit-family-side", label: "Left and right", unit: "letter heights" },
               { key: "panels.fit-family-side-min", label: "Left and right, at least" },
               { key: "panels.fit-family-top", label: "Top and bottom", unit: "letter heights" },
               { key: "panels.fit-family-top-min", label: "Top and bottom, at least" },
               { sub: "Epitaph" }, { key: "panels.fit-epitaph-side", label: "Left and right" }, { key: "panels.fit-epitaph-top", label: "Top and bottom" },
               { sub: "" }, { prefix: "panels.fit-" }] }
    ] },
    { id: "stones", name: "Stones", title: "Stones and shapes", groups: [
      { id: "newstones", title: "New stones", help: "Used by the stone builder and the reflection tool.",
        rows: ["shapes.offset", "shapes.reflection-opacity"] },
      { id: "pieces", title: "Granite pieces", help: "Used when you move a granite piece (base, tablet, cap) on the page.",
        rows: [{ key: "shapes.pieces-snap", label: "Snap together", find: "snap pieces together granite pieces" }, { key: "shapes.pieces-snap-distance", label: "Snap distance", when: ["shapes.pieces-snap", true] },
               "shapes.pieces-center", "shapes.pieces-joints", { key: "shapes.pieces-move", label: "Move items with their piece" }, { prefix: "shapes.pieces-" }] },
      { id: "bands", title: "Bands", help: "What a new band starts with. The band window shows the same choices.",
        // the Band window (docs\BandBuilder-Plan.md, 2026-12-14): the old builder's box size, position, contour, width and
        // "start in the middle" are gone; the pattern finish and the fitting are chosen per band (owner, 2026-12-14)
        rows: [{ key: "shapes.band-place", label: "Where it goes" }, { key: "shapes.band-offset", label: "Offset from the top" },
               { key: "shapes.band-y", label: "Height from the bottom (straight)" }, { key: "shapes.band-height", label: "Band height" },
               { key: "shapes.band-section-length", label: "Section length" }, { key: "shapes.band-gap", label: "Gap between sections" },
               { key: "shapes.band-mirror", label: "Mirror the left half" }, { key: "shapes.band-fit", label: "Fitting" },
               { key: "shapes.band-finish", label: "Pattern finish" }, { prefix: "shapes.band-" }] },
      { id: "moldings", title: "Moldings", help: "What a new border or molding starts with.",
        rows: ["shapes.molding-height", "shapes.molding-inset", { prefix: "shapes.molding-" }] },
      { id: "extras", title: "Views and extras", help: "Used by the isometric view, inserts, vases, benches and sundials.",
        rows: ["shapes.iso-thickness", "shapes.insert-gap", "shapes.setting-notes", "shapes.sundial-latitude", { prefix: "shapes." }] },
      { id: "shapebuilder", title: "Shape Builder", strip: /^shape builder:?\s*/i, help: "What the Shape Builder starts with.",
        rows: [{ key: "shapebuilder.unit", label: "Sizes shown in", toggle: [["in", "Inches"], ["ft", "Ft - Inch"]], find: "shape builder sizes shown in inches ft inch feet ft-in unit",
                 help: "How the Shape Builder writes sizes: Inches (36 x 8 x 24) or Ft - Inch (3-0 x 0-8 x 2-0). Size boxes take both, whichever is chosen: 36, 36 1/2, 3-6 or 3' 6\"." },
               "shapebuilder.granite", "shapebuilder.endView", { key: "shapebuilder.gap", when: ["shapebuilder.endView", true] },
               // Move3D step 3 (owner, 2026-12-14): how a face stretches when its arrow is dragged in the 3D view
               { key: "shapebuilder.stretch-auto-scale", label: "Stretch: Auto scale", find: "stretch auto scale arrow face 3d view base grows margin pieces follow",
                 help: "Dragging a face's arrow in the 3D view also moves the pieces round it: the base grows with the die and keeps its margin, pieces beside it move out. With Center too, the piece grows both ways. Off: only the piece changes." },
               { key: "shapebuilder.stretch-center", label: "Stretch: Center", find: "stretch center centre both ways arrow face 3d view",
                 help: "Dragging a face's arrow grows the piece equally both ways from its centre. Off: the opposite face stays where it is." },
               "shapebuilder.photo-size", { key: "shapebuilder.auto-gemstone", label: "Add Gemstone granites", find: "add gemstone granites gemstone swatches granite library shop setup" },
               { key: "shapebuilder.admin", label: "Developer checks on this PC", find: "developer checks admin switch window checks", help: "Shows the DeepCarve window checks on this PC, for developers. Shape Builder rights come from your DeepCarve account only: an admin account, or one allowed to change pricing settings, gets the Shape Builder's Admin switch and can save shapes." }, { prefix: "shapebuilder.", except: "shapebuilder.quote-" },
               { special: "link", act: "tab:shop/folders", label: "Shape Builder folder", link: "Shop tab", find: "shape builder folder shop tab other folders", text: "Shape Builder folder: on the Shop tab." }] },
      // round 11 (2026-12-08): were mixed into the Shape Builder group with no heading
      { id: "quote", title: "Quote: sandblast, etching and bands",
        help: "Used by Mark for the quote and Request Quote. Only counts and square inches are sent; DeepCarve prices them. Sandblast on the front is included.",
        rows: [{ key: "shapebuilder.quote-art-markers", label: "Etched and Sandblast Design finishing", find: "etched sandblast design finishing $0 markers quote" },
               { sub: "DeepCarve services" },
               { key: "shapebuilder.quote-svc-sandblast", label: "Sandblast, other faces", find: "sandblast other faces additional face square inches service quote" },
               { key: "shapebuilder.quote-svc-etch-custom-corner", label: "Custom Corner etching", find: "custom corner etching laser etching corner artwork etching in the design service quote $350" },
               { key: "shapebuilder.quote-svc-etch-corner", label: "Corner etching (when Custom Corner etching is Not sent)", find: "corner etching corner artwork service quote count" },
               { key: "shapebuilder.quote-svc-etch-scene-small", label: "Premade scene, small", find: "premade etched scene small full scene 30 or less service quote",
                 help: "The DeepCarve service for a premade etched scene whose longer side is Small scene up to (below) or less." },
               { key: "shapebuilder.quote-svc-etch-scene-large", label: "Premade scene, large", find: "premade etched scene large full scene 32 or more service quote",
                 help: "The DeepCarve service for a premade etched scene whose longer side is more than Small scene up to (below)." },
               { key: "shapebuilder.quote-svc-etch-custom", label: "Custom etching", find: "custom etching square inches service quote" },
               // owner, 2026-12-14 (band builder, answer 6): "By length, and a check box if it is shape carved"
               { key: "shapebuilder.quote-svc-band", label: "Sunk band (linear foot)", find: "sunk band linear foot running length service quote band builder" },
               { key: "shapebuilder.quote-svc-band-shape", label: "Shape carved band (linear foot)", find: "shape carved band linear foot service quote band builder" },
               { sub: "Shop rates said in the quote note" },
               { key: "shapebuilder.quote-band-rate", label: "Sunk band, per linear foot", find: "sunk band rate linear foot price quote note" },
               { key: "shapebuilder.quote-band-shape-rate", label: "Shape carved band, per linear foot", find: "shape carved band rate linear foot price quote note" },
               { sub: "" },
               { key: "shapebuilder.quote-etch-scene-limit", label: "Small scene up to", find: "premade scene size limit small large quote" },
               { prefix: "shapebuilder.quote-" }] }
    ] },
    { id: "granite", name: "Granite", title: "Granite library", groups: [
      { id: "libraries", title: "Granite libraries", scope: "pc",
        help: "Granite textures are only read. New granites are saved in DeepCarve's own Granite Fills folder.",
        rows: [{ special: "graniteLibrary" }] },
      { id: "newgranite", title: "New granites", help: "Used by Add a granite, and when a granite has no tile size of its own.",
        rows: [{ key: "fills.export-dpi", label: "Picture detail" }, { key: "fills.tile-default", label: "Tile size" }, { prefix: "fills." }] },
      { id: "questions", title: "Questions the granite tools ask", scope: "pc", help: "Turn a question off if you always give the same answer.",
        rows: [{ special: "graniteSwitches" }] },
      { id: "colorgroups", title: "Color groups", scope: "shop", help: "How the granite library is sorted into color sections (grays, blacks, reds ...).",
        rows: [{ special: "link", act: "graniteTab", label: "Edit color groups", link: "Open", find: "granite color groups colour group library sort new rename remove dot tile Granite tab DeepCarve Tools",
                 text: "Color groups: on the Granite tab of DeepCarve Tools." }] }
    ] },
    { id: "checks", name: "Checks", title: "Checks and warnings", groups: [
      { id: "letterchecks", title: "Lettering checks", help: "Used by Check lettering and the check before a proof. A check never stops you from saving a proof.",
        rows: ["lettering.size-check", { key: "lettering.advisor", label: "Cut-type advisor" }, { key: "lettering.font-mix", label: "Most fonts per stone" },
               { special: "link", act: "tab:lettering/smallest", label: "Smallest letter sizes", link: "Lettering tab", find: "smallest lettering minimum sizes lettering tab", text: "Smallest letter sizes: on the Lettering tab." }] },
      { id: "blast", title: "Lines too thin to blast", help: "Used by Check for blastable lines and the check before a proof.",
        rows: [{ key: "lines.blast-min", label: "Thinnest line" }] },
      { id: "panelfill", title: "Lettering inside a panel",
        help: "Used by Check proportions: how much of its panel the lettering should fill, least to most. Less looks lost, more looks crowded.",
        rows: [{ sub: "Family name" }, { pair: ["panels.check-family-wmin", "panels.check-family-wmax"], label: "Width" },
               { pair: ["panels.check-family-hmin", "panels.check-family-hmax"], label: "Height" },
               { sub: "Names and dates" }, { pair: ["panels.check-names-wmin", "panels.check-names-wmax"], label: "Width" },
               { pair: ["panels.check-names-hmin", "panels.check-names-hmax"], label: "Height" },
               { sub: "Epitaph" }, { pair: ["panels.check-epitaph-wmin", "panels.check-epitaph-wmax"], label: "Width" },
               { pair: ["panels.check-epitaph-hmin", "panels.check-epitaph-hmax"], label: "Height" },
               { sub: "" }, { prefix: "panels.check-" }] },
      { id: "layout", title: "Layout check before a proof", strip: /^layout:?\s*/i,
        help: "Each time you save a proof, every face is looked over. The proof can still be saved.",
        rows: [{ key: "proofs.layout-check", label: "Check layout", find: "check layout check the layout before a proof" },
               { sub: "How full a face is" }, "proofs.layout-max-fill", "proofs.layout-min-fill",
               { sub: "Family name" }, { pair: ["proofs.layout-name-min", "proofs.layout-name-max"], label: "Letter height", help: "Smaller or larger is flagged." },
               { pair: ["proofs.layout-name-low", "proofs.layout-name-high"], label: "Position", help: "Where the family name may sit." },
               { sub: "Margins and balance" }, { key: "proofs.layout-side-margin", label: "Side margin, at least" },
               { key: "proofs.layout-top-margin", label: "Top/bottom margin, at least" }, "proofs.layout-off-center",
               { key: "proofs.layout-balance", label: "Left/right difference" }, { prefix: "proofs.layout-" }] }
    ] },
    { id: "plot", name: "Plot", title: "Lines, plot and PDF", groups: [
      { id: "linetools", title: "Line tools",
        help: "Used by Set stroke width, Match stencil stroke width, Contour and Scale to line. Ctrl-click Set stroke width, Match stencil stroke width or Scale to line to change its amount on the spot; Contour asks for the size each time (Ctrl-click uses the last size, holes and corners without asking) and starts with the last size used.",
        rows: [{ key: "lines.width", find: "outline width set outline width" }, "lines.stencil", { key: "lines.bolder", find: "bolder thinner bolder / thinner by contour size" }, { key: "arrange.line-length", find: "scale to line scale to stroke line stroke line length" }, { prefix: "arrange." }] },
      { id: "cleanup", title: "Cleanup tools", help: "Used by Delete small pieces, Remove extra nodes and Make cuttable.",
        rows: ["lines.small", "lines.cleanup", "lines.reduce", { key: "lines.vectorize-min", label: "Thickest line kept", find: "make cuttable remove effects flatten effects gray design from outlines" }, { prefix: "lines." }] },
      { id: "plotpages", title: "Plot pages", help: "Used by Make plot page and the plot marks.",
        rows: ["plot.convert-min", { key: "plot.outline", find: "plot outline width outline width" }, "plot.mark-length", "plot.mark-gap"] },
      { id: "pictures", title: "Pictures and quick print", help: "Used by Export picture and Quick print.",
        rows: ["plot.picture-width", { pair: ["plot.print-width", "plot.print-height"], label: "Quick print fits inside", sep: "by", help: "Width by height." }] },
      { id: "pdf", title: "PDF", strip: /^pdf:?\s*/i, help: "Used by Export a PDF.",
        rows: [{ key: "plot.pdf-margin", label: "Margin" }, { key: "plot.pdf-dpi", label: "Color and gray detail" },
               { key: "plot.pdf-mono-dpi", label: "Black-and-white detail" }, { key: "plot.pdf-jpeg-quality", label: "Picture quality" }, { key: "plot.pdf-shrink", label: "Shrink to fit page" },
               { key: "plot.pdf-ask-empty", label: "Ask before the whole page" },
               "plot.pdf-text-curves", { prefix: "plot.pdf-" }, { prefix: "plot." },
               { special: "link", act: "tab:shop/folders", label: "Exports folder", link: "Shop tab", find: "exports folder shop tab other folders", text: "Exports folder: on the Shop tab." }] }
    ] },
    { id: "proofs", name: "Proofs", title: "Proofs and orders", groups: [
      { id: "infobar", title: "Proof info bar", strip: /^info bar:?\s*/i,
        help: "The frame on each proof saved from CorelDRAW: the order, family name, pieces, granite and designer.",
        rows: [{ key: "proofs.info-bar", label: "Add info bar" }, { key: "proofs.info-sizes", label: "Sizes from the drawing" },
               { key: "proofs.info-chars", label: "Letter count per piece" },
               { sub: "Customer approval" }, { key: "proofs.approval-heading", label: "Heading" }, { key: "proofs.approval-sentence", label: "Sentence" },
               "proofs.approval-lines", { key: "proofs.approval-footer", label: "Footer" }, { key: "proofs.approval-place", label: "Where it sits" },
               { sub: "" }, { prefix: "proofs." }] },
      // owner, 2026-12-09: lettering and panels carved into the stone in the 3D views and the AR files (Proof3D\Proof3DCarve.cs)
      { id: "carve3d", title: "3D carving", strip: /^3D depth:\s*/i,
        help: "How deep each engraving type looks in the 3D Proof, the Shape Builder's 3D view and Export 3D. The depths are starting guesses: change them to your shop's, Reset puts the default back.",
        rows: [{ key: "proof3d.carve-on", label: "Show the engraving carved", find: "3d carving carved sunk lettering depth engraving 3d proof ar export" },
               { sub: "Depths" }, "proof3d.carve-vcut", "proof3d.carve-ucut", "proof3d.carve-skin", "proof3d.carve-line", "proof3d.carve-sunkpanel",
               "proof3d.carve-double", { sub: "Raised and carved" }, "proof3d.carve-raisedR", "proof3d.carve-raisedS", "proof3d.carve-shape",
               "proof3d.carve-relief", "proof3d.carve-highrelief", { prefix: "proof3d." }] },
      { id: "time", title: "Design time", help: "Counts the time spent on each order's drawing, first design and revisions apart.",
        rows: ["time.on", { key: "time.idle", label: "Pause when idle for", when: ["time.on", true] }, { key: "time.many-revisions", label: "Flag after this many revisions" }, { prefix: "time." }] },
      { id: "orders", title: "Order drawings and plot files", scope: "pc", help: "Kept on the DeepCarve Orders docker's own Settings page.",
        rows: [{ special: "link", act: "dockerSettings", label: "Autosave and plot files", link: "Open", find: "order drawings autosave save order drawings automatically every minutes plot files per piece rules DeepCarve Orders docker own settings page",
                 text: "Autosave and plot files per piece: on the DeepCarve Orders docker's Settings page." }] }
    ] },
    // owner, 2026-12-12: Add to Display in the 3D Proof signs in to the Virtual Display with a shop key pasted here once
    // (ui/settings-display.js; kept on this PC only, never in the shop's shared settings)
    { id: "display", name: "Virtual Display", title: "Virtual Display", groups: [
      { id: "key", title: "Virtual Display key", scope: "pc",
        help: "The key Add to Display uses to send monuments from the 3D Proof to your Virtual Display library.",
        rows: [{ special: "displayKey" }] }
    ] },
    // owner, 2026-12-09: the add-on checks the private releases repo each time CorelDRAW opens (ui/settings-updates.js).
    // Its own tab, last in the row: he could not find it as the last group of the Proofs tab ("neither is there").
    { id: "updates", name: "Updates", title: "About and updates", groups: [
      { id: "updates", title: "About and updates", scope: "pc",
        help: "The DeepCarve version on this PC, whether it looks for a newer one when CorelDRAW opens, and the Update button when one is ready.",
        rows: [{ special: "updates" }] }
    ] }
  ];
  // Letter pricing was taken out (2026-12-06): its old settings are never shown, even while a host still lists them.
  // (lettering.price-family and lettering.price-names are only read once, to carry a shop's choice over to the count.)
  var HIDDEN = /^lettering\.price-/;
  // a setting the layout does not name goes to the tab of the host's section
  var SECTION_TAB = { shop: "shop", files: "shop", lettering: "lettering", engraving: "engraving", panels: "panels", tolerances: "checks",
                      colors: "engraving", granite: "granite", shapes: "stones", shapebuilder: "stones", plot: "plot", proofs: "proofs",
                      pricing: "lettering", advanced: "plot" };
  // section names other dockers and older menus use -> tab (and group)
  var ALIAS = { "display-key": "display/key", display: "display/key", shop: "shop", "shop-setup": "shop/setup", setup: "shop/setup", files: "shop/folders", storage: "shop/folders", paths: "shop/folders",
                folders: "shop/folders", advanced: "shop/corel", drawings: "shop/corel",
                lettering: "lettering", text: "lettering", letters: "lettering", tools: "lettering", lot: "lettering/lot",
                count: "lettering/count", "letter-count": "lettering/count", counting: "lettering/count",
                engraving: "engraving", finishes: "engraving/finishes", finish: "engraving/finishes", colors: "engraving/colors",
                color: "engraving/colors", paint: "engraving/colors", paints: "engraving/colors", etching: "engraving/etching",
                panels: "panels", panel: "panels", stones: "stones", shapes: "stones", shape: "stones", pieces: "stones/pieces",
                shapebuilder: "stones/shapebuilder", "shape-builder": "stones/shapebuilder", bands: "stones/bands",
                granite: "granite", fills: "granite", fill: "granite", library: "granite",
                checks: "checks", tolerances: "checks", tolerance: "checks", layout: "checks/layout",
                plot: "plot", lines: "plot", arrange: "plot/linetools", macros: "shop/corel", pdf: "plot/pdf", relief: "engraving/relief", "bas-relief": "engraving/relief",
                proofs: "proofs", proof: "proofs", "info-bar": "proofs/infobar", time: "proofs/time", timer: "proofs/time",
                "time-tracker": "proofs/time", pricing: "lettering/count", price: "lettering/count", prices: "lettering/count",
                // round 11 (2026-12-08): the new groups
                window: "shop/window", "deepcarve-window": "shop/window", "page-sizes": "shop/window",
                limits: "lettering/limits", "letter-limits": "lettering/limits", dates: "lettering/roles", "date-format": "lettering/roles",
                quote: "stones/quote", "request-quote": "stones/quote", sandblast: "stones/quote",
                // owner, 2026-12-09
                updates: "updates", update: "updates", about: "updates", version: "updates", upgrade: "updates", "about-and-updates": "updates",
                carving: "proofs/carve3d", carve: "proofs/carve3d", "3d-carving": "proofs/carve3d" };

  NS.LAYOUT = LAYOUT; NS.HIDDEN = HIDDEN; NS.SECTION_TAB = SECTION_TAB; NS.ALIAS = ALIAS;
})();
