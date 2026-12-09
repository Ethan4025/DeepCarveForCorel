# DeepCarve window: edits still needed in existing files

Date: 2026-12-06. Written during phase A of the DeepCarve window build, when only NEW files could be made (the toolbar
workflow was editing the shared files). Everything below is an edit to a file that already existed. Do them after
toolbar round 2 (and round 3, if it touches the same files) is finished; re-read each file first, because line
numbers will have moved. Find places by the guid or the text quoted, not by line number.

Root for every path: `C:\Users\Ethan\Desktop\DC Desktop\DeepCarveForCorel`.

## Typed sizes (2026-12-07): one rule, done

Owner (Q4 / B36): every length or size box takes whole numbers and decimals only (12, 1.5, .5, 1.5"); no fractions,
feet, cm or mm; anything else gets "Type a number like 1.5." Done: `WindowUnits.TryParse` now reads through
`Tools\LengthText.cs` (percent, degree and point boxes keep their mark: 90 %, 12°, 12 pt); the page loads
`ui\common\length.js` (DCLength) for the arrow-key nudge and the preview's mock host. Where 3.2 and the
WindowUnits self-tests below list `1 1/2`, `1-1/2`, `3 in`, `38.1 mm` or comma decimals, those are now refused
(WindowSelfTest.Units checks it). Nothing left to do here.

## Owner answers Q6 and Q7 (2026-12-07): done

- **Q6 (W5), remembered choices always changeable:** contour size, corner, Include holes, Keep the original, the two
  panel spacing gaps, the panel margins and Snap together can be changed with a locked-layer shape picked. Only the
  this-PC ones (contour and gaps) can also be changed while DeepCarve is Locked; the panel margins and Snap together
  are whole-shop settings and still need the subscription, as on the Settings docker (fix after review). Host:
  `WindowAllow.AnyTime` and `WindowAllow.ThisPcOnly` (self-tested) and `WindowBridge.AnyTime` / `ThisPcOnly` (busy and
  stale checks stay). The host also skips its open-drawing check for these, but with no drawing open the window shows
  no tabs, so that case is not reached. Page: `ui\window\window.js` ANYTIME and THISPC (same lists, page names) in
  `WIN.edit`; their controls are marked `.pc-free` and stay clear and clickable under `.body.locked` (`window.css`);
  a whole row is marked only when every control in it is one of these, so the Space across / Space down buttons
  beside the gaps stay grayed. `ui.js` seg and the contour corner button now carry `data-field`.
- **Q7 (W19), kerning:** the tip and the refusal both say "Text tool" (`views\text.js`; WindowPanel.cs already did).
- **Names (owner decided 2026-12-07, bugs batch):** the panel's Size tab button is **Edit Panel** (was Rebuild panel;
  `views\panel.js`; `WindowBridge` `panels.build` sends `undoName` "Edit Panel", so the Ctrl+Z step and the "old panel
  lines" question say Edit Panel; the toolbar keeps Build panel). The piece's Size tab button is **Edit Shape** (was
  Open in Shape Builder; `views\piece.js`; the menu keeps Shape Builder). The Settings row is **Snap together**
  (`PiecesTools.cs`, `ui\settings-layout.js`; key `shapes.pieces-snap` kept). The letter count already used
  "Names and dates" (`WindowCounts.Labels`). To try in CorelDRAW: Edit Panel, then Edit > Undo says "Undo Edit Panel".
- **Bugs batch fixes, to try in CorelDRAW (2026-12-07):** (1) Shape Builder face links: draw on a face page, wait for
  the link, Edit > Undo, Edit > Redo (it must still be there), then draw something new and check it links about a
  second later; do it twice, and check the log has no "the Edit menu Undo check is off". (2) Hide effects: hide effects
  in drawing A, copy an object, paste it into drawing B (already in front), open the Effects menu: it says Show effects.
  Hide in A, Ctrl+Z, open the menu: it should say Hide effects (only if CorelDRAW raises a shape event on that Undo;
  if not, the first click sets it right, as before). (3) Set Grayscale on a stone whose face pages were deleted:
  the end view turns gray too.
- **Review fixes (2026-12-07, code only), to try in CorelDRAW:** (1) `WindowWatch.Tick` stops the timer when the
  window is hidden, closed for good (`WindowFloat.Ended`) or has no page, before any CorelDRAW read (the miss is kept
  and comes when the window is shown; it used to poll once a second). (2) Shown again by itself (CorelDRAW restored
  after a minimize or Show desktop) is `WindowWatch.ShownAgain`, not forced, so the Text tool guard holds;
  `WindowFloat.Open` forces the catch-up (`WindowWatch.Shown`, forced only when a refresh is owed). Try: Text tool,
  type in a name, minimize CorelDRAW, restore it, keep typing (no disturbance). (3) `WindowBridge.Call` marks
  `ToolCatalog.BeginActive` for changes, after the busy checks, so face links (`SbLinks.ToolAtWork`) and Place
  inscription wait during Edit Panel's question or Space across / down clicks. (4) Place inscription refuses with
  `BusyWords` while `ToolKit.Running || ToolCatalog.Active`. (5) The order autosave's in-loop text-edit stop retries
  in 30 s. (6) `docs\previews\settings-view.html` loads the same scripts as `ui\settings.html`.
- To try in CorelDRAW: pick a shape on a locked layer, open Lines > Contour, tick Include holes (it changes, the
  drawing does not); on that same shape the Space across / Space down buttons on the Spacing tab are grayed and the
  gap boxes are not; while the window shows Locked, change a gap on the Spacing tab (it changes) and a panel margin
  (it is refused with "Locked").

## Float only (2026-12-07): the window is no longer a docker

Owner: "for the popout window I do not want it to be able to be docked. It should just float." CorelDRAW 2026's UI
config cannot make a docker float-only (no float/dock attribute on `dockerData`; `FrameWork` only has
Show/Hide/Add/RemoveDocker and IsDockerVisible; the Shape Builder's own attempt to float its docker by code is
untested), so the docker was replaced. Sections 0, 2, 3, 4 and 16 below describe the docker as first built; where
they differ, this section wins.

- **New** `Docker\WindowFloat.cs`: a WPF tool window titled "DeepCarve" holding the same `WindowDocker` page. Owner
  = CorelDRAW's main window (`ToolKit.MainWindow`, its root): above CorelDRAW only, hidden when CorelDRAW is
  minimized, closed by Windows when CorelDRAW closes (then the page unhooks and lets its browser go,
  `WindowDocker.LetGo`). Not in the taskbar, resizable (min 280 x 280), `ShowActivated = false`. The X and Alt+F4
  only hide it. Place and size: `window.place` ("x,y,width,height" in screen pixels, saved at the end of a move or
  resize and on hide), put back only when its title bar is mostly on a screen's work area, else near CorelDRAW's
  right side. Open state: `window.open` (set only by the user's show/hide); the first DeepCarve Tools toolbar to load
  opens it again 3 s after start-up (`WindowFloat.RestoreOnce`, from `WindowToggle`). While CorelDRAW's main window
  is disabled (any dialog) it is disabled too (500 ms check, only while shown). Both keys are this PC only
  (`Tools\Window\WindowSettings.cs`).
- `WindowDocker`: keeps its name and everything it did (WindowWatch hooks and unhooks, the page's focus report and
  `HasKeyboard`, `Spy` for WindowLiveTest, the browser start-up on first show, `_newest`). `Show/Hide/Toggle/IsShown`
  now go to WindowFloat; `IsShown` and `ShownNow` no longer ask CorelDRAW. `DockerGuid` and `HostItemGuid` are gone;
  `OldDockerGuid` names the old docker for the clean-up.
- `Addon\AppUI.xslt`: the docker `0d2ce4a1-…` and its wpfhost `f6e2b6b0-…` are removed; empty templates drop any copy of
  them, any `dockerData`/`container` reference to the old docker and a `selectedView` of it. `dde56d14-…` (Window >
  Dockers > DeepCarve) and `207edabc-…` (Show DeepCarve window) are now
  `check="*Bind(DataSource=DeepCarveMenuDS;Path=WindowShown)" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Window)"`.
  They need the add-on loaded (the DeepCarve Tools toolbar loads it at start-up); before, `*Docker()` loaded it.
- `Workspace\DeepCarveMenu.cs`: `DeepCarveMenuSource.Window()` (toggle) and `WindowShown`; the factory keeps CorelDRAW's
  data source proxy and calls `UpdateListeners("WindowShown")` when the window shows or hides, so the check mark follows.
- `Addon\UserUI.xslt`: drops a recorded place of the old docker (workspaces it is applied to).
- `tools\make-workspace.ps1` step 2h (after 2g): takes the old docker out of the workspace layout (its `dockerData`
  references, `container` state, a group's `selectedView`) and drops copies of its definitions and of buttons that
  still show it. Idempotent. Tried on a temp copy of this PC's DeepCarve.cdws (the real file was not changed): the old
  docker was the open tab of a floating group; afterwards none was left, the file was well-formed and a second run
  changed nothing. **The shop's workspaces still need `make-workspace.ps1 -Update` once** (with CorelDRAW closed).
- `tools\check-build.ps1`: the window and docker checks now expect no docker for the window and the two bound entries;
  the workspace sample has the old docker (floating group's open tab, state, definition copies) and must lose it, keep
  DeepCarve Orders, and not change on a second run. `WindowSelfTest` "floating place" checks the place parsing and the
  on-screen rule.
- Every caller of `WindowDocker`, checked by search: `WindowBridge` (Handle/Call/Panel take the page: unchanged),
  `WindowWatch.Target` (the newest page: unchanged), `WindowToggle` (IsShown/Toggle/VisibleChanged: now WindowFloat),
  `ArrangeTools` Edit artboard (`WindowDocker.Show()`), `DeepCarveCommands` "window"/"window-show"
  (`Toggle`/`Show`), `DeepCarveMenu` (new `Window`/`WindowShown`), `WindowPanel` (`OrdersDockerGuid`: unchanged),
  `WindowLiveTest` (`new WindowDocker(app)` with `Spy`, never shown: unchanged), `tools\check-build.ps1` (constants).
- Still for the owner in CorelDRAW (code only tonight): the window shows from all four places and never docks; the
  check marks follow it (C4); C3 (typing in its boxes must not trigger CorelDRAW shortcuts: the boxes are in WebView2's
  own window, so CorelDRAW should not see the keys, but check); a CorelDRAW dialog grays it; it comes back at the
  same place after a restart (C2); on two screens, unplug one and see it come back on the other.
- Fixes after review (same night):
  - make-workspace.ps1 step 2h and UserUI.xslt: a docker group (`viewHost`) that held only the old docker is taken
    out; when it was the only thing in a floating frame, the whole `<frame guid=…>` goes, with its `<frame guidRef=…>`
    place and the `container` state of its parts. An empty group docked at the side is taken out by itself (its
    `dockHost` stays). Only groups that held the old docker are touched, so a second run changes nothing. check-build
    has a third sample, "lone", for both cases.
  - WindowFloat: min width 280 (build plan C2), a remembered size bigger than the screen is made to fit its work area
    (`FitPlace`, self-tested); a close while CorelDRAW's window is gone or hidden (CorelDRAW closing) does not write
    `window.open = false`; once the window is destroyed (`WM_DESTROY` / Closed, `WindowFloat.Ended`) nothing raises
    `VisibleChanged` or calls the menu proxies' `UpdateListeners`, and it is not opened again.
  - Known: while CorelDRAW is minimized the toolbar button and check marks show Off (Windows hides owned windows);
    `window.open` is not changed. It reopens at start-up only when the DeepCarve Tools toolbar loads (help says so).
  - More owner checks: Ctrl+Z typed while the window has the keyboard no longer reaches CorelDRAW (it did in the
    docker): check it in C3. Close CorelDRAW with the window showing and see it come back at the next start. If a
    workspace had the old window floating alone, run `-Update` and check no empty floating frame shows.
  - Old build outputs (`dist\DeepCarve\AppUI.xslt`, `src\DeepCarveForCorel\bin\Release\AppUI.xslt`,
    `src\DeepCarveFiles\bin\Release\AppUI.xslt`) still declare the old docker: rebuild before any package is made.

## 0. GUIDs chosen for the window (already in `Docker\WindowDocker.cs`)

| What | GUID | Where it is used |
|---|---|---|
| dockerData (the docker itself) | `0d2ce4a1-6397-4478-ae11-28ffb30b99b1` | `WindowDocker.DockerGuid`, `*Docker('…')` checks |
| wpfhost item (holds `WindowDocker`) | `f6e2b6b0-a3bc-487d-8a3e-e3fbefdfa9d5` | `WindowDocker.HostItemGuid`, the dockerData container |
| checkButton for Window > Dockers | `dde56d14-1179-499c-aaa8-72564f297c9c` | `WindowDocker.CheckButtonGuid`, UserUI.xslt, make-workspace.ps1 |
| checkButton for the DeepCarve menu ("Show DeepCarve window") | `207edabc-a32e-4c6c-ab8b-3c127afd60ff` | AppUI.xslt menu only |

The main docker keeps guid `e6ab395f-e56f-403b-a33b-770406ce73fb` (`WindowDocker.OrdersDockerGuid`); only its caption
changes to "DeepCarve Orders".

## 1. Build check (no edit needed to compile)

`tools\check-build.ps1` compiles `src\DeepCarveForCorel\**\*.cs` with a wildcard, so every new file of this phase is
already compiled. Checked: `tools\check-build.ps1 -Name win` prints `check build OK` and `self-tests OK`.
`WindowSelfTest` was run by hand through reflection and passes; it is not in the script's list yet (item 6).

## 2. `src\DeepCarveForCorel\Addon\AppUI.xslt`

In `<xsl:template match="uiConfig/items">`, after the DeepCarve Tools checkButton (`e93b6d20-…`), add:

```xml
      <!-- The WPF control hosted in the DeepCarve window docker (Docker\WindowDocker.cs) -->
      <itemData guid="f6e2b6b0-a3bc-487d-8a3e-e3fbefdfa9d5"
                type="wpfhost"
                hostedType="Addons\DeepCarve\DeepCarve.dll,DeepCarve.Corel.WindowDocker"
                enable="true"/>

      <!-- Button that shows/hides the DeepCarve window (Window > Dockers) -->
      <itemData guid="dde56d14-1179-499c-aaa8-72564f297c9c" noBmpOnMenu="true"
                type="checkButton"
                check="*Docker('0d2ce4a1-6397-4478-ae11-28ffb30b99b1')"
                dynamicCategory="2cc24a3e-fe24-4708-9a74-9c75406eebcd"
                userCaption="DeepCarve"
                enable="true"/>
```

Next to the other DeepCarve-menu items (`b236255b-…` "Show DeepCarve docker", `8df92c8d-…`), add:

```xml
      <itemData guid="207edabc-a32e-4c6c-ab8b-3c127afd60ff" noBmpOnMenu="true" type="checkButton"
                check="*Docker('0d2ce4a1-6397-4478-ae11-28ffb30b99b1')"
                userCaption="Show DeepCarve window" enable="true"/>
```

In the DeepCarve menu (`commandBarData guid="2c9cb03a-…"`, the `<menu>` written once), add
`<item guidRef="207edabc-a32e-4c6c-ab8b-3c127afd60ff"/>` right after `<item guidRef="8df92c8d-8363-4639-9994-454a615f9f18"/>`.

In the menu template for existing menus (`match="uiConfig/commandBars/commandBarData[@guid='2c9cb03a-…']/menu"`), add
an insert-once rule like the Paint one:

```xml
      <xsl:variable name="hasWindow" select="boolean(item[@guidRef='207edabc-a32e-4c6c-ab8b-3c127afd60ff'])"/>
      ...inside the for-each, after the existing xsl:if blocks:
        <xsl:if test="not($hasWindow) and self::item[@guidRef='8df92c8d-8363-4639-9994-454a615f9f18']">
          <item guidRef="207edabc-a32e-4c6c-ab8b-3c127afd60ff"/>
        </xsl:if>
      ...after the for-each (no "Show DeepCarve Tools docker" entry to follow):
      <xsl:if test="not($hasWindow) and not(item[@guidRef='8df92c8d-8363-4639-9994-454a615f9f18'])">
        <item guidRef="207edabc-a32e-4c6c-ab8b-3c127afd60ff"/>
      </xsl:if>
```

In `<xsl:template match="uiConfig/dockers">`, add:

```xml
      <!-- The DeepCarve window: what is selected, as tabs (Docker\WindowDocker.cs). Opens docked; the user drags it out
           to float it and CorelDRAW remembers the place. -->
      <dockerData guid="0d2ce4a1-6397-4478-ae11-28ffb30b99b1"
                  userCaption="DeepCarve"
                  wantReturn="true"
                  focusStyle="noThrow">
        <container>
          <item dock="fill" margin="0,0,0,0" guidRef="f6e2b6b0-a3bc-487d-8a3e-e3fbefdfa9d5"/>
        </container>
      </dockerData>
```

Rename the main docker to "DeepCarve Orders" (guid `e6ab395f-…` stays):
- checkButton `fe84c719-…`: `userCaption="DeepCarve"` -> `userCaption="DeepCarve Orders"`.
- menu item `b236255b-…`: `userCaption="Show DeepCarve docker"` -> `userCaption="Show DeepCarve Orders docker"`.
- dockerData `e6ab395f-…`: `userCaption="DeepCarve"` -> `userCaption="DeepCarve Orders"`.
- Header comment: "defines the five dockers (DeepCarve Orders, DeepCarve, DeepCarve Tools, Shape Builder, DeepCarve
  Settings)"; the "Button that shows/hides the DeepCarve docker" comment says "DeepCarve Orders docker".

**Edit artboard** (toolbar round 2 or 3): point its action at the window. If it is an itemData with
`onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=EditArtboard)"`, add to `Workspace\DeepCarveMenu.cs`'s data source a
command that calls `DeepCarve.Corel.WindowDocker.Show();`. If it is a ToolDef (e.g. in `Tools\Arrange\ArrangeTools.cs`,
where the comment says "Edit artboard comes here once that window is built"), use
`Run = a => WindowDocker.Show()`. Either way it only shows the window (never toggles it off).

## 3. `src\DeepCarveForCorel\Addon\UserUI.xslt`

In the Dockers-menu template (`commandBarData[@guid='3eaa9bbe-…']/menu`), after the last `xsl:if`, add:

```xml
      <xsl:if test="not(./item[@guidRef='dde56d14-1179-499c-aaa8-72564f297c9c'])">
        <item guidRef="dde56d14-1179-499c-aaa8-72564f297c9c"/>
      </xsl:if>
```

Header comment: adds "DeepCarve Orders", "DeepCarve", "DeepCarve Tools", "DeepCarve Shape Builder" and "DeepCarve
Settings" to Window > Dockers.

## 4. `tools\make-workspace.ps1`

- `$dockerItems = @(…)`: add `'dde56d14-1179-499c-aaa8-72564f297c9c'` at the end.
- Words: every user-facing "DeepCarve docker" -> "DeepCarve Orders docker" (the note "DeepCarve docker entries added
  to Window > Dockers" is about all DeepCarve dockers, so it can stay "DeepCarve docker entries").
- `-Update`: if test C1 shows the new caption does not reach an existing workspace, patch `userCaption="DeepCarve"` on
  the `e6ab395f-…` dockerData and the `fe84c719-…` item to "DeepCarve Orders" there.
- C2b (read-only look): see whether DeepCarve.cdws can give the new docker a floating start place.

## 5. `src\DeepCarveForCorel\Workspace\ToolsToolbarHost.cs` (the on/off button)

Right after the cog line
(`bar.Children.Add(IconButton(CogGlyph, "DeepCarve Settings: …", () => DeepCarveCommands.Run("settings")));`), add:

```csharp
                bar.Children.Add(WindowToggle.Make());   // the DeepCarve window on/off (Docker\WindowToggle.cs)
```

`WindowToggle` (namespace `DeepCarve.Corel`) is a 30 x 32 ToggleButton with a small window picture, pressed while the
window shows, tooltip "DeepCarve window: On. Click to hide." / "DeepCarve window: Off. Click to show.", following
`WindowDocker.VisibleChanged` plus a 1 s `IsDockerVisible` check while the toolbar is loaded. If the toolbar's own
look should be used instead, copy `IconButton`/`Glyph` into a ToggleButton there and call `WindowDocker.Toggle()` /
`WindowDocker.IsShown()`.

## 6. `tools\check-build.ps1`

- Self-test list (the `foreach ($n in 'PiecesGeometry', … ,'EngravingTypes')` line inside `$selfTest`): add
  `'WindowSelfTest'` at the end. It checks classification, footer words, number parsing, anchors, keep proportions,
  styles, presets, the coalescer (fake clock), the stale guard, the allow-list, message shapes, status words, letter
  count by role, contour, settings, the page's field names, and that every tool id the window runs exists and is not
  hidden.
- File checks of build plan 7.2 (print problems, never fail), after `Invoke-SelfTests`:

```powershell
# DeepCarve window file checks (print only)
try {
  $app = [xml](Get-Content (Join-Path $src 'Addon\AppUI.xslt') -Raw)
  $usr = [xml](Get-Content (Join-Path $src 'Addon\UserUI.xslt') -Raw)
  $appText = Get-Content (Join-Path $src 'Addon\AppUI.xslt') -Raw
  if ($appText -notmatch 'dockerData guid="0d2ce4a1-6397-4478-ae11-28ffb30b99b1"\s+userCaption="DeepCarve"') { 'window check: the DeepCarve window dockerData is missing or not captioned "DeepCarve"' }
  if ($appText -notmatch 'dockerData guid="e6ab395f-e56f-403b-a33b-770406ce73fb"\s+userCaption="DeepCarve Orders"') { 'window check: the main docker is not captioned "DeepCarve Orders"' }
  if ((Get-Content (Join-Path $src 'Addon\UserUI.xslt') -Raw) -notmatch 'dde56d14-1179-499c-aaa8-72564f297c9c') { 'window check: Window > Dockers has no DeepCarve window entry (UserUI.xslt)' }
  if ((Get-Content (Join-Path $root 'tools\make-workspace.ps1') -Raw) -notmatch 'dde56d14-1179-499c-aaa8-72564f297c9c') { 'window check: make-workspace.ps1 $dockerItems has no DeepCarve window entry' }
  $guids = [regex]::Matches($appText, 'guid="([0-9a-f-]{36})"') | ForEach-Object { $_.Groups[1].Value }
  $dupes = $guids | Group-Object | Where-Object Count -gt 1
  if ($dupes) { 'window check: GUIDs used twice in AppUI.xslt: ' + (($dupes | ForEach-Object Name) -join ', ') }
  $asm = [Reflection.Assembly]::LoadFile((Join-Path $dir 'bin\Debug\net48\DeepCarve.dll'))
  foreach ($m in [regex]::Matches($appText, 'hostedType="[^,]+,([^"]+)"')) { if (-not $asm.GetType($m.Groups[1].Value)) { 'window check: hostedType class not found: ' + $m.Groups[1].Value } }
  $ui = Get-ChildItem (Join-Path $root 'ui') -Recurse -Include *.js,*.html,*.md | Select-String -Pattern 'selection window' -SimpleMatch
  foreach ($hit in $ui) { 'window check: "selection window" in ' + $hit.Path + ':' + $hit.LineNumber }
} catch { 'window check not run: ' + $_.Exception.Message }
```

  (Loading the DLL in the build process locks it; run this block in the same separate PowerShell as the self-tests,
  or use `[Reflection.Assembly]::Load([IO.File]::ReadAllBytes(...))`.)

## 7. `src\DeepCarveForCorel\Tools\ToolCatalog.cs`

At the end of the `Add(...)` list in `Load()` (after `Add("storage", …)`), add:

```csharp
            Add("window", WindowTools.Tools, WindowTools.Settings);
```

This lists the settings `window.page-presets` (text), `lettering.limit-family`, `lettering.limit-names`,
`lettering.limit-epitaph` (0 = no limit, the default) on the Settings docker, and the hidden tool `dev.window-tests`
(`Tools\Window\WindowTools.cs`, which runs the checks in `Tools\Window\WindowLiveTest.cs`; no group like `lines.bolder`). Until this line is in, the window still works: it
reads these keys with their defaults.

## 8. `src\DeepCarveForCorel\Tools\DocumentEvents.cs` (Property Bar edits refresh the window)

Add two events and hook them like `ShapeMove` / `ShapeTransform`:

```csharp
        /// <summary>A shape's fill, outline, text or other property changed (also from CorelDRAW's Property Bar).</summary>
        public static event Action<Document, Shape, cdrShapeChangeScope> ShapeChanged;
        /// <summary>A page changed (its size or orientation).</summary>
        public static event Action<Document, Page> PageChanged;
```

In `Hooked` add `public DIVGDocumentEvents_ShapeChangeEventHandler Change; public DIVGDocumentEvents_PageChangeEventHandler Page;`,
in the hook code `hk.Change = (s, scope) => …raise ShapeChanged…; hk.Page = p => …raise PageChanged…;
d.ShapeChange += hk.Change; d.PageChange += hk.Page;` and unhook both in the same place `ShapeMove` is unhooked.
Then in `Docker\WindowWatch.cs`: replace the two `WindowDocHooks.…` subscriptions and `WindowDocHooks.Start()` with
`DocumentEvents.ShapeChanged += (d, s, scope) => Mark(true); DocumentEvents.PageChanged += (d, p) => Mark(true);`
and delete the `WindowDocHooks` class (its own hooks were the stand-in).

## 9. `src\DeepCarveForCorel\Tools\ToolKit.cs` (no refresh while a tool runs)

Add `public static bool Running { get; private set; }` and set it around `work(doc)` in `Run(string, Action<Document>, bool)`:
`Running = true;` before `work(doc);` and `Running = false;` first thing in the `finally`. Then in
`Docker\WindowWatch.cs`, `WindowHooks.ToolRunning` becomes `ToolKit.Running || !app.EventsEnabled || app.Optimization`.

## 10. `src\DeepCarveForCorel\Workspace\DeepCarveCommands.cs`

In `Run(string name)`, next to the `"docker"` case, add (for a toolbar or menu command that toggles the window):

```csharp
                if (name == "window") { WindowDocker.Toggle(); return; }
                if (name == "window-show") { WindowDocker.Show(); return; }
```

## 11. No-dialog tool variants (optional move, no behavior change)

The window's no-dialog versions live in `Tools\Window\WindowQuiet.cs` for now, built from the same functions the
dialog tools use. When the toolbar work is done they can move next to their tools (and the dialog path can call them):

| WindowQuiet function | Move to | Built from |
|---|---|---|
| `SetPieceType`, `SetThickness` | `Tools\Pieces\PieceRoles.cs` as `SetQuiet(ShapeRange, role, thickness)` | `PieceRoles.Set`, `CanHaveRole` |
| `SetEngravingType`, `SetRaisedGranite`, `RaisedGranite`, `StoneUnder`, `Stones` | `Tools\Engraving\EngravingTools.cs` as `SetTypeQuiet` | `EngravingTypes.Set` + `ApplyLook`, `EngravingOutline.Build`; raised letters take the stone's granite |
| `SetPanelKind` | `Tools\Panels\PanelsKind.cs` as `SetKindQuiet` | SetTag `PanelUnit.KindTag` + `PanelsModel.KeepWidth` |
| `ApplyFontSet` | `Tools\Lettering\LetteringTools.cs` as `ApplyFontSetQuiet` | `LetteringRoles.Guess` + `Apply(lines, set, keep:true)` |
| `TagRole` | none (uses `LetteringRoles.Tag`) | owner: a role click only marks the text |
| `Contour` (with Keep the original) | `Tools\Lines\LinesTools.cs`: let the Ctrl path of Contour also read `lines.contour-keep` | `LinesGeometry.Offset` |
| `PanelFinish` (finish lock) | `Tools\Fills\FillsActions.cs` | `FillsActions.SetFinish` on the panel, its rings, or the picked section |
| `WindowPageCache` letter count by role | `Tools\Lettering\LetteringCount.cs` as `CountByRole(page)` | `CountWords` + role tag (untagged lines: the font-set guess) |

Not moved 2026-12-07 (wintodo): optional and invisible to the shop, and it would rewrite parts of seven shared tool
files that other overnight batches were changing the same night. Do it on a quiet day, one row at a time.

## 12. Help: `ui\help\index.json`

Add an article entry (group "Design tools", next to the other tool articles):

```json
    { "id": "deepcarve-window", "title": "The DeepCarve window", "group": "Design tools", "file": "deepcarve-window.md",
      "summary": "The window that shows and changes what is selected: granite pieces, lettering, panels, lines, the page and the order.",
      "keywords": "deepcarve window selected selection properties size position width height rotate flip granite finish piece type thickness snap font style letter size cut paint spacing kerning role letter count panel margin contour nodes stroke page size order toggle float dock" },
```

`WindowPanel` "help" opens `help/deepcarve-window` in the DeepCarve Tools docker.

## 13. Wording sweep: "DeepCarve docker" -> "DeepCarve Orders docker"

Last, with grep, in user-facing text only: `ui\index.html`, `ui\app.js`, `ui\settings.js`, `ui\help\*.md`,
`ui\tools\fills.js`, `ui\shapebuilder*`, `Tools\Plot\PlotTools.cs` (e.g. plot.proof's tip "in the DeepCarve docker"),
`Tools\SubscriptionLock.cs`, `Proofs\*.cs`, `ShapeBuilder\Sb*.cs`, `src\DeepCarveSetup\Program.cs`,
`src\DeepCarveFiles\Program.cs`, `tools\make-workspace.ps1`. Done when grep finds no user-facing "DeepCarve docker"
without "Orders". Never write "selection window" anywhere the user can see it.
**Swept again 2026-12-07 (wintodo):** the last three fixed: the Shape Builder's cog note and tooltip now say the
DeepCarve Settings docker (that is where `ToolsDocker.OpenSettings` opens them; `ui\shapebuilder\sb-host.js`,
`ui\shapebuilder.html`) and the price error says "Open the DeepCarve Orders docker to check the sign-in"
(`ShapeBuilder\SbPricing.cs`). Left on purpose: "a DeepCarve docker" (any of them) in getting-started.md and
tips.md, code comments, dated change log entries, and make-workspace.ps1's "DeepCarve docker entries" note.

## 14. Dev notes (`ui\index.html`, the `devView` section) and `docs\Later.md`

- Dev notes: add a changelog paragraph at the top of the dated entries, in the same form as the 2026-12-03 one:
  `<p><strong>2026-12-0x — The DeepCarve window</strong><br/>Added: a DeepCarve window docker that shows what is
  selected (granite piece, lettering, panel, lines and shapes, the page and order when nothing is selected, size and
  position for mixed selections) and changes it with no Apply buttons, one Undo per change; an on/off button on the
  DeepCarve Tools toolbar; Window &gt; Dockers &gt; DeepCarve. Changed: the main docker is now "DeepCarve Orders".<br/>
  Touches: <code>Tabs</code>, <code>Form</code>, <code>Button</code> (navy), <code>StatusPill</code>, <code>Tooltip</code>.</p>`
- `docs\Later.md` item 7 ("Selection window, owner's mockup changes"): rename to "DeepCarve window" and mark what is
  built; what is still open is the owner's walk-through against the round-5 mockup and the CorelDRAW checks C1-C18.

## 15. Notes for the page (ui\window\, the other part of this build)

The host follows the page's names (`Tools\Window\WindowContract.cs` maps them), so the page needs no change for:
`piece.width/height`, `page.fit`, `size.flip` ("h"/"v"), `stroke.width/color`, `nodes.type/edit`, `reduce.tolerance`,
`gaps.across/down`, `panel.margin.*`, `panel.lines.*` (Style as its words), `panel.sectionFinish`,
`text.raisedGranite`, remember keys `panel-lock` and `open-groups`, the lines tab ids (stroke, contour, nodes, size),
`win.start` on `listsChanged` (`win.lists` also works), `fills.paint {key}`, `panels.space {dir, gap as typed}`, `panels.build {}` (the saved
panel options are added), and `fills.finish` on a panel (whole panel, its lines and sections). Each view carries
`selKey`; the host's stale guard refuses an edit when it was typed for other shapes than the newest view shows, or
than are selected right now (a click on another shape that the window has not refreshed for yet).

## 16. CorelDRAW checks still to run (build plan 7.3)

Code checks run from Settings > Shop > CorelDRAW > **DeepCarve window checks** (Run), a row shown only while the Shape
Builder admin switch is on (Settings > Stones > Shape Builder > Admin switch on this PC); the hidden tool
`dev.window-tests` runs the same checks but cannot be started from a menu. They use a scratch drawing, closed without
saving, and write PASS/FAIL lines to the DeepCarve log: kinds (C16 part), one-shape speed and view size (C13 part), one
Undo per size change (C14 part), text width stays text (C8 part), the stale guard, the real start message and each
view and slow check (every key, no NaN), real "call" messages through WindowBridge (subscription closed (C18 part), a
stale view, a locked layer: each refused, nothing changed), 201 shapes give "many" in 50 ms or less, and text
alignment (added 2026-12-07: Left, Center, Right, Full justify and Force justify on artistic and paragraph text
together, the view shows the current one and none when the texts differ, one Undo, an unknown value refused, and
the subscription-closed, stale, busy and locked-layer refusals for `text.align`; the locked-layer one selects the text
while the layer can still be edited, then locks it, and stops unless one text is selected). Not yet run in CorelDRAW: the owner
should run the checks once and look for the "text alignment" lines; Full and Force justify on one-line artistic text
change nothing you can see (CorelDRAW justifies lines against the longest line). Still by hand or still to write: C1 (rename reaches existing
workspaces), C2/C2b (floating width and place), C3 (typing in boxes must not trigger CorelDRAW shortcuts; if it does,
handle WebView2 key events while a field has focus), C4 (toggle within 1 s after the docker's X), C5 (node and
character picks raise SelectionChange), C6 (ShapeChange scopes), C7 (style names for 9-, 2- and 1-style fonts), C9
(panel resize keeps Line Width with `fast:false`), C10 (Space between points snapping), C12 (fifth WebView2 start time,
logged as "window: started in N ms"), C15 (echo), C17 (Order tab calls only GetOrderAsync, and only when signed in),
C18 (subscription closed: every change refused with "Locked").

## 17. Follow-ups from the code review (2026-12-06)

Fixed in the new files already (nothing to do): live stale guard (`WindowSeqBook.StaleLive` + `WindowRead.ShapesKey`),
events in the 150 ms echo time are delayed instead of dropped, one window change at a time ("Wait: DeepCarve is
busy"), locked shape/layer check for every change to the selection (also above 200 shapes), Contour skips locked
parts, a 400-read budget for groups of groups, Set Grayscale state cached per drawing, catch-up poll when the window
is shown without IsVisibleChanged. Still needing shared files:

- **`tools\check-build.ps1`** (with item 6): after `Invoke-SelfTests`, check the page's script syntax (print only):

  ```powershell
  # DeepCarve window page: script syntax (print only)
  $node = Get-Command node -ErrorAction SilentlyContinue
  if ($node) {
    $ui = Join-Path $PSScriptRoot '..\ui\window'
    $bad = @(Get-ChildItem $ui -Recurse -Filter *.js | ForEach-Object { & $node.Source --check $_.FullName 2>&1 | Out-Null; if ($LASTEXITCODE) { $_.Name } })
    if ($bad.Count) { 'window page: syntax problem in ' + ($bad -join ', ') } else { 'window page OK' }
  }
  ```

- **"A tool is active" flag** (with item 9): `ToolKit.Running` covers only `work(doc)`. Tools that first wait for clicks
  (`Document.GetUserClick`: Space between points, Mirror copy) or show a WPF dialog pump messages before `ToolKit.Run`,
  and the window's 30 ms timer can then read the drawing mid-tool. In `Tools\ToolCatalog.cs`, add
  `public static bool Active { get; private set; }` and set it around the whole `Run(id, args)` body (and around
  `IToolPanel.Handle` in `Docker\ToolsDocker.cs`'s call handler) with try/finally, nested-safe (a depth counter). Then
  `WindowHooks.ToolRunning` in `Docker\WindowWatch.cs` becomes
  `ToolKit.Running || ToolCatalog.Active || !app.EventsEnabled || app.Optimization`.

- **C3 keyboard fallback** (only if check C3 fails): the page's `{type:"focus", on, field}` message and
  `WindowDocker.FocusField` were removed as unused 2026-12-06 (TechDebtReview W10); put them back first (fields.js,
  ui.js select, WindowBridge, WindowDocker) so the host knows the focused box. In
  `WindowDocker.StartAsync`, hook `_web.CoreWebView2Controller`'s `AcceleratorKeyPressed` (via the WPF control's
  `CoreWebView2` controller) and, while `FocusField != null`, leave digits, Delete, Backspace, arrows and Ctrl+Z to the
  page (`e.Handled = false`, `IsBrowserAcceleratorKeyEnabled` on). New file only; listed here because it waits on the
  owner's C3 result. (Still waiting on C3, 2026-12-07.)

- **Open in Settings** (optional): the window's `{type:"openSettings", section}` handler was removed as unused
  2026-12-06 (TechDebtReview W10); add it back in WindowBridge (and bridge.js) along with the link.
  If the owner wants it, add an "Open in Settings" link to the margin ? popover (`ui\window\help.js` TEXT.margin,
  section "panels") and the letter count ? (section "lettering"). New-file edit; no shared file needed.
  (Not built 2026-12-07: it waits for the owner to say he wants the links.)

- **Order status words in the window** (2026-12-07, sitebuild): the order list now shows each signed-in order's own
  DeepCarve status in plain words (`DeepCarveMapper.SiteStatus`: Revise, Design uploaded, Confirmed, Production, Ready
  to Ship, Ready to Deliver, Delivered). The window's Order tab still shows `OrderSummary.DeepCarveStatus` as DeepCarve
  writes it (`Docker\WindowOrder.cs`, `State = o.DeepCarveStatus ?? o.Status`), so "DesignUploaded" shows run together
  there, and `WindowStatus.ClassOf` may not know the words. To do: use `o.Status` (or `SiteStatus`) there and give
  `WindowStatus` the same colors as `ui\app.css` (Revise amber, Design uploaded blue, Confirmed navy, the production
  stages teal, Delivered green). Not done in this batch: the window is another batch's files.
  **Done 2026-12-07 (wintodo):** `WindowOrder` keeps `o.Status` (already `SiteStatus`, Draft when none) and sends
  `WindowStatus.Order(state)`: the list's words with classes `warn` (Revise), `blue` (Design uploaded), `navy`
  (Confirmed), `teal` (Production, Ready to Ship, Ready to Deliver), `ok` (Delivered), gray for Draft or a word
  DeepCarve adds later (`WindowStatus.OrderWords`, kept apart from the page's own `Words`). Page: `status.js` knows the
  three new classes, `window.css` colors those three exactly like `ui\app.css` (Revise and Delivered use the window's
  own `warn` #9a5b00 and `ok` #1f7a46, close to but not the order list's #b45309 and #15803d); `mock.js` shows Design
  uploaded. Self-tested
  (WindowSelfTest Status). Help: deepcarve-window.md, Order tab. To see in CorelDRAW: a signed-in order's Order tab.
- **DeepCarve window checks and Admin** (2026-12-07, sitebuild review): Settings > Shop > CorelDRAW > DeepCarve window
  checks again run only with the Admin switch on this PC (`ShapeBuilderTools.SwitchOn`), the same rule that shows its
  Run link (`devOnly: "shapebuilder.admin"`); the DeepCarve account role does not decide this developer check. The
  refusal now says it is for developers and where the switch is.
