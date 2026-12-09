# DeepCarve window: build plan

Date: 2026-12-06. Planning only. No code file was changed, and CorelDRAW was not opened.
Root for every path: `C:\Users\Ethan\Desktop\DC Desktop\DeepCarveForCorel`.
Based on: `docs\previews\selection-window.html` (round 5, final), `docs\Later.md`, the research report,
three draft plans and the judge's review. Plan 1 is the base. Ideas from Plans 2 and 3 are merged in, and
the errors the judge found are fixed.

---

## 1. Summary

- **What it is.** A fifth WebView2 docker titled **DeepCarve**. Its content changes with what is selected:
  - nothing selected: page size and the current order;
  - a granite piece;
  - text or lettering;
  - a panel;
  - lines and shapes;
  - a mixed selection: size and position only.
- **How it looks.** Navy `#173C79` and the Geist font. There are no Apply buttons; a field applies when you
  finish an edit. A **?** popover appears only where the mockup has one. Every status shows a word and a
  color, never a color alone.
- **Naming.**
  - The user never sees the words "selection window". The window is "DeepCarve" and help calls it
    "the DeepCarve window".
  - The current main docker "DeepCarve" is renamed **"DeepCarve Orders"**. Its guid `e6ab395f…` stays the
    same.
  - Code names avoid "selection" too: `WindowDocker`, `ui\window.html`.
- **Showing and hiding it.**
  - A **toggle button** on the DeepCarve Tools toolbar (a WPF ToggleButton in `ToolsToolbarHost`) shows it
    pressed when the window is on. Its tooltip states the state in words.
  - It is also listed in Window > Dockers and in the DeepCarve menu.
  - The toolbar round-2 menu item "Edit artboard" opens it as well.
- **Floating.** ~~An add-on cannot float a docker. The window opens docked the first time; the user drags it
  out, and CorelDRAW remembers its place after that.~~ **Changed 2026-12-07 (owner: "for the popout window I do
  not want it to be able to be docked. It should just float.")** CorelDRAW's UI config cannot make a docker
  float-only (a `dockerData` has no float or dock setting; FrameWork only shows, hides, adds and removes dockers),
  so the window is no longer a docker. It is the add-on's own WPF tool window titled "DeepCarve"
  (`Docker\WindowFloat.cs`) holding the same `WindowDocker` page: owner = CorelDRAW's main window (stays above
  CorelDRAW, not above other programs, hides when CorelDRAW is minimized, closed by Windows with CorelDRAW), not
  in the taskbar, resizable, not activated when shown, place and size remembered on this PC (`window.place`,
  put back only when its title bar is on a screen that is there now), open state remembered (`window.open`),
  its X only hides it, disabled while CorelDRAW's main window is disabled (a dialog is open). The docker
  `0d2ce4a1…` and its wpfhost `f6e2b6b0…` are gone from AppUI.xslt (templates drop any copy);
  `make-workspace.ps1` step 2h takes them out of the DeepCarve workspace.
- **How the code is built.**
  - First release: made only from existing DeepCarve tools and CorelDRAW properties, plus small no-dialog
    versions of five tools that open a dialog today.
  - Later work (letter count by role, raised-letter granite look, panel section finish, Keep the original,
    snapping) ships one item at a time in release 2.
- **When.** Building starts after **toolbar round 2** lands, because that work is editing the same
  workspace files. New-only files can be written earlier (section 6, Phase 0).

---

## 2. Owner decisions

### 2.1 Already decided by the owner
1. Window title "DeepCarve"; toolbar toggle shows and hides it (on/off state).
2. Main docker renamed "DeepCarve Orders".
3. ~~Floats, can dock, remembers its place.~~ Floats only, never docks, remembers its place (owner, 2026-12-07; see "Floating" above).
4. Content by selection as in round 5 of the mockup; mixed selection shows only size and position.
5. No Apply buttons; ? help only where needed; navy, Geist, word + color status.
6. Do not call it the "selection window".
7. Build after toolbar round 2 (`Later.md`). The round-2 "Edit artboard" item opens this window.

### 2.2 Defaults this plan uses until the owner answers (questions in section 9)
| # | Topic | Default | Where the switch lives |
|---|---|---|---|
| D1 | "Steeled outline should be dusted outlines" | The toolbar workflow does it, not this build. Default: rename the Lettering tool "Steeled outline" to "Dusted outline" (one tool) and keep the K10 gray until a Dusted gray exists. This build does not touch `TextTools.cs`. | toolbar workflow files |
| D2 | Number boxes "apply on edit" | Apply on Enter, Tab, leaving the box, or a 700 ms pause in typing. Up/Down arrows nudge (Shift ×10). Esc puts the old value back. One undo step per change, never one per keystroke. | `ui\window\fields.js` constant |
| D3 | Clicking a lettering role | Tag only (`LetteringRoles.Tag`); fonts change only through the font set drop-down. | `WindowPanel` flag |
| D4 | Locked subscription | The window still shows values; every change is refused with the gray word "Locked" and a Sign in button (same as the Tools docker). | — |
| D5 | Granite groups | Use the real Granite-tab groups: Black, Gray, White, Pink, Red, Brown, Gold & tan, Blue, Green, Multi & other, then the shop's own groups (the mockup left out White and Gold & tan). | Fills panel `state` |
| D6 | Page presets | Three built-in rows: Shop proof 11 x 8.5 in, Letter 8.5 x 11 in, Tabloid 11 x 17 in, then "Fit page to artwork". Editable in Settings. | setting `window.page-presets` |
| D7 | Letter limits per role (release 2) | Family 12, Names and dates 60, Epitaph 40 (the mockup's numbers). | settings `lettering.limit-*` |
| D8 | Panel spacing gaps | Keep today's behavior: remembered on this PC (`ToolSettings.RememberNumber`, keys `PanelsSpacing.AcrossKey/DownKey`). | — |
| D9 | Panel margins | Shop-wide, through `SettingsBridge.Set` (as they are today). The ? says so. | — |
| D10 | Finish lock "Unlocked" (one section of a double outline) and Round/Square raised granite look | Release 2. In release 1 the finish goes on the whole panel and the lock is not shown; raised types are set as tags only. | — |

---

## 3. Architecture and files

### 3.1 Namespaces (fix from the review)
- The existing dockers live in `DeepCarve.Corel` (`DeepCarve.Corel.SettingsDocker`, `DeepCarve.Corel.DockerUI`)
  or `DeepCarve.Corel.Tools` (`ToolsDocker`). There is **no** `DeepCarve.Corel.Docker` namespace.
- The new docker class is `DeepCarve.Corel.WindowDocker`. The hostedType is
  `Addons\DeepCarve\DeepCarve.dll,DeepCarve.Corel.WindowDocker`.
- `check-build.ps1:55` looks up self-tests only as `'DeepCarve.Corel.Tools.' + name`. So `WindowSelfTest`
  and the pure classes it tests go in namespace `DeepCarve.Corel.Tools`.

### 3.2 New files
| File | Namespace | What it holds |
|---|---|---|
| `src\DeepCarveForCorel\Docker\WindowDocker.cs` | `DeepCarve.Corel` | WPF `UserControl` hosting WebView2. Start-up copied from `SettingsDocker` / `ToolsDocker`. **Start-up:** `DockerUI.UseAddonFolder()`, `ToolKit.Use(app)`, `Workspace.DeepCarveMenu.Register(app)`, `MinWidth = 280`, a "Loading…" text. **WebView2:** the shared user-data folder; host `deepcarve.local` → `ui\`; host `dclib.local` → `ToolPaths.Own("")`, re-mapped on `ToolPaths.FoldersChanged`; `NavigationStarting` refuses other sites; `NewWindowRequested` handled; navigates to `https://deepcarve.local/window.html`. **Instances and showing:** the `_newest` static instance (CorelDRAW makes a new control on each workspace or docking change; old instances unhook on `Unloaded`); the "missed while hidden" flush on `IsVisibleChanged`; a static `VisibleChanged` event; `const DockerGuid`; static `Show()`, `Hide()`, `Toggle()`, `IsShown()` through `FrameWork.ShowDocker / HideDocker / IsDockerVisible`. **Posting:** `Post(object)`. |
| `src\DeepCarveForCorel\Docker\WindowBridge.cs` | `DeepCarve.Corel` | Message routing, using shape A (`call` / `reply`) like the Tools docker. `panel:"win"` goes to `WindowPanel`. `fills`, `panels`, `lettering` go to `ToolPanels.Find(name).Handle(...)`, but only for actions on an allow-list. Checks the `seq` stale guard and `SubscriptionLock.Open` on every change. Sets `_busy` and posts `busy`. Every handler is wrapped in try/catch, logged, and answered with `ok:false`. |
| `src\DeepCarveForCorel\Docker\WindowWatch.cs` | `DeepCarve.Corel` | The selection watcher and coalescer (section 4.4). |
| `src\DeepCarveForCorel\Docker\WindowRead.cs` | `DeepCarve.Corel` | With its parts and `WindowPageCache.cs`, the only code that reads COM for the view. Turns shapes into plain `ShapeFacts`, then builds the `view` and `patch` data. Reads in inches through `ToolKit.Look`. A partial class: the per-kind readers (page, piece, text, panel, lines) are in `WindowRead.Kinds.cs`; the page-wide cache is `WindowPageCache.cs` and the panel margins `WindowPanelMargins.cs` (split 2026-12-07). |
| `src\DeepCarveForCorel\Docker\WindowPanel.cs` | `DeepCarve.Corel` | `IToolPanel "win"`: `view`, `set`, `run`, `remember`, `fonts`, `styles`, `order`, `openOrders`, `openBuilder`, `help`. Every change runs inside `ToolKit.Run("DeepCarve: <field>", …)` or `ToolCatalog.Run`. |
| `src\DeepCarveForCorel\Tools\Window\WindowKinds.cs` | `DeepCarve.Corel.Tools` | **Pure.** `Classify(IReadOnlyList<ShapeFacts>)` returns `nodoc / none / piece / text / panel / lines / mixed / many`. Also makes the footer words. Self-tested. |
| `src\DeepCarveForCorel\Tools\Window\WindowUnits.cs` | `DeepCarve.Corel.Tools` | **Pure.** Parses and formats numbers: `1.5`, `.5`, `1.5"`, `90%`, `12°` (since 2026-12-07, owner Q4 / B36: whole numbers and decimals only, through `Tools\LengthText.cs`; fractions, feet, mm, cm and commas are refused with "Type a number like 1.5."). Clamps to ranges, with the error worded in inches. Also the anchor map (0-8 to `cdrReferencePoint`), the keep-proportions math, preset parse/match, and the style-name-to-`cdrFontStyle` map. |
| `src\DeepCarveForCorel\Tools\Window\WindowCoalescer.cs` | `DeepCarve.Corel.Tools` | **Pure** timing logic with a clock you can swap in, so the self-test can run it (section 4.4). |
| `src\DeepCarveForCorel\Tools\Window\WindowAllow.cs` | `DeepCarve.Corel.Tools` | The fixed list of tool ids, panel actions and `set` fields the window may use (section 4.3). |
| `src\DeepCarveForCorel\Tools\WindowSelfTest.cs` | `DeepCarve.Corel.Tools` | `internal static List<string> SelfTest()` (section 7.1). |
| `src\DeepCarveForCorel\Tools\Window\WindowLiveTest.cs` | `DeepCarve.Corel.Tools` | The checks the hidden tool `dev.window-tests` runs (section 7.3); the tool's catalog entry is `WindowTools.cs`. |
| `ui\window.html` | — | The page. Reuses `ui\tools\core.js` (`DCT.call / on`) and `ui\app.css` (Geist, `--navy`). |
| `ui\window\window.js`, `fields.js`, `status.js`, `help.js`, `window.css` | — | The shell and tabs; number boxes (D2) and the focus guard; the word-to-color table; all ? texts in one place; the styles. |
| `ui\window\views\{page,order,piece,text,panel,lines,size}.js` | — | One file per view. The granite list code is copied from `ui\tools\fills.js`. |
| `ui\window\mock.js` | — | A fake host that sends sample views. It loads only when `window.chrome.webview` is missing, so the page can be checked in a browser through `tools\preview-server.js` without CorelDRAW. |
| `ui\help\deepcarve-window.md` | — | Help article: what each view does, the toggle, and (since 2026-12-07) that the window floats and never docks. |

`ui\**` is copied to the add-on folder automatically. The SDK-style project compiles new `.cs` files without
listing them.

### 3.3 Files changed: shared with the toolbar workflow
Edit these only after toolbar round 2 is finished. Re-read each one first, and commit the changes as one small
change.
- `src\DeepCarveForCorel\Addon\AppUI.xslt`
  - New wpfhost item, using hostedType `…,DeepCarve.Corel.WindowDocker`.
  - New dockerData with `userCaption="DeepCarve"`, `wantReturn="true"` and `focusStyle="noThrow"`, holding
    `<container><item dock="fill" guidRef="<wpfhost guid>"/>`.
  - New checkButton with `check="*Docker('<new docker guid>')"` and the Dockers dynamicCategory, captioned
    "DeepCarve".
  - DeepCarve menu:
    - a checkButton "Show DeepCarve window" listed in the menu;
    - an insert-once rule for existing menus, like the Paint/Design rule;
    - the round-2 **"Edit artboard"** item is pointed at the same show action. The judge found that none of
      the drafts covered this. If round 2 already added it as a placeholder, only its action changes.
  - Rename the main docker to **"DeepCarve Orders"** at the checkButton (`:27` today), the menu entry "Show
    DeepCarve Orders docker" (`:124` today) and the dockerData (`:222` today). Keep guid `e6ab395f…`. Update
    the header comment. The line numbers will have moved after round 2; find them by guid.
  - The three new GUIDs are made once and written in a comment and in `WindowDocker.DockerGuid`.
- `src\DeepCarveForCorel\Addon\UserUI.xslt`: add the new checkButton to Window > Dockers (the "once" pattern)
  and update the header comment.
- `tools\make-workspace.ps1`
  - Add the new checkButton to `$dockerItems`.
  - Fix the "DeepCarve docker" words.
  - `-Update` patches the old caption if test C1 shows the rename does not reach existing workspaces.
  - Look into giving this docker a floating start place (test C2b). The script already writes docker
    placement (`viewHost` / `dockerData guidRef`).
- `src\DeepCarveForCorel\Workspace\ToolsToolbarHost.cs`: the toggle (section 4.5).
- `src\DeepCarveForCorel\Tools\Lines\LinesTools.cs` (release 2 only): the Contour "Keep the original" flag.

**Captions and ids expected after round 2.** The window never hard-codes a tool caption. It sends
`captions{id: caption}` from `ToolCatalog` at start-up, so later renames carry over without a window change.
Expected ids:

| Id | Expected caption |
|---|---|
| `lines.contour` | Contour. Round 2 drops the "…" from every caption. With Ctrl it runs without its dialog. |
| `lines.bolder`, `lines.thinner` | Hidden aliases. **Never** called. |
| `panels.space-across` | Horizontal |
| `panels.space-down` | Vertical |
| `panels.spread` | Space between points |
| `lines.outline-to-shape` | Stroke to Shape (capital S in round 2) |
| `fills.to-grey` | Set Grayscale |
| `fills.restore` | Bring back granite |
| `lettering.paint`, `fills.unpaint` | Paint menu |
| `fills.finish-*` | **Gone.** Use `FillsActions.SetFinish` (Fills panel `finish`). |
| "Sandblast sunk" | Merged into V sunk. It is left out of the Cut list; old drawings read as V sunk through `OldNames`. |
| Fit page to artwork | Round 2 removes the PAGES menu section, so `macros.page-fit` may disappear. The window calls `ArrangePages.FitToArtwork()` (`Arrange\ArrangePages.cs:82`, internal) directly. |
| Cut names Frost edge, Frosted, Outline frosted, Frost inlaid | Rename to Dusted edge, Dusted, Outline dusted, Dusted inlaid is pending (`Later.md:16-19`). The Cut list is filled from `EngravingTypes.All` at run time, so new names arrive by themselves. |

### 3.4 Files changed: only this build
- `src\DeepCarveForCorel\Tools\DocumentEvents.cs`: add `ShapeChanged(Document, Shape, cdrShapeChangeScope)`
  and `PageChanged(Document, Page)` to `Hooked`, hooked and unhooked like `Move` and `Transform`. Without
  these, edits made in CorelDRAW's Property Bar (font, outline, page size) do not refresh the window.
- `src\DeepCarveForCorel\Tools\ToolKit.cs`: a static `Running` flag, set and cleared around `work(doc)`. It
  only adds a flag.
- New no-dialog functions next to the existing tools. The dialog path calls them, so menu behavior stays the
  same.

  | File | New function | Built from |
  |---|---|---|
  | `Tools\Pieces\PieceRoles.cs` | `SetQuiet(ShapeRange, role, thickness)` → count changed | `Set`, only where `CanHaveRole` |
  | `Tools\Engraving\EngravingTools.cs` / `EngravingTypes.cs` | `SetTypeQuiet(ShapeRange, type)` | `Set` + `ApplyLook`, or `Outline(…)` for outline types |
  | `Tools\Panels\PanelsKind.cs` | `SetKindQuiet(ShapeRange, kind)` | SetTag `PanelUnit.KindTag` + `PanelsModel.KeepWidth` |
  | `Tools\Lettering\LetteringTools.cs` | `ApplyFontSetQuiet(ShapeRange, set)` | `LetteringRoles.Guess` + `Apply(lines, set, keep:true)` |
  | `Tools\Lettering\LetteringRoles.cs` | none (uses `Tag(Shape, LetterRole)` as it is) | D3 |
  | `Tools\Lettering\LetteringCount.cs` (release 2) | `CountByRole(page)` | `CountWords` + role tag |

- Settings (in the catalogs that own them; they then show in the Settings docker by themselves):
  - `window.page-presets` (list kind, like the approval lines);
  - release 2: `lettering.limit-family`, `-names`, `-epitaph`;
  - release 2: `lines.contour-keep`.
  - These are remembered on this PC only and are not shown in Settings: `window.keep`, `window.anchor`,
    `window.tab.<kind>`, `window.open-groups`.
- `tools\check-build.ps1`: add `'WindowSelfTest'` to the self-test list, and add the file checks in
  section 7.2.
- Wording sweep: "DeepCarve docker" becomes "DeepCarve Orders docker" in about 59 user-facing places:
  - `ui\index.html`, `ui\app.js`, `ui\settings.js`;
  - `ui\help\*.md` (9 files);
  - `ui\tools\fills.js`, `ui\shapebuilder*`;
  - `Tools\Plot\PlotTools.cs`, `Tools\SubscriptionLock.cs`, `Proofs\*.cs`, `ShapeBuilder\Sb*.cs`;
  - `src\DeepCarveSetup\Program.cs:358`, `src\DeepCarveFiles\Program.cs`;
  - `tools\make-workspace.ps1`.

  Several of these are toolbar-workflow files too, so this is the last phase and is done with grep.

### 3.5 Not touched by this build
- `Tools\Lettering\TextTools.cs` (in `Tools\Text\` until 2026-12-07), `ui\help\lettering.md` and `ui\settings.js:110-111` ("Steeled outline width",
  "Used by the Steeled outline and Shadow looks"). Decision D1 belongs to the toolbar workflow; these three
  places all need the same change when it is made.
- Existing ToolDefs and their captions.
- `DeepCarveCommands.DockerGuid`.

---

## 4. Bridge messages and core behavior

### 4.1 Page to host
```json
{"type":"ready"}
{"type":"tab","kind":"text","tab":"role"}
{"type":"focus","on":true,"field":"text.letterSize"}
{"type":"call","id":"c13","panel":"win","action":"set","args":{"field":"size.w","value":"36.5","seq":41,"keep":true,"anchor":7}}
{"type":"call","id":"c14","panel":"win","action":"run","args":{"tool":"plot.proof","ctrl":false,"shift":false,"seq":41}}
{"type":"call","id":"c15","panel":"fills","action":"apply","args":{"key":"jet-black","seq":41}}
{"type":"call","id":"c16","panel":"fills","action":"finish","args":{"finish":"Polish","seq":41}}
{"type":"call","id":"c17","panel":"win","action":"styles","args":{"font":"Optima"}}
{"type":"call","id":"c18","panel":"win","action":"order","args":{}}
{"type":"call","id":"c19","panel":"win","action":"remember","args":{"key":"tab.text","value":"cut"}}
{"type":"call","id":"c20","panel":"win","action":"openOrders","args":{}}
{"type":"openSettings","section":"panels"}
{"type":"signIn"}
```
- `tab` tells the host which tab is open, so slow checks run only for that tab.
- `focus` is used for the echo guard and the keyboard fallback.

### 4.2 Host to page
```json
{"type":"start","units":"in",
 "lists":{"granites":[{"key":"jet-black","name":"Jet Black","thumb":"https://dclib.local/…/Thumbnail.png","color":"black"}],
          "colors":[{"id":"black","label":"Black","dot":"#1d1d1f"}],"favorites":["jet-black"],
          "finishes":[{"key":"Polish","word":"Polished","hex":"#a1aec2"}],
          "pieceTypes":[{"name":"Tablet","thickness":6}],
          "cuts":[{"name":"V sunk","raised":false}],
          "paints":[{"key":"","label":"No paint"}],
          "fontSets":["Classic Roman"],
          "presets":[{"name":"Shop proof 11 x 8.5 in","w":11,"h":8.5},{"name":"Fit page to artwork","fit":true}]},
 "captions":{"panels.space-across":"Horizontal","lines.outline-to-shape":"Stroke to Shape"},
 "remember":{"tabs":{"text":"cut"},"keep":true,"anchor":7,"openGroups":["fav"]}}

{"type":"view","seq":42,"kind":"text","foot":"1 text object · 6 letters","locked":false,
 "size":{"w":8.2,"h":3.0,"x":2,"y":0,"rot":0,"fromMiddle":false},"data":{ }}
{"type":"patch","seq":42,"data":{"check":{"word":"Fine","cls":"ok"},"fonts":{"word":"3 families","cls":"warn"}}}
{"type":"reply","id":"c13","ok":true,"result":{"changed":"Width"}}
{"type":"reply","id":"c13","ok":false,"error":"Type a width between 0.01 and 500 in.","stop":true}
{"type":"reply","id":"c13","ok":false,"error":"Selection changed; not applied","stale":true}
{"type":"reply","id":"c14","ok":false,"error":"…","stop":true,"locked":true}
{"type":"busy","on":true,"why":"Click two points on the drawing"}
{"type":"subscription","locked":false,"message":""}
{"type":"listsChanged"}
{"type":"fonts","list":["Optima","Times New Roman"]}
```
- The `start` lists are sent once, and sent again on `listsChanged` (folders changed, catalog changed).
- The font list is big, so it is sent once, the first time it is asked for.
- On each selection a `view` carries only keys and values, never the granite list.

**`view.data` for each kind:**
- **nodoc:** nothing. The page shows "Open or start a drawing."
- **none:** `{page:{w,h,orient,preset:"<name>|Custom"}, grey:bool}`. The order details are asked for only
  while the Order tab is open, and arrive as a `patch`.
- **piece:**
  ```
  {count, granite:"key"|"mixed"|null, finish, role:"<name>"|"mixed", thickness, wth:[w,t,h], snap:bool}
  ```
- **text:**
  ```
  {count, letters, font|null, styles:[…], style, letterSize, widthPct, slant, cut, paint,
   charSpacing, kerning|null, lineSpacing, baseline, align, gaps:{across,down}, role|null}
  ```
  The slow parts arrive as a `patch`: `cutMin`, `check`, `fontMix`, and in release 2 `counts`.
- **panel:**
  ```
  {panelKind, margin:{ends,topBottom,unit:"in"|"xLetter"}, lines:{type,hard,corners,scallop,radius}, finish}
  ```
  Proportions arrive as a `patch`: `{word, cls, fill}`.
- **lines:**
  ```
  {curves, nodes|"many", stroke:{width,color|null}, contour:{size,holes,corner},
   nodePick:{count,type|null,shapeTool:bool}, grouped:bool}
  ```
  The count of open lines arrives as a `patch`.
- **mixed / many:** `{parts:{shapes,text,pictures…}}`, with only the size block.

### 4.3 What the window may run (allow-list, self-tested)
- **`run` tool ids** (through `ToolCatalog.Run`, which keeps the undo name, subscription check and log):
  `plot.proof`, `plot.area`, `fills.to-grey`, `fills.restore`, `shapes.pieces-joints`, `shapes.iso-view`,
  `panels.split-lines`, `panels.space-across`, `panels.space-down`, `panels.spread`, `lettering.check`,
  `panels.fit`, `lines.width`, `lines.open-select`, `lines.outline-to-shape`, `lines.duplicates`,
  `lines.reduce`, `arrange.mirror`, `lines.contour` (Ctrl only).
  - Refused: `lines.bolder`, `lines.thinner`, any `fills.finish-*`.
  - Fit page to artwork does not go through `run`; it calls `ArrangePages.FitToArtwork()` directly.
- **Panel actions:**
  - fills: `state`, `apply`, `finish`, `paint`, `unpaint`, `grey`, `restore`;
  - lettering: `measure`, `apply`;
  - panels: `build`, `space`, `spread`.
- **`set` fields:** the list in section 5. Each one is a single undo step named "DeepCarve: <field>".

### 4.4 Watching the selection (crash-safe and fast)
- **Never read the drawing inside a CorelDRAW callback.** Doing so crashed CorelDRAW before
  (`PanelsLineWidth.cs:46-49`).
- **Events:** `SelectionChanged`, `ShapeMoved`, `ShapeTransformed`, `ShapeCreated`, `ShapesDeleted`,
  `PageActivated`, `Activated`, `ToolFinished`, `Closing`, and the new `ShapeChanged` and `PageChanged`.
- **What an event does:** each one only sets `dirty` and restarts a 120 ms DispatcherTimer. There are never
  more than 400 ms between the first event and a refresh.
- **The refresh is skipped when:**
  - the docker is hidden (set `missed` and catch up on `IsVisibleChanged`);
  - `ToolKit.Running` is true, `EventsEnabled == false` or `Optimization` is on (wait for `ToolFinished`);
  - less than 300 ms have passed since `Closing` (the `_closingAt` guard);
  - a window call is running (`_busy`).
- **Cheap first pass:**
  - read the selection count and shape types, then classify;
  - details are read only for the open tab;
  - slow checks come on a second tick as a `patch`; until then the page shows the gray word "Checking…".
- **More than 200 shapes:** the `many` view (size and position only, footer "Many shapes: 1,240"). No tag
  reads.
- **Never** walk `ActivePage.Shapes` on a selection change. Page-wide reads (letter count, fonts used) run
  only when the Role tab is open. They are cached per page and marked stale by `ShapeChanged`, `ShapeCreated`,
  `ShapesDeleted` and `ToolFinished`.
- **Dedupe:** a view that is byte-for-byte the same as the last one is not posted.
- **`seq`:** every view and patch carries a `seq`. The page drops older ones.
- **Echo guard:**
  - after the window's own change the host refreshes once and ignores events for 150 ms;
  - the page never overwrites the field that has focus or holds an unsent edit; it updates that field when
    the field loses focus.
- **Stale edit guard:** an edit whose `seq` is older than the newest view is refused with "Selection changed;
  not applied". A value typed for one shape can never land on the next.
- **COM safety:**
  - No `Shape` is kept across messages; each call re-reads the selection.
  - Nothing touches COM from `Task.Run`.
  - The only async work is `GetOrderAsync` (3 s timeout), awaited back on the UI thread.

### 4.5 Toolbar toggle
- Option A, chosen: a WPF `ToggleButton` in `ToolsToolbarHost.cs` right after the cog, in the same
  `IconButton` / `Glyph` style, with a small window glyph.
- `IsChecked` comes from `WindowDocker.IsShown()`. A click calls `WindowDocker.Toggle()`.
- The pressed look follows `WindowDocker.VisibleChanged`, which is raised from `Loaded`, `Unloaded` and
  `IsVisibleChanged`. A 1 s DispatcherTimer that asks `IsDockerVisible` is the fallback; it runs only while
  the toolbar is loaded and covers closing with the docker's own X.
- Tooltip: "DeepCarve window: On. Click to hide." / "DeepCarve window: Off. Click to show."
- It works in every workspace that has the toolbar, with no workspace patch.
- Option B (a native `*Docker()` checkButton on the toolbar) is used only if test C4 shows option A cannot
  stay in step.

### 4.6 Size changes on panels and pieces
- `ToolKit.Run` turns events off, so `PanelsLineWidth` (which keeps a panel's line width) and the pieces'
  snap and joint logic never see a size change made from the window.
- The plan: size, position and rotate on panels and pieces run with `ToolKit.Run(…, fast:false)`. If test C9
  shows that still misses, call their keep logic directly after the change, inside the same undo step.

---

## 5. Tab-by-tab mapping

Work tags:
- **T**: existing DeepCarve tool or function.
- **C**: CorelDRAW property.
- **N1**: new code, first release.
- **N2**: new code, release 2. The control is left out of release 1, not shown grayed.

### 5.1 Size and position block (every view with an object, including mixed)
| Control | Read | Write | Work |
|---|---|---|---|
| W, H | `ShapeRange.GetBoundingBox` (in) | `SetBoundingBox(…, keep, ref)`; panels use `SetSizeEx` from the middle (4.6) | C |
| X, Y | bounding box, relative to the anchor | `SetPositionEx(ref, x, y)` | C |
| Keep-proportions lock (navy word "Locked" / orange-yellow word "Unlocked") | `window.keep` | passed to the size call | C + N1 |
| 9-point anchor (not on panels) | `window.anchor` | mapped to `cdrReferencePoint` | C |
| Rotate | `RotationAngle` (blank when mixed) | `RotateEx` around the anchor | C |
| Flip H, Flip V | — | `Flip(cdrFlipHorizontal / Vertical)` | C |
| Footer ("Mixed: 3 shapes, 2 text") | `WindowKinds` | — | N1 |

### 5.2 Nothing selected

**Page tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Preset drop-down (shop presets, "Fit page to artwork", "Custom") | `window.page-presets`; the current size is matched within 0.001 in, otherwise "Custom" | `Page.SetSize`; the Fit entry calls `ArrangePages.FitToArtwork()` | N1 + T |
| W, H, Portrait / Landscape | `ActivePage.SizeWidth / SizeHeight / Orientation` | `SetSize`, `Orientation` | C |
| Set Grayscale (pressed look when gray) | gray state | Fills `grey` / `restore` | T |
| Make proof (primary) | — | `run plot.proof` | T |

**Order tab** (read only; never writes to the server)

| Control | Read | Work |
|---|---|---|
| Order no. + status word ("No order" in gray when none) | `SbHost.OrderNow()` / `ArtboardService.ActiveOrderId` | N1 |
| Family, Monument, Proof word | `AddonRuntime.Client.GetOrderAsync` (3 s timeout, cached per order for 60 s, only while the tab is open); `ProofRevisions.ProofCount`, `ProofVersion` | N1 |
| Open in DeepCarve Orders docker (primary) | `FrameWork.ShowDocker("e6ab395f…")` | T |
| Size and area | `run plot.area` | T |

### 5.3 Granite piece

Granite and finish go on **every** selected piece. If only some pieces can take a piece type, the footer says
"2 of 3 changed".

**Granite tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Search, Favorites, color groups (D5), granite list | lists in `start`; the current granite from `FillsGranite.ReadTag` ("mixed" if the pieces differ) | Fills `apply {key}`, which puts it on every selected piece. The "Whole page?" question can never come up from here. The page marks the clicked granite at once; the reply confirms it or puts the old mark back. | T (page N1) |
| ? beside Granite color | — | popover | N1 |
| Finish (face) tiles: Polished, Steeled, Sawn, Rock Pitch, Starburst | `FillsFinish.Picker`, `FinishShades.HexOf`; current from `FinishOf` | Fills `finish` (`FillsActions.SetFinish`) | T |

**Size tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Width / Thickness / Height | bounding box + `PieceRoles.ThicknessOf` (`PieceSurvey.Size`) | W and H through the size block; T through `PieceRoles.SetQuiet(…, thickness)` | N1 |
| Size and position block | 5.1 | | C |
| Edit Shape (was Open in Shape Builder, owner 2026-12-07) | — | `ShapeBuilderDocker.Show("edit")` | T |

**Piece tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Piece type + thickness | `PieceRoles.All`, `Get`, `ThicknessOf` | `PieceRoles.SetQuiet` | N1 (small) |
| Snap together On/Off + status word | `Pieces.On(SnapKey)` | `Pieces.ToggleSnap()`, only when the state differs | T |
| Redraw joint lines | — | `run shapes.pieces-joints` | T |
| Isometric proof view | — | `run shapes.iso-view` (opens its own dialog, which is fine) | T |

### 5.4 Text and lettering

If several text objects are selected, a field whose values differ shows blank with the placeholder "Mixed",
and typing applies to all of them.

**Font tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Font | `TextRange.Font`; list from `Application.FontList` (sent once, when first asked) | `Font` | C |
| Style (only the font's own styles; grayed when it has one) | WPF `FamilyTypefaces` mapped to `cdrFontStyle`, cached per family | `TextRange.Style` | N1 (C7) |
| Letter Size | Lettering panel `measure` | `TextGeometry.SizeSelection` | T |
| Width %, Slant | `Shape` matrix | `Stretch(…, StretchCharactersSize:true)` / `Skew` | C. Ships in release 1 only if test C8 passes; otherwise release 2. |
| Font set (no label) | `LetteringData.FontSets()` | `ApplyFontSetQuiet` | N1 (small) |
| Smallest size word (green "Fits" / red "Too small") | `LetteringCheck.CutMinimum` against Letter Size (patch) | — | T |
| Split into lines (primary) | — | `run panels.split-lines` | T |

**Cut tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Engraving type + ? | `EngravingTypes.All` (V sunk merged; Dusted names once renamed); `Of(s)` | `SetTypeQuiet` | N1 (small) |
| Round raised / Square raised take the piece's granite | — | release 1: tag only | N2 |
| Paint ("No paint" takes it off) | `FillsPaints.All`; tag `DeepCarvePaint` | Fills `paint` / `unpaint` | T |

**Spacing tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Letter space, Line spacing, Baseline shift, Align | `CharSpacing`, `LineSpacing`, `VertShift`, `Alignment` | same, plus `SetLineSpacing` (units from test C8) | C |
| Kerning (only when 2 letters are picked) | `RangeKerning` on the picked characters | same | C (C5) |
| Horizontal + gap, Vertical + gap, ? | `PanelsSpacing.AcrossKey / DownKey`, `Mode()` | the gap is remembered (D8); the button runs Panels `space {dir, mode, gap}` | T |
| Space between points + ? | — | Panels `spread`; host posts `busy` "Click two points on the drawing" while waiting | T. Snapping is N2 unless test C10 shows CorelDRAW already snaps. |

**Role tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Lettering role (Family name / Names and dates / Epitaph) + ? | tag `DeepCarveLetterRole` | `LetteringRoles.Tag` (D3) | T |
| Check: Lettering word, Fonts used word | `LetteringCheck.Check(range)`, `FontMixKey` (patch, Role tab only) | — | T |
| Check lettering (primary) | — | `run lettering.check` | T |
| Letter count by role + ?, orange-yellow when over the limit | `LetteringCount.CountByRole` + `lettering.limit-*` | — | N2 |

**Size tab:** the block in 5.1.

### 5.5 Panel

When a panel and its own lettering are selected together, the window shows the Panel view. The order of
precedence is piece, then panel, then text, then lines.

**Panel tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Panel kind (Family / Names / Epitaph) | tag `DeepCarvePanelKind` / `PanelsModel` | `PanelsKind.SetKindQuiet` | N1 (small) |
| Proportions word + ? (the ? shows the fill %, e.g. 82 % of the width) | `PanelsCheck.Check(range)` on each view (read only, patch) | — | T |
| Fit panel to names (primary) | — | `run panels.fit` | T |

**Size tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Margin: Ends, Top and bottom + ? | `panels.fit-*` for the panel's kind through `SettingsBridge.List`. Family margins are shown as "× letter height". | `SettingsBridge.Set` (shop-wide, D9) | T |
| Size and position (from the middle, no 9-point grid) | 5.1 | `SetSizeEx` from the middle, `fast:false` (4.6) | C |
| Panel lines: Style, Line Width, Corners, Scallop (only when Scalloped) | `PanelsOptions` (`panels.defaults`) | save the options | T |
| Edit Panel (primary; was Rebuild panel, owner 2026-12-07; undo name "Edit Panel") | — | Panels `build` | T |

**Finish tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Finish tiles | `FinishOf` | Fills `finish` on the whole panel | T |
| Lock: Locked (whole panel) / Unlocked (one section) + ? | `window.panel-lock` | Unlocked puts the finish on the picked section of a double outline | N2 |

### 5.6 Lines and shapes

- **Groups** are classified by what they hold. Node and Contour controls are grayed with the words
  "Ungroup first".
- **Shape tool with nodes picked:** the Lines view opens on the Nodes tab.

**Stroke tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Stroke width | `Outline.Width` (blank when mixed) | `Outline.Width` | C |
| Set stroke width (primary) | — | `run lines.width` (the shop's width) | T |
| Color swatch + hex | `Outline.Color` as hex | `Outline.Color.RGBAssign` | C |
| Open-lines word + Select open lines | count of open subpaths (patch) | `run lines.open-select` | N1 (count) + T |
| Stroke to Shape, Remove stacked duplicates | — | `run lines.outline-to-shape`, `run lines.duplicates` | T |

**Contour tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Contour box (a minus value shrinks), corner button, Include holes + ?, little P preview | `lines.contour-last / -corner / -holes`, otherwise the shop line width | remembered on change | T |
| Apply contour (primary) | — | `run lines.contour` with **Ctrl=true** (no dialog; uses the remembered values) | T |
| Keep the original | `lines.contour-keep` | flag read on the Ctrl path | N2 |

**Nodes tab**

| Control | Read | Write | Work |
|---|---|---|---|
| Node type pictures (Cusp / Smooth / Symmetric; current one in navy) | `Curve.Selection()` node types. Grayed with "Pick nodes with the Shape tool" when none are picked. | `NodeRange.SetType` | N1 (C5) |
| Join / Break / Straight / Curved | the picked nodes | `JoinWith`, `BreakApart`, `SegmentRange.SetType` | N1 |
| Nodes count, Tolerance, Remove extra nodes (primary) | `Curve.Nodes.Count` (shows "many" above 200 curves) | `run lines.reduce` | T |

**Size tab:** the block in 5.1, plus Mirror copy (`run arrange.mirror`, T).

### 5.7 Odd selections
| Selection | Window shows |
|---|---|
| No document | "Open or start a drawing." No tabs. |
| PowerClip, bitmap or OLE object | Size and position only; the footer names it ("1 picture"). |
| Any shape on a locked layer, or a locked object | Fields shown but grayed, with the gray word "Locked layer". No edits are sent. |
| More than 200 shapes | `many` view. |
| A DeepCarve tool is running | Last view kept, fields grayed (`busy`); refresh on `ToolFinished`. |
| Subscription closed | View shown, changes refused (D4). |

### 5.8 Status words (word + color; `ui\window\status.js`)
| Color | Words |
|---|---|
| green | Fits, Fine, On, Open, Sent |
| orange-yellow | Crowded, Not sent, 2 open, 3 families, Over by 7, Unlocked |
| red | Too small, Problems, Can't change |
| gray | Off, Checking…, No order, Locked, Locked layer |

- After an edit, the right side of the footer shows "Changed: Letter Size" for 2 s, or "Can't change:
  <reason>" in red.
- **? popovers** appear only beside: Granite color, Engraving type, Panel spacing, Space between points,
  Lettering role, Letter count, Proportions, Margin, Size and position (panel), the finish lock, and Include
  holes. Esc or a click outside closes them. Contour and node pictures use tooltips instead.

---

## 6. Phases with done criteria

Every phase ends with `tools\check-build.ps1` printing **check build OK** and **self-tests OK**.

**Phase 0: gate and new-only work.**
- **Can start now:**
  - every new file in 3.2 (the page is checked against `mock.js`);
  - the `DocumentEvents` relays and the `ToolKit.Running` flag;
  - the no-dialog functions;
  - the new settings and the check-build line.
- **Waits:** everything in 3.3, and the wording sweep.
- **Done when:**
  - the owner has answered section 9, or agreed to the defaults;
  - toolbar round 2 is reported finished and its files are re-read;
  - the three new GUIDs are chosen.

**Phase 1: shell, name, toggle, watching.**
- **Work:**
  - `WindowDocker`, `WindowBridge`, `WindowWatch`, `WindowKinds`;
  - the AppUI, UserUI and make-workspace entries;
  - the "DeepCarve Orders" rename in the XSLT;
  - the toolbar toggle, the DeepCarve-menu check, and the "Edit artboard" action;
  - a page that shows the kind, the tabs and the footer only.
- **Done when:**
  - the window opens from the toggle, the DeepCarve menu, Edit artboard, and Window > Dockers;
  - the toggle's pressed look matches within 1 s after closing with the docker's X (C4);
  - Window > Dockers lists both "DeepCarve" and "DeepCarve Orders", in DeepCarve.cdws and in a user workspace
    (C1);
  - 500 scripted selection changes in 2 s give 10 or fewer refreshes and no exceptions;
  - there is no refresh while a DeepCarve tool runs;
  - tests C2, C3, C4 and C12 have answers.

**Phase 2: size and position, mixed, odd selections.**
- **Done when:**
  - every kind shows the block, and a panel sizes from its middle;
  - Ctrl+Z takes back exactly one edit;
  - a stale edit is refused with its words;
  - the focused box is never overwritten;
  - values match the Property Bar to 0.001 in;
  - the 5.7 cases show as described.

**Phase 3: nothing selected.**
- **Done when:**
  - a page-size change made in the Property Bar shows up in the window (C6);
  - the Fit entry calls `ArrangePages.FitToArtwork()`;
  - the Order tab shows a sample order and "No order", and the log shows no call other than `GetOrderAsync`.

**Phase 4: granite piece.**
- **Done when:**
  - with 2 pieces selected, one click colors both in one undo step;
  - the groups and their order match the Granite tab;
  - a view post stays under 20 KB and builds in 50 ms or less (C13);
  - piece type works without a dialog.

**Phase 5: lines and shapes.**
- **Done when:**
  - Apply contour runs without a dialog, using the window's values;
  - node buttons act on the picked nodes, and say so in words when none are picked (C5);
  - groups show "Ungroup first".

**Phase 6: text and lettering.**
- **Done when:**
  - style lists are right for a font with 9 styles, one with 2 and one with 1 (C7);
  - an old drawing with "Sandblast sunk" shows "V sunk";
  - a role click changes only the tag (D3);
  - font set and cut work without a dialog;
  - Space between points shows the busy line while waiting for clicks;
  - width and slant are in only if C8 passed.

**Phase 7: panel.**
- **Done when:**
  - the proportions word updates on each click on a panel;
  - a margin edited here shows in the Settings docker;
  - resizing keeps the Line Width (C9);
  - Edit Panel works;
  - finish goes on the whole panel.

**Phase 8: help, wording, release.**
- **Work:**
  - every ? in place;
  - `ui\help\deepcarve-window.md`;
  - the "DeepCarve Orders docker" sweep;
  - the file checks in 7.2;
  - one log line per `set` / `run`;
  - the layout checked at 280 to 360 px.
- **Done when:**
  - grep finds no user-facing "DeepCarve docker" without "Orders";
  - the owner walks every tab against the round-5 mockup and says OK;
  - `docs\Later.md` item 7 is updated with what is still open.

**Release 2** (each item ships on its own):
1. Letter count by role, with the shop limits per role.
2. Round raised and Square raised take the piece's granite.
3. Contour "Keep the original".
4. Panel finish lock: one section of a double outline.
5. Space between points snaps to a nearby node or line, if C10 shows CorelDRAW does not already do it.
6. Width % and slant, if C8 needed another method.
7. Dusted gray and the cut renames, once D1 is settled. The window lists follow by themselves.

---

## 7. Tests

### 7.1 `WindowSelfTest.SelfTest()` (pure, no COM; added to the list at `check-build.ps1:53`)
1. **Classify** (table-driven over `ShapeFacts`):
   - empty → none; no document → nodoc;
   - 1 piece / 2 pieces → piece;
   - piece + text → mixed;
   - panel + its own lettering → panel;
   - panel-tagged curve → panel;
   - text, and curves with a role tag → text;
   - plain curves → lines;
   - group of pieces → piece; mixed group → lines with nodes grayed;
   - bitmap → mixed;
   - 201 shapes → many;
   - a shape tagged both piece and panel → piece.
2. **Footer words:** "Mixed: 3 shapes, 2 text", "1 text object · 6 letters", "2 of 3 changed", singular and
   plural forms.
3. **WindowUnits:**
   - every input form in 3.2 gives the right value;
   - empty text or "abc" is refused;
   - range errors are worded in inches;
   - formatting per field (3 decimals for inches, 0 for %, 1 for °).
4. **Anchor map:** cells 0-8 map to `cdrReferencePoint` and back; panels map to `cdrCenter`.
5. **Keep proportions:** with the lock on, a new W scales H; with it off, H stays.
6. **Style map:** "Demi Bold Italic", "Extra Black", "Book", "Regular", "Bold Italic" each map to a
   `cdrFontStyle`. An unknown name is reported, never silently set to Normal.
7. **Presets:** "Shop proof 11 x 8.5 in" parses to (11, 8.5); the Fit entry is recognized; a bad row is
   skipped; 11×8.5 matches the preset and 11×8.4 shows "Custom".
8. **Coalescer** (with a fake clock):
   - 500 events in 2 s give 10 or fewer refreshes;
   - the last refresh always comes;
   - a hidden window gives one refresh when shown;
   - nothing refreshes while `Running` is set;
   - the 150 ms echo window works.
9. **Stale guard:** an older `seq` is refused and an equal one is accepted.
10. **Allow-list:**
    - every tool id exists in `ToolCatalog` and is not hidden;
    - `lines.bolder` and `lines.thinner` are refused;
    - no `fills.finish-*` id is used;
    - "Sandblast sunk" is not in the cut list, and `EngravingTypes` still reads it as V sunk.
11. **Message shapes:** a sample `start`, a `view` for each kind, a `patch` and a `reply` all round-trip
    through Newtonsoft. The required keys are present and there are no NaN or Infinity values.
12. **Status words:** each word maps to exactly one color class.
13. **Settings:** `window.page-presets` (and, in release 2, `lettering.limit-*`, `lines.contour-keep`) exist
    with defaults and ranges.

### 7.2 File checks in `check-build.ps1` (print problems; never fail the build, like today)
- **AppUI.xslt and UserUI.xslt load as XML.**
  - The GUIDs are unique.
  - The new dockerData has `userCaption="DeepCarve"`, and `e6ab395f…` has `userCaption="DeepCarve Orders"`.
  - The new checkButton guid appears in UserUI.xslt and in `make-workspace.ps1 $dockerItems`.
  - The dockerData `guidRef` points to the new wpfhost item.
- **Classes and ids exist.**
  - Every hostedType names a class that exists in the built DLL (checked by reflection). This catches a
    wrong namespace.
  - Every `run` id and `set` field used in `ui\window\**\*.js` is in `WindowAllow`.
- **Wording.**
  - No "selection window" in `ui\**`, `ui\help\**` or the AppUI captions.
  - No "DeepCarve docker" without "Orders" in `ui\**`, `src\**\*.cs` or `tools\make-workspace.ps1`.
- **Links.** `ui\window.html` loads only `deepcarve.local` and `dclib.local` URLs and files that exist.
- **Optional:** `node --check ui\window\*.js` when node is installed.

### 7.3 CorelDRAW checks (code-only)
- The automatic checks run from the hidden tool `dev.window-tests`, which is hidden like `lines.bolder`. It:
  - makes a **new scratch drawing**;
  - builds sample shapes: a rectangle tagged as a piece, artistic text "HARRIS", a panel built with
    `PanelsBuilder`, and a P-shaped curve;
  - writes PASS/FAIL lines with timings to the DeepCarve log;
  - closes the drawing without saving.
- It does no order writes and no uploads, and never writes to production.
- Rows marked "owner" need the owner's own hands once.

| # | Check | How / pass when |
|---|---|---|
| C1 | Renamed `userCaption` reaches existing workspaces | Owner: DeepCarve.cdws and a user workspace both show "DeepCarve Orders". If not, `make-workspace.ps1 -Update` patches it. |
| C2 | Narrowest floating width; place kept after restart | Owner: usable at 280 to 300 px; the place survives a restart. Since 2026-12-07 the floating window (WindowFloat) remembers it itself on this PC (`window.place`); also check: it stays above CorelDRAW, not above other programs, hides when CorelDRAW is minimized, closes with CorelDRAW, is not in the taskbar, and can never dock. |
| C2b | Can the workspace give a floating start place? | Done another way (2026-12-07): the window is no longer a docker; it opens near CorelDRAW's right side the first time. A read-only look at `DeepCarve.cdws` found the old docker as the open tab of a floating docker group; `make-workspace.ps1` step 2h takes it out. |
| C3 | Typing in fields steals CorelDRAW shortcuts | Owner checklist: digits, Delete, Backspace, Enter, Esc, arrows, Ctrl+Z in a box with a shape selected. The shape must stay and the tool must not switch. If it fails: handle WebView2 `AcceleratorKeyPressed` while a field has focus. Last resort: tell the owner before building WPF text boxes. |
| C4 | Toggle sync | Code: Show, Hide, workspace switch, docked behind a tab; log `IsDockerVisible`, `Unloaded`, `IsVisibleChanged`. Owner: close with the X once. The toggle must be right within 1 s. Since 2026-12-07 (floating window): the toolbar button follows `WindowFloat.Shown`; also check the check mark of Window > Dockers > DeepCarve and DeepCarve > Show DeepCarve window (bound to `DeepCarveMenuDS.WindowShown`, refreshed through the data source proxy's `UpdateListeners`). |
| C5 | `SelectionChange` for Shape-tool node picks and text-cursor or character picks; how to read picked characters (`Text.Selection` or `Story.Range`) | Code: pick nodes through `NodeRange`, select a text range, count the events. |
| C6 | `ShapeChange` scopes for font, size and outline; `PageChange` on a page-size change | Code: change through the object model with events on, and log the scopes. |
| C7 | WPF style names against `TextRange.Font` / `cdrFontStyle` | Code: fonts with many styles (Optima if installed), two styles and one style; set each style and read it back. |
| C8 | Width % through `Stretch(…, StretchCharactersSize:true)`; units of `RangeKerning` and `VertShift` | Code: stretch to 80 %, check the text stays text (`Type == cdrTextShape`); set kerning and measure the gap. |
| C9 | Panel resize keeps the Line Width; piece resize keeps snap and joints | Code: `SetSizeEx` with `fast:true` and with `fast:false`; compare outline width and joints after `ToolFinished`. |
| C10 | `GetUserClick(Snap:true)` snaps to nodes and lines | Owner: two clicks near a line with Snap To Objects on; the code logs the distance to the nearest node. |
| C12 | A fifth WebView2 on the shared data folder | Code: time from the constructor to `ready` with the other four open; 2 s or less. |
| C13 | Speed | Code: a page with 2,000 shapes and 30 pieces. A 1-shape refresh takes 30 ms or less; 201 shapes give `many`; time `Pieces.PieceIds`; the `start` post with about 300 granites. |
| C14 | One undo step per change, with the same result as the dialog tool | Code: each `set` raises the undo count by 1; the quiet path and the dialog path (with Ctrl defaults) give the same tags and fills on twin shapes. |
| C15 | Echo | Code: 20 window size edits give at most 20 refreshes and no storm. |
| C16 | Odd selections (5.7) | Code: build each case and check the `kind` and that no exception is logged. |
| C17 | Order tab | Code: with a sample order id and with none, only `GetOrderAsync` is called. |
| C18 | Subscription closed | Code (test switch): every change is refused with "Locked"; the view still shows. |

---

## 8. Risks

| Risk | Guard |
|---|---|
| Reading the drawing in a CorelDRAW callback crashes CorelDRAW | Callbacks only mark dirty; reads happen on the timer; `_busy` and `_closingAt` guards. |
| Event storms on a marquee or drag | Coalescer (120 ms, max 400 ms), dedupe, `seq`, `many` view, slow checks only for the open tab. |
| Typed value lands on the wrong shape | `seq` stale guard; the focused field is never overwritten. |
| One undo step per keystroke | Changes commit on Enter, Tab, leaving the box, or a 700 ms pause (D2). |
| Size changes skip panel line width and piece snap | `fast:false` or a direct keep call (4.6, C9). |
| Clash with the toolbar workflow | Gate after round 2; re-read shared files; captions read from `ToolCatalog`; allow-list self-test catches removed ids; Fit page called directly. |
| Wrong namespace means the docker never loads | `DeepCarve.Corel.WindowDocker`; reflection check in 7.2. |
| Typing triggers CorelDRAW shortcuts | `wantReturn` + `focusStyle="noThrow"`; C3; `AcceleratorKeyPressed` fallback. |
| Large drawings are slow | No page walks on selection; per-page caches; granite and font lists sent once; node counts capped. |
| Floating cannot be forced | Solved 2026-12-07: the window is the add-on's own floating window (WindowFloat), not a docker, so it can never dock. |
| Production data | Order tab is read only; live tests use a scratch drawing; no uploads or writes without the owner's OK. |

---

## 9. Open questions for the owner (plain shop words)

1. **Steeled outline → Dusted outline.** You wrote "Steeled outline should be dusted outlines." Earlier you
   said to keep Steeled outline and add a separate Dusted outline. Which one now?
   - (a) One tool, renamed "Dusted outline", still using today's Steeled gray for now.
   - (b) One tool, renamed "Dusted outline", with its own new Dusted gray (that gray has to be made first).
   - (c) Keep both, as you said before.
   - (d) Did you also mean the panel line styles ("Steeled panel only", "Single line and steeled band"), or
     the "Steeled" face finish?
2. **Lettering role.** When you click Family name, Names and dates or Epitaph in the window, should it only
   mark the text with that role, or also switch it to your shop's font for that role?
3. **Typing in boxes.** OK if a number goes on when you press Enter or Tab, click away, or stop typing for
   about 3/4 of a second? Each change is then one Undo.
4. **Page sizes.** Which page sizes should the list start with? (Proposed: Shop proof 11 x 8.5, Letter,
   Tabloid, plus Fit page to artwork.)
5. **Letter limits.** For the later letter count: how many letters are allowed for Family name, Names and
   dates, and Epitaph? (The mockup used 12, 60 and 40 as examples.)
6. **Granite colors.** The window will show the same color groups as the Granite tab, which adds White and
   Gold & tan to the mockup. OK?
7. **Panel spacing gaps.** Should the Horizontal and Vertical gap sizes stay saved on each computer (as now),
   or be the same for the whole shop?
8. **Later items.** OK for these to come after the first version?
   - finishing just one section of a double-outline panel;
   - raised letters showing the stone's granite;
   - Contour "Keep the original";
   - letter count by role.

## Owner answers (2026-12-06)

1. Steeled outline: keep it AND add a "Dusted outline" next to it (toolbar round 2 does this).
2. Clicking a lettering role only marks the text (no font change).
3. Number boxes apply on Enter, Tab, clicking away, or after **1 second** without typing; one Undo per change.
4. Page sizes: start with the proposed list (Shop proof 11 x 8.5, Letter, Tabloid, Fit page to artwork) unless the owner says otherwise.
5. Letter count limits: **none yet**. Just count; no orange-yellow until limits are set in Settings (the setting exists, empty by default).
6. Granite color groups: match the Granite tab (owner asked to keep that grouping).
7. Horizontal / Vertical gaps: stay as they are saved today.
8. **Everything goes in version 1**: the finish lock for one section of a double outline panel, raised letters showing the stone's granite, Contour "Keep the original", and letter count split by role.
9. Names in the window must match the toolbar names exactly (Horizontal, Vertical, Space between points, Stroke to Shape, Set Grayscale, Letter Size, Contour, and so on).

## Name changes from toolbar round 3

Toolbar round 3 (2026-12-06) checked every action that is in both the window mockup and the toolbar. Most
already matched. Where the toolbar wording comes from an owner decision, the mockup
(docs\previews\selection-window.html) was changed instead, and the window must use these words:
- **Stroke to Shape** (capital S, owner, toolbar round 2): the mockup had "Stroke to shape" in the Stroke tab's
  Clean up section, the notes and the mapping table.
- **Isometric proof view** (no "…"; owner: no "…" in any caption): the Piece tab's Proof button had
  "Isometric proof view…".
- **Contour** and **Granite per piece** (no "…"): fixed in the mockup's mapping table and notes.

The toolbar was changed to the window's words (the window reads captions from `ToolCatalog`, so nothing more to
do for these):
- Shapes > Granite pieces: "Snap pieces together: On / Off" is now **Snap together: On / Off** (since
  2026-12-07 the Settings row says **Snap together** too; saved key `shapes.pieces-snap` unchanged).
- Panels > Lettering: "Split lettering into lines" is now **Split into lines** (also on the Panels tab and in
  its undo name).
- Panels tab (DeepCarve Tools docker), panel style list: "Steeled line" is now **Steeled panel only** and
  "Single line with steeled band" is now **Single line and steeled band** (saved keys `frost` and
  `single-frost` unchanged). The width box for the outer band, used only by "Single line and steeled band", is
  now **Steeled band** (was "Steeled line"; saved key `Frost` unchanged), so it is not mixed up with the
  "Steeled panel only" style.

Window job (done; checked 2026-12-07: neither file has a fallback caption "Split lettering into lines" any more, the
page reads the caption from `ToolCatalog` and the preview's mock says **Split into lines**). Was:
- `src\DeepCarveForCorel\Docker\WindowPanel.cs`: `["panels.split-lines"] = "Split lettering into lines"`.
- `ui\window\views\text.js`: `WIN.caption('panels.split-lines', 'Split lettering into lines')`.

Still different on purpose (owner decided 2026-12-07):
- Window **Edit Panel** (was Rebuild panel) runs the toolbar's **Build panel** (`panels.build`); its undo step
  is named "Edit Panel" (WindowBridge sends `undoName`). The toolbar tool also builds a new panel around
  lettering, so it keeps "Build panel".
- Window **Edit Shape** (was Open in Shape Builder) vs the DeepCarve menu entry **Shape Builder** (the menu names
  the docker, and keeps its name).
- Window **Smallest size** status word vs the toolbar's **Font Sizes** (owner's name; it edits the smallest size
  per font, it is not the same control).
