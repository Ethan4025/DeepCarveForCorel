# DeepCarve Shape Builder: page ⇄ host contract

Status: **final for the first build, 2026-12-04; changed 2026-12-05** (owner's request: the 3D view is back,
the Quote panel is gone, and the page asks to update a changed stone in the drawing; see section 10; the 2D/3D
views show the granite pictures the drawing is filled with, see 3.12); **changed 2026-12-06** (mockup B: a step bar, the
save buttons taken out, open large / put away; see section 11).
Owner of this file: the Shape Builder page (UI) agent.
The host (C#) agent implements every action below. Anything marked *optional* may answer `null` / an empty
list and the page copes.

- Page: `ui\shapebuilder.html` (scripts and styles in `ui\shapebuilder\`), served as
  `https://deepcarve.local/shapebuilder.html` by the **DeepCarve Shape Builder** docker (its own WebView2,
  opens floating and large; works down to about 420 px wide).
- Granite photos shipped with the page: `ui\shapebuilder\granites\<id>.jpg` (list in
  `ui\shapebuilder\granites\index.json`, see section 7). They are the shop's own Gemstone Memorials photos.
- Units: **inches** everywhere. Geometry is **y up**, origin at the bottom-left of the part (see 4.2).
- Map these virtual hosts in the docker exactly as the Tools docker does: `deepcarve.local` → `ui\`,
  `dclib.local` → the DeepCarve folder (`ToolPaths.Own("")`, its Granite Fills and Granite Textures included).
  The page only ever **reads** from them (thumbnails).
- `https://deepcarve.local/fills/{dc|textures}/{folder}/{file}` → one granite library picture (`.fil`, a JPEG), served by
  the docker itself (`WebResourceRequested`), read only, same origin as the page so the 3D view may use it (3.12).

---

## 1. Envelope (same style as the DeepCarve Tools docker)

Page → host (`window.chrome.webview.postMessage(JSON string)`):

| Message | When |
|---|---|
| `{type:"ready"}` | Once, when the page has started. The host may then send queued events. |
| `{type:"call", id, panel:"sb", action, args}` | Every action in section 3. `id` is unique per call (`"c1"`, `"c2"`, …). |
| `{type:"openSettings", section:"shapes"}` | The cog. Open the one Settings page (main DeepCarve docker) at the Shapes section. |
| `{type:"openHelp", article:"shape-builder"}` | A (?) icon or the Help button. Open `ToolsDocker.Show("help/<article>")`. |
| `{type:"dockMode", mode:"large" \| "small"}` | Open large while a stone is built, small after Put in CorelDRAW or Put away (3.13). No reply. |
| `{type:"signIn"}` | The Sign in button of the "locked" note. Opens the DeepCarve sign-in (never locked). The Tools docker page accepts the same message. |

Host → page (`PostWebMessageAsString(JSON string)`):

| Message | Meaning |
|---|---|
| `{type:"reply", id, ok:true, result}` | The action worked. `result` is described per action. |
| `{type:"reply", id, ok:false, error:"<plain words for the user>", stop:true\|false}` | `stop:true` = a `ToolStop` (shown as a plain note); `false` = an unexpected failure (shown in red). |
| `{type:"reply", id, ok:false, error, stop:true, locked:true}` | The DeepCarve tools are locked (no active subscription; only once the subscription check is turned on, see `docs\DeepCarve_Subscription_And_Setup.md`). `error` is the one plain lock message; the page shows it with a Sign in button that sends `{type:"signIn"}`. Every action except `hello` can answer this. The Tools docker page gets `{type:"subscription", locked, message}` when the lock changes. |
| `{type:"event", panel:"sb", name, payload}` | News, section 5. |
| `{type:"selection"}` | The CorelDRAW selection changed (the page then calls `readSelection`). |

Rules for the host: run every action on CorelDRAW's thread; never put the DeepCarve access token, cookies or
the user's e-mail in any reply or event; drawing work in **one undo step** (`ToolKit.Run`).

---

## 2. What the page keeps itself

- The whole piece state `P` (the builder's own model, unchanged from the web app), undo/redo, the 2D editor,
  point editor, library browsing, the engraving face maker (`facesSVG`, unchanged) and the local quantity math
  (`priceAll`, unchanged except that it has **no local rates**: every rate comes from DeepCarve, section 3.7).
- Nothing is kept in the browser's own storage. The unit comes from the `shapebuilder.unit` setting (section 6),
  applied at `hello` and again whenever the `settings` event brings a different value; the Shown In drop-down on
  the Build panel changes it for the open piece only.

---

## 3. Actions (`panel:"sb"`)

### 3.1 `hello` → who and where

`args: {}`

```
result: {
  version: "1.0",                       // add-on version text, shown in About
  signedIn: true,                       // signed in to DeepCarve right now
  locked: false,                        // true = the DeepCarve tools are locked (no active subscription)
  admin: false,                         // shows Admin tools (item type, finishing type and engraving rule editors, shape
                                        // delete, shape Save and Edit points). Owner answer 11 (2026-12-07): the signed-in
                                        // DeepCarve account decides: an Admin account, or one whose permissions include
                                        // the pricing settings (ShapeBuilderTools.AdminFrom); signed out = false.
                                        // Never let anyone flip this in the page.
  order: { number: "2243-26-0075", family: "Diaz", folder: "C:\\...\\Orders\\2243-26-0075", line: 1 } | null,
                                        // the order drawing in front (null = not an order drawing). No customer e-mail.
  settings: { ...see section 6... }
}
```

### 3.2 `store.list` / `store.set` / `store.del` → the shared Shape Builder folder

The web app's four collections become files in the **shared folder** (setting `shapebuilder.folder`,
default `Documents\DeepCarve\Shape Builder`; every PC points at the same folder). One JSON file per record,
so two PCs never overwrite each other's work:

| `coll` | Folder | What |
|---|---|---|
| `types` | `<folder>\Shapes\<id>.json` | custom shapes (tops, sides, corners, outlines, end profiles, edges, extras) |
| `defs` | `<folder>\Lists\<id>.json` | item type changes, finishing types, finishes, additions, the old single file of engraving rules (a copy, see `rules`), granite pattern sizes and color changes, the shop's changes to standard shapes, standard items the shop hides (see the list below) |
| `rules` | `<folder>\Rules\<id>.json` | the engraving rules, one file per rule (since 2026-12-07; see "Engraving rules, one file per rule" below) |
| `assets` | `<folder>\Designs\<id>.json` | saved designs (whole pieces). Not used by the page since 2026-12-06 (Save This Piece and Saved Pieces were taken out). Since 2026-12-06 the host no longer keeps or watches it either (S15); the files are left on disk as they are. |

There is **no `books` collection** any more: DeepCarve is the only price book. No approval step: a saved shape
is in use at once (`status` is always `"approved"`).

```
store.list  args: { coll: "types" | "defs" | "rules" }        // "assets" is no longer answered (S15, 2026-12-06)
            result: { folder: "<full path>", records: [ { id, ...data } ] }      // records in any order
store.set   args: { coll, id: "<id>" | null, data: { ...record without id... }, since?: <number> }
            result: { id }                     // a new id when id was null: letters, digits and "-" only
store.del   args: { coll, id }
            result: { deleted: true }          // Recycle Bin on a local drive; <coll folder>\Deleted on a network folder
```

- **Changed 2026-12-06 (two PCs saving the same record).** The page sends `since`: the record's `updated` stamp as it
  read it (`0` when it had no such record). When the file on disk has another `updated`, another PC saved it in
  between, and `store.set` refuses with `ToolStop(SbStore.ChangedElsewhere)` ("Another PC changed this in the shared
  folder after this PC read it. ..."). The page then lists that collection again and shows the message. Without
  `since` (an older page) a save goes through as before. Saves of one record from one page go one after another.
- **Deleting (2026-12-06).** On a network share or a mapped network drive (and a removable drive) Windows has no Recycle
  Bin but still reports the delete as done, so the file is always moved into a `Deleted` folder beside it there
  (`SbStore.LocalDrive`). The log names where it went.
- **Writing (2026-12-06).** If a share refuses `File.Replace`, the `.tmp` file is copied over the record and removed.
  `*.json.tmp` files older than a day are removed when the collection is listed. The watcher's quiet time for this
  PC's own files runs from the end of the write.
- **Change news (2026-12-06).** The `store` event carries `{ coll }` and the page lists only that collection again. A
  listing asked for before this page's latest save or delete in that collection is not used (it is asked for again),
  so a late answer never puts an old record back. If the watcher stops (network drop, full buffer) it is made again
  every 5 s until it works, then `store` is sent for `types`, `defs` and `rules`. While the folder as set cannot be reached
  (`ShapeBuilderTools.Folder` gives the default folder), the default folder is watched and the folder as set is looked
  at every 5 s; once it is there again the watcher moves back to it and `store` is sent again. A closed docker stops hearing the event and
  lists all three again when it is shown.
- **Duplicates (2026-12-06).** When two files hold the same `cat` and `rid` (a OneDrive conflict copy), every screen
  reads the one under the file name the page gives it (`<cat>_<rid>` made safe) first. Back to standard, Show, Delete
  and Reset delete every file for that `cat` and `rid`.

- `data` is plain JSON, a few KB (a design with 8 columbarium parts is about 20 KB). Write it as UTF-8, write to
  `<file>.tmp` then replace, so a half-written file is never read.
- (`assets` is no longer kept, S15 2026-12-06; its old files named `<name>-<short id>.json` stay on disk.)
- The `defs` records the page writes, by `cat` (the file name is `<cat>_<rid>` made safe, so `shape_top:oval` is
  `shape-top-oval.json`). Changed **2026-12-06** (Admin edits the standard library in place); no message changed:
  - Every change to a standard item keeps only the fields that differ from the shipped item, so a later release's
    corrections to the other fields still reach the shop. A change that leaves nothing different deletes the record.
    A field the shipped item does not have counts as the value the page reads for it (an addition's `min: 0`,
    `cut: true`; a shape's every-slot `appl`; points saved from the editor that are still the shipped points), so a
    save with nothing changed writes nothing. A standard shape record has no `kind`; an upright item type has no `profile`.
    A standard shape's change is saved after `defs` is listed again, so points another PC edited are not lost.
  - `item`, `finish`, `add`, `member`: a shop item, or a change to the standard one with the same `rid` (laid over it).
    A finishing type keeps `cat: "member"` and the shape category it is for in `for` (records saved before 2026-12-06
    kept the category in `cat`; a file whose name starts with `member-` is still read as a finishing type).
  - `shape`: a change to a standard library shape, `rid` = its id (`top:oval`), with the custom-shape fields
    (name, group, set, tags, def, add, items, appl ...). `points: true` when its points were edited (then `nodes`
    holds them; a round or scotia corner is then drawn from the points, not as a true arc); otherwise the shipped
    points stay. A field the record does not have stays the shipped one.
  - `granite`: `rid` = the color id; `scale` (pattern size) only.
  - `color`: `rid` = the color id; the shop's words for a standard color (`name`, `code`, `family`, `origin`, `note`,
    only those that differ). Kept apart from `granite` so a pattern size saved on one PC never writes old words over
    another PC's change. The granite library is still matched by the shipped name. "Shop granite" colors (from the
    granite library) are changed with the Granite tools, not here.
  - `hide`: `{ area, rid, on }`, a standard item the shop does not offer (`area`: `shape`, `granite`, `item`, `finish`,
    `add`, `member`; file `hide_<area>_<rid>`). `on: false` shows an item that is hidden as shipped (a few additions).
    A piece that already uses a hidden item keeps it. The defaults the builder falls back on cannot be hidden.
  - `engrave` (`rid: "rules"`, file `engrave-rules.json`): the old single file of engraving rules. Since 2026-12-07 the
    rules themselves are in the `rules` collection, one file per rule; this file is kept as a copy for older DeepCarve
    (see "Engraving rules, one file per rule" below). A rule or exemption added in Admin is saved only once its surface and finish are both chosen.
  - **Back to standard** deletes the `shape`, `color` or list record (it asks first); the pattern size and Hide / Show
    are separate records, so they stay. Stones already in CorelDRAW are not changed: a stone keeps the standard shapes
    it was built with (`types` in its mark, `std: true`), and Edit selected uses those if the library shape changed
    since. A stone put in CorelDRAW before 2026-12-06 has no `std` shapes in its mark: opened again with Edit
    selected, it takes the library's current shape.
  - The other PCs see every save and delete through the folder's change event (`store`), which lists the named collection again.
    `SbStore` stays quiet only about the files this PC just wrote, and sends the event once, half a second after the
    last file event of a burst (so the folder is listed after the file is in place).
- **Engraving rules, one file per rule (2026-12-07, S2 second half; `ui\shapebuilder\sb-rules.js`).** Before, all
  engraving rules were one file (`Lists\engrave-rules.json`), so every change rewrote every rule and two PCs changing
  different rules clashed. Now each rule is its own record in the `rules` collection (`<folder>\Rules\<id>.json`):
  `{ kind: "offFinish" | "exempt", shape, finish, order }` (a finish rule or an exemption), or
  `{ kind: "off", item, faces, order }` (an old item type rule, no longer edited in Admin but still read). A change
  writes only that rule's file, with the usual `since` check, so the same rule changed on two PCs is still refused
  for the second one. A new rule gets a new id from the host; `order` keeps the list in the order the rules were made.
  - **Older DeepCarve on other PCs (the compatibility choice, made without the owner, 2026-12-07).** An older
    DeepCarve lists only `Shapes` and `Lists` (not sub-folders, and its watcher ignores folders it does not know), so
    it never sees the `Rules` folder. So that it still sees and uses every rule, the page **keeps writing the old
    file** after every change, as a copy of all the rules, with one extra field `ruleFiles` (a short code of the rules
    in it). The old file is **never deleted**. Older DeepCarve reads it as before; when it saves it, it writes only
    `off`, `offFinish` and `exempt`, so the mark is gone (or no longer matches the rules) and the page knows an older
    PC changed it. That change is then **taken in**: rules it added get a rule file; rules it removed are deleted,
    but only rules that were in the copy it read (the page keeps that copy as the `rules` record `engrave-base`,
    `{ kind: "base", rules }`), so a rule added on a newer PC in the meantime is not lost and a rule deleted on a
    newer PC is not brought back. Then the copy is written again.
  - **Moving over (lazy, safe to run twice).** The first time a newer page lists the folder and finds the old file
    without the mark, every rule in it is taken in. A rule taken in gets a file name made from the rule itself
    (`rule-<kind>-<code>`), so two PCs doing this at the same moment write the same files instead of two copies. If
    that file name already holds another rule (the rule taken in was changed here since), the rule gets a new file
    instead, so the changed rule is not written over.
    Opening again finds the mark and does nothing. While the old file holds rules not yet taken in, the page reads
    the rules from it.
  - **A rule deleted on one PC stays deleted.** Its file goes (Recycle Bin or `Rules\Deleted`), and the copy and the
    base are written without it, so it is not taken in again.
  - **When.** The page takes in an older PC's change whenever it lists `defs` or `rules` (opening, or another PC's
    save). The copy is written after each rule change here, after taking in, when the old file is missing, and when
    the whole folder is listed (opening) and the copy no longer matches the rule files (a copy that could not be
    written before). A copy that cannot be written is not shown as an error (also after a change in Admin, where the
    rule itself is saved): it is written again next time.
  - **Limit.** An older DeepCarve from before 2026-12-06 has no `since` check: if it saves rules it read before
    another PC's change, it still writes its old view, as it always did, and that is taken in (a rule deleted on a
    newer PC in between can come back, and a rule added or changed on a newer PC in between can be undone, that way). Once every PC runs this version, the old file is only a copy.
- A record that cannot be read is skipped (and logged), never deleted.
- Folder missing or not writable: `ToolStop("The Shape Builder folder cannot be written: <folder>. Choose another one in Settings.")`.

### 3.3 `granites` → the DeepCarve granite library

`args: {}`

```
result: {
  granites: [
    { key: "dc/GeorgiaGrey",                 // FillsLibrary key (dc/ = DeepCarve's own, gt/ = Granite textures)
      name: "Georgia Grey",
      thumb: "https://dclib.local/Granite Fills/Fills/GeorgiaGrey/Thumbnail.png",   // any address the page can load
      tileIn: 12,                            // inches one picture repeat covers (Granite.Size)
      source: "dc" | "textures",
      builderId: "georgia-grey" | null }     // the Shape Builder granite this is, when the names match (section 7)
  ]
}
```

The page shows its own 58 granites (with the shipped Gemstone photos) and marks each one that is (or is not) in
the DeepCarve library. Library granites that are not among the 58 are added to the picker under "Shop granite".
If the library cannot be read, answer `{granites: []}`.

### 3.4 `insert` → draw the design in CorelDRAW

The main action. Draws the piece on the active page of the drawing in front, as tagged granite pieces, in **one
undo step**. With `stone` set and that stone still in the drawing, it is **replaced in place** (same position,
granite fill kept where the granite did not change), exactly like `ShapesBuilder.Build` does today.

Since 2026-12-05, when the stone being updated has face pages (3.9b `facePages`) and **Also update the face pages**
in the Changed bar is ticked (the default), the page also sends `updateFaces: true`, `stem` and `faces` (every face,
as 3.9 sends them). In the SAME undo step the host then links both sides first (3.9a, the page in front wins),
replaces the stone, rebuilds each face page that has a face in the list (page size, the builder's shapes, granite,
finish, mark and name; the design keeps its place from the middle of the page), lays the face views out again and
copies each rebuilt face's design onto the new stone. Pages of faces the stone no longer has are left as they are
(a note says so); the result's `notes` say what was done.

```
args: {
  stone: "<id of the stone being edited>" | null,
  name: "Tablet 36 x 8 x 24",              // the design's name (for the undo name: "Shape Builder: <name>")
  piece: { ...P... },                       // the full piece state; store it on EVERY part's tag (re-editing)
  types: [ ...encoded custom shapes the piece uses... ],   // store with the piece (another PC may lack them)
  itemType: { id: "tablet", name: "Tablet", family: "upright" | "profile" | "assembly",
              deepcarve: { name: "Tablet", certain: true } | null },     // section 8
  parts: [ PART, ... ],                     // 1 part, or 8 for a columbarium
  endView: { parts: [ VIEW, ... ] } | null, // the end (right end) view of every part, for the side profile
  finishGrid: FINISH_GRID,                  // section 4.4: what goes on the proof info bar
  quote: { total, requestForQuote, priceBook, signedIn } | null   // the last prices (section 4.5 without its lines).
                                            // Still sent with every insert although the Quote panel is gone (2026-12-05).
}
result: { stone: "<id>", replaced: true | false, shapes: 3 }
```

The same call serves **Put in CorelDRAW**, **Update in CorelDRAW** (top bar) and **Update in the drawing** (the
"Changed" bar, section 10.3). After a good answer the page takes `result.stone` as the stone being edited.

PART (section 4 explains each field):

```
{
  id: "main",                      // the builder's part id: main, base, lwall, rwall, back, shelf, door1, door2, cap
  role: "die",                     // die | base | slant | bevel | flush | ledger | bench-top | bench-leg | bench-pedestal |
                                   // vase | cross | coping | footstone | pedestal | custom | cap | wall | back | shelf | door
  name: "Tablet",                  // plain part name for the shape's name in CorelDRAW ("Tablet", "Left Wall", ...)
  granite: { id: "georgia-grey", name: "Georgia Grey", key: "dc/GeorgiaGrey" | null },  // key from 3.3 when known
  size: { length: 36, width: 8, height: 24 },          // inches (width = thickness for uprights)
  position: { x: 0, y: 0, z: 0 },                      // part center-x, bottom y, center-z in inches, relative to the main part
  front: VIEW,                                         // what CorelDRAW draws: the face seen from the front
  faces: { front: "polished", back: "polished", top: "rock", left: "rock", right: "rock", bottom: "sawn" },
  looks: { "diamond-k3x9": "starburst" }               // only for a shop finish (an id not built in) used in faces: its
                                                       // "Looks Like" (polished | steeled | sawn | rock | starburst)
}
```

The finish of the drawn face (front, else face, else top) is mapped by `SbDraw.MapFinish`: a built-in id or one of
the finish words as they are; a shop finish id by its `looks` entry (so a shop finish that looks like Starburst is
filled with `Starburst.fil`); only then a guess from the id's words (`FillsFinish.Parse`), else Polish. Added
2026-12-05; an add-on that does not know `looks` fills a shop finish as before.

VIEW:

```
{
  path: "M0 0L36 0L36 20.5 ... Z M12 8L ... Z",     // SVG path data, inches, y UP, outline then every through cut-out
  outline: [[0,0],[36,0], ...],                    // the same outline as points (y up)
  holes:   [ [[x,y],...], ... ],                   // through cut-outs (combine with the outline so the fill shows them)
  runs:    [ { tag: "top", key: "main.top", finish: "rock", points: [[x,y],...] }, ... ],
                                                   // the outline split by face/edge/corner (tag = bottom, right, top,
                                                   // left, e_<a~b>, c_tl ...). For finish lines and joint snapping.
  areas:   [ { kind: "wing" | "zone" | "recess" | "surface" | "addition", key: "main.wingL", name: "Left Wing Face",
               finish: "polished", points: [[x,y],...] }, ... ],   // drawn as separate, unfilled outlines on top
  bands:   [ { kind: "band" | "wing" | "zone", key: "main.e_top~front", name: "Top/Front Edge", finish: "polished",
               look: "polished", w: 2, points: [[x,y],...], inner: [[x,y],...] }, ... ],
                                                   // owner, 2026-12-08: the front view's edge bands (margins,
                                                   // chamfers; joined at the corners as the builder's 2D front view
                                                   // draws them: outer run then inner run) and the wings and zones whose
                                                   // finish differs from the part's. Drawn by SbDraw as shapes of their
                                                   // own on the part, in their own finish (tag DeepCarveShapeBand)
  width: 36, height: 24                            // the bounding box of `outline`
}
```

The host should: combine `outline` + `holes` into one curve, filled with the part's granite through the Fills code
(`DeepCarveGranite` tag), named by `name`, tagged `DeepCarveShape = {"stone": id, "part": role, "builder": "sb",
"piece": P, "types": [...], "partId": "main"}`; draw `areas` as thin outlines grouped with the part (or skip them);
put the end view (when given) to the right of the piece with a 6" gap, tagged as a side view. Parts of an assembly
are placed by `position` (front view: x and y only; z is depth and only orders the stacking).
Since round 14 (2026-12-08) a stone may be an assembly of several pieces (a die on a base): section 12 (A1-A5) adds
`itemType`, `piece`, `pieceRole`, `primary`, `finishGrid`, `quote` and `noEnd` to each PART.

### 3.5 `readSelection` → edit a stone already in CorelDRAW

`args: {}`

```
result: {
  stone: "<id>" | null,                 // null = nothing usable selected
  name: "Tablet" ,                      // shape name, for the "Edit the selected stone" button
  piece: { ...P... } | null,            // from a Shape Builder stone's tag
  types: [ ... ] | null,                // the custom shapes stored with it
  legacy: { top, length, height, dropL, dropR, taperL, taperR, topOffset, ... } | null
                                        // a stone made by the old Shapes tab: its stored settings, unchanged.
                                        // The page converts it (serp/half serp/roof/oval top: drop = rise, taper =
                                        // tapered sides; flat top: dropL/dropR = top corner radii, taperL/taperR =
                                        // bottom corner radii, straight sides; a roof's off-center peak is not kept)
                                        // and opens it as a NEW piece: the page does not send `stone` for it, so
                                        // insert draws a new die and the old stone (die, base, vases) is left alone.
}
```

Never throws for an odd selection (text, groups, nothing): answer `{stone:null}`.

### 3.6 `sizes` → slab sizes from DeepCarve's Price Matrix

`args: { itemType: { id, name, family, axis, deepcarve: {name, certain} | null }, granite: { id, name } }`

`axis` is the item type's thickness dimension (`width` or `height`); when it is missing the host uses its own table
(base, flush, bevel, benchTop, ledger: height; tablet, benchLegs, benchPed, cross: width; else profile family: height).

```
result: {
  signedIn: true,
  axis: "width" | "height",              // the dimension the thickness entries fill
  thickness: [ { value: 6, label: "6\"", shop: true, group: "Shop sizes" }, { value: 8, label: "8\"", group: "DeepCarve Price Matrix" } ],
  sizes:     [ { length: 36, width: 8, height: 24, label: "3-0 x 0-8 x 2-0", shop: true, group: "Shop sizes" },
               { ..., label: "... (recently used)", shop: true, recent: true, group: "Recently used" }, ... ],
  message: "" | "Sign in to DeepCarve (Settings > DeepCarve account) for slab sizes." | "DeepCarve has no sizes for this item type."
}
```

Order: shop defaults (the shared file `<Shape Builder folder>\shop-sizes.json`, shaped
`{ "<builder item type id or name>": [ { length, width, height } ] }`), then sizes recently used on this PC, then the
Price Matrix. Since 2026-12-07 the Price Matrix is read at `/api/pricing/price-matrix` only: its `columns` for the item
type are size brackets (a thickness such as `8" Bevel`, or a slant's `10x16`), so it adds thickness entries (and a
slant's width x height sizes), never slab lengths. The page groups the drop-down by `group`.

The page shows these as drop-downs next to the size boxes; any size can still be typed. Sizes picked or typed are
kept as given (to the nearest 1/4"); only dragging a size handle on the drawing moves in 2" steps. Signed out or unmapped
item type: empty lists and a `message`.

### 3.7 `pricing` → price the lines through DeepCarve

**Turned off 2026-12-07 (round 6, owner):** the page no longer calls `pricing`; nothing is asked of DeepCarve while the
user works. The add-on answers an older page's call with every line unpriced (`SbPricing.PricingBridgeOff`, no call).
Prices come only from `quote.send` (3.14): its answer's `parts: [ { id, total } ]` are DeepCarve's stone totals, shown on
each piece's granite line. Line states on the page (`SBX.rateFor` → `{ state, amount, note }`, words from
`SBX.priceWord`): ask "Request Quote", wait "Checking", site (the amount; finishing lines too since batch q2), with
"Priced together", add "Add in DeepCarve" (red; a finishing line not sent, the reason in its tip; batch q2 fix, was rfq "Request for Quote"), quote "On the quote" (said like onquote),
signin "Sign in for price", order "On order", locked "Locked", off "In CorelDRAW only". The text below is the old
contract, kept for reference.

The page works out every line and its quantity itself (`priceAll`, unchanged), then asks DeepCarve for the rates.
DeepCarve is the only price book; signed out, the page says "Prices unavailable: sign in to DeepCarve" and shows
quantities only.

```
args: {
  itemType: { id, name, deepcarve: {name, certain} | null },
  granite:  { id, name, key },
  size:     { length, width, height },
  parts:    [ { id, name, granite: {id,name,key}, size } ],
  lines: [
    { n: 0,                               // index; echo it back
      kind: "granite" | "finishing",
      label: "Front, Steeled",            // plain words, also used on the quote
      detail: "3-0 × 2-0",                // the page's own description
      unit: "sqft" | "linft" | "each",
      qty: 6.0,                           // square feet, linear feet or count
      part: "main",
      face: "main.front" | null,          // face/edge/corner/addition key (section 4.3)
      finish: "steeled" | null,           // polished | steeled | sawn | rock | starburst (or a shop finish id)
      group: "e_margin" | null,           // the finishing type (member) id, if any
      size: "2" | "2x4" | null,           // the finishing type size, if any
      addition: "coreHole" | null,        // the addition id, if any
      shape: "top:gothic" | null,         // the shape type id for shape surcharges (Gothic, hearts, Latin cross)
      src: "face" | "edge" | "corner" | "addition" | "granite" | null }   // which part of the builder made the line
  ]
}
result: {
  signedIn: true,
  lines: [ { n: 0, rate: 7.0 | null, amount: 42.0 | null, note: "" } ],   // null = no DeepCarve rate (Request for Quote)
  priceBook: "DeepCarve pricing",          // shown under the total
  message: ""                              // e.g. "Prices unavailable: sign in to DeepCarve."
}
```

Since 2026-12-07 the host also sends `amount`, DeepCarve's own sum for the line to the cent (SbSiteFormulas, from
DeepCarve's Calculation_Formulas.pdf), and the page shows it as it is; without an `amount` the page works out rate x
quantity as before (rounded to $0.50). `note` is optional. The page keeps each answer for exactly what it sent: the whole line (kind, label,
unit, quantity, part, face, finish, group, size, addition, shape, src) plus the piece it belongs to (item type id,
granite id and library key, part granites, length/width/height). Changing the granite, a thickness or the item type
therefore asks again; nothing else is asked twice. Answers are dropped when the sign-in changes. When the call fails
(an error or a `ToolStop`), the page shows "Not priced" with the message and a Try again link, and does **not** ask
about those lines again until the piece changes or Try again is clicked (no retry loop).

Since 2026-12-07 the host uses the addresses recorded on the site (docs\QuoteIntegration-2026-12-07.md): `/api/item-types`
(the item type's id by name), `/api/pricing/price-matrix` (its `columns` are the item type's size brackets),
`/api/pricing/stones/for-line-item` (no query: each color's price cell per bracket; the Price Matrix's preferred
supplier, else the shop's own), and `/api/pricing/finish-rates/for-line-item` and `/api/pricing/services/for-line-item`
with `?stoneId=&itemTypeId=`, each kept 10 minutes. Granite: the part's thickness must be one of the brackets exactly
(a slant: its width x height), then (length x the size that is not the thickness) / 144 x the cell price, or length / 12
x the cell price for a slant. A finishing line: the finish group of exactly the line's group, shape, addition or label,
in the site's finish type (polished → **Polish**, rock → Rock Pitch, sawn → Sawn, steeled → Steeled; Starburst has
none recorded, so it stays Request for Quote; `SbSiteBook.FinishType`), for the bracket, priced only when its pricing
type is the line's own unit. Else a service of exactly that name (per instance x quantity, per piece flat). Anything
else comes back `rate: null`. Not included: the shop's fixed parts of an item type formula and the shop's markup (their
stored form was not read on the site); Send to Quote (3.14) gets DeepCarve's full price.

### 3.14 `quote.send` and `quote.state` → Send to Quote (since 2026-12-07)

**Changed 2026-12-07 (round 7, batch cp): the quote's customer.** Before a NEW quote (the page asks `quote.state` at the
press; no `quote` means a new one), the page calls `quote.customers { stone }` → `{ orgs: [ { id, name, place, email } ],
contacts: [ { id, org, name, role, email } ], picked: { org, contact }, capped }` (`SbCustomers.ListAsync`; `email` is
only true/false: no e-mail address ever goes to the page). The C# side reads `GET /api/admin/organizations` (active
only) and `GET /api/user/byOrganizationParentId?parent_org_id=<session user.fk_organization_id>&page=N&limit=50` (every
page, at most 40), keeps both in memory only for that request, and gives `picked` from `shapebuilder.quoteCustomers`
(ids only: per stone key `|<stone>`, else `last`). The window "Who is this quote for?" (`pickCustomer` in sb-corel.js)
resolves `{ org, contact }` ids or null (Cancel: no call). `quote.send` then carries `customer: { org, contact }`;
`SbQuote.MakeAsync` resolves them (`SbCustomers.ResolveAsync`, refused plainly when not found or when neither the
contact nor the organization has an e-mail), remembers the ids, and fills `fk_organization_id`, `fk_client_org_user_id`,
`client_name` ("fname lname") and `client_email` (the contact's, else the organization's). A revision ignores
`customer`. The "Customer to be chosen" placeholder and the account's own e-mail are gone. The 3D Proof relay refuses
`quote.customers` like the other quote actions.
Round 8, batch nc (owner answer 3): `customer: { org, contact: null }` is accepted for an organization with no contact
in the lists read (`SbCustomers.Resolve`); the body then has `fk_organization_id` set, `fk_client_org_user_id: null`,
`client_name` = the organization's name and `client_email` = its `email_id` (no e-mail: refused). An organization with
contacts still needs one; when the contact list stopped at 40 pages (`capped`), no contact is refused. The pick is kept
as `{ org, contact: null }`.

**Changed 2026-12-07 (round 7, batch cr): Request Change.** With an order's drawing in front the button reads Request
Change and `quote.send` refuses with `SbQuote.OnOrderText` ("...: press Request Change to ask DeepCarve for a change.").
Four new actions (SbOrderChange.cs, Connection\OrderChange.cs), only on a press, never from a CorelDRAW event, nothing in
the drawing changes (no undo step); refused while the subscription is locked like every action but `hello`:
- `change.compare { itemType, parts }` → `{ differs: true | false | null, words }`: sizes and granite against the order
  list already read (no call). null when it cannot tell (the button stays navy).
- `change.draft { itemType, granite, parts, stone }` → the window `{ id, order, title, intro, diffs: [ { label, old, new } ],
  reason, mode: "send" | "copy", off, waiting, notes }`, or `{ id, order, choose: [ { part, name, lines: [ { id, words } ] } ] }`
  when a piece's order item must be picked, or `{ error }`. Measures the Starburst on the face pages (read only), then
  reads the order. `change.draft { id, chosen: { part: lineId } }` answers the pick.
- `change.send { id, reason, another }` → switched off (the default): `{ copied, text, message, copiedMessage }`, nothing
  sent; on: `{ ok, number, message }`, `{ changed, diffs, reason, message }`, `{ ask }` or `{ error }` (one POST, no retry).
- `change.cancel { id }` → `{ ok }`: the window was closed, nothing kept.

**Changed 2026-12-07 (round 6): Request Quote.** The navy button at the end of the steps (`SBX.quoteButton`, outline
copies in the price lines and the small view). With an order's drawing in front, `quote.state` answers `{ order, quote:
null }` and `quote.send` refuses with "This stone is on order N; no quote needed." Otherwise the link is kept by the stone
id only (key `|<stone>`), the reference is `<name> (Shape Builder <first 8 of the stone id>)`, the client is "Customer to
be chosen", and the answer adds `parts: [ { id, total } ]` (DeepCarve's stone total of each piece, matched by `lineRef`).
The first call is refused unless every line carries -1 and no finishing or service (`SbQuote.SafeCheckBody`). The text
below describes the earlier order-based button.

**Changed 2026-12-07 (round 6, batch q2): finishing, revisions, copied stones.** Each `parts[i]` also carries `finishing:
[ { key, kind: face|edge|addition, face, faces: [a, b], type, group, size, addition, variant, qty, finish, finishName,
label } ]` (only billed faces, every edge and addition; `SBCore.quoteAsks()`) and `shape: { top, topName, outline, left,
right, kind }`. `SbFinishing.Map` says which DeepCarve group, side and finish each is (Tablet, Base, Bevel, Slant, Flush;
FinishingMatch section 7), `SbFinishing.Build` finds them by exact name in `finish-rates/for-line-item?stoneId=&itemTypeId=`
for the piece's granite (group, finish type on its list, rate for the item type, `allowedSides` when listed, the cell for
the bracket or one with no bracket) and puts them on the line's `finishing` (same group and finish merged: sides for
linear foot and per piece, quantities for each; never two faces on one square-foot entry), each with `total_price` -1,
the six side flags (no size, and no `fk_finish_service_name` / `fk_finish_service_type_name` until a beta check proves
their values: batch q2 fix). `SafeCheckBody` now asks -1 on every finishing and service
(a kept price adjustment keeps its value). The 409's `currentLines[].finishings` and `services` `[ { ref, total } ]` are
read by the order of their refs (`SbSiteBook.ByRank`). The answer adds `finishing: [ { keys, total, group, finish } ]`
and `notSent: [ { key, why } ]` (the page shows these as the price, Priced together, or Add in DeepCarve). Service
fills (batch s1): at the press the C# side measures the Starburst on the stone's face pages (`SbServices.Measure`) and
puts DeepCarve's "Starburst" service on each piece's line (`service`, quantity = sq ft to 0.01, a half away from zero
since round 7 batch sb, total -1; only a per_piece service is sent);
the answer adds `services: [ { line, service, sqft, total } ]` (total: DeepCarve's, from the 409, else null) and the note says what went on and what did not ("DeepCarve has
no Starburst service yet"). The page sends no Starburst face as finishing (nor a shop finish that Looks Like
Starburst), and sends `parts[].services: ["Starburst"]` for a piece with such a face, so the note says so when none was
measured on its face pages (`SbServices.Missing`). Only visible, printable layers are measured; Starburst inside a
PowerClip is not counted and is said. The link's `svc` signatures mark the add-on's
own service rows, so they are not asked about at the next revision; Keep leaves off a site service with the same name
as one sent now. Revising: rows
of the version the add-on did not send (finishing not in the link's `sent` signatures, every service and adjustment) make
the answer `{ ask: true, quote, extras: [words], extrasSig }` with nothing changed; the page asks Keep / Replace /
Cancel and calls again with `siteExtras: "keep" | "replace"` and the same `extrasSig`. Keep leaves off a site finishing
row with the same group and finish as one sent now on that line (never billed twice). A stone copied on its page gets a
new id for the copy first (`SbQuote.SplitCopies`, one undo step; the back-most parts keep the id) and the answer says
`copied: n` with the note (the `ask` answer too; the page shows that note whatever the user chooses). Once every piece
is priced, the page's total is the answer's `total` (the quote's list price, kept site rows included: `SBX.siteTotal`).

An outline button of the price lines (the step bar keeps the view's one navy button). `quote.state { stone, name }` →
`{ order, quote, version }` is what this PC remembers for the stone of the order in front (no call). The link is kept
by the order and the stone id only (`shapebuilder.quotes`); a stone not yet put in CorelDRAW has no id, so the page
grays the button ("Not put in CorelDRAW") and `quote.send` refuses it (a key from the name or sizes would make a second
quote after each change; checker fix 2026-12-07). `quote.send` takes the 3.7 args (`itemType`, `granite`, `size`,
`parts`) plus `stone` and `name`, and returns `{ quote, version, made, total, status, note }`. One quote line item per
part, granite only (item type, color and supplier ids, bracket, length, width, height); finishing and services are not
put on the quote from here. Make: `POST /api/quoting` with each stone total -1 (`SbQuote.CheckTotal`; proven on beta
2026-12-07 for Base, Bevel, Tablet and Slant: always `409`, nothing saved; 1 could match a real $1 line and save), so
DeepCarve answers
`409 PRICING_CHANGED` with its prices and saves nothing, then the same body with DeepCarve's totals (`201`). Each line
carries `granite_weight` from the item type's own `weight_formula` (`/api/item-types`; beta has one for Bevel and Slant
only) and `total_weight` is their sum, as the site's New Quote screen fills them; Update Quote sends the weight at the
new size. The lines are built by the pure `SbSiteBook.Items` (the same code the beta harness printed, QuoteIntegration
section 14); the preferred supplier comes from the whole Price Matrix (`MatrixAllAsync`: 100 colors a page) and is
matched by the row's `stoneIds`. A refusal names the field DeepCarve gives in `errors[0].message`. Change
(the same stone again): `GET /api/quoting/{quote}` (only a `draft` is changed), `GET .../versions/{n}` for the line
ids, then `PUT .../versions/{n}` with only `{ items, total_weight, net_price, list_price }`, in the same two steps.
The change is refused (nothing sent) when a line of the version has finishing, services or adjustments (added on the
site): the PUT carries granite lines only and sending those back as read was never proven. The
client is a direct customer of the signed-in shop, named by the order's family name, with the signed-in account's own
e-mail (making a quote e-mails nobody). Never called: send, confirm, decline, delete, new version. Signed out, no order
in front, a piece DeepCarve has no price for, and every refusal of DeepCarve come back as a `ToolStop` with plain words.

### 3.8 `sendQuote` (removed)

**Removed from the add-on in the cleanup round of 2026-12-05.** The page stopped calling it when the Quote panel and
its Send to DeepCarve button were taken out (10.2). `SbHost` no longer serves the action and `SbPricing.SendQuoteAsync`
is deleted, so the Shape Builder no longer posts order notes or writes quote files to the order folder. A message
with `action:"sendQuote"` now gets the host's unknown-action error.

### 3.9 `facesToPages` → engraving faces on new CorelDRAW pages

```
args: {
  name: "Tablet 36 x 8 x 24",
  stem: "tablet-36x8x24",
  stone: "<id>" | null,                 // the stone this design was put in CorelDRAW as (3.4), if any
  granite: { id, name, key } | null,    // the stone's granite, as 3.4 "insert" sends it (since 2026-12-05)
  faces: [ { key: "main.front", id: "tablet-front", label: "Tablet, Front, Polished · 36\" × 24\"",
             name: "Front", part: "" , finish: "polished", look: "polished",     // look: the finish's "Looks Like"
             granite: { id, name, key } | null,                                  // the face's part granite, else the stone's
             width: 36, height: 24,
             engravable: true, reason: "" ,
             fileName: "tablet-36x8x24-front.svg",
             svg: "<?xml ...><svg ...>...</svg>",          // the face's own SVG file, unchanged (layers: engravable,
                                                            // non-engravable, 0.5" and 1" margins; 1 unit = 1 inch)
             link: { view: "front" | "end" | null,          // since 2026-12-05 (3.9a): the view of the stone the face is
                     part: "main",                          // the part's id (insert's PART id, DeepCarveShape "partId")
                     at: [x, y] | null } } ]                // the face's bottom left corner in that view's box, inches
}
result: { pages: [ { key: "main.front", page: 3 } ], linked: 2, message: "" }
```

The page sends either the faces that can be engraved (**Import Engravable Faces**, the main part of the Engraving
tab's split button) or every face (**Import All Faces**, in the split button's drop-down); every face sent is linked
(3.9a). A face of this stone that already has a page is brought up to date on that page (size, finish, granite; the
design stays) instead of getting a second page.

Each face goes on a **new page** of the drawing in front (page size = face size, named after the face label),
imported from its SVG at true size. One undo step for all pages. Since 2026-12-05 every face page comes in as a
**granite piece** (owner: "they should come over as granite pieces"):

- The face SVG names its layers and its outline by id: `<face id>-engravable`, `<face id>-non-engravable` (left out
  when the face has no non-engravable area: an engravable face with no cut-outs or additions), `<face id>-margin-0-5in`,
  `<face id>-margin-1in`, and the outline path `<face id>-face` (`data-kind="face"`). CorelDRAW names imported objects
  from the id.
- The host takes the import's wrapper groups apart (the file group, the face group, the engravable group), deletes
  CorelDRAW's empty placeholders (type 0, cdrNoShape: the file's `<desc>` and `<title>`s) and empty groups, so the face
  outline stands on the layer by itself. A face with no engraving has its outline in the non-engravable group: it is
  taken out (the outline is the piece and never locked) and the rest is grouped again. The margin and non-engravable
  groups are matched by their exact ids (a part named "Margin ..." is not taken for one). No outline by name: the
  biggest filled shape outside the non-engravable group, else the biggest one in it; if it cannot be taken out, the
  non-engravable group is not locked. One face that goes wrong only gets a note; the other faces still come in.
- The outline is filled like a part of 3.4 (`SbDraw.FillPiece`, shared with `SbDraw.Finish`): the face's granite in
  the face's finish (`SbDraw.MapFinish(finish, look)`; same picture, tile size and Rock Pitch Horizontal/Vertical as
  the stone), with the `DeepCarveGranite` tag. It gets no `DeepCarveShape` tag (it is not a part of the stone). No
  granite named: the finish's gray with a finish-only tag, so the next granite click fills it in that finish.
- The margin groups (unfilled guides) and the non-engravable group are locked. Nothing is said when a face simply has
  no non-engravable area; a note only when one exists and could not be locked.
- Every shape from the builder carries the shape tag `DeepCarveEngraveFace` = face key (written after the groups are
  taken apart), and the page `DeepCarveEngraveFace = {"key", "fileName", "stone", "name", "label", "granite",
  "finish", "look"}` (a granite click falls back to that finish when the face lost its granite tag), so 3.10 can find it. Page names stay at most 24 characters (CorelDRAW 2026 crash).
  Since 2026-12-05 the mark also holds `"w"`, `"h"` (the face size), `"link"` (3.9a; only when the stone was known until 2026-12-08, always since) and
  `"sync": { "f", "m" }` (the fingerprints of both sides at the last link); the face outline carries
  `DeepCarveFaceOutline = "1"`.

### 3.9a The two-way link between face pages and the stone (since 2026-12-05)

Owner: "bi-directional". What is drawn on a face page shows on the matching face of the stone on its main page (the
page holding the stone's parts), and what is drawn there shows on the face page. Code: `ShapeBuilder\SbLinks.cs` (the
links, designs and fingerprints), with `SbLinks.Sync.cs` (copying, the views' granite), `SbLinks.Undo.cs` (the step
record), `SbLinks.Views.cs` (the face views) and `SbLinks.Auto.cs` (the automatic link).

**Partners.** Every imported face gets one on the main page:
- `view: "front"` (`<part>.front` and the wing faces): the part's front view, the stone part itself;
- `view: "end"` (`<part>.right`): the part's end view (it shows the right end, as seen from outside);
- any other face (back, top, bottom, left end, edges, corners, additions), and a front or right end whose view is not
  on the page (end view turned off, a stone of the old Shapes tab): a **face view**, a copy of the face outline at true
  size in the face page outline's granite fill (no fill before 2026-12-06), round the stone as an unfolded box (one row under the stone before 2026-12-08; below), with the
  face's name above it in 18 pt Arial. Face views and their labels carry `DeepCarveFaceView = {"stone", "key", "at"}`
  (`"label": true` on the label), `DeepCarvePiece = "0"` and `DeepCarvePlot = "omit"`: never a piece, never plotted.
  **Granite on the views (since 2026-12-06).** A face view and the end view show their face's granite in its finish:
  the face view keeps the fill of the face page outline it is copied from; the stone's end view is filled by `insert`
  (`SbDraw.FillPiece`) with its part's granite in the finish of the part's right end (else left end, else `end`, else
  the front: `SbDraw.EndFinishWord`). Neither gets a `DeepCarveGranite` tag (no piece survey, price, finish list or
  Granite tool takes them for granite). `DeepCarveFaceDress` on each holds `SbLinks.DressKey` of the face page outline's
  granite tag and fill (else the mark's granite, finish, look): when the outline changes (a granite click), the next link
  copies its fill onto the view and the end view (`Fill.CopyAssign`, `SbLinks.Redress`), also after `insert` without
  `updateFaces` in the stone's own undo step (`SbLinks.DressViews`). Front views are stone parts and keep their own fill.
  **Grayscale (bugs batch 2026-12-07).** The end view keeps what `insert` filled it with in its own tag
  `DeepCarveViewGranite` (`FillsGranite.ViewTagName`, the granite tag's JSON), so Set Grayscale grays it and Bring back
  granite brings it back (`FillsGranite.GrayViews` / `RestoreViews`, inside the same undo step) in a drawing without
  linked faces. An end view with `DeepCarveFaceDress` follows its face page instead. End views drawn before this have no
  such tag and stay as they are until the stone is updated once.
  **Undo from the Edit menu (bugs batch 2026-12-07).** Besides Ctrl+Z / Ctrl+Y, an edit link is skipped while CorelDRAW's
  Redo can be clicked (`SbLinks.RedoWaiting`: the Redo item found once by caption on the menu bar
  `f3016f3c-...`, `ICUIAutomation.IsEnabled`), as Redo is only there right after an Undo. If Redo still looks available
  right after a link's own new step, the check turns itself off (logged) and edits link as before. Not tried in
  CorelDRAW yet. Fix pass (same night): Redo is read only on a drawing with linked faces (`DeepCarveFaceLinks` = 1),
  so other drawings never walk the menu; the self-check after a link runs once CorelDRAW is idle
  (`SbLinks.CheckRedoLater`, `DispatcherPriority.ApplicationIdle`) and turns the check off only after two wrong readings
  in a row. Set Grayscale / Bring back granite leave an end view to its face page only while it is a current link
  partner (`SbLinks.Links`), not just because it carries `DeepCarveFaceDress` (that tag stays after face pages are
  deleted).
  **Stacking.** A redrawn stone part, end view or face view takes the old one's place in the stacking order
  (`Shape.OrderFrontOf(old)` before the old one is deleted), so linked copies and lettering drawn over it stay on top
  (before 2026-12-06 the new part went on top of its layer and hid them after an update without the face pages).
  The left end is not linked to the end view, which shows the right end (the left end is its mirror image).
- Where the face sits on its partner: `at` (from the page: the face's bottom left corner in the view's box, for a front
  face, a wing face and a right end laid flat from the end itself), else centered on it.

**Linked copies, not symbols.** The design is kept as ordinary shapes on both sides; each copy, and what it was copied
from, carries `DeepCarveFaceTwin = {"stone", "key", "layer"}` (layer: the main page layer it was drawn on, so it goes
back onto it). CorelDRAW symbols (`Document.SymbolLibrary`, `ShapeRange.ConvertToSymbol`, `Layer.CreateSymbol`,
`SymbolDefinition.EnterEditMode`) were looked at: a symbol's shapes can only be reached in Edit Symbol mode, so the
DeepCarve tools that read the page (letter counts and pricing, lettering styles, panels, swap finishes, engraving types,
the proof checks) would no longer see the lettering, and adding a newly drawn shape to a symbol needs `EnterEditMode`,
the kind of odd API use CorelDRAW 2026 has crashed on. Linked copies use only `Shape.CopyToLayer`, `Shape.Move`,
`Shape.Delete` and shape properties.

**What is design.** On a face page: every unlocked shape that did not come from the builder (no `DeepCarveEngraveFace`
tag). On the main page: the linked copies of that face (while they still touch its partner), and new unlocked shapes
lying inside a partner's box (when several partners hold a shape, as a part's front and its wing faces share one: the
face whose own frame holds the shape's middle, then the smallest partner, then the front face). A linked copy of a face
of this stone whose face page was deleted stays on the stone, unlinked; it is never handed to another face. Never: stone parts (`DeepCarveShape`), marked pieces,
granite pieces (a panel counts as design, and so does a linked copy with a granite tag, since 2026-12-06), joint lines, the proof info bar, face views, guidelines, dimensions,
connectors, shapes on locked, hidden or master layers. **Locked shapes are never linked**: lock a shape to keep it on
one side only.

**When it links.** `SbLinks.Sync` compares a fingerprint of each side's design (shape ids, types, boxes to 0.001",
fill type and color, outline width, text, node counts, group contents) with the one in the mark: the side that changed
is copied over the other (the other side's linked copies are deleted first); when both changed, the page the user just
left wins (the face page when that is not known), and a shape on the other side that was never linked (drawn there
since the last link) is kept and copied over too, so nothing drawn is lost. After a face page is rebuilt (`insert`
with `updateFaces`, or importing a face that already has a page) every linked copy of it on the main page is replaced,
also one the new stone no longer reaches. Face views never land on what else is under the stone (notes, dimensions, the
proof info bar): the row moves down below it. `insert` from a face page brings the stone's main page to the front first. Each copy keeps its place relative to the face. It runs:
- when the user switches pages in a drawing that has linked faces (document tag `DeepCarveFaceLinks = "1"`;
  `DocumentEvents.PageActivated`, 400 ms later, never while a Shape Builder action runs), one undo step
  "Link face designs", and only when something changed;
- since 2026-12-06, about 900 ms after an edit on such a drawing (`ShapeCreated`, `ShapeChanged`, `ShapesDeleted`,
  `ShapeMoved`, `ShapeTransformed`, and `ToolFinished` of any DeepCarve tool but the Shape Builder's own actions,
  whose changes raise no CorelDRAW events), the page in front winning when both sides changed. The events only note
  the drawing; the look runs on the dispatcher and waits (`SbLinks.LiveReady`) while the mouse button is down, while
  text is being edited (`Document.SelectionInfo.IsEditingText`) or the Text tool is in hand (`Application.ActiveTool ==
  cdrToolDrawText`; since 2026-12-06: between two names nothing is being edited, and a link then replaced the copies
  and left the typed text highlighted, so the next keys typed over it; either one that cannot be read is a wait too,
  logged once), while events are off or another DeepCarve tool is at
  work (`ToolKit.Running`, `ToolCatalog.Active`: also while a tool waits for clicks or shows a dialog, as the DeepCarve
  window does) or another drawing is in front. `insert` without `updateFaces` runs with `SbLinks.Busy` set, so its own
  `ToolFinished` sets off no link and the update stays one undo step; the next edit or page switch links. Edits made while Ctrl+Z / Ctrl+Y are down (Undo / Redo by key) are never linked right
  away (Redo stays; the next page switch links them). The timer keeps looking every 900 ms, so the link runs within
  about a second of the user picking another tool. A wait for typing alone never gives up; any other wait gives up
  after about 15 minutes (`MaxWaits`, `SbLinks.WaitCounts`). A page switch replaces an edit link that is still waiting
  and links 400 ms later, with the same waits (the Text tool in hand too: a switch made between two names would
  otherwise link between them; its timer keeps looking every 400 ms); when both sides of a face changed the page left
  wins, unless the user edited the page in front after the switch while that link waited (then the page in front,
  edited last, wins). CorelDRAW's events in the first 300 ms after the switch (the switch may end a text edit on the
  page left) and a DeepCarve tool's `ToolFinished` (it may be an automatic run) do not count as such an edit. A link
  that cannot run (another tool at work) or fails is tried again (a failure at most 3 times in a row); what it could
  not copy, and a face with no partner (once per session), is written to the log. Before this, only a page switch
  linked: a name typed on a face page with the stone's page also on screen (multipage view, a second window) never
  reached the stone;
- `linkFaces` (below), importing faces (3.9: what is already drawn over the stone
  comes onto the new face pages), and `insert` with `updateFaces` (3.4).

**Faces imported before the stone, and the unfolded box (2026-12-08, owner).** Owner's drawing that day: the faces were
imported before the stone was drawn, and the stone was then drawn ON the first face page (left in front by the import),
where the links never look for it; the face pages kept no stone, so nothing ever linked. Now:
- `insert` never draws a new stone on a face page (`SbDraw.StonePage`): when the page in front carries a face mark and
  does not already hold this stone, the first page that is neither a face page nor a linked copy page
  (`FillsGranite.IsCopyPage`) comes to the front; with none, a page "Stone" is added at the end and a note says so. A
  stone being updated that is only on a face page (drawn there before this) is first moved, same place and stacking
  order, onto a usable layer of that plain page (`SbDraw.MoveParts`, all or nothing, in the same undo step; a note says
  so), so it is updated there and its faces link. When it cannot be moved it is updated where it is and a note says to
  move it to a plain page by hand.
- Laying the views out again (`LayViews`) also moves what was drawn on an old view and is not linked yet (shapes wholly
  inside the old view's box with no linked-copy tag) with that view, so it stays on its own face. `LinkNow` links once
  before it adopts or lays out views. `Missing` leaves out face pages with no outline (they never get a view). Parts are
  netted highest front first; a top or bottom whose place lies on another part (a base's top under its die) goes in the row.
- The face page mark always holds `"link"` (also with `"stone": null`); `SbLinks.Links` still skips a mark with no stone.
- After `insert` draws a stone (both paths) `SbLinks.Adopt(d, newId, oldId)` re-stamps with the new id every face page
  with no stone, and every page of `oldId` (the stone the Shape Builder was editing) when `oldId` is on no page any more
  (pure rule `SbLinks.Adoptable`). Only when the new stone is on a page; pages of another stone that is on a page are
  never touched. The rest of the mark is kept ("primary" too); its `"sync"` fingerprints are dropped (the face page's
  design then goes onto the new stone); a mark from before with no `"link"` gets one from its key
  (`SbLinks.LinkFromKey`, as `sbFaceLink`). Then the views are laid out and the designs linked (with `updateFaces`,
  `SbFaces.UpdatePages` does that). In the stone's undo step and one face-links step record (the plain `insert` now
  records one when the drawing has face pages). The reply's `notes` say how many pages were linked (the Shape Builder
  shows `notes` after every Put / Update since then). `linkFaces` with a stone given also adopts pages with no stone.
- Missing face views (a face whose stone is on a page but which has no partner) are laid out by `SbLinks.LayMissing`
  from `insert` (`DressViews`) and `linkFaces`, and that face page's design is copied onto its new view. Never from the
  automatic links.
- **The unfolded box.** The face views are no longer one row under the stone: `SbLinks.NetLayout` (pure, self-tested)
  lays out one net per part round that part's front view: TOP centered above it (a slant's slant face takes the top's
  place), BOTTOM centered below, LEFT END to its left, RIGHT END to its right (the end view when it is on the page), BACK
  right of the right end; bottoms level with the front. An edge strip between two neighbouring faces (front and top,
  bottom, left end or right end; right end and back) goes in the gap between them, the face beyond moving out. Corners,
  other edges, unknown face ids and every face of a part with no front view go in a row below everything. Each view has
  0.6" above it for its label; nothing overlaps the stone, another view, or anything else on the page that does not
  touch the stone (a view that would moves outward, away from the front). Views laid out before (the older row) move to
  their place the next time the views are laid out (import, update with faces, a missing view), their linked copies
  with them. Partner boxes never overlap, so a design on the main page always has one owner.
- Shape Builder: for profile pieces (slant, bevel, flush, base) the main engraved strip (the slant face, else the top)
  is sent first (`sb-flatten.js facetsOf`; keys unchanged), so it is the piece's primary face.
### 3.9b `linkFaces` and `facePages`

```
linkFaces  args: { stone: "<id>" | null }  result: { copied: 1, message: "" }   // Link Drawing Now; the page in front wins
facePages  args: { stone: "<id>" }         result: { count: 3, keys: ["main.front", ...] }   // face pages of this stone
```

`linkFaces` with no linked face pages: `ToolStop`. `facePages` never fails (count 0, keys []). Since round 17
(owner, 2026-12-08) `keys` lists the face keys that have a page, so the page sends a switched-off face in an update
only when it already has a page (C1 below).

### 3.9d Round 17 (owner, 2026-12-08): Engravable switch, whole project, log, Export 3D

- **C1 `engrave` on every facet** of `facesToPages`, the update payload and `linkFaces` (bool, missing = true).
  `SbFaces.Place`: a face with `engrave:false` and no page gets no page, no link and no face view; one that already
  has a page keeps it untouched (not rebuilt). `SbFaces.UpdatePages`: the same, and a switched-off face is not counted
  in "face pages are for faces the stone no longer has". A switched-off face needs no `svg`. `linkFaces` reads no faces.
- **C2 whole project:** an assembly's faces come with `facesSVGAll` keys (`main.front`, `p2.front`, `p2-wingL.front`) and
  `piece`/`pieceName`/`graniteId`. Each new face page's mark now keeps `piece`. When an update sends an assembly's
  faces and every existing page of the stone is the first piece's and some page has no `piece` in its mark, the
  update says: "These face pages were imported one piece at a time and may have overwritten each other. Click Import
  Faces again to bring in every piece." (`SbFaces.PiecewisePages`).
- **C3 `log {text}`** → `{}`: one line "shape builder: ..." in the add-on's log (one line, at most 400 characters).
- **C4 `chunk {id,n,of,data}`** (the 3D Proof's `Proof3DSave.Chunk`, same pieces) and
  **`export3d {glb, usdz, name, pieces}`** (`SbExport3D`): `glb`/`usdz` are chunk ids (`usdz` may be left out: then only
  the .glb is saved). Both files are checked (`Proof3DFiles.CheckGlb`/`CheckUsdz`, 25 MB at most). With the drawing
  saved from an order: `<orders>\<order>\proofs\3D\<order> 3D.usdz|.glb` (a free numbered name, never replacing a file)
  and Explorer opens on them; else Windows' Save window ("3D file (*.glb)", `<name> 3D.glb`) and the .usdz goes beside it
  with the same name. → `{ message, folder, files: [...] }` (cancelled: `files` empty) or `ToolStop`. Nothing goes to DeepCarve.

### 3.9c `faceArt` → the face designs on the builder's own 3D view (owner, 2026-12-08)

```
faceArt  args: { stone: "<id>", fresh: false, mark: "<the last answer's mark>" }
         result: { token, faces: [{ key, label, url, rect, face: [w, h], px: [w, h] }], notes: [...], mark }
               | { same: true, mark }      // the face pages did not change since mark: nothing is made
               | { busy: true }            // the owner is at work in the drawing: asked again shortly
```

A picture of each face page's design of the stone (the 3D Proof's own `Proof3DArt.Export`, in the builder's own cache:
the two dockers never delete each other's pictures). The pictures are served at `https://deepcarve.local/p3art/...` by
the Shape Builder docker too. The page asks only while its 3D view shows and a stone from the drawing is open, and puts
each design on its face with `proof3d/p3-map.js` (`P3Map.dress`). It asks when the stone is opened (`fresh`), after
Put/Update, after face pages are made or linked, and on the `drawing` event (section 5).

Review fixes (2026-12-08): each face's size is part of the mark, so a stone resized and updated makes new pictures even
when its design did not change. `busy` is answered before any face page is read, and the page asks again after 2.5 s,
then 5, 10, 20 and every 30 s at most (the `drawing` event starts over). With another drawing in front (the stone is not
in it and it has no face page of the stone) the answer is `{ same: true, mark }` with the mark sent, so the designs stay.

### 3.10 `saveDesignedFaces` (removed)

Removed 2026-12-06 with its button, Save Designed Faces (owner's request). It saved the face pages that carry a
design into `<order folder>\Faces\`. `SbHost` no longer serves the action and `SbFaces.SaveDesigned` is gone.

### 3.11 `saveFile` (removed)

Removed 2026-12-06 with Save All as ZIP and the Save and Copy of each face (owner's request). It opened a Windows Save
dialog for one face SVG or a ZIP of all faces. `SbHost.SaveFile` is gone; faces go to CorelDRAW pages with 3.9.

### 3.12 `fills` → the granite pictures the drawing is filled with

Added 2026-12-05 (owner's request: "Make the 2D/3D model use the same granite fills as corel").

```
args: { granite: { id, name, key },          // as graniteInfo / insert's part granite
        finishes: ["polished", "steeled", "sawn", "rock", "starburst", ...],   // every finish id the page offers
        looks: { "diamond-k3x9": "starburst" } }   // each shop finish id: its "Looks Like" (as insert, 3.4)
result: {
  granite: "dc/AmericanBlack",               // the word insert's granite resolves by (SbDraw.GraniteWord: key, else name, else id)
  key: "dc/AmericanBlack" | null, name: "American Black" | null,   // the library granite (Polish); null = not in the library
  library: true,                             // false: not in the library, CorelDRAW fills every face with its finish's gray
  finishes: {
    "<finish id>": { finish: "Polish" | "Frost" | "Dusted" | "Rough" | "Pitched" | "Starburst" | "Lettering" | "White",   // library names (shown Polished, Steeled, Dusted, Sawn, Rock Pitch, Starburst; Dusted shows the Steeled picture)
                     k: 30,                // the finish's shop gray (CMYK K): what CorelDRAW shows when there is no picture
                     plain: false,         // true: Lettering / White, a plain gray, never a picture
                     stretch: false,       // true (Pitched, Starburst): one picture covers the face's box; false: repeated tiles
                     wide: PIC | null,     // the picture of a top piece's face wider than tall
                     tall: PIC | null,     // the picture of any other face of a top piece (the same file, Rough.fil for Rock Pitch)
                     baseWide: PIC | null, // since 2026-12-10, Rock Pitch only: a base piece's face wider than tall (Horizontal.fil)
                     baseTall: PIC | null }// and any other base face (Vertical.fil); absent (older add-on): wide / tall serve both
  },
  notes: ["American Black: the Steeled picture comes from the Granite textures folder."]
}
PIC = { url: "https://deepcarve.local/fills/textures/AmericanBlack/Horizontal.fil?v=1c9...",   // ?v= the file's time
        key: "gt/AmericanBlack", name: "American Black",   // the granite the picture comes from
        tileIn: 8, tileH: 8.0,                          // one tile, inches (Granite.Size; Size × the picture's height ÷ width)
        cover: true,      // since 2026-12-10 (a top piece's Rock Pitch): one picture over the face in its own proportion, centred
        bright: true }    // since 2026-12-10 (Steeled, Dusted): the Steeled picture is not made; this is Frost.fil, shown brighter
// a made Steeled picture: https://deepcarve.local/fills/steeled-textures/<folder>/Steeled.fil (or steeled-dc/), served only
// from Documents\DeepCarve\Granite Fills\Steeled\{gt|dc}\<folder>\Steeled.fil (SbGranites.FillFile)
```

The host works it out with the code that fills the drawing in `insert` (`SbDraw.Finish` → `FillsGranite.Put`):
`SbDraw.MapFinish` (polished → Polish, steeled → Frost, sawn → Rough, rock pitch → Pitched, starburst → Starburst
(`Starburst.fil`, one picture over the face); also the CorelDRAW tools' words Polished, Steeled, Sawn, Rock Pitch and
the old Polish, Frost, Rough, Pitched; dusted as Dusted since 2026-12-06, Steeled before; a shop finish id by its `looks` entry; other words as `FillsFinish.Parse`, else Polish), `SbGranites.Resolve` (the key, else the best granite of that name; when it has no
picture for the finish, another granite of the same name that has one; when none has, since 2026-12-06 a granite whose
name is the same by `SbGranites.Twin`, used for nothing else: Grey = Gray, a trailing HD and then a trailing Gray left out,
granite names only, never folder names, an exact-name granite first, so Georgia Grey gets the Rock Pitch picture of the
Granite textures' Georgia Gray and Silver Cloud Grey that of SIlverCloudHD; since 2026-12-07 `Twin` also knows stones
the two libraries name differently (`SbGranites.SameStone`, exact names only): Impala Black (South African) gets the
pictures of Impala Black HD (folder NightBlackHD); the note names the granite it came from;
the twin only lends its picture: in a CorelDRAW drawing `SbDraw.FillPiece` tags the piece, and the builder saves it, as
the granite asked for (`Resolve`'s `owner`), while `PIC.key`/`name` here are the twin's), `FillsGranite.PictureFor` (the finish's
file; Rock Pitch on a base piece `Horizontal.fil` when the shape's box is wider than tall, else `Vertical.fil`; on a top
piece `Rough.fil`, owner 2026-12-10; Sawn `Frost.fil`; Steeled the made `Steeled.fil`, `FillsSteeled`) and
`FillsGranite.TileSize`. `wide`/`tall` null: no such picture (CorelDRAW shows the finish's gray). A host error
answers `{ finishes: {} }`.

How the page uses it (`SBX.libInfo`, `SBX.libFill` in `sb-corel.js`; `libFin`, `fitUV`, `libFace` in `sb-3d.js` and draw2D's
`fillOf` in `sb-app.js`), inside CorelDRAW only, after `granites` has been read (so the word is the one `insert` sends):

- asked once per granite (and finish list); asked again after the `granites` event, when the docker gets the focus
  back (the answer already in is shown until the new one arrives, so a replaced `.fil` shows up), and 30 seconds after
  a failed or empty answer. A picture is used once it has loaded; one that does not load is never used. Only the last
  24 loaded pictures are kept in the page; the 3D view frees the textures a new model no longer uses.
- **front view** (the one view CorelDRAW draws): each part is filled with the one finish `SbDraw.FinishWord` picks
  from the faces `insert` sends (front, else face, else top; `sbDrawnFinish`), so a bevel's front view shows its
  front face's finish. Since 2026-12-08 (owner: "We should basicly show the drawing on the artboard the same we we do
  in the 2D shape builder") the edge bands (a base's polished margin, joined chamfers) and the wings and zones of
  another finish are drawn on top of the part in their own finish, from `front.bands` (3.4).
- **3D model, back, end and top views**: CorelDRAW does not draw these (its end view shows the part's granite in its
  end finish since 2026-12-06, and there is no back or top view; linked face pages get face views, 3.9a), so they have no counterpart on the artboard. Each face, edge band, wing, corner, cut-out side and
  addition there takes the picture CorelDRAW would use for its own finish, worked out the same way.
- a face's box is its width and height as drawn (2D) or on the model (3D: a face that lies mostly level keeps its own
  along/across; any other face: the surface direction that climbs most is up), and decides wide or tall exactly as
  `PictureFor` does.
- `stretch: false`: repeated tiles `tileIn` × `tileH` inches (2D: an SVG pattern in drawing inches; 3D: the surface's
  inch uv with repeat 1/tileIn, 1/tileH). `stretch: true`: one picture over the face's box (2D: an
  objectBoundingBox pattern; 3D: the surface's uv set to 0..1 over its box); with `cover` the picture keeps its own
  proportion and is centred on the box, the rest cut off (2D: a userSpaceOnUse pattern the size of the cover; 3D:
  `coverUV`). Base or top piece: `baseOf` / `isBasePart` in `sb-app.js` (a model part by its role, else the piece's
  role in the assembly, else its item type). Rock Pitch keeps its chipped 3D shape;
  its chip shading is not laid over a library picture.
- no tint over a library picture: the picture shows the finish, as on the artboard.
- no picture there (`library: false`, a plain-gray finish, or `wide`/`tall` null for that face's box): the
  finish's plain gray, (100 − `k`)% light, as CorelDRAW fills it.
- not known yet (before the answer and the picture are in) and always outside CorelDRAW: the builder's own photo or
  drawn swatch with the finish tint, as before.
- tiles are laid out from the middle of each face's box (2D: one pattern per face; 3D: the face's uv shifted).
  CorelDRAW lays them out from the shape itself (`TransformWithShape` off, origin 0, 0); that this is the middle
  of the shape and not a corner has not yet been checked on a CorelDRAW page. Size and picture match either way.
- the admin's per-granite pattern size does not change library pictures (they use the library's tile size, as
  CorelDRAW does); the Colors admin page says so inside CorelDRAW.

**Pictures**: `https://deepcarve.local/fills/{dc|textures}/{folder}/{file}` (`ShapeBuilderDocker.ServeFill`,
`SbGranites.FillFile`): `dc` = `FillsLibrary.OwnRoot` (Documents\DeepCarve\Granite Fills\Fills), `textures` =
`FillsLibrary.TexturesRoot` (Documents\DeepCarve\Granite Textures, read only). Only a finish picture (`Polish.fil`, `Frost.fil`,
`Rough.fil`, `Starburst.fil`, `Horizontal.fil`, `Vertical.fil`) whose full path stays inside one of those two folders;
anything else is 404, a method other than GET 405. Read with FileShare.ReadWrite, never written; sent as
`image/jpeg`, `Cache-Control: max-age=3600`. Same origin as the page, so the page's CSP (`img-src 'self'`) allows
it and WebGL may use it (`dclib.local` is another origin and would taint the 3D view).
No disk work on CorelDRAW's thread: the two roots are remembered when the docker starts and when the folder settings
change; the path check and the read run in the background. A folder or file that is a junction or link is refused,
and so is a picture over 64 MB. If the docker closes while a picture is being read, the request is dropped quietly.

### 3.13 `dockMode` → open large, put away (no reply)

Added 2026-12-06 (mockup B). `{type:"dockMode", mode:"large" | "small"}`, posted by the page (`SBHost.dockMode`):
- `large` when the page starts and when the user opens it large again (Open large, Keep it open, Edit selected);
- `small` after a good Put / Update in CorelDRAW and when the user presses Put away.

The page switches itself between the large view (step bar, drawing, panel) and the small dock view. The docker:
- **floating** (its root window is owned by CorelDRAW and is not one of CorelDRAW's frame windows): `large` remembers
  the window's place and makes it 75% of the work area of the screen it is on, centered (left alone when it is already
  that big); `small` puts the remembered place back, or with nothing remembered makes it a 400 px wide column at its
  right edge.
- **docked**, with no owner, or not sure: nothing is resized. CorelDRAW's object model has no call to float, dock,
  size or move a docker (the frame-window calls only hold document views), so a docked docker keeps its size and only
  the page changes. Re-docking from code is not possible either.

---

## 4. Shapes of the data

### 4.1 Piece state `P`

Unchanged from the web app (see `docs\ShapeBuilder_Port_Plan.md` A.1): `name, itemType, granite, unit, dims,
outlineMode, outline, top, rise, flip, sym, leftType, leftAmt, rightType, rightAmt, corners, profile, prof, asm,
faces, partGranite, extras, edges, pt, wings, margin, additions, stretch, unitPrice`. The host stores it as it
is (JSON) and gives it back unchanged. It never needs to read inside it.

### 4.2 Geometry

- Every point is `[x, y]` in inches, **y up**. For a part's front view x runs 0 → length and y 0 → height
  (bottom-left corner of the part's box at 0,0). The host flips y for CorelDRAW only if its own code needs it
  (`ShapesPath` is already y up).
- The points are **exactly the points the builder's model produces** (the same code as the web app, not
  rewritten): straight runs are their two end points; curves (serp and oval tops, round corners, convex sides,
  hearts…) are the model's own sampling of each Bézier segment into 20 straight steps. The host draws them as
  given. Fewer nodes for plotting: the host may fit curves through the points (CorelDRAW's own "reduce nodes"),
  never move them.
- Through cut-outs (holes, cross/heart/square/circle cut-outs) are `holes`, already in the part's frame.
  Notches are already cut into the outline.

### 4.3 Surface keys

`<part>.<face>`: `main.front`, `main.top`, `base.left` …; edges `main.e_top~front`; corners `main.c_tl`;
additions `main.a_<uid>`. Wings: `main.wingL`, `main.wingR`. These keys are in `faces`, `runs`, `areas`, the
finish grid and the price lines.

### 4.4 FINISH_GRID

```
{
  item: "Tablet", size: { length, width, height }, granite: "Georgia Grey",
  faces: [ { key: "main.front", part: "Tablet", face: "Front", finish: "polished", finishName: "Polished",
             standard: "polished", billing: "granite" | "finishing" } ],
  edges: [ { key: "main.e_top~front", name: "Top / Front Edge", shape: "Margin", size: "1", finish: "polished", finishName: "Polished" } ],
  corners: [ { key: "main.c_tl", name: "Top / Left End", shape: "Round", size: "2\"", finish: "polished", finishName: "Polished" } ],
  additions: [ { key: "main.a_x1y2", name: "Core Hole", qty: 2, finish: "", face: "Top" } ],
  text: "Front: Polished; Back: Polished; Top: Rock Pitch; ..."   // one line for the proof info bar
}
```

### 4.5 QUOTE

```
{ lines: [ { label, detail, unit, qty, rate, amount, kind, face, requestForQuote } ], total: 412.5,
  requestForQuote: 2, priceBook: "DeepCarve pricing", signedIn: true }
```

---

## 5. Events (host → page, `{type:"event", panel:"sb", name, payload}`)

| name | payload | Page does |
|---|---|---|
| `signin` | `{ signedIn: true/false, admin: bool, locked: bool }` | Re-prices, re-reads sizes, shows "Prices unavailable" when signed out. `admin` follows the Settings switch `shapebuilder.admin`; the host also sends this event when that switch changes. `locked` = the DeepCarve tools are locked; the host also sends this event when the lock changes. |
| `order` | `{ order: {...as in hello...} \| null }` | Shows the order in the top bar; Send to DeepCarve uses it. |
| `settings` | `{ settings: {...section 6...} }` | Applies them (e.g. reloads the shared folder after a folder change). |
| `edit` | `{ stone, piece, types, legacy }` (same as 3.5) | Opens that stone for editing (DeepCarve menu "Edit stone in Shape Builder"). |
| `store` | `{ coll }` | Another PC changed the shared folder (optional `FileSystemWatcher`): the page calls `store.list` again. |
| `drawing` | `{}` | Owner, 2026-12-08: the drawing was edited (sent some time after the last edit, when nothing is at work; `DrawingWatch`, the 3D Proof's rules). The page asks `faceArt` (3.9c) again when its 3D view shows. |
| `granites` | `{ changed: true }` | The DeepCarve granite library changed (e.g. the Gemstone photos were imported by `SbGranites.AutoImport`): the page calls `granites` (3.3) again and rebuilds its library keys and "Shop granite" entries. |

The `selection` message (section 1) is separate and has no payload.

---

## 6. Settings (SettingDefs the host adds to the **Shapes** group, so they show on the Settings page)

| key | type | default | meaning |
|---|---|---|---|
| `shapebuilder.folder` | text | `Documents\DeepCarve\Shape Builder` | the shared folder of designs and shapes (3.2); also holds `shop-sizes.json` (3.6) |
| `shapebuilder.unit` | choice `in` / `ft` | `in` | how sizes are shown (`ft` = 2-6 style) |
| `shapebuilder.endView` | on/off | on | draw the end view beside the piece on Insert |
| `shapebuilder.granite` | text | `georgia-grey` | granite of a new piece (builder id) |
| `shapebuilder.gap` | number, in | 6 | gap between the piece and its end view |
| `shapebuilder.admin` | on/off | off | this PC shows the Admin tools (sent as `admin` in `hello` and `signin`, not in `settings`) |
| `shapebuilder.stretch-auto-scale` | on/off | on | Move3D step 3: dragging a face's arrow in the 3D view also moves the pieces round it (`stretchAuto`) |
| `shapebuilder.stretch-center` | on/off | off | Move3D step 3: a dragged face grows the piece both ways from its centre (`stretchCenter`) |

`hello` and the `settings` event send them as `{ folder, unit, endView, granite, gap, stretchAuto, stretchCenter }`. The page has
no settings screen of its own: the cog opens the shared Settings page. Move3D step 3 (owner, 2026-12-14): the two stretch
settings also show as check boxes on the 3D view bar; changing one calls **`setting { key, on }`** -> `{ settings }`
(SbHost.cs: only `shapebuilder.stretch-auto-scale` and `shapebuilder.stretch-center` are taken, anything else is refused
with a plain note; saved with `ToolSettings.SetSwitch` like the Settings page does).

---

## 7. Granite photos for the DeepCarve granite library

The page ships the 44 Gemstone Memorials photos in `ui\shapebuilder\granites\` (`<id>.jpg`, about 12" of stone per
picture, made to repeat without a seam). `ui\shapebuilder\granites\index.json` lists them:

```
[ { "id": "georgia-grey", "name": "Georgia Grey", "file": "georgia-grey.jpg", "code": "GG", "group": "Domestic",
    "family": "Grey", "tileIn": 12, "folder": "GeorgiaGrey" } ]
```

The host imports each one into the DeepCarve granite library (`Documents\DeepCarve\Granite Fills\Fills\<folder>`,
the add-on's own format: `Fill.settings`, `Thumbnail.png`, the polished `.fil`; `SbGranites.AutoImport`, once per
CorelDRAW session when the Shape Builder opens, is the only way in since the unused `SbGranites.Import(bool)` was removed
2026-12-07), once, never touching
the Granite textures, and prefers the `dc/` granite over a `gt/` granite of the same name. `granites`
(3.3) then reports `builderId` for them.

---

## 8. Item types

The builder keeps its 16 item types. `itemType.deepcarve` is filled only where the match is certain (see
`docs\ShapeBuilder_ItemType_Mapping.md`); otherwise it is `null` and the host prices by the builder's own name
only if DeepCarve has an item type with exactly that name (case-insensitive), else leaves the granite line without a
rate.

---

## 9. Page entry points (for the host)

The add-on reaches the page only through SBHost events (section 5: `edit`, `order`, `settings`, `signin`, `granites`,
`store`); the old `window.SBPage.open` / `window.SBPage.state` entry points were removed (2026-12-05). The page itself is `ui\shapebuilder.html`; its scripts load in
this order: `common/call-bridge.js` (the call and reply messages, shared with the Tools docker and the DeepCarve window), `sb-host.js` (messages), `sb-corel.js` (the CorelDRAW side, `window.SBX`), `vendor/three.min.js`
(three.js r128, for the 3D view), `sb-rules.js` (engraving rules), then the parts of the builder (2026-12-07, F20, code moved
unchanged): `sb-data.js` (data tables), `sb-3d.js` (3D view, rock pitch, 3D cuts), `sb-admin.js` (Admin pages), `sb-import.js`
(reading DXF and SVG), `sb-flatten.js` (laying a surface flat), `sb-pen.js` (pen tool editor), each setting one `window.SB.<name>`,
and last `sb-app.js` (the builder), which calls them.

---

## 10. Changes of 2026-12-05 (owner's request)

### 10.1 The 3D view is back

The 2D/3D switch at the left of the view bar. 3D shows the whole stone, every part (die, base, cap, wings, steps,
columbarium parts...), in its granite, with every finish the Finishing panel offers drawn on the model: Polished,
Steeled, Sawn, Rock Pitch (pitched faces are built as broken facets) and Starburst on faces, tops, ends and sides
(Rock Pitch and Starburst are face finishes only: edges and margins, bevels, chamfers, corners and additions are Sawn,
Steeled or Polished), plus the real cuts of additions and engraving (notches, chamfers, recesses, holes).
Click a face to set its finish (the same face popup as in 2D); drag to turn; scroll (or pinch) to zoom.

- three.js r128 ships with the add-on: `ui\shapebuilder\vendor\three.min.js` (MIT, notice in
  `ui\shapebuilder\vendor\three.LICENSE.txt`). Nothing is loaded from the internet.
- The granite pictures on the model are the same as in 2D. Inside CorelDRAW they are the granite library pictures
  CorelDRAW fills each finish with (3.12, since 2026-12-05). Otherwise: `tileOf(id)` in `sb-app.js`, that is
  `shapebuilder/granites/<id>.jpg` (served by `deepcarve.local`, so WebGL may use it), a shop library thumbnail
  from 3.3 for "Shop granite", or the drawn swatch for a color with no photo.
- No WebGL: the 3D view shows "The 3D view is not available on this device. Use the 2D view." If the graphics card
  drops the 3D view later (sleep, driver restart, remote desktop), it says so until three.js gets the view back, then
  draws the stone again.
- The STEP/STL export of the web page is **not** part of the add-on.
- The 3D view is drawn by the page alone; its library pictures come from `fills` (3.12).

### 10.2 The Quote panel is gone

The Quote window (its rail button and badge, the price list, Send to DeepCarve, the Price Engine Hand-Off text) is
taken out. Save This Piece and Saved Pieces moved to the Granite panel (and were taken out on 2026-12-06, section 11). Prices still come from DeepCarve (3.7): the
step bar total and the price shown for each face and line. `sendQuote` (3.8) is no longer called and has been removed from the add-on, and the page no longer
builds the `handoff` it sent. A price request that fails is shown in the top bar (10.4).

### 10.3 "Changed": update the stone in the drawing

While the page is editing a stone that is in the drawing (opened with Edit selected / the `edit` event, or after
Put/Update in CorelDRAW), a one-line bar sits under the step bar. It is there the whole time the stone is being edited
and is always the same height (40 px), so the work area never moves when the design changes:

- **Up to date** (green): the stone in the drawing matches the design.
- **Changed** (amber): "This stone has changed. Update it in the drawing?" with **Update** (navy; it calls `insert`
  with `stone` set, one undo step) and **Not now**. While it shows, Update in CorelDRAW in the top bar is outlined,
  so there is one navy button. In a narrow docker the sentence is cut short; the whole of it is in its tooltip.
- **Not updated** (gray): after Not now, until the next change. Update in CorelDRAW in the top bar still updates.

How it decides:
- The page compares a signature of the design (the piece `P` that `insert` sends, plus the shapes drawn only for
  this piece; the display unit and the Edit Points backup are left out) with the one taken when the stone was opened
  or last put in the drawing.
- On opening, the signature is taken at the first rebuild after the stone is loaded. For 800 ms after that a rebuild
  the user did not cause (no click, key, wheel or typing since the stone was opened) moves it too, in case the builder
  settles the piece over a second rebuild. A change the user makes is never taken in.
- Changing the view (2D/3D, turning, zoom, the face looked at, changing steps) is not a change.
- "Changed" goes away after a good update and when the design is changed back. A failed update keeps it (its button
  comes back on and the error note shows). The bar goes away on New stone; with no stone being edited there is no bar.
- Opening another stone (Edit selected, the `edit` event) while the design has changes that are not in
  the drawing asks first: "Your changes to <name> are not in the drawing yet. Open the other stone anyway?"
  (Open / Cancel). (Saved Pieces, which could also be opened in the stone's place, were taken out on 2026-12-06.)
- The page cannot see an undo in CorelDRAW: after Ctrl+Z of an update the artboard has the old design again while
  the bar still says Up to date. Pressing Update in CorelDRAW puts the new design back.

### 10.4 Prices that fail

When DeepCarve does not answer a price request, the top bar shows **Prices failed** (red; the error in its tooltip)
with **Try again**, which asks DeepCarve again for the lines that failed. Those lines are not asked about again by
themselves (no retry loop) until the piece changes or Try again is pressed. The removed Quote panel used to show this.

---

## 11. Changes of 2026-12-06 (owner's request: mockup B)

The page follows `docs\previews\shape-builder-b.html` on every screen, with the real data:
- A step bar under the top bar: **1 Shape**, **2 Granite**, **3 Finishing**, **4 Engraving** (small rounded-square numbers,
  each with a short summary), the price (click it for every line) and the one navy button, Put / Update in CorelDRAW.
  The round rail buttons and the floating panels are gone. The chosen step's panel (470 px) sits beside the drawing
  with Back and Next; Finishing has tabs for Faces, Edges, Corners, Extras and Additions; the 3D view has a Pick a face row.
- Taken out: Save This Piece, Saved Pieces (the `assets` collection is no longer read), Save All as ZIP, the per-face
  Save and Copy and the SVG text box, Save Designed Faces. Their host actions `saveFile` (3.11) and `saveDesignedFaces`
  (3.10) were removed from the add-on.
- Kept: Import Engravable Faces / Import All Faces and Link Drawing Now (3.9, 3.9b), every other action and event.
- Open large / put away: 3.13. After Put in CorelDRAW the page shows its small view, with a note that has Keep it open.
- The 3D view is unchanged: the same renderer (antialias, pixel ratio up to 2, sRGB output), camera, lights, materials,
  textures and controls. Only the box around `#view3d` moved; it still sizes itself from that box (ResizeObserver).


## 12. Assemblies (round 14, owner 2026-12-08): contract A1-A5

Owner: "Build assemblies in the 3D builder and show the assemblies on the artboard, meaning being able to put a tablet or
slant on top of a base." An assembly is ONE stone (one stone id) with N pieces: any number of dies on a base, a base on
a sub-base. It makes one DeepCarve quote with one line per piece. **A stone with no `stack` key behaves exactly as
before**: the page sends none of the fields below and the add-on reads none of them.

### A1. The saved piece (`insert`'s `piece`, `readSelection`'s `piece`)

`ROOT` is the first die and keeps every field it has. Three optional keys, written only while there is an added piece:

```
ROOT.place   = { on: 'p2' | null, x: null | number, setback: null | number }
ROOT.stack   = [ { uid: 'p2', role: 'base' | 'subbase' | 'die', piece: { ...a piece state, no stack/place },
                   place: { on: 'main' | uid | null, x: null | number, setback: null | number } } ]
ROOT.nextUid = 3
```

- Removing the last added piece deletes `stack`, `place` and `nextUid`: the stone is a single stone again, with the
  same saved JSON and design signature as before.
- The root's role is always `die` and it cannot be removed. Changing its Item Type keeps the stack.
- A sub-base is item type `base` with role `subbase`. Only `base` / `subbase` pieces can be in `on`: a die sits on a base
  or sub-base, a base on a sub-base or the ground, a sub-base on the ground. A cycle or a missing `on` falls to the ground.
- Not offered for an item of family `assembly` (Columbarium).
- Move3D (owner, 2026-12-14; docs\Move3D-Plan.md), both optional, so a stone without them is placed as before:
  `place.z: null | number` (a ground piece's centre front to back from the middle, + is the front; Set mode or the
  Assembly panel) and `place.free: null | {x, y, z}` (Free mode in the 3D view: the piece's own place in the stone, x and
  z its centre, y its bottom; `on` is kept). Written by right-dragging a piece in the 3D view (`SBPlace.dragTo` /
  `moveTo`); no add-on code reads them, they travel in the piece JSON.

### A2. Part ids

Root parts keep their ids (`main`, its wings), so old face keys and links do not change. An added piece's part id is
`uid` for its `main` part and `uid-<part>` for the others (`p2`, `p2-wingL`). Uids come from `nextUid` and are never
reused. Face keys stay `<partId>.<faceId>`; ids never contain `.`. In the page's 3D view the meshes of a piece that is
not the active one are keyed `uid|<key>` in the piece's own ids; the 3D Proof turns them into face keys
(`P3Map.faceKey`: `p2|main.front` -> `p2.front`, `p2|wingL.back` -> `p2-wingL.back`).

### A3. Placement (`ui\shapebuilder\sb-place.js`, `SBPlace.placeAll(root)`)

`{ uid: { x, y, z } }`: x centre, y bottom, z centre, front +z. Ground pieces at y 0, z 0; one piece on the ground is at x 0 (a single stone is as before),
several stand side by side 6 in apart (`GROUND_GAP`), centred as a group, and a typed x on the ground is the centre from
the middle (round 14 review: a die added with no base, or a second base, no longer stands inside the first). y = the
support's y + its height.
`x == null`: automatic, the support's automatic children (root first, then stack order) spread with even gaps
(gap = max(0, S.L - sum L) / (n + 1)); wider than the base: touching and centred, with a warning. A typed x is the
centre from the support's centre. `setback == null`: centred front to back; else z = S.z + S.W/2 - setback - W/2, so the
setback is the gap from the support's **front** edge to the piece's front face (open owner question: docs\Later.md).
Export positions are relative to the root die: (piece offset + part pos) - (root offset + root part pos), so a base
under the die has a negative y.
Move3D: a piece with `place.free` is at `free` (`o.free = true`, y never below 0) and takes no room in the even spacing
of the others; what sits on it sits on its top. A ground piece with `place.z` is at that z. The 3D view, the 2D views of
the other pieces, `insert` (drawing and face pages), exact 3D / Save STEP and the 3D Proof all take positions from here.
Move3D step 2: `placeAll(root, opt)`, opt `{proud(uid), boxes(uid)}` (the page gives them; with none the result is as
before). A piece on a rock pitch top (`proud(support).top`, `SBPlace.ROCK_HIGH` = 1.667 in, the highest chip of the
3D view's rock) sits that much higher, on the rock's highest point, and `o.spot = {h, side: 'top', on, pads}` is the
spot joint that fills the gap (setting pads, each `{x, y, z, w, d, t}` from the piece's place: 4 x 4 in or a quarter
of the contact, as thick as the gap, 2 in in from the contact's edges, a front and a back row of
max(2, ceil(L / 24) + 1); one row under 8 in deep). Two pieces standing side by side with the rock gap between them
(a rock pitch end or front) get a side joint on the second piece (two upright pads). `o.joints` lists every joint.

Move3D step 3: `SBPlace.stretchPlan(root, uid, axis, side, dd, {auto, center}, opt)` (a face's arrow in the 3D view;
`SBPlace.faceAxis(key)` says which faces have one) changes `piece.dims` and, to keep the other pieces where they belong, the
`place` of the pieces round it (typed `x` / `setback` / ground `z` / `free`); nothing new is stored.

### A4. `insert` (section 3.4)

Stone level as before: `piece` (the root, with its stack), `itemType` (the root's), `types`, `granite`. `parts` holds
every piece's parts, root first, then the stack in order. For an assembly each PART also has:

```
itemType:  { id, name, family, axis, deepcarve }   // that piece's own item type (itemInfo shape)
piece:     'main' | 'p2' ...                        // the piece the part belongs to
pieceRole: 'die' | 'base' | 'subbase'
role:      SB_ROLE[item], or 'sub-base' for a sub-base piece
primary:   true                                     // on the root's main part only
finishGrid, quote                                   // that piece's own (section 4.4 / 4.5), on each of its parts
noEnd:     true                                     // a die whose end view is hidden (see below)
spotJoints: [{side, gap, on, pads:[{x, y, z, w, d, t}]}] // Move3D: on a piece's first part, the spot joint
                                                    // (pads in inches from the part's position; not granite, not priced)
```

`endView.parts` uses the same ids, x = MINUS the relative z for an assembly (round 14 review: the end view's outline has
the front at its left, as the builder's own end view, so a piece further forward is further left and the setback is not
mirrored; a single stone sends the relative z as before). Of dies on one support with the same z,
width and height only the rightmost one's end is drawn; the others are left out and their parts get `noEnd: true`, so
the add-on gives their faces face views of their own (SbLinks.HasOwnView).

The add-on (SbDraw): each part's tag gets its own `itemType` (else the stone's), `pieceId` (the uid: the tag's `piece`
key already holds the whole design) and `pieceRole`, `primary` and `position`. The main part is the `primary` one, else
the first die in the order sent. A piece's own finish grid and quote totals go on that piece's main part (the part whose
id is the uid, `main` for the root: `DeepCarveFinishes` tag), the stone's own grid stays the fallback for the main part.
An old part is matched to the new one by part id first (and end view or not), then by name as before. `sub-base` /
`subbase` roles become the Tools\Pieces "Sub-base" type; a base on a sub-base stays the first base. The sizes used are
remembered per piece in its own item type. `readSelection` parts also return `partId`, `position`, `itemType`, `piece`.
When a base is added under a die that is already drawn, the new set's bottom goes where the die's bottom was: the die is
lifted by the base's height (SbDraw.Origin).

### A5. `quote.send` (section 3.14)

Stone-level `itemType` stays the root's. Each `parts[i]` also has `itemType` (same shape) and `piece`; `parts[i].shape`
comes from that piece's own top and ends; additions are keyed `<partId>.a_<uid>`. Parts are in the order above, so a
revision keeps the line order. The add-on (SbQuote) resolves each part's DeepCarve item type once per item type
(falling back to the stone's), with its own size axis, brackets and weight formula (SbSiteBook.Items with a per-part
type); finishing (finish-rates) and services are read with each line's own item type, and the sandblast and etching
rules use each line's type (SbArt.Put). A refused item type names the piece ("Base: Shop Base is not a DeepCarve item
type ..."). A revision whose piece count differs from the quote's line count is refused ("A piece was added or
removed ..."): lines are never added to or taken off a quote from here (docs\Later.md). Change requests give each piece
its own item type (SbOrderChange.Pieces). Round 14 review: the quote link
kept on this PC also holds the part ids of the lines in order (`ids`), and a revision whose pieces are not the same ones
in the same order is refused too (`SbQuote.PieceOrderRefusal`: a piece removed and another added keeps the count but
would move the lines). The page keeps the highest uid it handed out outside its undo history, so an undo never lets a
uid be used for a second piece, and SbDraw never matches an old part to a new one of another piece role.
## 13. Changes of 2026-12-10 (owner's request: tidy)

- **One button.** The page's top button reads *Place in CorelDRAW*, then *Update* (`insert`, section 3.4). The Engraving step's split button and *Import All Faces* are gone: every face is sent with `engrave` (checked) and `make` equal (a checked face of any kind gets its page; `allFaces` is always true and not read by the add-on).
- **Checks.** A piece made since says `engraveDef: 2`: only its primary face is checked (front of an upright piece, slant face of a slant, top of the other lie-flat pieces); `engraveOn` holds the other faces the user checked, `engraveOff` the primary face unchecked. A piece without `engraveDef` is read as before (every face checked but those in `engraveOff`).
- **`view3d` { on }** (page to add-on, answer `{}`): whether the page's 3D view shows a stone. While on (and the docker is shown) the add-on looks for link changes CorelDRAW raised no event for about every 0.7 s when idle (`SbLinks.Poll.cs`, `SbLinks.PollGate`), links them and sends the `drawing` event. An older add-on refuses the action; the page then does not ask again.
- **`faceArt`** answers `sinceEdit` counted from the change that was seen (`Proof3DSteps.SinceChange`), or -1 when nothing changed recently.
- **`faceArtPicture`** is no longer asked for by either page (the *Make picture the old way* button is gone); the add-on still answers it for an older page.
- **Review of the same day.** The check also rests while a CorelDRAW dialog, menu or drop-down list is open, while Redo can be clicked, and in a drawing whose unit is not inches; a link counts toward "stuck" only when a second look right after it still finds something (trying fonts one after another never stops it). The page asks `view3d` again after any failure but "does not know". A new columbarium has its doors' fronts checked (`primaryFaceKeys`). The 3D Proof has **`log` { text }** (answer `{}`): one line "3d proof: ..." in the add-on's log, for a design shown flat.
