<!-- Copy of the merged Monu-Cad plan (2026-12-08), kept here so the project notes do not point at a temp folder. Where it differs, the owner's answers in docs\OwnerAnswers-2026-12-07.md ("2026-12-08, Monu-Cad import" and its follow-ups) win, and the converter under Documents\Monu-Cad Converted is reference only (not changed): Prim.Item exists only in the add-on's copy of Geometry.cs. -->

# Monu-Cad import in the DeepCarve add-on (Library tab): merged plan

Repo: `C:\Users\Ethan\Desktop\DC Desktop\DeepCarveForCorel` (paths below are relative to it). `S` = `src\DeepCarveForCorel`.
Core source: `C:\Users\Ethan\Documents\Monu-Cad Converted\Monu-Cad Converter App\src\MonuCad.Core\`.
Test data (read-only, never copied): `C:\MONU-CAD_Win'95\Mcd`, `Mcc`, `Fonts`.

## 0. Verified facts (checked against code on 2026-12-08)

- **Framework.** The add-on is net48 (`S\DeepCarveForCorel.csproj:4`) with LangVersion 9.0 (`src\Directory.Build.props:8`).
  - The csproj is SDK-style. `tools\check-build.ps1:34` compiles `$src\**\*.cs`, so new `.cs` files under `S` are picked up by both builds automatically.
  - Plan B compiled the Core files at C# 9 / net48 with 0 errors and 0 warnings. The Core uses only the BCL (`Encoding.GetEncoding(28591)` exists on net48).
- **Interop.** `Corel.Interop.VGCore` is referenced with `EmbedInteropTypes=true` (csproj:50-54, check-build.ps1:39-43). The HintPath is CorelDRAW 27; the add-on supports 2024-2026.
  - **Do not change it.** Turning embedding off would bind the add-on to the v27 interop assembly, change type identity for every `Shape`/`Color`/event handler, and affect `DeepCarveFiles.exe`, which uses the add-on through InternalsVisibleTo.
  - `PutCurveInfo` / `CreateCurveFromArray(ref CurveElement[])` / `GetCurveInfo` need SAFEARRAY-of-record marshaling. That needs the registered type library, which an embedded type lacks. Nothing in the add-on uses them (grep: none).
- **Curve drawing already used everywhere.** `S\Tools\Shapes\ShapesPath.cs:114-128` (`ToCurve`: `CreateSubPath` / `AppendLineSegment` / `AppendCurveSegment2` / `Closed`).
  - It is used by `ShapeBuilder\SbDraw.cs:143`, `Tools\Plot\PlotDraw.cs:62`, `ShapesSketch.cs:218`, `ShapesIso.cs:237` and `ShapesEffects.cs:136`.
  - Cost for the largest demo, DD01: about 3.6k segment calls and about 223 curves. All 26 demos together come to about 28k segment calls.
  - Inside `ToolKit.Run` (Optimization on, events off) this is estimated at well under a second. That is not measured yet, so log a Stopwatch time.
- **Undo, events, quiet piece work.**
  - `ToolKit.Run(string undoName, Action<Document> work, bool fast = true)` is at `S\Tools\ToolKit.cs:65`. It gives one undo step in inches, with Optimization on and EventsEnabled off, then calls `DocumentEvents.ToolFinishedNow`.
  - `Pieces.Mark` (`S\Tools\Pieces\Pieces.cs:280-294`) is the pattern to copy: `_busy = true; try { ToolKit.Run(undo, d => { ...; RedrawJoints(d, d.ActivePage); }); } finally { _busy = false; } Note(ToolKit.Doc);`.
  - `_busy` and `Note(Document)` live in `Pieces.Watch.cs` (lines 33 and 273). `RedrawJoints` is private at `Pieces.cs:188`. Pieces is a partial class, so a new method in `Pieces.cs` can use all three.
- **Piece and rider rules.**
  - A piece is a shape tagged `DeepCarvePiece = "1"` (Marked, always a piece; `PieceKinds.KindOf`).
  - A rider is a non-piece top-level shape. It rides on the smallest piece holding at least half of its bounding box (`PiecesGeometry.Owners`, about line 127).
  - So each lettering line and each emblem must be its own top-level group. One big group would ride on nothing.
  - `PieceRoles` (around line 115-127) resolves a role from the shape *name* through `Find(s.Name)` (keys, names, aliases such as "Die" or "Base"). So imported pieces must not be named after a role. Use "Monu-Cad piece N".
- **Polished fill.** No helper exists for exactly this. The expression the add-on uses is `shape.Fill.ApplyUniformFill(ToolKit.Shade(FillsFinish.K(GraniteFinish.Polish)))`. This is what Shape Builder does when no granite is named (`SbDraw.cs:371`, `ToolKit.Shade(FillsFinish.K(f))`), and what Bring back granite falls back to (`FillsFinishes.cs:226`).
  - `ToolKit.Shade(int key)` is at `ToolKit.cs:308`. It follows the shop's Finish shades setting (blue or gray), the same shade Set Grayscale produces (`FillsActions.cs:252`, `FillsGranite.Gray`).
  - Do **not** use `SbDraw.FillPiece(..., null, ...)`. It also writes a finish-only granite tag, which would make Bring back granite and the save prompt treat the pieces as grayed granite.
  - Set Grayscale and the shop settings are untouched.
- **Shared-edge closing already exists.** `LinesGeometry.CloseSharedEdges(List<Shape>)` is at `S\Tools\Lines\LinesGeometry.cs:520`.
  - It is used by "Repair a DXF import" and is meant for CAD drawings where a base is an open line ending on the die.
  - It uses CorelDRAW boundaries (`CreateBoundary`), skips probe points inside closed pieces, and caps at 800 probes.
  - Related helpers: `LinesGeometry.CuttingOutline(Shape)` (line 376) and `LinesGeometry.UsableLayers(Page)` (line 64).
- **Hidden text layer.** `EngravingByColor.cs:517` skips only special, master or non-Editable layers, so it reads hidden ones. `LETTERING_TEXT` must therefore be `Visible=false`, `Printable=false` **and** `Editable=false`.
- **Library tab.** `ui\index.html:162-164` is `<section class="module placeholder" id="mod-library" hidden>` with "Coming soon".
  - Page buttons use `data-act`, handled in `ui\app.js` around lines 1739-1790 (`name === "..."` chain). Requests go through `send(action, payload)`.
- **Bridge.** `S\Docker\WebBridge.cs`:
  - `LockedAction` is at line 74, with its list around line 93.
  - The action switch is about line 197. `_artboards.Hold()` is used at line 194.
  - `placeInscription` (lines 318-357) is the model: Hold, then the busy check `ToolKit.Running || ToolCatalog.Active` returning `WindowBridge.BusyWords`, then catch `ToolStop`.
  - `ToolCatalog.RunForWindow(id, args)` (`ToolCatalog.cs:239`) runs a tool with the subscription gate and rethrows refusals as `ToolStop` for the window. It is already used by `WindowPanel.cs:178`.
- **Toolbar.** The Library group already exists. Its tip is at `S\Workspace\ToolsToolbarHost.cs:45` ("Library: nothing here yet."), and the empty menu text is at about line 235.
- **Catalog.** `ToolCatalog.cs:174-191` holds the `Add("group", X.Tools, X.Settings)` list; the last entry is `Add("window", ...)` at line 191. The comment at about lines 77-80 says Library is empty.
- **File picker.** `S\Docker\SettingsDocker.cs:246-268`: when `ToolDialogs.Scripted != null`, `path = ToolDialogs.Scripted("open", title, start) as string`; otherwise it uses `new Microsoft.Win32.OpenFileDialog`. `ToolDialogs.Info(title, message)` is at `ToolDialogs.cs:57`.
- **Folder setting.**
  - `SettingsBridge.Shop.cs:61-76` `SetFolderSetting` calls `SavableOrStop`, which creates the folder and tests writing. That is wrong for a read-only Monu-Cad Fonts folder.
  - `UsualFolder(SettingDef)` is at line 258.
  - `ToolSettings.PerPcKeys` is at `ToolSettings.cs:77`.
- **Self-tests.** `tools\check-build.ps1:59` lists class names. Each is loaded as `DeepCarve.Corel.Tools.<Name>`, and its `SelfTest()` is called by reflection in a separate PowerShell, with no CorelDRAW running.
- **Help.** Sources are in `ui\help\*.md`, plus `ui\help\index.json`, `getting-started.md`, `settings.md` and `stone-pieces.md`.
- **Core API.**
  - `MonuCadConverter.Convert(path, ConvertOptions, FontLibrary)` returns `ConvertedDrawing` with `Raw`, `Shapes` (joined), `Bounds[4]`, `Warnings`, `ClosedCount` and `OpenCount`. It throws `InvalidDataException` when the file is only partly read.
  - `Geom.Flatten`: for `f.Kind != 7` (a .mcc component file), everything is emitted on the GEOMETRY layer. Drawings put placements on EMBLEMS and kern groups through `Lettering(...)` on LETTERING / LETTERING_TEXT.
  - `Geom.Join(List<Prim>, ConvertOptions)` joins per layer.
  - `ArcSegments.ToBeziers(Vtx a, Vtx b)` gives Béziers of at most 90° each. `ArcSegments.Sample(PathPrim, perArc)` samples a path.
  - `FontLibrary.Find(string nearFolder)` tries `<parent>\Fonts` for up to 5 parents, then the install folders.
  - `Prim` has `Layer` and `Hidden`; `PathPrim` has `V` and `Closed`; `TextPrim` has `X`, `Y`, `H` and `Text`.
  - `Writers.cs` is not used by `Converter.cs`.
- **Expected numbers** (reproduced by Plan B's probe):
  - Demo_SM02: 24 x 12 in, 67 closed / 160 open.
  - Demo_DD01: 50.2 x 29.28 in, 170 closed / 53 open.
  - All 14 .mcd and 12 .mcc files convert without error.

## 1. Conflicts between Plan A and Plan B, and how they are resolved

| Topic | A | B | Decision |
|---|---|---|---|
| Core location | `Tools\Library\MonuCad\` | `S\MonuCad\` | `S\MonuCad\`. It mirrors the converter, and the namespace stays `MonuCad`. Never add a type or namespace named `MonuCad` under `DeepCarve.Corel.*`. |
| Writers.cs | leave out | include | Leave out (unused). |
| Placement index field | `Group` | `Item` | `public int Item = -1;` on `Prim`. |
| Open outer outlines | chord-close in pure C# | existing `CloseSharedEdges` | Use `CloseSharedEdges`. It is already tested on CAD imports and gives real areas, not chords. Pure-C# candidates only choose which open lines to pass in. |
| Fonts folder order | file's parents, then setting, then install scan | setting first | Owner: "auto-detect next to the file, else the setting". So use A's order. |
| Bridge | BeginInvoke `ToolCatalog.Run` | `RunForWindow` with Hold | B: `RunForWindow` inside Hold and the busy check. The result text goes back to the tab, and the Info dialog is still always shown (see risk note in 5.2). |
| Piece name | "Granite piece" | "Monu-Cad piece N" | "Monu-Cad piece N" (avoids `PieceRoles` name matching). |
| Piece outline | default | `CuttingOutline` | `LinesGeometry.CuttingOutline`, the add-on's cutting line, for pieces, art and lettering. |
| Lettering fill | outlines only | optional black fill with counters | Default: outlines only, no fill (owner: keep Monu-Cad's outlines). Fill is an owner question. |
| New doc page | drawing + 1 in | drawing + 2 in each side | +2 in each side, landscape when wider. |
| Self-test location | `MonuCadSelfTest` | same | Same: `DeepCarve.Corel.Tools.MonuCadSelfTest`. |

## 2. Batch 1: Core and CorelDRAW drawing

### 2.1 Copy the Core files

Copy `McdFile.cs`, `Geometry.cs`, `Chainer.cs`, `FontLibrary.cs` and `Converter.cs` to `S\MonuCad\`.
- Keep `namespace MonuCad`.
- Header line in each: `// Copied from Documents\Monu-Cad Converted\Monu-Cad Converter App\src\MonuCad.Core (owner's own code). Keep the two copies the same.`

Make one change, and make it in **both** copies (the converter's Core and the add-on's):
1. `Geometry.cs:19`: `public abstract class Prim { public string Layer; public bool Hidden; public int Item = -1; }`.
2. `Geom.Flatten` (Geometry.cs about lines 237-247):
   - Loop over `f.Items` with an index `i`.
   - After each `Emit(...)` or `Lettering(...)` call, set `Item = i` on every prim added to `outp` since the start of that iteration. Record `int start = outp.Count` first, then loop `for (k = start; k < outp.Count; k++) outp[k].Item = i;`.
   - In the `Kind != 7` (.mcc) branch, leave `Item = -1`.
3. `Geom.Join` (line 330): key the per-layer dictionary by `Layer + "\u0001" + Item` instead of `Layer`, and copy `Item` onto the output `PathPrim`/`TextPrim`. GEOMETRY prims are all at `Item = -1` only if `McdShape` items are not stamped. **Decision: do not stamp GEOMETRY** (`Item` stays -1 for `McdShape`), so GEOMETRY still joins as one pool, as before.
4. Re-check: closed/open counts must stay SM02 67/160 and DD01 170/53. Plan B found per-placement joining gives the same counts on all 14 drawings.

### 2.2 `S\Tools\Library\MonuCadDraw.cs` (namespace `DeepCarve.Corel.Tools`, internal static class)

- `internal static ShapesPath ToPath(PathPrim p, double dx, double dy)`:
  1. `MoveTo` the first vertex plus the offset.
  2. For each segment i to i+1 (and n-1 to 0 when closed): if `Bulge == 0`, `LineTo`; otherwise call `CurveTo` for each `Bez` from `ArcSegments.ToBeziers(V[i], V[next])`.
  3. When closed with a straight closing segment, add no `LineTo` back to the start. When closed with an arc closing segment, add the Bézier(s) back to the start. In both cases end with `Close()`. This is the same rule as `Writers.PathData`.
  - Check the exact `ShapesPath` method names in `ShapesPath.cs` and adapt.
- `internal static Shape Draw(Layer layer, PathPrim p, double dx, double dy)` calls `ToPath(...).ToCurve(...)`, using the existing method's signature at `ShapesPath.cs:114`. Do not write any new COM curve code.
- **Not used:** `PutCurveInfo` and `CreateCurveFromArray`, for the interop reason above. Also not used: temp SVG/DXF `Layer.Import`. CorelDRAW brings such shapes in locked (`SbFaces.cs:118-140`), needs scale fixes, and matching shapes back to the source is fragile. The DXF route also drops hidden layers and may show a dialog.

### 2.3 `S\Tools\Pieces\Pieces.cs`: after `Mark` (line 294)

```csharp
/// <summary>Runs an import that draws pieces in one undo step, with the piece watcher quiet; joint lines are redrawn inside the step.</summary>
internal static void RunQuiet(string undoName, Action<Document> work)
{
    _busy = true;
    try { ToolKit.Run(undoName, d => { work(d); RedrawJoints(d, d.ActivePage); }); }
    finally { _busy = false; }
    Note(ToolKit.Doc);
}
```

## 3. Batch 2: monument and emblem semantics, pieces, fill, warnings

### 3.1 `S\Tools\Library\MonuCadPlan.cs` (pure C#, no CorelDRAW types, self-testable)

`internal static MonuCadPlan Make(ConvertedDrawing dr, bool emblem)` produces:

- `Pieces`: a list of PathPrim.
- `Candidates`: open PathPrims that might be outer outlines.
- `Art`: other GEOMETRY paths.
- `Lettering`: groups by `Item` on the LETTERING layer.
- `Emblems`: groups by `Item` on the EMBLEMS layer.
- `Texts`: TextPrims on LETTERING_TEXT.
- `Notes`: a list of strings.
- `Center`: `(cx, cy)` of the piece box, or of the whole drawing when there are no pieces.

Rules (Plan B's thresholds, which were tested on the demos):

1. **Piece.** A closed GEOMETRY path that is not inside a larger closed GEOMETRY path.
   - Area must be at least max(1 sq in, 1% of the drawing's box area).
   - "Inside" is tested by polygon sampling (`ArcSegments.Sample`, 16 per arc) with point-in-polygon. A path is inside when 90% or more of its sample points are inside or within 0.05 in of the outline.
2. **Candidate.** An open GEOMETRY path whose box spans at least 25% of the drawing's width or height, and which has sample points outside every piece.
3. **Art.** Everything else on GEOMETRY, including the small closed bits that were refused as pieces.
4. **.mcc.** All paths go into one emblem group. No pieces, no candidates, no texts.
5. **Expected results:**
   - SM01/02, SD01/02, SSL01/02, DSL01/02, DF01/02 and DD01: 1 piece each, 0 candidates.
   - FE01: 2 pieces (1944 and 73 sq in), 7 candidates.
   - FE02: 2 pieces (1612 and 262 sq in), 4 candidates.
   - DD02: 0 pieces, 10 candidates. The 23 tiny closed curves are dropped as art.

### 3.2 `S\Tools\Library\MonuCadImport.cs`: `internal static void Run(ToolArgs a)`

1. **Pick the file.**
   - Use `ToolDialogs.Scripted("open", "Import Monu-Cad", start)` when it is set; otherwise `Microsoft.Win32.OpenFileDialog`.
   - Filter: `Monu-Cad drawing or emblem (*.mcd;*.mcc)|*.mcd;*.mcc`.
   - Start folder: last used (`ToolSettings.RememberText("library.monucad-last", ...)`, per PC), else `C:\MONU-CAD*\Mcd` if it exists.
   - Cancel returns quietly.
   - `.fnt` stops with `ToolStop("This is a Monu-Cad lettering font, not a drawing. Choose a .mcd drawing or a .mcc emblem.")`. Any other extension stops with `"Choose a .mcd drawing or a .mcc emblem."`.
2. **Find the fonts folder** (owner's order):
   1. `var hit = FontLibrary.Find(fileDir)`. Use it when `hit` is `<ancestor of fileDir>\Fonts`.
   2. Otherwise use the `library.monucad-fonts` setting, if that folder has `Mcfonts.lst` or `Mcfonts.lst-full`.
   3. Otherwise use `hit` (Find's install-folder scan), if any.
   4. Otherwise `dir = null`: lettering outlines are missing and the converter warns.
   - Never copy or cache fonts.
3. **Convert** before touching CorelDRAW: `MonuCadConverter.Convert(path, new ConvertOptions { FontsDir = dir /* check field name */ }, dir == null ? null : new FontLibrary(dir))`.
   - Catch `InvalidDataException` and `IOException`, and rethrow as `ToolStop("This Monu-Cad file could not be read (" + ex.Message + ").")`.
   - Nothing to draw: `ToolStop("Nothing to import.")`.
4. **Plan:** `MonuCadPlan.Make(dr, ext == ".mcc")`.
5. **Document.**
   - If `ToolKit.Doc == null`: `App.CreateDocument()`, units inches, page size = drawing box + 2 in on each side, landscape when wider.
   - Otherwise use the active page as it is (never resized).
   - Layer: `d.ActiveLayer` if usable (not locked, hidden or special, not the joint-lines layer). Else the first of `LinesGeometry.UsableLayers(page)`. Else stop with SbDraw's wording ("The active layer is locked or hidden...", `SbDraw.cs:126-132`).
6. **Draw** with `Pieces.RunQuiet("Import Monu-Cad: " + name (cut to 60 characters), d => { ... })`. This is one undo step, with Optimization on and events off, so there is no create/move event storm.
   1. Offset `dx, dy` = page centre minus `plan.Center`. For .mcc, centre on the selected piece if exactly one piece is selected, else on the page.
   2. **Pieces**, for each: `MonuCadDraw.Draw`, Name `"Monu-Cad piece " + n`, polish fill (section 0), `LinesGeometry.CuttingOutline(s)`, `ToolKit.SetTag(s, "DeepCarvePiece", "1")` (use the constant `Pieces.PieceTag`). **No** `DeepCarvePieceRole`.
   3. **Candidates.** Draw them, then call `LinesGeometry.CloseSharedEdges(pieces + candidates)`. Every returned shape that is closed and not one of the original pieces becomes a piece, with the same treatment as above. Remaining open lines get `CuttingOutline` and go to art. Notes: `"N outlines were open and were closed along a shared edge: check them."` / `"N outlines stay open: close them and use Mark as granite piece."` (subject to owner question 1).
   4. **Art.** Draw all paths with `CuttingOutline` and no fill. Group them per final piece: the smallest piece whose box holds the art's box centre and at least half its box. Name each group `"Monu-Cad art"`. Art outside every piece goes into one group `"Monu-Cad lines outside the stone"`, with a note.
   5. **Emblems.** One group per `Item`, named `"Emblem"`, outline only.
   6. **Lettering.** One group per `Item` (kern group), named `"Lettering: " + text` (text cut to 40 characters, from the same Item's TextPrim), outlines only. No fill unless the owner chooses otherwise.
   7. **Stacking order** (each new shape goes on top): pieces, art, emblems, lettering.
   8. **LETTERING_TEXT.** Use `page.Layers.Find("LETTERING_TEXT")`, or create it.
      - If it exists, set it Visible, Editable and Printable first.
      - For each TextPrim: `layer.CreateArtisticText(x+dx, y+dy, TEXT, Font: "Arial", Size: max(1, H / 0.7 * 72))`, centre alignment, as `CorelImport.Draw` does. Tag each with `ToolKit.SetTag(t, PlotDraw.Tag, "omit")` (check the constant).
      - Then set the layer `Visible=false`, `Printable=false`, `Editable=false`. Keep the layer name exactly `LETTERING_TEXT` (owner's request). The add-on's own helper layers use sentence case, but this one is Monu-Cad's name.
   9. **.mcc.** All paths go into one group named after the file (`"Emblem " + name`). No piece tag, no fill, no text layer.
   10. **On an exception** inside the step, delete the shapes made so far and rethrow (`SbDraw.cs:161-165` pattern).
   11. **Select** all new top-level shapes, so one drag moves the riders with them.
   12. `Log.Write("monucad: " + name + " pieces=.. art=.. lettering=.. emblems=.. ms=..")`.
7. **Message, always** (store it in `MonuCadImport.LastResult` for the bridge, then call `ToolDialogs.Info("Import Monu-Cad", text)`). Text in this order:
   1. For every .mcd: **"Check the lettering before cutting: Monu-Cad's letter spacing may have shifted in the import. Check the spacing of every line against the Monu-Cad drawing. The words are on the hidden LETTERING_TEXT layer."**
   2. The converter's `dr.Warnings` (missing font X, no letter X in Y, missing emblem Z). For a missing font, add "Set your Monu-Cad fonts folder in Settings > Files."
   3. The plan and draw notes: open or closed outlines, loose lines, and "No granite piece found: select the stone outline and use Mark as granite piece."
   4. Summary: "N granite pieces marked (use Not a granite piece for any that is not granite), N lettering lines, N emblems."

### 3.3 Edge cases

- Second import on the same page: it is centred too and may overlap, so it comes in selected. `LETTERING_TEXT` is reused.
- A busy tool or an open undo step returns `BusyWords`. A locked subscription is handled by `RunForWindow` (`SubscriptionLock.Require`).
- Large drawings: a few thousand nodes. The logged time will show if one is slow.
- Known gap: Letter count and the proof info bar count only text, so Monu-Cad outline lettering is not counted and the hidden layer is skipped (`LetteringCount.cs:132`).
- Pieces tagged "1" are protected from the colour-table cut type (`Pieces.PieceIds` in EngravingByColor). The locked hidden layer is skipped there too.

## 4. Batch 3: Library tab UI, settings, help, self-tests

### 4.1 Catalog and toolbar

- **`S\Tools\Library\LibraryTools.cs`** (namespace `DeepCarve.Corel.Tools`):
  - `Tools()`: one `ToolDef { Id = "library.import-monucad", Group = "Library", Section = "Import", Caption = "Import Monu-Cad", Run = MonuCadImport.Run }`, with tip ".mcd monument or .mcc emblem, one file at a time".
  - `Settings()`: one `SettingDef { Key = "library.monucad-fonts", Group = "Library", Section = "files", Kind = "folder", DefaultText = "", Label = "Monu-Cad fonts folder", Help = "The Fonts folder of your own Monu-Cad (with Mcfonts.lst). Empty: found next to the file or in the Monu-Cad install." }`.
  - Copy the exact field names from an existing `*Tools.cs`, for example `StorageSettings.cs:20`.
- **`S\Tools\ToolCatalog.cs:191`**: after `Add("window", ...)`, add `Add("library", LibraryTools.Tools, LibraryTools.Settings);`. Update the comment at about lines 77-80.
- **`S\Workspace\ToolsToolbarHost.cs:45`**: change the tip to `"Library: import a Monu-Cad drawing (.mcd) or emblem (.mcc)."`.

### 4.2 Settings

- **`S\Tools\ToolSettings.cs:77-82`**: add `"library.monucad-fonts"` to `PerPcKeys`, so the path never goes into the shop file.
- **`S\Docker\SettingsBridge.Shop.cs:61-76`** `SetFolderSetting`: when `def.Key == "library.monucad-fonts"`:
  - Do not call `SavableOrStop`.
  - Require that `Directory.Exists(full)` and that `Mcfonts.lst` or `Mcfonts.lst-full` is in it. Otherwise stop with `ToolStop("This is not a Monu-Cad Fonts folder (no Mcfonts.lst in it).")`.
- **`UsualFolder`** (line 258): for this key, return `FontLibrary.Find(null) ?? ""`. Check that Find handles null; if not, pass `""`.
- **`ui\settings-layout.js`** (folders rows, about lines 22-25): add `{ key: "library.monucad-fonts", label: "Monu-Cad fonts folder", help: "Your own Monu-Cad Fonts folder (Mcfonts.lst). Empty: found by itself." }`.

### 4.3 Bridge and Library tab

- **`S\Docker\WebBridge.cs`**:
  - Add `"library.importMonuCad"` to the `LockedAction` list (about line 93).
  - New case after `placeInscription` (about line 357):
    ```csharp
    case "library.importMonuCad":
        using (_artboards.Hold())
        {
            if (Tools.ToolKit.Running || Tools.ToolCatalog.Active) { result = new { error = WindowBridge.BusyWords }; break; }
            try { Tools.ToolCatalog.RunForWindow("library.import-monucad", new Tools.ToolArgs()); result = new { ok = true, message = Tools.MonuCadImport.LastResult }; }
            catch (Tools.ToolStop ex) { result = new { error = ex.Message }; }
        }
        break;
    ```
    Match the local variable and break/return style of the neighbouring cases. Clear `LastResult` at the start of `Run` so a cancelled pick returns `message = null`.
  - **Risk:** the file dialog and the Info box are modal inside the bridge call. If that blocks WebView2 (it should not; `SettingsDocker` opens dialogs from bridge calls), fall back to Plan A: `Dispatcher.CurrentDispatcher.BeginInvoke(() => ToolCatalog.Run("library.import-monucad", new ToolArgs()), DispatcherPriority.Background)` and return `{ ok = true }`.
- **`ui\index.html:162-164`**: replace the placeholder section content (keep `id="mod-library"`, drop the `placeholder` class):
  - `<h2>Library</h2>`
  - A navy button `data-act="importMonuCad"` with the text "Import Monu-Cad".
  - `<p>`: "A Monu-Cad drawing (.mcd) becomes granite pieces with its lettering and art; an emblem (.mcc) comes in as one group. One file at a time. For a whole folder use the Monu-Cad converter."
  - `<div id="libMsg" class="note"></div>`.
  - Links: "Monu-Cad fonts folder" (`data-act="openSettingsDocker"`, files section) and "How it works" (help `monu-cad`).
- **`ui\app.js`**, in the `data-act` chain (about line 1739):
  ```js
  else if (name === "importMonuCad") { btn.disabled = true; btn.textContent = "Importing"; send("library.importMonuCad").then(r => { $("libMsg").textContent = r && r.error ? r.error : (r && r.message) || ""; }).finally(() => { btn.disabled = false; btn.textContent = "Import Monu-Cad"; }); }
  ```
  Adapt to how the handler gets the clicked element.
- **`ui\preview-mock.js`** (about line 36-87): add the mock reply `"library.importMonuCad": { ok: true, message: "Check the lettering before cutting: ..." }`.

### 4.4 Help

- **New `ui\help\monu-cad.md`**, "Import Monu-Cad". Cover:
  - What comes in and how .mcd and .mcc differ.
  - Outer outlines become granite pieces (polished shade, no piece type).
  - Open outlines are closed along shared edges and listed.
  - Lettering is Monu-Cad's outlines plus the hidden LETTERING_TEXT layer, and **always check spacing before cutting**.
  - The fonts folder: your own Monu-Cad, never included with DeepCarve.
  - It is one undo step.
  - Bulk work belongs in the converter.
- **`ui\help\index.json`**: add an entry in the "Design tools" group.
- **`ui\help\getting-started.md`** (about lines 12 and 16): remove "(the Library is empty for now)" and "asset library (coming)".
- **`ui\help\settings.md`**: add the fonts folder setting.
- **`ui\help\stone-pieces.md`**: add one line saying Monu-Cad imports mark pieces.

### 4.5 Self-test: `S\Tools\Library\MonuCadSelfTest.cs`

`public static class MonuCadSelfTest { public static List<string> SelfTest() }` in namespace `DeepCarve.Corel.Tools`. Add `'MonuCadSelfTest'` to the list at `tools\check-build.ps1:59`. It is pure C#, read-only and writes nothing.

- **Synthetic cases:**
  - A closed square gives 1 piece.
  - A square inside a square gives 1 piece plus 1 art.
  - Two touching squares give 2 pieces.
  - A tiny closed curve next to a long open U: the curve is art, and the U is a candidate.
  - A point on the outline counts as inside.
  - Bulge 1 gives 2 Béziers ending exactly on the vertex.
  - Closed with a straight last side: no extra `LineTo` (check through `ShapesPath.ToSvg()` operation counts, or the path's op list).
- **Demo cases**, only if `Directory.Exists(@"C:\MONU-CAD_Win'95\Mcd")`, else skip silently. Fonts via `FontLibrary.Find(@"C:\MONU-CAD_Win'95\Mcd")`; when none is found, skip the count checks.
  - All 14 .mcd and 12 .mcc files convert, fully read.
  - Demo_SM02: width 24, height 12 (±0.01), ClosedCount 67, OpenCount 160, 1 piece, 0 candidates.
  - Demo_DD01: 50.2 x 29.28 (±0.01), 170 closed / 53 open, 1 piece, 0 candidates. Its EMBLEMS group lies outside the piece.
  - Demo_DD02: 0 pieces, at least 1 candidate.
  - FE01 and FE02: 2 pieces each.
  - Joining per (layer, Item) gives the same counts as joining per layer on all 14 drawings.
  - Every .mcc gives 0 pieces and 1 emblem group.

### 4.6 Setup and licensing

- `tools\make-setup.ps1` zips the whole output folder. No change is needed, because the Core is compiled into DeepCarve.dll. Nothing from `C:\MONU-CAD_Win'95` may ever be placed in `S`, `bin` or `dist`.
- The Core is the owner's own code. Per the handoff, the format was decoded from the files, not from Monu-Cad's program. Monu-Cad's fonts and drawings are never bundled, copied or cached; they are only read where the customer installed them. The fonts setting is per PC.

## 5. Build order and checks for the builder

1. Batch 1: copy the Core and make the `Item` change in both copies; add `MonuCadDraw` and `Pieces.RunQuiet`. Run `tools\check-build.ps1` once the other build is finished.
2. Batch 2: `MonuCadPlan` and `MonuCadImport`. Check that the build passes.
3. Batch 3: catalog, settings, bridge, UI, help and self-test. The check-build self-test must print the demo counts above with no failures.
4. First live test in CorelDRAW is the owner's step: import SM02, DD01, DD02 and one .mcc. Check one undo, joint lines, riders moving with pieces, the hidden locked LETTERING_TEXT layer, the warning box, and the logged ms.

## 6. Open questions for the owner

1. **Open outer outlines** (DD02, FE01 and FE02, and DD01's two small side pieces): when the add-on closes them along a shared edge (`CloseSharedEdges`), should the closed areas be marked as granite pieces automatically and listed in the warning? Planned default: yes. The alternative is to leave them as lines for you to mark by hand.
2. **Lettering look:** keep Monu-Cad letters as thin outlines with no fill (planned default), or fill them with the Lettering shade with counters as holes? With the fill, the colour table reads them as cut lettering.
3. **Letter count:** is it acceptable that imported Monu-Cad outline lettering is not counted by Letter count or the proof info bar?
