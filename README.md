# DeepCarve for CorelDRAW

A CorelDRAW 2024–2026 add-on that is the shop's hub for monument design and its live
connection to **DeepCarve**. It carries the shop's design tools and syncs orders,
proofs and plot files (into the order's documents) and, later, the asset library and the plot queue with DeepCarve.

See `../DeepCarve_Addon_Architecture.md` for the full architecture and roadmap.

> **Status: Phase 0 — foundations (skeleton).** This compiles into a .NET docker add-on
> that loads in CorelDRAW, shows the DeepCarve design-system UI shell in a WebView2 panel,
> and establishes the live connection (connect-on-launch + hourly heartbeat) behind the
> `IDeepCarveClient` abstraction. The DeepCarve calls are **stubbed** — no real sync yet.

## What's here

```
DeepCarveForCorel/
├─ README.md                         ← this file
├─ DeepCarveForCorel.sln
├─ src/DeepCarveForCorel/
│  ├─ DeepCarveForCorel.csproj        ← .NET Framework 4.8 class library
│  ├─ DeepCarveAddon.cs               ← add-on entry; Corel SDK hooks (OnConnect/OnDisconnect)
│  ├─ Docker/
│  │  ├─ DeepCarveDockerControl.cs    ← WinForms UserControl hosting WebView2
│  │  └─ WebBridge.cs                 ← host ⇄ JS message bridge
│  ├─ Connection/
│  │  ├─ IDeepCarveClient.cs          ← the ISyncClient abstraction (swap backend here)
│  │  ├─ SessionBridgeClient.cs       ← session-bridge stub (rides the web session)
│  │  └─ ConnectionManager.cs         ← connect on launch + hourly heartbeat
│  ├─ Models/ { OrderSummary.cs, LineItem.cs }
│  └─ Addon/ { config.xml, AppUI.xslt, UserUI.xslt, CorelDrw.addon, DrawPE.addon }
└─ ui/                                ← the WebView2 content (DeepCarve design system)
   ├─ index.html, app.css, app.js
```

## Prerequisites to build

- **Visual Studio 2022** (already installed on this machine) with .NET desktop workload.
- **.NET Framework 4.8** developer pack.
- **WebView2 Runtime** (ships with Windows 11 / Edge) + the `Microsoft.Web.WebView2` NuGet
  package (restored automatically).
- **CorelDRAW 2024–2026** installed, for the COM interop references
  (`Corel.Interop.VGCore`). Add these as COM references in the project from your installed
  CorelDRAW (see the TODO in `DeepCarveForCorel.csproj`).

## Build

```powershell
# from this folder, once Corel interop references are added:
dotnet restore
msbuild DeepCarveForCorel.sln /p:Configuration=Release
```

(Or open `DeepCarveForCorel.sln` in Visual Studio 2022 and build Release.)

## Install (deploy the add-on to CorelDRAW)

The add-on deploys like any CorelDRAW docker add-on — into the CorelDRAW Addons folder:

```
C:\Program Files\Corel\CorelDRAW Graphics Suite\27\Programs64\Addons\DeepCarve\
```

Copy into that folder: the built assembly (renamed `DeepCarve.CorelAddon`), `config.xml`,
`AppUI.xslt`, `UserUI.xslt`, the two empty `.addon` markers, and the `ui/` folder. Restart
CorelDRAW; the docker appears under **Window → Dockers**.

> A proper installer (and code-signing) is a later roadmap item; for now this is a manual copy.

## Setup program and DeepCarve Files

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-setup.ps1
```

builds everything into `dist\`:

- `dist\DeepCarve\` — the add-on folder (`DeepCarve.dll`, `ui\`, the Corel registration files) with
  **DeepCarve Files** (`DeepCarveFiles.exe`, source in `src\DeepCarveFiles`) beside it.
- `dist\DeepCarveSetup.exe` — the small setup for the website (2026-12-10): no add-on files inside. It
  opens the DeepCarve sign-in, and only after DeepCarve confirms the sign-in it downloads the newest
  release and installs it into CorelDRAW 2026, and can add the DeepCarve workspace and DeepCarve Files
  shortcuts for the signed-in Windows user. See docs\Updates.md, "The small setup for the website".
- `dist\DeepCarveSetup-Full.exe` — only with `-Full`: one file that carries that folder and installs it
  with no sign-in and no internet (what `DeepCarveSetup.exe` was before). Each release holds this one.

DeepCarve Files shows the same order screens as the docker (`ui\index.html?app=files`) in a window
of its own that stays on top of other programs. Proof and plot files are dragged in from Windows
folders or picked with Choose file and are copied, unchanged, into the order's folder under
`Documents\DeepCarve\Orders`; the Files tab browses folders. It shares `DeepCarve.dll` and `ui\`
with the docker, so it must stay in the `DeepCarve` folder, but it does not need CorelDRAW: the
folder can be copied to a PC without CorelDRAW and `DeepCarveFiles.exe` started from there (the
Microsoft WebView2 runtime is needed). Its window position and the keep-on-top setting are kept in
`%LOCALAPPDATA%\DeepCarveForCorel\files.json`.

## The retired DeepCarve toolbar

The first DeepCarve toolbar (menu button, Orders, Proof, Plot file, Save artboard, Settings) was retired:
the docker's tabs and its menu do the same, Ctrl+S and autosave save the artboard, and DeepCarve Files
is in the docker's menu. `make-workspace.ps1 -Update` (and the setup program) take it out of an existing
DeepCarve workspace, with CorelDRAW closed. Commands still go through `Workspace\DeepCarveCommands.cs`.

## Design tools (DeepCarve Tools toolbar and docker)

The shop's design tools, written as our own code (`src\DeepCarveForCorel\Tools`). The DeepCarve
workspace carries the **DeepCarve Tools** toolbar under the standard toolbars: seven drop-downs
(**Granite, Panels, Lettering, Shapes, Lines, Plot, Arrange**) drawn by `Workspace\ToolsToolbarHost.cs`,
then a (?) that opens Help and a cog that opens Settings. The groups were renamed on 2026-12-03 (Fills is
now Granite, Text is Lettering) and the Macros drop-down was retired: its page, layer and open-by-number
tools moved to Arrange, and its nudges, turns, grow/shrink, view switch, guideline delete and redraw were
removed (CorelDRAW has them). Tool ids keep their first names (`fills.*`, `text.*`, `macros.*`);
`ToolCatalog.GroupName` maps the old group names. Tools that need more than a click are on a tab of the
**DeepCarve Tools** docker (`Tools\ToolsDocker.cs`, page `ui\tools.html`, scripts `ui\tools\*.js`):
Granite, Panels, Lettering, Plot and **Help**. The drop-downs no longer have "…panel" entries for those tabs.
The Shapes tab was retired on 2026-12-04: stones are designed in the **DeepCarve Shape Builder** docker
(below); `ToolsDocker.Show("shapes")` and `DCT.show('shapes')` open that docker instead.

- **The DeepCarve menu.** CorelDRAW's menu bar has a **DeepCarve** menu right after Help
  (`Workspace\DeepCarveMenu.cs`, entries in `Addon\AppUI.xslt`, placed by `Addon\UserUI.xslt` and
  `make-workspace.ps1 -Update`): the seven groups (each opens the toolbar's own drop-down at the mouse
  pointer, built from `ToolCatalog`, so menu and toolbar cannot drift apart), Show DeepCarve docker,
  Show DeepCarve Tools docker, Settings, Help, DeepCarve Files and About DeepCarve. The entries call the data
  source `DeepCarveMenuDS`, which the add-on registers when a DeepCarve toolbar or docker loads (with
  retries, and again after a workspace switch). CorelDRAW loads the add-on only then, so if the tool entries
  do nothing, open the DeepCarve Tools toolbar or a DeepCarve docker first (the two Show-docker entries
  always work). Not yet tried in a running CorelDRAW: watch the "DeepCarve menu:" lines in the log.
- **One Settings page.** Every setting is on one page of the DeepCarve docker (`ui\app.js`,
  `Docker\SettingsBridge.cs`), opened by the cog in either docker or on the toolbar, DeepCarve > Settings,
  or the host command `settings` / `settings:<section>`. Sections: DeepCarve account, Window (DeepCarve
  Files only), Order drawings, Granite, Panels, Lettering, Shapes, Lines, Plot, Plot files per piece,
  Arrange, Proofs, Time tracker. It has a find box, folding sections and Reset per value. `SettingsBridge`
  reads every `SettingDef` by reflection and adds the settings that are not presets (the proof info bar,
  the shop's own engraving types, the time tracker, and the on/off and folder settings of
  `ExtrasSettings`). The Tools docker no longer has a Settings tab.
- **Help.** The Tools docker's **Help** tab is a searchable knowledge base: one Markdown file per article in
  `ui\help\`, listed in `ui\help\index.json` (id, title, group, file, summary, keywords) and drawn by
  `ui\tools\help.js` with its own small formatter. Adding an article is a new file plus one line in the
  index. Every (?) in the dockers opens the matching article; `ToolsDocker.Show("help/<id>")` opens one.
- **New in this round** (notes per area in `docs\tools\`):
  - granite pieces snap onto the piece below, get joint lines on a locked "Joint lines" layer (printed, never
    plotted) and carry what sits on them (`Tools\Pieces\`, `docs\tools\pieces.md`);
  - engraving types, Dusted / Polish outline letters and Edit outline letter words, and the proof info bar
    drawn around every proof saved from CorelDRAW (`Tools\Engraving\`, `Proofs\ProofInfoBar.cs`,
    `docs\tools\engraving.md`);
  - the per-order design time tracker (below);
  - the extra tools: Remove bevels, Remove effects, Check for blastable lines with a
    "Check the artwork" pre-check before proofs and plot files, zoom to the page on open, PDF black-and-white
    resolution and shrink to page, and folder locations as settings
    (`Tools\Extras\`, `docs\tools\extras.md`).
- **New on 2026-12-04** (help articles in `ui\help\`):
  - the **DeepCarve Shape Builder** docker (`ShapeBuilder\`, page `ui\shapebuilder.html` + `ui\shapebuilder\`,
    contract `docs\ShapeBuilder_Bridge.md`, unmapped item types in `docs\ShapeBuilder_ItemType_Mapping.md`):
    the owner's Shape Builder web app without the 3-D view, prices and slab sizes from DeepCarve only, designs in a
    shared folder setting, engraving faces on new pages, the Gemstone granite photos in the DeepCarve granite
    library. Window > Dockers, DeepCarve > Shape Builder, Shapes > Open Shape Builder;
  - Panels: keep line width after a resize, Check panel proportions, Fit panel to names, Swap polish and frost,
    Set panel kind, Bas-relief look, Etched portrait panel (`Tools\Panels\`, `Tools\Fills\FillsRelief.cs`,
    `FillsEtch.cs`);
  - Lettering: font sets (`ui\data\font-sets.json`, shop copy in `Documents\DeepCarve\Lettering`), smallest size
    per font, Check lettering, cut-type advisor, Count letters per piece, cut presets, Lot number, Paint or gold
    leaf (`Tools\Lettering\`, `Tools\Fills\FillsPaints.cs`);
  - Granite: Finish swatch, Granite per piece, Add Gemstone granites;
  - Shapes: Set piece type (stacking order for snapping), band builder, moldings, columns, vases and benches,
    cremation bench, sundial, isometric proof view, inserts in another granite (`Tools\Shapes\`,
    `Tools\Pieces\PieceRoles.cs`);
  - Arrange > Check layout, and the proof pre-check also runs the layout, panel and lettering checks
    (`Tools\Extras\LayoutCheck.cs`, `ProofPreflight.cs`); the proof info bar lists per-piece sizes (W × T × H),
    overall rise, granite per piece, paints and an optional letter count; proof revisions per round in the time
    tracker (`Orders\ProofRevisions.cs`);
  - the setup carries and installs the licensed MLC monument fonts for the signed-in user (`docs\Fonts.md`).
  - Geist and Geist Mono (vercel/geist-font v1.9.2, SIL Open Font License) come with the add-on: the screens load
    them from `ui\fonts` (nothing from the internet) and setup installs Geist for the user for the proofs (`docs\Fonts.md`).
- **How a tool is built.** Each group lists its tools in `Tools\<Group>\*Tools.cs` (`ToolDef`: id,
  drop-down, caption, tip, Ctrl/Shift keys, work) and its presets (`SettingDef`: a number, `Unit = "on/off"`
  for a switch, or `Kind = "text"` / `"choice"` with `Options` and `DefaultText`); `ToolCatalog`
  collects them. Work on the drawing goes through `ToolKit.Run`: one undo step, in inches, screen
  always redrawn. Dialogs are `ToolDialogs` (canceling always just stops the tool). Automatic
  behavior (granite on open/save, today's date on a new drawing's page) uses `DocumentEvents`, which
  passes the drawing concerned: a hook never works on the drawing that merely happens to be active.
- **Libraries.** Everything is under `Documents\DeepCarve`: the granite textures
  (`Granite Textures\<Color>`, only read), new granites (`Granite Fills\Fills`), exports (PDF, AI, PLT,
  pictures), the gold and silver leaf stains, the inserts (the vase), design artwork, fonts and the order
  drawings. These folders (`paths.*`) can be changed on the Settings page. Presets and remembered values are
  in `%LOCALAPPDATA%\DeepCarveForCorel\tools.json`.
- **Marks in drawings.** Shape/document properties `DeepCarveGranite`, `DeepCarvePlot`,
  `DeepCarveShape`, `DeepCarvePanel` (see `ToolKit.cs`), and since 2026-12-03 `DeepCarvePiece`,
  `DeepCarveJoint`, `DeepCarveJointOf`, `DeepCarveEngrave`, `DeepCarveEngravePart`, `DeepCarveOutlineEdit` and
  `DeepCarveProofInfo`; the tags added on 2026-12-04 (piece role and thickness, panel ids and line widths, lot
  numbers, paint, finish, look, bands, moldings, inserts, Shape Builder finishes) are listed in `ToolKit.cs`.
- **Per-group notes**, including what differs from the old design add-on: `docs\tools\<group>.md`.
- **Checking the code** without touching the build folders: `tools\check-build.ps1 -Name <any>`.
  Test scripts may set `ToolDialogs.Scripted` to answer dialogs; the add-on never sets it.

## DeepCarve sign-in and upload

The add-on and DeepCarve Files talk to the **production** DeepCarve site only (since 2026-12-05; the beta
site is no longer used). The calls are listed in `docs\DeepCarve_API_Map.md`; the site addresses are in one
place, at the top of `Connection\DeepCarveSession.cs` (web `https://deepcarve.online`, API
`https://api.deepcarve.online/v1`). Checked read-only on 2026-12-05: `/login` answers, `/api/auth/session`
answers `{}` signed out, and `GET /v1/order` answers 401 "No Token provided" without a sign-in.

- **Sign in.** Settings > DeepCarve account > Sign in (or the Sign in button on the Orders tab)
  opens DeepCarve's own sign-in page in a small window. The password is typed there and is never
  read or kept by the add-on. The window opens DeepCarve's `/login` page and closes by itself once DeepCarve says who is signed in. The
  sign-in is kept by the WebView2 browser data of each program
  (`%LOCALAPPDATA%\DeepCarveForCorel\WebView2` for the docker, `...\WebView2Files` for DeepCarve
  Files), so the docker and DeepCarve Files are signed in separately. The access token is held in
  memory only: it is not written to disk or to the log, and the page never gets it. Sign out
  deletes the DeepCarve cookies of that program.
- **Subscription check and shop setup at sign-in** (built, switched off until DeepCarve's site supports it): what the site must send and how to turn it on is in `docs\DeepCarve_Subscription_And_Setup.md`.
- **Orders.** Signed out, the Orders tab shows the SAMPLE orders (`ui\sample-orders.json`) and says
  so. Signed in, it shows the user's DeepCarve orders (`GET /order`, every page) ; they are kept for
  two minutes, and Refresh reads them again. Their proof status shows Draft: the design list
  (`GET /designs-management`), the only place a design's review status is, is not read, because on
  beta it is about 100 MB and takes minutes (every design carries its pictures). Sample orders are never mixed in. Names and dates of the inscription
  are not read from DeepCarve yet.
- **Proof and plot file upload** (`Proofs\ProofUploader.cs`, `Connection\OrderDocuments.cs`). A proof or plot
  file is saved on this PC first, as before. Signed in, the saved file itself is then added to the order's
  Documents in DeepCarve: a proof into the slot "Design Proof", a plot file into "Cut File"
  (`POST {api host}/api/order-detail/{order number}/documents/files`, multipart `typeId` then `file`; the slot
  id is found by name in `GET .../documents` and kept for the sign-in, with 20 / 4 when the list cannot be read).
  It works for every real order, with or without a DeepCarve design. A file saved for a sample order (signed out)
  is marked `Sample` on its record and is never uploaded. A file over 25 MB is not uploaded. An SVG goes up as a
  clean copy made for the upload only (no `<script>`, `<foreignObject>`, `<image>`, on... attributes, or links
  that are not '#id'): DeepCarve refuses SVGs with scripts, embedded content or outside links, and CorelDRAW's SVG
  export links its bitmaps. The saved SVG is not changed; the message says when pictures were left out. The
  outcome is written on the file's record (`proofs.json` / `plots.json` under `%LOCALAPPDATA%\DeepCarveForCorel`:
  `Uploaded`, `UploadedAt`, `MediaId` = the document file id, `UploadError`, `KeptHereOnly`). A failed upload
  never undoes the save: the saved file shows why it is not in DeepCarve (not signed in, DeepCarve did not find
  the order, DeepCarve refused the file, no connection) with an Upload action to try again.
- **Local documents folder** (`Proofs\LocalFiles.cs`). Every saved proof and plot file is also copied to
  `<folder>\<order>\Piece N` (`Pieces 1-2`, `Whole order`); the copy is `LocalPath` on its record. The folder
  is the per-PC setting `files.local-folder` (Settings docker) in CorelDRAW, and DeepCarve Files' own
  `LocalFolder` in `%LOCALAPPDATA%\DeepCarveForCorel\files.json` (empty: the CorelDRAW value, read fresh from
  tools.json, never written from DeepCarve Files); empty: `Documents\DeepCarve\Files`. An existing file is never replaced (" (2)" is added). When DeepCarve refuses the
  file (reason `format`: 422 `FILE_NOT_ALLOWED`, 415, or a 400-422 naming the format) the proof or plot file is **Saved here only** (`KeptHereOnly` on its record, amber on the page, with the reason and
  the folder). Proofs uploaded the old way (to a design, before 2026-12-05) keep DeepCarve's `url` as `MediaUrl`,
  used to download the picture into the local folder when the file is gone from this PC; the documents upload
  answers with an id only, so `MediaUrl` stays empty for it.
- **Drag out** (`Proofs\FileDrag.cs`). A saved proof or plot file row (and in DeepCarve Files any file of the
  order's folder or the Files tab) is `draggable`; on dragstart the page cancels its own drag and sends
  `dragOut` { kind, id } or { path }. The host finds the file (local copy, else the order's folder, else a
  download) and, if a mouse button is still down, calls WPF `DragDrop.DoDragDrop` on the UI thread with a
  `DataObject` holding `FileDrop` (CF_HDROP) and "Preferred DropEffect" = copy, allowed effect Copy only. CorelDRAW
  imports a file dropped on the drawing; Explorer and email get the file. The docker drags from `DockerUI`
  (`WebBridge.DragSource`), DeepCarve Files from its window. While the page's own file is on its way out, a drop
  back on the page is ignored (it would otherwise start a proof).
- **Not connected yet.** DeepCarve has no plot queue call (plot files go into the order's documents only), and
  the proof email to the customer is not sent (no call for it either). The upload adds the file to the order's
  documents; it does not change the order's status or its design.

## Design time tracker

Each order's design time is counted on this PC (`Orders\OrderTimer.cs`, `Orders\TimeStore.cs`) and shown on
the order as a **Design time** card in the docker: First design (before the order's first proof), Revisions,
Added (typed in with a required note; minus to correct) and Total, with Pause/Resume, Add time and **Send to
DeepCarve**.

- It times the order drawing in front, starting after the second change to it (not on open), only while
  CorelDRAW is the program in front, and pauses after 5 minutes with no mouse or keyboard use (setting, 1–60).
  Plot pages, the Plot drop-down's tools and saving proofs or plot files are not timed.
- The switch to Revisions comes from `proofs.json` (read only; Sample proofs ignored) or the docker's own
  submitProof. Proofs made on the web or another PC are not seen.
- Kept in `%LOCALAPPDATA%\DeepCarveForCorel\time\time.json` (one writer at a time across CorelDRAW windows,
  `time.json.bak` kept, a damaged file set aside and never overwritten), saved every 30 s and on pause, order
  switch, drawing close and exit. The on/off and idle-minutes settings are kept there too.
- **Note sync.** Send to DeepCarve posts the totals as one note on the DeepCarve order
  (`POST /api/order-detail/{order}/notes`, falling back to `/api/orders/{order}/notes` on 404; see
  `docs\DeepCarve_API_Map.md`). Signed out, refused or offline, the card shows the note text with Copy
  instead. Each press adds a new note; `sentAt` / `sentText` in time.json record the last one sent.

## Known placeholders (finalize during Phase 0 completion)

1. **Docker registration XSLT.** `Addon/*.xslt` + `config.xml` are modeled on the known-good
   KnockOut add-on (a *tool*). The **docker**-specific registration (how CorelDRAW mounts a
   .NET docker panel) must be confirmed against the CorelDRAW SDK / an existing docker sample;
   the GUIDs here are fresh placeholders.
2. **Corel SDK entry points.** `DeepCarveAddon` marks where the SDK calls `OnConnect` /
   `OnDisconnect` and hands us the `Corel.Interop.VGCore.Application`. Wire to the real SDK
   interface once the interop reference is added.
3. **Session-bridge.** `SessionBridgeClient` makes the calls in `docs\DeepCarve_API_Map.md` with
   the signed-in user's token (see "DeepCarve sign-in and upload" above). Not connected yet (no calls exist on DeepCarve for them):
   a plot queue and commands pushed from DeepCarve; the add-on does not send the proof email itself. Order notes are live: the time
   tracker's Send to DeepCarve.
