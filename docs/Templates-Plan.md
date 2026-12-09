# Templates for monuments and emblems, and the Library: a plan

Written 2026-12-08 night while the owner slept ("if you feel inclined put a plan together for some tools to templatize the
monuments and emblems and how we can interact with them in our library we will build"). Nothing here is built. It is a
plan to read, change and answer (questions at the end). Panels, emblems and the Library are "later" work, so this plan
starts small and builds on what the add-on already has.

## 1. What we already have to build on

- **Granite pieces** already know what they are: each piece is marked as a piece, can have a piece type (tablet, base,
  cap, slant, ...) and a thickness, and carries its granite. Lettering, emblems and art ride on the piece they sit on.
- **Lettering** already knows its role: Family name, Names, Dates, Epitaph. The role is kept on the text, or guessed.
- **Panels** already remember how they were built (type, line widths, spacing), so they can be rebuilt around new words.
- **Lettering styles** (being built now): a saved look for letters (granite fill, outline, bevel or shading).
- **Import Monu-Cad** (built, not yet tried in CorelDRAW): an old drawing comes in as granite pieces, lettering blocks
  and emblem groups; an emblem file comes in as one group.
- **Shape Builder** has its own Library and a **shared shop folder** with Admin-only saving, versions and a Deleted
  folder. The shop settings folder works the same way for settings. The template library should follow the same rules
  so it feels the same.
- **The converter** (Documents\Monu-Cad Converted) turns a whole folder of Monu-Cad files into .dxf and .svg. Its
  Drawings and Emblems folders are what feed the .svg library of the online design tool.

## 2. What a monument template is

A template is a finished-looking monument where the parts that change from job to job are marked as **slots**.

- **Pieces**: each granite piece with its type (tablet, base, ...), its size (width, height, thickness) and its shape
  (flat top, serp top, ...). If the stone came from Shape Builder, the template keeps the Shape Builder stone, so it can
  be opened and changed there and priced the same way.
- **Granite and finish**: the granite of each piece and the finish of each face. A template can keep its granite, or be
  marked "granite chosen per job" (then it comes in with the shop's polished gray until a granite is picked).
- **Lettering slots**: one slot per line or block, by role: Family name, Name 1, Dates 1, Name 2, Dates 2, Epitaph,
  and free extra lines. Each slot keeps its font, letter size, lettering style, where it is centered, and how it may
  grow (see section 4). The sample words in the template ("SMITH", "JOHN", "1940 - 2020") are only placeholders.
- **Emblem slots**: a marked place for an emblem (for example "center top", "left of the names") with its box size.
  The slot holds a default emblem but can be swapped.
- **Panels**: a panel stays tied to the lettering slots inside it, so when the words change the panel is rebuilt with
  its own saved settings.
- **Art that stays**: borders, moldings, bands, carvings that are part of the design, not filled per job.
- **Card details**: a name, a number (the shop's own design number, if it has one), tags (section 5), a thumbnail, and
  where it came from (drawn here, Shape Builder, Monu-Cad file name).

## 3. Making a template ("Save as template")

1. Open or draw the monument in CorelDRAW (or import it from Monu-Cad).
2. Select the stone (all its pieces, lettering and art) and press **Save as template** (Library drop-down and the
   Library tab).
3. A check window lists what it found: the pieces with their types and sizes, each lettering line with the role it
   will be (already tagged, or guessed, so the user can change it), each emblem as an emblem slot, and each panel.
   Things it is not sure about are shown in amber with a plain question ("Is this a name or the epitaph?").
4. The user names it, picks a folder and tags, and saves. The thumbnail is made from the drawing.

From a **Monu-Cad import**: after Import Monu-Cad, the same button works. Imported lettering is outlines, not text, so
the import's hidden words (already kept for Letter count) give each block its words and role guess; the slot is filled
later with real CorelDRAW text in the shop's font for that role. Imported pieces have no piece type, so the check window
asks for one (tablet, base, ...). This is how the old Monu-Cad drawings become a real template library over time.

A template can be **opened, changed and saved again** (a new version; drawings already made from the old version keep
what they had), the same way Shape Builder shapes work.

## 4. Filling a template

- **Place it**: from the Library tab (section 6). It comes in as normal granite pieces with lettering, emblems and
  panels, in one undo step, on the page in front.
- **Fill the words**: a small form lists the slots by role (Family name, Names, Dates, Epitaph). The user types the
  words, or presses **Use the order's inscription** when an order drawing is open (the same reading that Place
  inscription already does). Dates go through the new date formats from the Name and dates tool (for example
  10-8-26 to OCTOBER 08, 2026). Empty slots are taken out; a second name and dates pair can be left off for a single.
- **Resize to a new stone size**: type the new sizes of the main piece (for example 36 x 24 instead of 24 x 18). The
  rules:
  - Pieces scale to the new size; bases follow their tablet's width plus the same overhang the template had.
  - Lettering **keeps its letter size** (a 2 in family name stays 2 in) and stays centered on its spot; it only gets
    smaller if it no longer fits, never below the shop's smallest size for that font, and the user is told.
  - Emblems keep their size by default, or scale with the stone when the slot says "scale with stone".
  - Panels are rebuilt around their lettering with their own settings, not stretched.
  - Borders, bands and moldings are rebuilt along the new edges (they are already tools that run along a shape), not
    stretched, so their pattern pieces stay the right size.
  - Margins (space from the edge of the stone to the lettering) stay the same in inches.
- After filling, the normal checks run: Letter count, layout check, and the lettering style check (merged letters).

## 5. Emblem templates

- An emblem in the Library has **sizes**: a usual size, and the sizes the shop sells or likes (for example 4, 6 and
  8 in). Placing it asks for a size, or uses the slot's size.
- **Color and finish variants**: the same emblem can be saved as carved (black cut), steeled, frosted, polished or
  painted, or one emblem with a **Recolor** step that puts the shop's own shades or paints on it when placed. Recolor
  uses the same shades the Granite and Paint tools use, so it follows the shop's blue or gray setting.
- **Kinds**: carved emblem, etching (picture), bronze or ceramic (a place for a picture), and art that becomes part of
  the stone (border corners, crosses, flowers).
- Monu-Cad emblems (.mcc) come in through Import Monu-Cad as one group; **Save as emblem** puts them in the Library
  with a size and a name. The converter's Emblems folder (24 files now) can be brought in one by one.

## 6. The Library and how the user works with it

**Where it lives**
- **Shop library**: a shared folder (the same idea as the Shape Builder folder), so every PC sees the same templates and
  emblems. Only an Admin saves, changes or deletes there; everyone can use it. Deleted items go to a Deleted folder
  (or the Recycle Bin on a local drive) so they can be put back.
- **My library**: per PC, for one user's own drafts and favorites, never shared until "Move to shop library".
- **Folders and tags**: folders like Uprights, Slants, Flats, Benches, Cremation; Emblems > Religious, Military,
  Floral, Hobbies. Tags for anything else (single, companion, heart, serp top, family name only, ...).
- **Search** by name, number and tags; filter by kind, size range and number of names.
- **Thumbnails** made when saving; **Favorites** (a star) and **Recent** at the top.

**On the Library tab** (DeepCarve Orders docker, where Import Monu-Cad already is)
- Browse the folders as a grid of thumbnails, search at the top, Monuments / Emblems switch.
- Click a card for its details (sizes, slots, granite, where it came from) with **Place** (navy).
- **Drag** a card onto the page to place it where it is dropped (if CorelDRAW allows dropping from the docker; if not,
  Place puts it beside the selection or in the middle of the page, as the other tools do).
- With an emblem selected in the drawing: **Replace emblem** puts the chosen emblem in its place, same center and
  same height (or the slot's size).
- With a template stone selected: **Swap template** puts in another design and **keeps the words**: each line goes into
  the slot with the same role in the new design. Lines with no matching slot are left beside the stone and listed.
- **Save as template** and **Save as emblem** (Admin for the shop library; anyone for My library).
- **Import Monu-Cad** stays here.

**Sync**
- **Online design tool**: its library is .svg. Each emblem and template in the shop library also keeps an .svg copy,
  so the same items can be sent to the design tool's library. The converter already makes the .svg for the old Monu-Cad
  files. First step: an **Export for the design tool** button that writes the .svg files into one folder; sending them
  straight to the online library only after we know how that library takes files (question below).
- **DeepCarve**: a template made from a Shape Builder stone keeps what it needs to make a quote (item types, granite,
  sizes, finishing), so **Request Quote** works right after placing it. Templates could later be shown on the DeepCarve
  site as the shop's catalog; not planned until asked.

## 7. File formats

- **CorelDRAW file** (.cdr) for each template and emblem: the real drawing, with all the add-on's tags kept, so it
  opens and edits like any drawing. This is the master copy.
- **A small details file** (.json) beside it: name, number, folder, tags, sizes, slots and their roles, emblem sizes and
  variants, version, who saved it and when, and the Shape Builder stone when there is one. The Library reads these
  files for browsing and search without opening CorelDRAW files, so it stays fast.
- **A thumbnail** (.png) beside it for the grid.
- **An .svg copy** for the online design tool and the web.
- The converter's .dxf files are not needed in the library (the .cdr replaces them).

## 8. Build order (small steps first)

1. **Emblems first** (smallest and most useful): Save as emblem (from a selection, with name, folder, tags, sizes),
   the Library tab grid with search and Place, and Replace emblem on the selected one. Shop folder plus My library.
2. **Monu-Cad emblems in**: bring the converter's emblems in through Import Monu-Cad and Save as emblem, one by one;
   check the outlines and holes on each.
3. **Monument templates, fixed size**: Save as template with the check window (pieces, lettering slots by role,
   emblem slots, panels), Place, and the Fill the words form (including Use the order's inscription).
4. **Resize to a new stone size** with the rules in section 4.
5. **Swap template keeping the words**, Favorites and Recent, versions.
6. **Color and finish variants** and Recolor for emblems.
7. **Export for the design tool** (.svg folder), then sync with the online library once we know how it takes files.
8. Later, when asked: a template catalog on the DeepCarve site, and turning many Monu-Cad drawings into templates
   with less clicking.

Each step is one batch that the owner can try in CorelDRAW before the next one starts.

## 9. Risks and things to watch

- **Imported lettering is outlines, not text.** A Monu-Cad template's lettering must be rebuilt as real text in the
  shop's fonts when filled; the old outlines are only a guide. Spacing may differ from the original.
- **Role guessing is a guess.** The check window must let the user fix every role before saving, and the role is then
  kept on the template so it never has to be guessed again.
- **Resizing** a carved design can look wrong (a serp top that is too flat on a wider stone, an emblem too small).
  The user should always see the result and can Ctrl+Z it in one step.
- **Shared folder** on a network drive can be slow or offline: the Library should keep a last good list on each PC and
  say "Can't reach" in plain words, the same as the shop settings folder.
- **Two PCs saving the same template** at once: refuse the second save and show the newest, as Shape Builder does.
- **Copyright of emblems**: emblems from Monu-Cad's own library or other vendors may not be the shop's to share or to
  put on the online design tool. Only the shop's own work should be sent there until the owner says otherwise.
- **Drag and drop** from the docker into CorelDRAW may not be possible on every CorelDRAW version; Place always works.
- **Size of the library**: hundreds of .cdr files are fine, but thumbnails and the details files must be made when
  saving, never by opening every drawing.
- **Prices**: a template never carries its own price. DeepCarve prices it when the quote is made, as today.

## 10. Questions for the owner (morning)

1. Start with **emblems** first, as in the build order, or with monument templates?
2. Where should the **shop library** live: the same shared folder as Shape Builder, or its own folder? Should only an
   Admin be able to save to it?
3. When a template is **resized**, should emblems keep their size or grow with the stone by default?
4. The **online design tool's .svg library**: how are files put into it today (a folder you upload, a page on the site,
   someone at DeepCarve)? Should the add-on send to it, or only make a folder of .svg files?
5. Are the **Monu-Cad emblems** and drawings yours to share on the online design tool, or only for use in your shop?
6. Do you have **design numbers** (catalog numbers) for your monuments that the template should keep?
7. Which **folders** do you want to start with for monuments and for emblems?
8. Should a template keep its **granite**, or always come in gray until a granite is picked for the job?

## Build spec (2026-12-09)

Binding for the "templates" branch. Owner's answers of 2026-12-09 (docs\Questions-2026-12-08.md, last section):
**both** monument templates and emblems; the shop library in **its own folder**; emblems **keep their size when a
template gets smaller and grow with it when it gets larger**; no online library yet, **"we will sync them"** (a hook
only, no site is called); Monu-Cad emblems are **for the shop only**; the **design number is the file name** for now;
**made-up starting folders** the owner will adjust; a template comes in **grey until a granite is picked**. Comments
with these rules cite "owner, 2026-12-09".

Three rounds, each one commit, each passing the build check (7 OK lines), `node --check` and the two UI self-tests.
Nothing here installs, starts CorelDRAW, touches the real %LOCALAPPDATA%\DeepCarveForCorel files or
calls the DeepCarve website. DeepCarve Files is not changed (the Library tab stays CorelDRAW only).

### Shared decisions (all rounds)

**Folder.** New setting `library.folder` (group Library, section files, kind folder, kept per PC like the Shape Builder
folder: add it to `ToolSettings.PerPcKeys`). Empty = `<DeepCarve folder>\Library` (`ToolPaths.Own("Library")`, the same
folder that already holds `Etchings`, which the library never lists). Label "Shop library folder"; help: "Where your
monument templates and emblems are kept. Use a shared network folder so every PC sees the same library. Set on each PC."
Layout:

```
<library>\Monuments\<folder>\<number>.cdr | .json | .png
<library>\Emblems\<folder>\<number>.cdr | .json | .png
<library>\<kind>\<folder>\Old versions\<number> v<n>.*   (kept on re-save, never listed)
<library>\Deleted\<kind>\<folder>\...                    (delete moves here, never listed)
```

**Starting folders** (made only when `Monuments` or `Emblems` does not exist yet, so a folder the owner removes stays
removed): Monuments: Uprights, Slants, Flats, Bevels, Benches, Companions, Singles, Infants, Cremation, Monu-Cad.
Emblems: Religious, Floral, Military, Hobbies, Animals, Borders & Panels, Patriotic, Monu-Cad. The owner adjusts them
in Explorer; the library lists whatever folders are there.

**Design number** = the source file's name without extension: the Monu-Cad file name kept on imported shapes
(`MonuCadDraw.SourceTag`), else the open CorelDRAW document's file name, else empty. Always shown in the save form so
it can be typed over (the owner sends the real numbers tomorrow). The number is the file name in the library, made safe
for Windows (characters `\/:*?"<>|` become `-`, trimmed, at most 80); an empty number is refused in plain words.

**Details file** (`<number>.json`, read for browsing and search; the .cdr is never opened to list):
`schema` 1, `kind` ("monument" | "emblem"), `number`, `name`, `folder`, `tags` [], `width`/`height` (inches, the whole
saved art), `main` {w, h} (monument: the largest granite piece), `pieces`, `lettering` [{role, words}], `emblems`
(count), `source` ("drawn" | "monucad" | "shapebuilder"), `sourceFile`, `shopOnly`, `sync` {allowed, syncedVersion},
`version`, `saved` (ISO time), `savedBy` (Windows user name). No prices, no customer or order data.

**Shop only and the sync hook.** `shopOnly` is true when anything saved carries `MonuCadDraw.SourceTag` (owner,
2026-12-09: Monu-Cad emblems are for use in the shop only). It is sticky: a re-save keeps it true, and no button clears
it. New `Tools\Library\LibrarySync.cs`: `MaySync(item)` = `!shopOnly && sync.allowed`; `Waiting(root)` = items that may
sync and whose `version > sync.syncedVersion`; an `ILibrarySyncTarget` interface with a `Send(item, files)` method and
**no implementation registered**, so nothing is ever sent. Comment: "owner, 2026-12-09: there is no online library yet,
we will sync them; the target is added when that library exists." `sync.allowed` defaults to true for the shop's own
work and false for shop-only items.

**Emblem check (merge note).** Emblem marking is being built on another branch. This branch reads emblems through ONE
function, `LibraryEmblems.IsEmblem(Shape)`, true for: a shape whose library tag (below) says kind emblem; a Monu-Cad
emblem group (`MonuCadDraw.SourceTag` present and name "Emblem"); or a shape carrying the tag named by the constant
`EmblemsBranchTag = "DeepCarveEmblem"` (a guess at the other branch's name, **read only, never written here**). At merge
time only that constant and that function change; its comment says so.

**Library tag.** Every top shape placed from the library gets `DeepCarveLibraryItem` = JSON {kind, number, version,
place (a new id per placing)}. Resize and Replace find a placed template by its `place` id. The tag is written only on
placing, never into the saved .cdr.

**Grey until a granite is picked** (owner, 2026-12-09). New `Tools\Fills\FillsGranite.Pending.cs`:
`MakePending(IEnumerable<Shape>)` gives every granite stone part (a finish gray or a granite picture, `IsStonePart`) its
own finish's gray with the granite pending, through the existing `FinishOne(s, finish, null, false, res)`. Lettering
(K100/K0), paint, emblems and art are left alone. A granite click on the placed template then puts the granite on, as it
already does for pending pieces. Used on the copy being saved (so library files are grey) and again on placing (so a
.cdr dropped into the folder by hand also comes in grey).

**Admin.** Saving, replacing and deleting in the shop library follow the Shape Builder rule (`ShapeBuilderTools.Admin`,
the same refusal words, adapted: "Only a DeepCarve admin ... can save to the shop library"). Listing and placing are
open to everyone. Reading the Admin flag uses the account already signed in; no new website call.

**Can't reach.** A folder that is missing or not answering (checked on a worker thread, at most 1.5 s, like the shop
settings folder) gives "Can't reach the shop library folder: <path>." No cached list in this branch.

### Round 1: library folder, Save as template / emblem, Place, grey granite

Files: new `Tools\Library\LibraryStore.cs` (folders, starting folders, safe names, details read/write, versions, list,
Deleted), `LibraryItem.cs` (the details model), `LibrarySave.cs`, `LibraryPlace.cs`, `LibrarySync.cs`,
`LibraryEmblems.cs`, `LibrarySelfTest.cs`; `Tools\Fills\FillsGranite.Pending.cs`; `LibraryTools.cs` (new entries and the
setting); `tools\check-build.ps1` (add `LibrarySelfTest` to the self-test list).

- **Save as template** (Library drop-down, section "Library"): needs a selection with at least one granite piece
  (`Pieces.PieceTag`) or Monu-Cad piece; else "Select the whole stone (its pieces, lettering and art) first." A
  selection that holds Shape Builder stone parts (`SbDraw.Tag`) is saved with `source` "shapebuilder"; it is not opened
  in the Shape Builder here. `ToolDialogs.Form`: Design number (prefilled), Name, Folder (choice of the Monuments
  folders), Tags (comma list). The lettering found is listed by role (`LetteringRoles` tag or guess, Monu-Cad words) into
  `lettering`; no check window yet.
- **Save as emblem**: any selection. Form: number, name, Emblems folder, tags. `height` = the selection's height.
- **How a save works**: copy the selected top shapes into a new temporary document (`CopyToLayer`), `MakePending` on the
  copy, export a PNG thumbnail (longest side 256 px, `ExportBitmap` of the copy), `SaveAs` the .cdr, close the copy
  without asking, then put the user's document and selection back. Files are written beside the target first and swapped
  in. An existing number asks "Design <n> is already there. Replace it? The old one is kept in Old versions." and
  bumps `version`. The user's drawing is never changed.
- **Place from library** (Library drop-down; the Library tab replaces the picker in round 3): a file picker opened in the
  library folder (.cdr). Import into the drawing layer (`MonuCadDraw.DrawingLayer`), one undo step "Place from library",
  centered on the page in front (`NewDocumentIfNone` first), all of it selected, the library tag on every top shape,
  `MakePending` on the stone parts. Note: "Placed <number> <name>. The granite is grey until you pick one."
- **Self-test** (pure, no CorelDRAW): starting folders, safe names, details round trip, `shopOnly` sticky after re-save,
  `MaySync` false for shop-only, `Waiting` by version, Old versions naming.

### Round 2: emblem sizes, Replace emblem, Resize template (the scaling rule)

Files: new `Tools\Library\TemplateScale.cs` (pure math), `LibraryResize.cs`, `LibraryReplace.cs`; `LibraryPlace.cs`,
`LibraryTools.cs`, `LibrarySelfTest.cs`.

- **Emblem size**: placing an emblem asks "Height" (`AskNumber`, default the saved height, inches). The emblem is scaled
  evenly to that height.
- **Replace emblem**: select one emblem (`IsEmblem`, or any single group when nothing qualifies, after a Confirm), pick
  an emblem from the library: the new one goes at the same center and the same height, one undo step, the old one is
  deleted (Ctrl+Z puts it back).
- **Resize template**: select any part of a placed template (library tag; else the selected granite pieces with what lies
  on them). Form: new width and height of the main piece (the largest piece). Shape Builder parts: refused, "This stone
  came from the Shape Builder: change its size there." Rules (owner, 2026-12-09, and section 4 of this plan):
  - sx = newW / oldW, sy = newH / oldH, measured on the main piece; centers move from the main piece's center by the
    offset times (sx, sy).
  - Main piece: new width and height. Other pieces: width times sx, height kept; each keeps its distance to the main
    piece's nearest top or bottom edge, so bases and caps stay touching.
  - Lettering (text, role-tagged shapes, Monu-Cad lettering blocks) and panels: size kept, only moved. Lettering that
    now sticks out of its piece is listed in the note, not shrunk.
  - Emblems (`IsEmblem`): `TemplateScale.EmblemFactor(sx, sy)` = `Math.Max(1, Math.Min(sx, sy))`: a smaller stone keeps
    the emblem's size, a larger one grows it evenly by the smaller of the two growths, so it still fits. Moved like the
    rest.
  - Other art (bands, borders, lines): stretched with the stone (sx, sy); the note says "Check the borders and bands."
  - One undo step "Resize template". Note lists what changed.
- **Self-test**: smaller (0.75, 0.75) keeps emblems at 1; larger (1.5, 1.5) gives 1.5; wider and shorter (1.5, 0.8)
  gives 1; a base under the main piece stays touching after both a growth and a shrink; centers move by the right offset.

### Round 3: Library tab and help

Files: `ui\index.html`, `ui\app.js`, `ui\app.css` (Library tab), `Docker\WebBridge.cs` (new actions, `LockedAction`),
new `Docker\LibraryBridge.cs`; `ui\help\library.md` (new), `ui\help\index.json`, `ui\help\getting-started.md`,
`ui\help\monu-cad.md` (a line pointing to Save as emblem), `Workspace\ToolsToolbarHost.cs` (Library tip text).

- **Bridge actions** (`library.*`): `list {kind}` -> {folder, reachable, message, folders[], items[] (details only)};
  `thumb {kind, folder, number}` -> {png as data URI} asked per card as it shows and kept by the page; `suggest` ->
  {number} for the current selection; `save {kind, number, name, folder, tags}`; `place {kind, folder, number, height?}`;
  `replaceEmblem {folder, number}`; `resize {width, height}`; `delete {kind, folder, number}` (moves to Deleted, Admin).
  save, place, replaceEmblem, resize and delete are `LockedAction`s like `library.importMonuCad`; list and thumb are not.
- **The tab**: a Monuments | Emblems switch; a folder list (All first); a search box (number, name, tags); a grid of
  cards (thumbnail, number, name, a small "Shop only" mark on Monu-Cad items). Click a card: its details (size, pieces,
  lettering roles, where it came from) with **Place** (navy), **Replace selected emblem** (emblems), **Delete**. Under the
  grid: **Save selection as template** / **Save selection as emblem** (an in-page form: number prefilled from `suggest`,
  name, folder, tags), **Resize template** (width, height, button), then **Import Monu-Cad** and its message as today.
  The Library drop-down entries stay and do the same things.
- **Help** (`library.md`): where the library lives and how to share it, the starting folders, design numbers (the file
  name for now), grey until a granite is picked, the resize rule for emblems, Monu-Cad items are shop only and never
  synced, Old versions and Deleted.

### Assumptions for the owner (asked again in the round reports)

1. The shop library defaults to `Documents\DeepCarve\Library` (beside Etchings); point "Shop library folder" at a network
   folder to share it.
2. Only a DeepCarve admin saves, replaces or deletes in it, as in the Shape Builder (question 2's second half was not
   answered).
3. "My library" (per-PC drafts), Favorites, Recent, Swap template, Fill the words, the check window, color variants and
   Export for the design tool wait for a later batch.
4. When a template grows wider but shorter (or the other way), emblems keep their size.
5. A Shape Builder stone template is placed as drawn shapes; Resize refuses it.

### What to try (after all three rounds are installed)

Import a Monu-Cad emblem, Save as emblem into Emblems > Monu-Cad (see the number prefilled and the Shop only mark);
draw or import a stone with granite, Save as template into Uprights; Place it (comes in grey; click a granite); Resize
it smaller and larger and watch the emblem keep, then grow; Replace the emblem; look at the files in the library folder.
