# Emblem editor plan (2026-12-08)

Owner request, 2026-12-08: combine emblems and panels so the higher one wins. The lower one is clipped where the higher one sits on it, the higher one keeps all its inner detail, and the outer outlines join into one. Later the pieces can be split back apart and the originals come back exactly.

Owner answers that this plan is built on:
1. "Higher" means the real top-to-bottom order of the drawing. A higher CorelDRAW layer is above a lower one. Inside one layer, the front shape is above the back one.
2. No gap and no extra outline around the top emblem.
3. Nothing happens until the **Combine** button is clicked. While combined, the pieces move as one group. **Uncompound** splits them apart and puts the originals back, moved, scaled or rotated along with the group since combining.
4. Anything **marked as an emblem** counts, panels included, so there must be a way to mark and unmark.

This file is the plan only. No code has been written yet.

**Revision 2 (2026-12-08), after a review checked against the code.** Fixed: the outer-edge rule (step 12), outline-only silhouettes (step 6), a curve-returning outer-subpath helper (step 6), the joined outline drawn as a line only (step 13), filled shapes clipped as fill and stroke separately (step 9), no nested `ToolKit.Run` (steps 3 and 18), splitting from the last crossing back (step 9), layers by name on the current page, master layers refused, stacking restored by neighbour (steps 3, 15, section 4), effect and edit checks on Uncompound (section 4), the matrix tag and `DeepCarveEmblemWas` dropped (2.3), the hidden-originals skip in `ToolKit.Leaves` (section 7), and the box check before every weld (step 5).

**Revision 3 (2026-12-08), owner request: paint and granite on emblems and panels.** New section 9. Changed to match it: the joined outside line takes the top emblem's **paint** (step 13), the working copies keep their paint and granite tags (step 8), a granite inside is clipped like any fill (step 14), the "Emblem granite" part (2.3), colours set with **Colour emblem** are not counted as edits by Uncompound (section 4), and a new build round 5 (6.3).

**Revision 4 (2026-12-08 late night), owner's new decisions** (also in `docs\OwnerAnswers-2026-12-07.md`, last section). There is **no "Colour emblem" window** any more: paint, finish and Compound / Uncompound live in the **DeepCarve window**, the floating window that changes with the selection (`Docker\WindowFloat.cs` holding `Docker\WindowDocker.cs`; page `ui\window\`; parts chosen in `Tools\Window\WindowKinds.cs`; described in `docs\DeepCarve-Window-Menus.md`). With a panel selected the same window can **rebuild the panel** (9.5). An emblem's granite **is the granite of the stone piece it sits on**; only the finish (texture) can be picked (9.4). A compounded piece has **one paint** (9.6). Section 5, section 9 and the open questions were rewritten; step 13, section 4 step 3 and round 5 were brought in line. The **Emblems** toolbar drop-down stays, so **Mark as emblem** is always reachable (Q1).

---

## 1. In plain words

The buttons go in a new **Emblems** drop-down on the DeepCarve Tools toolbar (owner Q1, section 8; the names are the owner's Q7 names). Compound and Uncompound are also offered in the **DeepCarve window** when emblems or panels are selected (section 5, revision 4).

- **Mark as emblem** tells DeepCarve that the selected shapes are emblems or panels. Each marked group counts as one emblem. Hold **Ctrl** while clicking, or use **Not an emblem**, to take the mark off. A mark does not change the drawing. It is a label saved in the .cdr.
- **Combine** joins the selected marked emblems into one piece:
  - The top one stays whole.
  - Lines of a lower one that are under a higher one are cut away.
  - The outside edges of all of them become one joined outline.
  - The result is one group that moves, scales and rotates as one piece.
- **Uncompound** takes a combined piece apart. The combined lines are removed and the original emblems come back exactly as they were before, at the place, size and angle the combined piece has now.

**Worked example.** A serpentine **panel** sits on the stone. A **rose** emblem sits on the panel, overlapping its top edge. A small **cross** sits on the rose. All three are marked as emblems, and in the drawing the cross is in front of the rose, which is in front of the panel.

1. Select all three and click **Combine**.
2. The cross is on top, so it stays whole: its outline and all its inner lines.
3. The rose loses the lines that were under the cross. The rest of its petals stay.
4. The panel loses its lines under the rose and the cross. That includes the part of its top edge that ran behind the rose.
5. The outside edge is now one line: the panel's edge, running out around the part of the rose that sticks above the panel and back down.
6. Drag the combined piece 2 inches left and rotate it 10 degrees. It moves as one.
7. Click **Uncompound**. The panel, rose and cross come back whole and unclipped, still 2 inches left and turned 10 degrees, as three separate pieces again.

---

## 2. Data model

### 2.1 The emblem mark

Paths are relative to `src\DeepCarveForCorel\` unless noted.

- Tag name: **`DeepCarveEmblem`**, stored with `ToolKit.SetTag` / `GetTag` (`Tools\ToolKit.cs:277-288`), so it is saved in the .cdr in `Shape.Properties[name,1]`.
- Values:
  - `"1"`: a marked emblem or panel (a top-level shape or group).
  - `"set"`: a combined piece (the group Combine makes).
  - `"original"`: an original kept hidden inside a combined piece.
  - `"part"`: a line Combine made (the joined outline or a clipped detail).
- A new class `Tools\Library\Emblems.cs` holds the constants and the checks: `Tag = "DeepCarveEmblem"`, `IsEmblem(s)`, `IsSet(s)`, `IsOriginal(s)`. This follows `FillsRelief.Tag` / `IsRelief` (`Tools\Fills\FillsRelief.cs:27`).
- Add the new tag names to the tag list comment at `Tools\ToolKit.cs:198-236`.
- **Panels:** shapes made by the Panels tools (`DeepCarvePanel`, `Tools\Panels\PanelsModel.cs:55-72`) count as emblems **only when marked**, as the owner answered. This keeps the rule simple: only shapes marked as emblems count. Open question Q2 asks whether built panels should count without being marked.
- **Monu-Cad import:** emblem groups are named `"Emblem"` / `"Emblem <file>"` (`MonuCadImport.cs:184-188, 273-287`) but carry no tag. Open question Q3 asks whether the import should mark them by itself (it would be a one-line `SetTag` at those spots).

### 2.2 How the originals are kept: options compared

| Option | Survives save/reopen | Moves with the group | Copy/paste, Ctrl+D | Exact restore | Risk |
|---|---|---|---|---|---|
| A. Hidden copies on a locked, hidden layer "DeepCarve emblem originals" | yes | **no**: the transform must be worked out and applied by hand | copies of the group lose their originals | only if the transform math is right | orphans left when the group is deleted; another layer to manage |
| B. Originals kept **inside** the combined group, hidden | yes | **yes**, CorelDRAW moves them | the duplicate carries its own originals | yes, they are the real shapes, untouched | other tools that walk into groups must skip them |
| C. Originals written into a tag (serialized as text) | yes | no | yes | no: CorelDRAW cannot rebuild every fill, outline, text or effect from text | big tags; fidelity loss |

**Pick B.** This is the pattern the add-on already uses for outline letters. `EngravingOutline.Make` keeps the original lettering hidden at the back of the group, tagged and left off plot pages. `Unwrap` deletes the made parts, ungroups, and shows the original again (`Tools\Engraving\EngravingOutline.cs:160-215`). B is the only option where CorelDRAW itself gives the owner's answer 3: the originals are moved, scaled and rotated with the group, with no matrix math of ours that could drift.

### 2.3 What the combined piece looks like

```
Group  "Combined emblems"           DeepCarveEmblem=set                       (front of the list = front)
  ├─ Curve "Emblem detail" (n)      DeepCarveEmblem=part, DeepCarveEmblemRole=detail   (fill pieces: no outline; stroke pieces: no fill)
  ├─ Curve "Emblem outline"         DeepCarveEmblem=part, DeepCarveEmblemRole=outer    (line only, no fill; the piece's one paint)
  ├─ Curve "Emblem granite" (n)     DeepCarveEmblem=part, DeepCarveEmblemRole=granite  (fill only, clipped; section 9)
  └─ Group "Emblem originals"       DeepCarveEmblem=original, Visible=false, DeepCarvePlot=omit
       ├─ <cross>   (unchanged original, hidden, its own tags untouched)
       ├─ <rose>
       └─ <panel>
```

All originals go in one hidden sub-group at the back, so a single `Visible=false` and a single plot-omit tag cover them. The plot page already removes it: `PlotPage.cs:133-137` walks into groups and deletes anything tagged omit.

Tags on the **set group**:
- `DeepCarveEmblemSet`: a new set id (`Guid.NewGuid().ToString("N")`).
- `DeepCarveEmblemOrder`: one entry per original, **in the same order as the children of the originals sub-group** (bottom to top), written as `layerName|anchor;...`. `layerName` is the layer it came from. `anchor` is `1` when the shape just in front of it on that layer was tagged `DeepCarveEmblemAnchor=<set id>:<n>`, or `0` when it was at the front of its layer (see step 15). Entries are matched to originals by **child position**, never by StaticID, because StaticIDs change on copy/paste.
- `DeepCarveEmblemParts`: the node count of each made part at combine time, so Uncompound can tell whether the combined piece was edited (section 4).
- `DeepCarveEmblemVersion` = `"1"`, so the format can change later.

No matrix tag is stored. Uncompound does not need one, because the originals move with the group, and `GetMatrix` on a group has not been checked live. The members' own tags are **not changed** by Combine: the `original` and plot-omit tags go on the sub-group only, so nothing has to be saved and put back on the members.

### 2.4 What survives what

- **Save, close, reopen:** yes. Tags live in the .cdr, and the originals are real shapes in the group.
- **Copy/paste and Ctrl+D:** the copy carries its own hidden originals and tags, so Uncompound works on it too. Both copies have the same set id. That is harmless, because Uncompound only works on the group it is given. Combine gives each new set a fresh id, so a later Combine never mixes them up.
- **Undo:** Combine and Uncompound are each one undo step through `Pieces.RunQuiet` (`Pieces.cs:301-307`), which itself calls `ToolKit.Run` (`Tools\ToolKit.cs:60-91`, `BeginCommandGroup`). It is never wrapped in a second `ToolKit.Run`.
- **CorelDRAW's own Ungroup:** if someone ungroups the combined piece by hand, the hidden originals sub-group is left behind, invisible. Mitigations:
  1. **Uncompound** also accepts a lone `original` sub-group and simply shows its contents and clears the tags.
  2. The existing document check (`DocumentEvents.ToolFinishedNow`) can report "hidden emblem originals with no combined piece" (later, optional).
- **Exporting from CorelDRAW (DXF, PDF):** hidden shapes may still be exported by CorelDRAW's own exporters. This is a real risk, covered in section 7.

---

## 3. Combine, step by step

The entry point is `Emblems.Combine()`, all inside `Pieces.RunQuiet("Combine emblems", d => ...)` (`Pieces.cs:301-307`). RunQuiet already calls `ToolKit.Run`, so this is one undo step and the granite piece watcher stays quiet while it works. Do not call `ToolKit.Run` inside it.

**Gather**
1. `sel = ToolKit.Selection(2, "Select two or more emblems (marked with Mark as emblem) to combine.")` (`ToolKit.cs:48-58`).
2. `members = FillsSpecial.TopLevel(sel)` (`FillsSpecial*.cs:93`). Keep those with `IsEmblem`. Shapes that are not marked are refused with "N of the selected shapes are not marked as emblems. Mark them first or leave them out." Nothing is changed.
3. Refuse with a plain `ToolStop`:
   - A member is already a combined piece (`IsSet`): "Uncompound it first, then combine all of them together." Combining in more than one level is left out on purpose, so Uncompound always returns real originals.
   - A member is locked (`FillsSpecial.Editable` / `ToolKit.IsLockedOrLayer`, `ToolKit.cs:259`).
   - A member is or holds a PowerClip (`LinesGeometry.HasPowerClip`, `LinesGeometry.cs:115`). Reuse the wording at `PanelsBuilder.cs:85`.
   - A member is a granite piece (`Pieces.PieceTag`, `Pieces.cs:31`).
   - A member is a bitmap or holds artistic media (`LinesGeometry.ToCurves` returns false, `LinesGeometry.cs:208-214`).
   - A member is on a mark layer (`LinesGeometry.IsMarkLayerName`, `LinesGeometry.cs:101`).
   - A member is on a master layer or a special layer. `ArrangeShapes.LayersBottomUp` leaves those out (`IsNormal`, `ArrangeShapes.cs:40-43`), so the sort would wrongly rank it on top. Message: "The rose is on a master layer. Move it to a normal layer first."
   - A member has no closed outline at all (only open lines, as some Monu-Cad art does). Its silhouette would be empty. Message: "The cross has no closed outer line, so DeepCarve can't tell where it covers the others. Close its outline first."
   - The members are on different pages.

**Order**

4. Sort the members bottom to top in the drawing's real order: `ArrangeShapes.LayersBottomUp(page)` (`Tools\Arrange\ArrangeShapes.cs:49-69`) gives the layer rank, and inside a layer the back-to-front rank (ZOrder 1 is the front). This is the same rule as `SbDraw.cs:875-881` (`OrderBy(LayerAt).ThenByDescending(ZOrder)`). Put it in a **pure** helper, `EmblemOrder.Sort(IList<(int layerRank, int z, T item)>)`, so it can be self-tested.

**Overlap check**

5. Each member must touch the rest. Build overlap links. For each pair, compare the boxes first; only pairs whose boxes meet go on to the costly check that the silhouettes really meet (a non-empty `WeldEx Intersect`), so big Monu-Cad art is not welded pair by pair for nothing. If the links split into more than one cluster, refuse: "The cross does not touch the others. Move it onto them, or leave it out of the selection." Nothing is changed. (Open question Q4.)

**Silhouettes (read only)**

6. For each member, build `sil[i]` with a new `Emblems.Silhouette(member)`. It follows `EngravingOutline.Silhouette` (`EngravingOutline.cs:46-60`: walk `ToolKit.Leaves`, read `DisplayCurve`, read text through a converted copy, `TextAsCurve` 63-75) with two changes:
   - It takes **closed subpaths only** from each leaf before welding. `Silhouette` welds whole curves with `WeldWith` and drops any curve that fails (`EngravingOutline.cs:52-55`), and open lines can't be welded at all (`LinesVectorize.cs:162`), so outline-only art would come out empty or wrong.
   - It then keeps **only the outer subpaths**, so the emblem's holes do not let lower lines show through. `LinesGeometry.OuterSubPaths` (`LinesGeometry.cs:345`) can't be used as it is: it is private, returns subpath indexes, and returns null when there are no holes. Add a new internal helper next to it, `LinesGeometry.OuterOutline(Curve c)`, that returns a new `Curve` holding the closed subpaths that lie inside no other closed subpath (the whole closed part when there are no holes), built on the same test.
   - If `sil[i]` comes out empty, refuse as in step 3. With owner answer 2, the silhouette is not grown or shrunk.
7. `cover[i]` = the union of `sil[j]` for every j above i. Build it top-down with `Curve.WeldEx(..., cdrWeldMethodUnion)` (`docs\vgcore-api.txt:1204`). The top member has no cover.

**Working copies (the originals are never cut)**

8. For each member, `Duplicate()` it. Convert the duplicate's text to curves (`TextGeometry.cs:102-107` pattern) and convert everything else with `LinesGeometry.ToCurves`. Break combined curves apart with `LinesGeometry.Break` (`LinesGeometry.cs:502-508`), as `PanelsBuilder.cs:218` does. Strip DeepCarve tags from the copies (`PanelsBuilder.Copy`, `PanelsBuilder.cs:330-338`), **except** the colour tags of section 9 (`DeepCarveLinePaint`, `DeepCarvePaint`, `DeepCarveGranite`, `DeepCarveEmblemRole=granite`), so every clipped piece keeps its paint and granite. Track every temporary shape in a list so the failure path can delete it.

**Clip each lower member** (for i below the top):

9. Each leaf is clipped by what it shows, never by area subtraction alone:
   - **Its outline (stroke)**, and every open path: **line clipping**.
     1. For each subpath, find where it crosses the cover's subpaths with `SubPath.GetIntersections` (`docs\vgcore-api.txt:7399`).
     2. Sort the crossings along the subpath and split it **from the last crossing back to the first** (`SubPath.BreakApartAt`, `vgcore-api.txt:7382`). Splitting at one crossing changes the offsets of the crossings after it, so the last ones go first.
     3. Keep the pieces whose midpoint is **outside** the cover (`Curve.IsPointInside`, `vgcore-api.txt:1191`).
     4. Closed lines that end up open stay open. That is correct here: they now end on the higher emblem's edge.
   - **Its fill**, if it has one: **area subtraction**, `rest = Blastable.Subtract(leafCurve, cover[i])` (`Tools\Extras\Blastable.cs:311-317`, Intersect then Xor because WeldEx argument order is unreliable). The result is drawn as a **fill-only shape with no outline**. If null, the fill is fully covered and is dropped.
   - So a leaf with both a fill and an outline becomes two shapes: the fill (no outline) behind, the clipped stroke (no fill) in front. Area subtraction alone would give the fill a new outlined edge along the higher emblem, a second seam line on top of the higher emblem's own edge, which owner answer 2 rules out.
10. The top member's copy is not clipped.

**Join the outer outlines**

11. `outer = union of all sil[i]` (WeldEx Union, with `RemoveKnifeEdges` flag). This is the one joined outer outline.
12. Every member's own outer edge (the subpaths of `sil[i]`, the top member included) is sorted with one midpoint rule, with no distance matching (distances are not reliable after the boolean steps):
    1. Let `below[i]` = the union of `sil[j]` for every j **below** i.
    2. Split `sil[i]`'s edge where it crosses `cover[i]` and where it crosses `below[i]`, last crossing first (as in step 9).
    3. For each piece, test its midpoint:
       - inside `cover[i]`: under a higher emblem. **Drop it.**
       - inside `below[i]`: it runs across a lower emblem. This is the **seam** the owner wants. **Keep it as detail.**
       - outside every other member: it is part of the joined outline. **Drop it here**, because `outer` draws it once.
    4. A member's detail lines that are not on its outer edge are clipped by step 9 only. Edge pieces are taken out of the step 9 results by **which subpath they came from** (the outer subpaths found in step 6), not by measuring distance.
    5. For the top member, `cover` is empty, so its edge is only split by `below`: the parts across lower members stay as seam, the rest is drawn by `outer`.
13. Draw `outer` with `layer.CreateCurve(outer)` (`EngravingOutline.cs:130`) as an **outline only, no fill**, and put it at the **back** of the group, so it can never cover the detail. It takes the line thickness and colour of the **top** member's outer shape (owner, 2026-12-08, Q5). **That colour is the piece's one paint** (revision 4, 9.6): at Compound every line part, this one included, takes the top emblem's paint and its `DeepCarveLinePaint` tag (or no paint and no tag, if the top emblem's line is not painted). Tag it `part` / role `outer`.

**Fills and outlines of the detail**

14. Each clipped piece keeps the look of the leaf it came from: a fill piece keeps the fill (no outline), a stroke piece keeps the outline (no fill). Only the geometry is clipped. A member's **granite inside** (section 9, role `granite`) is a fill piece: it is cut by `cover[i]` with the fill rule of step 9, then given the granite of the stone under the piece again (9.4) with `FillsGranite.Put` + `WriteTag`, its own finish kept, because the cut makes a new curve. The tile placement is kept from its `DeepCarveGranite` tag. The top member's granite inside is not cut. Stacking inside the group, back to front: `outer`, then each member's fill pieces and stroke pieces in member order bottom to top, then the originals sub-group at the very back.

**Group and store**

15. Pull all the originals into one sub-group:
    - First record, for each original, its layer name and the shape just in front of it on that layer that is not a member, the same way `SbDraw.cs:883-897` does (walk `layer.Shapes` from the front, remember the last non-member; none means it was at the front of its layer). That neighbour is named by a fresh tag, `DeepCarveEmblemAnchor=<set id>:<n>`, put on the neighbour itself, so it still works after copy/paste and save. A z-index is not stored: it goes stale as soon as anything else is added or removed.
    - If the members are on different layers, `MoveToLayer` each one onto the **top member's layer**.
    - Then `Group()` in bottom-to-top order. Name it "Emblem originals", tag it `original` and `DeepCarvePlot=omit` (on the sub-group only; the members keep their own tags), set `Visible=false`, and send it to the back.
16. Group the outer outline, the detail pieces and the originals sub-group. Name the group "Combined emblems" and write the tags from 2.3.
17. Select the result (`App.CreateShapeRange()` … `CreateSelection()`, as in `FillsRelief.cs`).

**Granite pieces**

18. The whole thing already runs inside `Pieces.RunQuiet` (see the entry point), so the piece watcher does not move things mid-work. Afterwards the combined group moves with the stone it sits on, like any other art (`Pieces.Watch.cs:11,49`).

**Speed (big traced art)**

19. Count the leaf curves and nodes first. Above about 5,000 leaves or 200,000 nodes, ask with `ToolDialogs.Confirm`: "This emblem is very detailed (N lines). Combining may take a minute. Go ahead?"
20. Test boxes before every boolean and every crossing search, so leaves whose box does not meet `cover[i]` are kept whole with no curve work.
21. `ToolKit.Run` (through RunQuiet) already turns Optimization on and events off. If a `WeldEx` call fails with `RPC_E_SERVERFAULT`, turn Optimization off just for that call, as `TextGeometry.cs:341-354` does.

**Failures: nothing changed**

22. Steps 6-14 only read the originals and work on copies. If anything fails before step 15, delete every temporary shape in a `finally` block, log `tools: emblem combine: ...`, and stop with "Could not combine these emblems: <reason>. Nothing was changed."
23. If grouping fails in steps 15-16, put the originals back as they were (move them back to their layers and neighbours, make them visible, remove the anchor tags), delete the made parts, and stop the same way. The undo step is a second safety net: the user can press Ctrl+Z.

---

## 4. Uncompound

Entry point: `Emblems.Uncompound()`, inside `Pieces.RunQuiet("Uncompound emblems", ...)` (no nested `ToolKit.Run`). It handles one or more selected combined pieces in one undo step.

1. Selection: `FillsSpecial.TopLevel(sel)`. Keep the shapes where `IsSet` is true, or a lone `original` sub-group left over from a hand ungroup. If there are none: "Select a combined emblem piece (made with Combine)."
2. Find the `original` sub-group inside. If it is missing: "This piece has lost its originals and can't be split back." Nothing is changed.
3. **Checks before anything is thrown away** (one question for all of them, with `ToolDialogs.Confirm`; No changes nothing):
   - **Effects on the group.** An envelope, perspective, contour, PowerClip or similar applied to the combined piece also changed the hidden originals. Message: "This piece has an effect on it (envelope). The originals will come back with that effect. Go ahead?"
   - **Edits inside the piece.** Compare each `part`'s node count with `DeepCarveEmblemParts`, and check its fill and outline still match. Paint and finish put on from the **DeepCarve window's Emblem tab** or the paint swatches (section 9) are **not** edits. Those tools colour the hidden originals at the same time. So for colour, the check only compares a part's line colour with its `DeepCarveLinePaint` tag and its fill with its `DeepCarveGranite` tag. If anything else differs (Ctrl+click node edits, a colour put on by hand from CorelDRAW's palette), say: "The combined piece was edited since it was combined. Uncompound brings back the originals and those edits will be lost. Go ahead?"
4. Delete every child tagged `part`. Ungroup the set group, then ungroup the originals sub-group (`EngravingOutline.Unwrap` pattern, `EngravingOutline.cs:196-215`).
5. Match each original to its `DeepCarveEmblemOrder` entry by **child position** (Combine wrote both bottom to top). StaticIDs are not used.
   - Look up the recorded layer **by name on the page the piece is on now**, not on the page it was combined on, so a piece dragged to another page stays there. `MoveToLayer` it there if that layer exists, is not locked, not a master and not a mark layer. Otherwise leave it on the current layer and tell the user once.
   - Restore the stacking as `SbDraw` does: find the shape tagged `DeepCarveEmblemAnchor=<set id>:<n>` on that layer and `OrderBackOf` it; with no anchor (it was deleted, or this is a copy), `OrderToFront` on that layer. Each call wrapped in try. Remove the anchor tag afterwards. A pasted copy of a piece finds no anchors (or the first piece's, if both are on the page; the set id is checked against this group's), so it simply goes to the front.
6. `Visible=true`. The members' own tags were never changed, so nothing has to be put back. **`DeepCarveEmblem=1` stays**, so the emblems are still marked and can be combined again.
7. Select the restored originals.

**Exactness.** The originals were never edited, only hidden, grouped and possibly moved to another layer. Their geometry, fills, outlines, text and names come back exactly. Any move, scale, rotation, skew or mirror the group got was applied to them by CorelDRAW, which is answer 3. This works the same after save and reopen, because everything is in the .cdr. The limits: an effect put on the group (envelope, perspective, contour, PowerClip) also changes the originals, and edits made inside the combined piece are lost. Step 3 warns about both.

---

## 5. Where it lives in the UI

Revision 4 (owner, 2026-12-08 late night). There are two places, and no separate colour window:
- the **Emblems** drop-down on the toolbar, for **marking** (and Compound / Uncompound, so they also work with the DeepCarve window closed);
- the **DeepCarve window** (the floating window that changes with the selection), for everything you set on an emblem or a panel: paint, finish, Compound, Uncompound and panel rebuild.

**5.1 The Emblems drop-down (toolbar)**
- **New file** `Tools\Library\EmblemTools.cs`, modelled on `Tools\Library\LibraryTools.cs:14-22`. It yields these `ToolDef`s with `Group = "Emblems"` (their own drop-down, owner Q1; it needs the toolbar wiring in readers' section B: `AppUI.xslt`, `make-workspace.ps1`, `DeepCarveMenu.cs`, a tooltip case and a glyph in `Workspace\ToolsToolbarHost.cs:35-60`):
  - `emblems.mark`: "Mark as emblem" (Ctrl clears, as `Pieces.Mark` does, `Pieces.cs:278-293`).
  - `emblems.unmark`: "Not an emblem".
  - `emblems.compound`: "Compound emblems" (Q7).
  - `emblems.uncompound`: "Uncompound emblems" (Q7).
  - **No "Colour emblem" button** (revision 4): paint and finish are set in the DeepCarve window only.
  - "Mark as emblem" with Ctrl and "Not an emblem" do the same thing. Both are kept: Ctrl matches `Pieces.Mark`, the button is easier to find.
  - Captions are sentence case with no "…" (`ToolCatalog.cs:19-21`).
- **Register** with one line after `ToolCatalog.cs:194`: `Add("emblems", EmblemTools.Tools, EmblemTools.Settings);`. `Settings()` holds the paint list of 9.2.
- **DeepCarve menu:** drawn from the catalog (`Workspace\ToolsToolbarHost.cs:227-306`), so the tools show there too.
- **My Buttons:** the tools show up there by themselves (`Tools\MyButtons.cs:62-78`). Short words through `ButtonCaption` (`MyButtons.cs:49-58`): "Emblem", "Not emblem", "Compound", "Uncompound". No presets, and `tools.json` is not touched.
- **Right-click menu:** none. The codebase has no right-click hook for add-on tools, so none is added.

**5.2 The DeepCarve window**

The window shows ONE part for what is selected; the first rule that fits wins (`WindowKinds.Part`, `Tools\Window\WindowKinds.cs:35-80`; table in `docs\DeepCarve-Window-Menus.md`). Changes:
- **New fact** `Emblem` in `WindowRead` (`Docker\WindowRead.cs`, `WindowRead.Kinds.cs`): true for a shape `Emblems.IsEmblem` or `Emblems.IsSet` (a compounded piece). Built panels keep their `Panel` fact (Q2: they count as emblems and stay panels).
- **New part** `emblem` (constant `WindowKinds.Emblem`), checked **after** `piece` and **before** `panel`, `text` and `lines`. Today a marked emblem that is a group shows the Lines and shapes part; after this it shows the Emblem part.

| What is selected | Part | Tabs |
|---|---|---|
| One or more emblems, or a compounded piece, alone or with panels | **Emblem** | Emblem, Size |
| Only panels (with or without lettering), as today | **Panel** | Panel, Size, Finish, and **Emblem** (new) |
| Emblem(s) with lettering or plain lines | **Mixed** | Size only (as today for other mixes) |

- **Emblem tab** (new view `ui\window\views\emblem.js`, the pattern of `views\panel.js`):
  - **Paint**: a list: No paint, then the shop's emblem paints (9.2), "Show every paint" opens the rest. One paint for the whole selection.
  - **Which lines**: All lines / Outside line only / Inside lines only (9.3). Not shown on a compounded piece (one paint for all of it, Q9-4) or on an outline-only panel.
  - **Granite**: shown as words only, never a list: "Granite: Jet Black (from the Die)" (9.4). "No stone under this emblem" when none.
  - **Finish inside**: No granite inside / Polished / Dusted / Steeled / Sawn / Rock Pitch / Starburst, only the finishes the stone's granite has a picture for (9.4).
  - **Compound emblems** (navy) when **2 or more** emblems or panels are selected: a panel with one or more emblems, several emblems, or several panels (owner, revision 4). Grayed with a short reason when fewer than two of them touch (Q4).
  - **Uncompound emblems** (navy) when a compounded piece is selected.
  - **Mark as emblem** link only on a Panel part shape that is not a built panel, so a hand-drawn panel can be marked from here too; the toolbar stays the main way to mark.
- **Panel tab**: a new **Rebuild** block for the selected panel (9.5).
- **Allowed actions** (`Tools\Window\WindowAllow.cs`): add `emblems.compound` and `emblems.uncompound` to `RunIds`; new set fields `emblem.paint`, `emblem.lines`, `emblem.finish` and `panel.rebuild.*` (9.5) in `SetFields`; each is one undo step "DeepCarve: <label>" through `WindowPanel` (`Docker\WindowPanel.cs`), and `WindowPanel.TouchesSelection` is true for all of them, so a locked shape refuses them.
- **Docs:** add the Emblem part and the Rebuild block to `docs\DeepCarve-Window-Menus.md`.
- **Messages:** plain sentences, as written in sections 3 and 4.
- **Help:**
  - New `ui\help\emblems.md` (mark, combine, uncompound, with the worked example), and an entry in `ui\help\index.json` "Design tools", next to `shapes` (`:57`) and `monu-cad` (`:60`). Keywords: emblem panel mark unmark combine uncompound clip join split restore.
  - Update `ui\help\getting-started.md:12,16` (the new Emblems drop-down and the Emblem tab of the DeepCarve window).
- **Docs:**
  - A section in `docs\tools\shapes.md`, written in the style of `docs\tools\panels.md:113`.
  - The change log in `ui\index.html:203`.
  - Open items in `docs\Later.md`.

---

## 6. Tests

### 6.1 Self-test (pure code, no CorelDRAW)

New `Tools\Library\EmblemSelfTest.cs`, in the namespace `DeepCarve.Corel.Tools`, with `static List<string> SelfTest()`. Add `'EmblemSelfTest'` to the name list at `tools\check-build.ps1:59`.

- **Order:** `EmblemOrder.Sort`
  - Members on two layers with mixed z-order come out bottom to top.
  - Ties keep the selection order.
  - An empty list and a single item are handled.
- **Clusters:** with given overlap pairs, the cluster finder reports the one that is off on its own.
- **Order tag:** write and read `DeepCarveEmblemOrder` and `DeepCarveEmblemParts`.
  - Layer names with `|` or `;` are escaped.
  - Missing fields, a count that does not match the children, and an unknown version are refused with a message, not an exception.
- **Line clipping on plain numbers:** a small 2-D helper (segment-in-polygon by midpoint, polyline split at several crossings, last crossing first) checked on a square cut by a circle polygon. This is the same rule the CorelDRAW path uses, written without COM so it can be tested.
- **Edge sorting (step 12):** with three polygons, edge pieces land in drop / seam / outer correctly, the top member included.
- **Tag value parsing:** `IsEmblem`, `IsSet` and `IsOriginal` treat `null` and unknown values as false.

### 6.2 CorelDRAW test plan (code only, no clicks)

A test harness method, `EmblemProbe.Run(Document d)`, can be called from the existing developer self-check route on a **new blank document it creates and closes without saving**. It never runs against a real order file or the production server.

1. **Build:** a rectangle panel; an outline-only rose made of 3 closed curves; an ellipse "cross" in front. Mark all three.
2. **Order:** move the cross to a higher layer, and check that `Sort` puts it on top.
3. **Combine.** Check that:
   - There is one group with `DeepCarveEmblem=set`.
   - It has 1 `outer` part with no fill, at the back, and its area equals the union area of the 3 silhouettes within 0.1 %.
   - No detail point lies inside a higher member's silhouette.
   - No line is drawn twice: no detail piece runs along `outer`, and a filled panel with an outline gets no second line along the rose's edge.
   - An outline-only (open lines) emblem is refused with the "no closed outer line" message.
   - The originals sub-group is hidden and has 3 children with unchanged node counts and areas.
4. **Move:** move by (2, 0), rotate 10° and scale 120 % with `Shape.Move` / `Rotate` / `Stretch`.
5. **Uncompound.** Check that:
   - There are 3 shapes, visible, on their recorded layers, in the old stacking order.
   - The box centers match the original centers under the same transform within 0.001 in.
   - The tags are as before, and `DeepCarveEmblem=1` is kept.
6. **Undo:** `d.Undo()` after Combine returns the shape count and visibility to the start.
7. **Save and reopen:** save the test document to the scratch folder, reopen it, Uncompound, and do the same checks.
8. **Duplicate:** `Duplicate()` the set group, then Uncompound both. Each one gives back its own 3 originals.
9. **Refusals:** each of these must be refused with the document unchanged: a PowerClip member, a locked member, an unmarked member, a member on a master layer, members that don't touch, and an already combined member.
9a. **Other page:** move the combined piece to page 2 (which has a layer of the same name), Uncompound, and check the originals stay on page 2.
9b. **Warnings:** edit a node of a part, then Uncompound: the "edits will be lost" question appears, and No changes nothing. Same for an envelope on the group.
9c. **Hidden originals skipped:** with a combined piece on the page, run Silhouette, a Fills tool and Blastable on it and check none of them sees the hidden originals.
9d. **Live checks:** whether hidden children count for the group's box, Align and snapping in CorelDRAW 2026, and whether CorelDRAW's own DXF/PDF export writes them. Note the answers in this file.
10. **Text:** a text "IHS" emblem on top. After Combine, the original is still real text (not curves) in the originals sub-group.
11. **Speed:** a member with 3,000 traced leaves. Log the time. The size question appears above the limit.
12. **Failure path:** force a failure (a test-only flag) after the copies are made. Check that no temporary shapes are left and the originals are untouched.

---

## 6.3 Build rounds

Each round builds, passes `tools\check-build.ps1` and its self-tests, and is tried live by the owner before the next starts.

1. **Mark.** `Emblems.cs` (tag, checks), `EmblemTools.cs` with **Mark as emblem** / **Not an emblem**, catalog line, the `ToolKit.Leaves` skip for `original` groups (reviewed caller by caller), help page stub. No geometry yet.
2. **Combine and Uncompound, plain.** Gather, refusals, order, overlap check, the hidden originals sub-group, layer and anchor records, and Uncompound with the layer-by-name and anchor restore. The made parts in this round are simply unclipped copies, so keeping and restoring the originals can be proven first (tests 1-2, 4-9b).
3. **Clipping.** Closed-only silhouettes and `LinesGeometry.OuterOutline`, cover, line clipping (last crossing first), fill/stroke split, the edge sorting of step 12, and the line-only joined outline. Pure 2-D self-tests first, then tests 3, 10, 11, 12.
4. **Polish.** Uncompound warnings (effects, edits), the size question, live checks 9c-9d, help, docs and change log.
5. **Paint and granite** (section 9). No emblem code exists yet (no `Emblems` class; `ToolKit.Leaves` does not skip hidden originals yet), so this round starts after round 1. Paint on **all lines**, and granite on **filled panels**, need only round 1. **Outside / inside lines only** and the **granite inside an emblem or an outline-only panel** need the closed silhouettes and `LinesGeometry.OuterOutline` of round 3, so those parts go in after round 3 (or round 3's silhouette code is pulled forward). It covers Black and White in the main paint list, the emblem paint list setting, the **Emblem part and tab of the DeepCarve window** (5.2), paint on lines (and gold leaf lines filled with the gradient), the finish inside from the stone's own granite, the paint swatches and granite clicks on emblems, the proof lines, the plot weld fix and the paint packet for the quote (9.8). The Compound and Uncompound parts (9.6) go in once rounds 3-4 are done.
6. **Panel rebuild in the DeepCarve window** (9.5). Needs only round 1 (and none of it if done before the emblem work: it is panel code). The panel's own build options tag, the Rebuild block, the Sunk panel style.

## 7. Risks, limits and open questions

**Risks and limits**
- **Hidden originals in other exports.** CorelDRAW's own DXF, PDF or print may include hidden shapes inside a group. DeepCarve's plot page skips them through `DeepCarvePlot=omit`, but outside DeepCarve this has to be checked in a live CorelDRAW before release.
- **Other DeepCarve tools that walk into groups** would see the hidden originals. `ToolKit.Leaves` (`ToolKit.cs:268-275`) does not skip hidden shapes, and Silhouette, Fills and Blastable all use it. **Add the skip there**: `Leaves` does not walk into a group tagged `DeepCarveEmblem=original`. It is one line, but every tool that uses `Leaves` is affected, so check each caller (grep `ToolKit.Leaves`) in the review. Tools that walk `Shapes` themselves (Lines checks, Panels) get the same skip one by one.
- **The user can unhide the originals** in CorelDRAW's Object Manager. Nothing stops that; Uncompound still works afterwards.
- **Group box, Align and snapping** may count the hidden children. Not known until checked live (test 9d). The hidden originals are always inside the made outline anyway, except for the parts of a lower emblem that are cut away, which are inside the higher one, so the box should not change.
- **Layers while combined.** All the pieces sit on the top member's layer. If lettering is on a layer between a lower panel and the top emblem, the panel's clipped lines are now drawn above that lettering until Uncompound. Tell the owner; the help page says it too.
- **Not tested live.** `WeldEx`, `GetIntersections` and `MoveToLayer` inside groups have not been run in a live CorelDRAW for this use (as with `docs\Round3_Questions.md:82`). Welds can be refused (`docs\Later.md:530-531`).
- **Seam accuracy.** Line clipping cuts exactly at the higher emblem's edge. Tiny slivers or one-node leftovers can be left where curves almost touch, as with `CloseSharedEdges` overshoots (`docs\Later.md:99-101`). Plan a minimum-length cleanup (drop pieces shorter than 0.01 in).
- **One level only.** A combined piece cannot itself be combined again. Uncompound it first.
- **Different layers.** While combined, all the pieces sit on the top member's layer. They go back to their own layers (by name, on the page the piece is on now) on Uncompound.
- **Exact restore has limits.** Move, scale, rotate, skew and mirror are exact. An effect put on the combined piece also changes the originals, and edits made inside it are lost; Uncompound asks first (section 4, step 3).
- **Not supported:** PowerClips, bitmaps, artistic media and effect groups (contour, blend, extrude) are refused. They cannot be clipped as lines.

**Open questions for the owner**
- **Q1 (answered, see 8).** Is the **Library** drop-down, under the heading "Emblems", a good home? Or do you want a separate **Emblems** button on the toolbar?
- **Q2 (answered, see 8).** Should panels built by the DeepCarve Panels tools count as emblems by themselves, without being marked?
- **Q3 (answered, see 8).** Should **Import Monu-Cad** mark its emblems as emblems automatically?
- **Q4 (answered, see 8).** If one selected emblem does not touch the others, should Combine stop and say so (planned)? Or combine the ones that touch and leave that one alone?
- **Q5 (answered, see 8: top emblem).** The joined outer outline is a line only (no fill, so it can't hide the inside lines) and takes the pen of the **lowest** piece, usually the panel. Is that right, or should it take the top emblem's pen?
- **Q7 (answered, see 8).** The buttons are called **Combine** and **Uncompound**, your words. Is that how you want them to read, or "Combine emblems" / "Uncompound emblems"?
- **Q8 (answered, see 8).** An emblem made only of open lines (no closed outer line) can't be combined, because DeepCarve can't tell what area it covers. Is refusing with a message OK?
- Paint, granite and panel questions: see 9.11 (Q9-1 to Q9-5 answered in revision 4; Q9-6 and Q10-1 to Q10-5 still open).
- **Q6 (answered, see 8).** If you ungroup a combined piece with CorelDRAW's own Ungroup, the hidden originals stay in the drawing, invisible. Is it OK that **Uncompound** is the way to fix that, or should DeepCarve warn you right away?

## 8. Owner's answers (2026-12-08 night) — these override anything above
- **Q1 Toolbar:** the buttons get **their own toolbar** ("Emblems"), not the Library drop-down.
- **Q2 Built panels:** panels built by the DeepCarve Panels tools **count as emblems without being marked**, and they **stay
  panels** (every Panels tool still treats them as panels; the emblem mark is added, nothing panel-related is removed).
- **Q3 Monu-Cad:** **Import Monu-Cad marks its emblems** as emblems by itself.
- **Q4 One emblem not touching:** Combine **combines the rest** and leaves that one alone (say so in the message). It refuses
  only when fewer than two of the selected emblems touch.
- **Q5 Outline look:** the joined outside line takes the **top emblem's** line thickness and colour (owner, 2026-12-08). Since
  revision 3 that colour is the top emblem's **paint** (section 9.6).
- **Q6 Hand-ungrouped piece:** owner: "If you move the piece that was combined then both copies should move." That is how it
  works: the hidden originals are inside the combined piece and move, scale and rotate with it. A piece ungrouped by hand is
  still fixed with Uncompound (no extra warning).
- **Q7 Names:** **"Compound emblems"** and **"Uncompound emblems"** (and "Mark as emblem" / "Not an emblem").
- **Q8 Open-line emblems:** **refuse with a message** (no closed outer line to cut along).

**Owner's decisions, 2026-12-08 late night (revision 4) — these override anything above, section 9 included:**
- **No separate colour window.** The options go in the **DeepCarve window** (the floating window that changes with the
  selection). With a panel and emblem(s), several emblems, or several panels selected, it offers **Compound**; on a
  compounded piece, **Uncompound** (5.2).
- **Panel rebuild** from the same window: take off rounds, double outline to single, sunk panel, etc. (9.5).
- **An emblem inherits the granite colour of the stone piece it is on.** Only the texture (finish) can change: Polished,
  Dusted, Steeled, Sawn... never the colour (9.4).
- **A compounded piece takes one paint colour** for all its emblems and panels (9.6).
- **Q9-1** yes: Black and White go in the main Paint tool too. **Q9-2** no different granite colours, only textures.
  **Q9-3** quote: count how many paint colours are on each granite piece and which; build a packet for DeepCarve, which
  works out the price and sends a quote back (9.8). **Q9-4** one paint for the compounded emblem. **Q9-5** gold leaf on lines
  is OK as long as it is filled with the gradient (9.3).
- **Q1 still stands for marking:** the **Emblems** toolbar drop-down keeps Mark as emblem / Not an emblem (and Compound /
  Uncompound emblems). Only the planned "Colour emblem" button is dropped.

---


## 9. Paint and granite on emblems and panels

Owner request, 2026-12-08: "We also need to be able to choose the granite color and litho color of the emblems... the 'Pen' color ... would be the paint color (or others say litho but we will say paint) and everything inside of the emblem can have a granite fill assigned to it (It needs to also be the same with panels)."

Owner, 2026-12-08 late night (revision 4; section 8 has the list): no separate colour window, the options go in the DeepCarve window; the panel can be rebuilt from there; an emblem **inherits the granite colour of the piece it is on** and only its texture (finish) changes; a compounded piece is **one paint**; Black and White join the main Paint tool; the quote gets a **paint packet**; gold leaf on lines is filled with the gradient.

The word on every button, message, proof and help page is **paint**. "Litho" is never used.

No other vendor's colouring tool was opened or copied for this section. It is built only on DeepCarve's own granite and paint code.

### 9.1 In plain words

Every emblem and every panel can have:

- **Paint** on its **lines** (the "pen"). A gold rose has gold lines. A panel with a black line has black paint.
- **A finish inside** its outer line, behind the lines. The **granite is always the granite of the stone the emblem sits on**: a rose on a Jet Black die shows Jet Black inside, Polished or Steeled or Dusted... You pick only the finish, never the granite.

How you use it:

1. Select one or more emblems or panels. The **DeepCarve window** (the floating window that changes with what you select) shows the **Emblem** tab (5.2).
2. Pick a **Paint**, and for a single emblem, **Which lines** (all, outside only, inside only).
3. The tab says which granite the emblem shows, for example "Granite: Jet Black (from the Die)". Pick the **Finish inside**: No granite inside, Polished, Dusted, Steeled, Sawn...
4. Each change is one undo step, as with every field of the DeepCarve window.
5. With two or more emblems or panels selected, **Compound emblems** is on the same tab. A compounded piece shows **Uncompound emblems** instead, and one Paint for the whole piece.

The paint swatches also work on an emblem: clicking a colour in **Paint colors** (Finishes & colors tab) paints the emblem's **lines**. A **Granite** tab click never changes an emblem's granite (it always follows its stone); it only changes stones, and the emblems on a stone follow it (9.4).

The proof info bar lists them, for example "Paint: Gold (rose emblem)" and "Emblem finish: Jet Black, polished". The plot page and stencil cutting ignore both: they still get the plain cut lines only, exactly as today.

**Panels** work the same way, and can also be **rebuilt** from the DeepCarve window's Panel tab (9.5):
- A **filled** panel (frost panel plus rings): the paint goes on the rings, and the finish inside goes on the frost panel, in the granite of the stone under it.
- An **outline-only** panel: the paint is its line colour, and the finish inside fills it, like an emblem.

**Compound emblems** makes **one paint** for the whole piece: all its lines take the top emblem's paint (9.6). **Uncompound emblems** brings back the originals; they keep the piece's paint if it was changed while compounded (9.6).

### 9.2 Paint: the colour list

- **Where the colours come from.** Reuse `FillsPaints.All` (`Tools\Fills\FillsPaints.cs:40-55`): the 21 Lithichrome colours with the owner's hex values, the 4 metallics (Silver, Gold, SF 80 Gold, Bronze), and Gold/Silver/Copper leaf.
- **Black and White in the main Paint tool** (owner, Q9-1: yes). Add **Black** `#000000` and **White** `#FFFFFF` to `FillsPaints.All` (kind `"Plain"`, type Lithichrome paint), so the Paint tool, the Finishes & colors swatches (`FillsPanel.cs:176`), the lot number (`LotNumber.cs:45`), engraving-by-colour (`EngravingByColor.cs:279`) and the saved palette all offer them.
  - **Risk, must be handled:** `FillsPaints.ExactColor` (`FillsPaints.cs:240-260`) finds a paint by its exact RGB. Black lettering (K100) and white (K0) drawn in plain RGB black or white would then read as "painted Black/White", and `PanelsSwap` and `StillPainted` would treat them as paint. Fix: `ExactColor` skips kind `"Plain"`. Black and White count as paint **only** through the `DeepCarvePaint` / `DeepCarveLinePaint` tag. Self-test: a K100 shape with no tag is not paint.
  - Check every caller that lists `FillsPaints.All` by count or position (the "21 Lithichrome" text, the palette file) so adding two entries changes nothing else.
- **Shop list for emblems.** New setting `emblems.paints` (a `ToolSettings` text, names separated by `|`), shown in `EmblemTools.Settings()`. It holds the paints the Emblem tab offers first, in order. The default is `Black|White|Gold|Silver|Bronze|Gold leaf`. "Show every paint" adds the rest of `FillsPaints.All` under them. Names not found by `FillsPaints.Find` are skipped with a log line. No new colour table is made.
- **Last used.** `emblems.paint-last`, the same pattern as `fills.paint-last` (`FillsPaints.LastKey`).

### 9.3 Paint: how it is put on

New code in `Tools\Library\EmblemColours.cs`, called from `WindowPanel` (fields `emblem.paint`, `emblem.lines`) and from the paint swatches.

- **Lines (emblems, outline-only panels).** For each line leaf of the emblem (`ToolKit.Leaves`, which skips hidden originals since round 1):
  - Set `Outline.Color = FillsPaints.Rgb(paint.Hex)`.
  - Line thickness, fill and cut type are not changed.
  - Text in an emblem (e.g. "IHS") counts as a line leaf. Text has a fill, not just a line: paint it with `FillsPaints.Put` like lettering, so a filled letter does not stay black inside a gold line. The `DeepCarvePaint` tag goes on **the text shape only, never on the emblem group**: `FillsPaints.PaintOwner` climbs parent groups (`FillsPaints.cs:190-196`), so a tag on the group would make the finish-inside shape count as painted and `KeepsOwn` would refuse granite on it.
  - Line paint does **not** change cut types: `EngravingByColor` reads fills only. Nobody should call `EngravingByColor.Apply` on emblem lines to "pick up" the paint.
- **Gold, silver and copper leaf on lines** (owner, Q9-5: OK "as long as we are using the gradient to fill it"). A CorelDRAW line has one flat colour, so a leaf line is shown with a **leaf overlay**:
  - The line keeps its own outline (the cut line) and gets the leaf's flat `Hex` colour as a fallback.
  - On top of it, a copy of the line turned into a filled shape (`Outline.ConvertToObject`, the same call as **Stroke to Shape**, tool `lines.outline-to-shape`), filled with the leaf **gradient** by `FillsPaints.Put` (`FillsPaints.cs:80-95`), no outline. Tagged `DeepCarveEmblemRole=leaf` and `DeepCarvePlot=omit`, so the plot page deletes it (`PlotPage.cs:133-137`) and the cut line is unchanged.
  - It sits just in front of its line inside the emblem group. Changing the paint away from leaf deletes it; changing the line (thickness, Refit) makes it again.
  - Compound treats leaf overlays like the "Emblem granite" shapes: made again from the clipped line parts, never clipped themselves.
- **Which lines.** "Outside line only" = the leaves whose closed subpaths make the emblem's outer edge (`LinesGeometry.OuterOutline` from round 3, matched by which subpath they came from, as in step 12.4). "Inside lines only" = every other line leaf. Until round 3 is built, only "All lines" is offered. Not offered on a compounded piece (9.6).
  - `Outline.Color` covers a whole shape, so only part of one curve cannot be painted. "Outside line only" / "Inside lines only" are offered only when the outer edge is its own leaf. When the outer edge shares a curve with inner lines (an emblem drawn as one curve), the window asks "This emblem is one curve. Break it apart so its outside line can be painted on its own?". Yes runs Break apart (`BreakApartEx`) as its **own undo step** before the colouring step, and the message says so. No: only "All lines". (Q9-6, still open.)
  - **Outline-only panels** are one combined curve of every edge offset (`PanelsBuilder.cs:305-317`) and the Panels tools find them as that one curve, so they are **never** broken apart: they get "All lines" only.
- **Area pieces (filled panel rings).** These are areas, not strokes, so use the existing fill paint: `FillsPaints.Put(ring, paint)` and the existing `DeepCarvePaint` tag (`EngravingTypes.PaintTag`). Rebuilds already copy a ring's fill (`PanelsModel.cs:452-466`). The panel finish swap already leaves painted shapes alone (`PanelsSwap.cs:18-21`).
- **Tag on a painted line.** New tag **`DeepCarveLinePaint`**, JSON `{"paint":"Gold","type":"Gold leaf","was":"#000000"}`. `was` is the line colour before, so "No paint" can put it back. It is a separate tag from `DeepCarvePaint` on purpose:
  - `FillsPaints.StillPainted` / `PaintOwner` look at the **fill**. A line-painted emblem with a finish inside would look "not painted" to them and lose its mark.
  - `FillsGranite.KeepsOwn` would refuse granite on a shape carrying `DeepCarvePaint` (`FillsGranite.Apply.cs:228-234`). Line paint must not block the finish inside.
- **Undo check.** Tags are not covered by Ctrl+Z, so `EmblemColours.LinePaintOf(s)` trusts the tag only while `Outline.Color` still equals the paint's `Hex`. This is the same rule as `StillPainted`. Otherwise the tag is treated as left over and ignored.
- **No paint.** Puts `was` back (black when missing), removes the tag and any leaf overlay.
- **Add the tags** (`DeepCarveLinePaint`, role `leaf`) to the tag list comment at `Tools\ToolKit.cs:198-236`, and `DeepCarveLinePaint` to `PanelsModel.CopiedTags` (`PanelsModel.cs:468-472`) so panel rebuilds keep it.

### 9.4 Finish inside (the stone's own granite)

**The granite is never picked** (owner, revision 4, and Q9-2: "We do not need different colors of granite just different textures"). It is always the granite of the stone piece the emblem sits on. Only the finish is picked: **Polished, Dusted, Steeled, Sawn**, and Rock Pitch and Starburst where the granite has a picture for them (`GraniteFinish`, `FillsLibrary.cs:19`; Lettering and White are not offered). One finish for the whole inside of an emblem.

**Which stone.** `WindowQuiet.StoneUnder(emblem, WindowQuiet.Stones(page))` (`Tools\Window\WindowQuiet.cs:155-171`): the granite of the **smallest stone piece under the middle** of the emblem, the same rule the window already uses for "letters show the stone's granite". The window reads it once per page through `WindowPageCache.StoneUnder` (`Docker\WindowPageCache.cs:39`). No stone under it (or a stone without a granite tag): the tab says "No stone under this emblem: put it on a granite piece first" and the finish list is grayed.

**Which area.** "Inside the emblem" means the area inside the emblem's **outer** line: the union of its closed outer subpaths. This is `Emblems.Silhouette(member)` from step 6, the same shape Compound uses to know what an emblem covers. The inner detail lines sit on top of it, so the finish shows between the outer line and the detail and inside every closed detail area.

**How it is made.**
1. Build the silhouette curve and draw it with `layer.CreateCurve` as a **fill-only** shape (no outline) named "Emblem granite".
2. Tag it `DeepCarveEmblemRole=granite` and `DeepCarvePlot=omit`. Without the omit tag the plot page would give it a black line (`PlotPage.cs:71-77`), and that line would be a second cut line on the outer edge.
3. Put it **at the back of the emblem**, inside the emblem group:
   - If the emblem is a single shape, group it with the granite shape. Move the `DeepCarveEmblem=1` mark to the new group, so the emblem is still one marked piece.
   - Built panels keep their own structure (9.5).
4. Put the granite on it with DeepCarve's existing granite code, never a new fill routine:
   - `FillsGranite.Put(shape, granite, finish, tag, null)` (`FillsGranite.Apply.cs:243`), **then** `FillsGranite.WriteTag(shape, tag)`. `Put` only puts the fill on and fills in `tag.Tile`; it does not write the tag. Without `WriteTag` the shape has no `DeepCarveGranite` tag, and save-grayscale, Bring back and the proof bar would not see it. When `Put` returns false (no picture for that finish), nothing is written and the message names the missing finish.
   - `granite` is the stone's (above); `finish` is the one picked. Tiles, stretch for Starburst and Rock Pitch, and the 59-inch tile limit all come with `Put`.
   - The default finish is Polished.
5. **Changing the finish later.** The existing "Emblem granite" shape is found and refilled, not rebuilt: `Put` + `WriteTag` with the same granite and the new finish (`Apply` is not used: it keeps the current finish, `FinishOf` `:20`). The old tile placement (`ReadTag(s).Tile`) is passed as `keep`. "No granite inside" deletes it.
6. **The emblem changes shape.** If the emblem is edited, its granite shape no longer matches. The Emblem tab shows a **Refit** link when the silhouette's box differs from the granite shape's box; it rebuilds the silhouette and keeps granite, finish and tile placement from the tag. Compound always rebuilds it from the originals' own granite shapes.

**Keeping the granite the stone's.** The emblem's granite must follow its stone:
- **Moved to another stone.** When the window reads an emblem whose granite tag `Key` differs from `StoneUnder`, it shows "This emblem shows Jet Black; the stone under it is Imperial Gray" with a **Match the stone** button (one undo step: `Put` + `WriteTag` with the stone's granite, finish kept). It is not changed silently while reading (reading never changes the drawing). Compound, a finish change and Refit always match the stone first.
- **The stone's granite is changed.** `FillsActions.Apply` (`FillsActions.cs:52-104`), after it changes stone pieces (whole page with nothing selected, or a swap selection), refills every "Emblem granite" shape and granite frost panel piece whose middle is on a changed stone with the stone's new granite, **keeping each one's own finish** (`Put` + `WriteTag`, fresh tiles). The same message says "and N emblems on it".
- **A Granite tab click with an emblem selected** does not put that granite inside the emblem (revision 4: the colour comes from the stone). The emblem is left out and the message says "Emblems take the granite of the stone they are on: change the stone, or the finish in the DeepCarve window."
- **The swap and whole-page paths must not put a different granite on emblem granite.** New check `EmblemColours.OwnGranite(s)`: true for a `DeepCarveEmblemRole=granite` shape, and for a panel frost piece whose `DeepCarveGranite` tag shows granite (not a grayed finish shade). Those shapes are left out of today's swap and whole-page loops (`PageShapes` + `Parts`, `FillsActions.cs:52-58`; `Parts(top)`, `:88`) and handled only by the "follow the stone" step above. `FillsGranite.Parts` / `PageShapes` themselves are **not** changed: save-grayscale and Bring back (`FillsGranite.Drawing.cs:17,37`) and the etch tool (`FillsEtch.cs:205`) must still reach these shapes.
- `KeepsOwn` and `IsStonePart` are **not** changed. An emblem's lines are never sent to `MakeGranite`.

**Paint swatches on emblems.** `FillsPaints.PaintSelection` gets an emblem branch: an emblem's lines get line paint (9.3), never a fill paint. Today the emblem would be skipped or filled.

**Save, grayscale, Bring back.** These need no new work, because the granite shape is an ordinary `DeepCarveGranite` shape:
- `FillsAuto` grays it before save and brings it back after (`FillsGranite.Gray` / `Restore`).
- The "Black and white" copy never brings it back (`IsCopyPage`).

### 9.5 Panels: paint, finish and rebuild

Built panels count as emblems without a mark and stay panels (owner, Q2). They show the **Panel** part of the DeepCarve window, with a new **Emblem** tab (paint, finish inside, Compound) and a new **Rebuild** block on the Panel tab.

**Paint and finish inside.**
- **Filled panel** (frost `panel` piece plus rings, `PanelsBuilder.cs:288-303`):
  - **Finish inside** goes straight on the frost panel piece with `FillsGranite.Put` + `WriteTag` and the stone's granite (9.4). No extra shape is made: that piece already is the inside.
  - **Paint** goes on the ring pieces with `FillsPaints.Put` and `DeepCarvePaint` (9.3), because they are areas.
- **Outline-only panel** (one closed curve, `:305-317`): paint is its line colour (`DeepCarveLinePaint`), and the finish inside is a separate "Emblem granite" shape behind it (9.4), grouped with the panel. The panel's own tags and id are left as they are, so every Panels tool still finds it.

**Rebuild the panel** (owner, revision 4: "rebuild the panel to take off rounds, or change from a double outline to a single or a sunk panel ect..."). What the Panels tools can already build (`Tools\Panels\PanelsOptions.cs`, `PanelsBuilder.cs`):
- line style `Type`: `frost` (Steeled panel only), `single` (Single line), `single-frost` (Single line and steeled band), `double` (Double line) (`WindowContract.PanelStyles`, `Tools\Window\WindowContract.cs:79-82`);
- `Hard` (line width), `Frost` (steeled band), `Bar` (bar between the two lines);
- `Scallop` + `Radius` (scalloped corners, `PanelsBuilder.cs:276-282`);
- `Recreate` (build on the shape's bounding rectangle, instead of the drawn arched or serpentine shape);
- `Filled` (solid frost and line pieces) or the one combined cutting outline;
- `Inside` (lines built inward) and `Offset`.
- `PanelsBuilder.Build(PanelsOptions o, string undoName)` (`:51`) already takes the options as an argument, and re-running it on a built panel rebuilds that panel (`:9-11`; its own pieces are found by the `DeepCarvePanel` / `DeepCarvePanelId` tags).
- The engraving types already include **Sunk panel**, Raised panel and Framed panel (`EngravingTypes.cs:56-59`), but no builder makes them.

Today the window's **Size** tab "Panel lines" fields (Style, Line Width, Corners, Scallop) change the **shop's saved defaults** (`PanelsOptions.Saved()` / `Save()`, `Docker\WindowPanel.cs:298-311`; read back from the defaults, not from the panel, `Docker\WindowRead.Kinds.cs:266-282`), and **Edit Panel** rebuilds with those defaults. Plan:
1. **The panel remembers how it was built.** New tag **`DeepCarvePanelBuild`** on the frost panel piece (or the outline), JSON of its `PanelsOptions` (`Type, Hard, Frost, Bar, Scallop, Radius, Inside, Filled, Recreate, Offset`), written by `PanelsBuilder` on every build. Added to `PanelsModel.CopiedTags`.
2. **Older panels without the tag** are read from their pieces: `Type` from the rings' `DeepCarvePanelRing` specs (`PanelRingSpec`, `PanelsModel.cs:30-48`: no ring = frost; one K100 = single; K100 then K10 = single-frost; K100, K10, K100 = double), `Hard` / `Frost` / `Bar` from the ring widths, `Scallop` / `Radius` from `DeepCarvePanelShape` ("scallop;radius;..."), `Filled` false for an `outline` piece (widths from `DeepCarvePanelEdges`). Anything that cannot be read takes the shop default. So old drawings keep working.
3. **Rebuild block** on the Panel tab (the "Panel lines" fields move here from the Size tab), showing the **selected panel's own** values:
   - **Lines:** Steeled panel only / Single line / Single line and steeled band / Double line, and **Sunk panel** (new, below). "Double outline to single" is picking Single line.
   - **Line width**, and Steeled band or Bar when the style has one.
   - **Corners:** **Square** / **Scalloped** + size. **Square takes off the rounds**: on a panel scalloped by the builder, it rebuilds without the scallop (`DeepCarvePanelShape` says the base was a rectangle). On a rounded-corner rectangle (a CorelDRAW rectangle with corner radii) it rebuilds on the same rectangle with the radii set to 0. On a curve with rounds drawn into it there is no corner to square, so the block offers **Make rectangle** instead (`Recreate`: the panel is rebuilt on its bounding rectangle; arched and serpentine tops are lost, and the button says so).
   - **Cut as:** Filled (frost and lines) / Cutting outline only (`Filled`).
   - **Rebuild panel** (navy, today's "Edit Panel"): runs `PanelsBuilder.Build(o, "Rebuild panel")` with these options on the selected panel, through the window's run path (`WindowAllow.PanelActions["panels"]` already allows `build`; a new `rebuild` action passes the options instead of the saved defaults). One undo step. Lettering inside is not moved.
   - **Save as shop standard** (small link): writes these options to `panels.defaults`, which is what the Size tab fields do today. Nothing else in the window changes the shop's defaults any more.
4. **Sunk panel** (new style `sunk` in `PanelsOptions.Types` and `WindowContract.PanelStyles`): built as the panel area with no lines (as `frost`), tagged `DeepCarveEngrave = Sunk panel` (`EngravingTypes.SunkPanel`) so the proof's info bar names it, with the finish inside from the Finish tab or the Emblem tab. Changing back to a lined style removes the tag. What a sunk panel should look like beyond that is Q10-2.
5. **Colours survive the rebuild:**
   - `PanelsModel` rebuild (`:442-472`): `CopyLook` already copies `Fill` and `Outline` by value (`:452-466`), so the granite picture and the line paint already carry over, and `DeepCarveGranite` is already in `CopiedTags`. Added: `DeepCarveLinePaint` and `DeepCarvePanelBuild` in `CopiedTags`, and a refit of the "Emblem granite" shape of an outline-only panel (9.4 step 6). A frost piece whose size changed gets `Put` + `WriteTag` again with the stone's granite, its finish and its tile placement, so its tiles fit the new size.
   - A **new style with more rings** (single to double) gives the new rings the paint of the old ones (the first ring's `DeepCarvePaint`), so one paint stays one paint.
   - `PanelsSwap` (`:449-462, :537-550, :560-580`): today the swap fills the piece with a plain shade (`:573`) and then only updates the tag. The fix goes **inside that tagged branch**: when the piece showed granite (not a grayed shade), find the granite by the tag's `Key` (`FillsLibrary.Find`) and call `Put` + `WriteTag` with the new finish instead of leaving the plain shade. A grayed piece keeps today's behaviour. Painted rings are already skipped.
   - Re-running Build on a shape with a granite fill already builds on a copy (`PanelsBuilder.cs:126-131, 175-182`). Pieces we tagged are replaced. Copy their colour tags across the same way.
6. **A panel inside a compounded piece** cannot be rebuilt (its pieces are hidden originals): the block says "Uncompound first".

### 9.6 Compound and Uncompound

- **Where:** the Emblem tab of the DeepCarve window, when **2 or more** emblems or panels are selected: a panel with one or more emblems, several emblems, or several panels (owner, revision 4); and the Emblems toolbar drop-down. Same tool (`emblems.compound`), same rules as section 3.
- **One paint** (owner, revision 4 and Q9-4). At Compound, every line part, the joined outside line included, and every painted ring part takes the **top emblem's paint** (its `DeepCarveLinePaint`, or `DeepCarvePaint` on an area). If the top emblem has no paint, the piece has none. The message says "One paint for the piece: Gold (from the rose). Change it in the DeepCarve window."
- **Finish inside:** each member's "Emblem granite" (or a filled panel's frost piece) is a fill piece. It is cut by `cover[i]` and given the stone's granite again, with the member's own finish, by `FillsGranite.Put` + `WriteTag`. The top member's is not cut. All take the granite of the stone under the piece (9.4). The granite parts go behind every line part, just in front of the hidden originals.
- **The Emblem tab on a compounded piece** shows one **Paint** (no "Which lines") and one **Finish inside**. A change colours the made parts **and** the hidden originals the same way, so Uncompound loses nothing and does not warn (section 4, step 3).
- **Uncompound** deletes the made parts, including the cut granite parts and leaf overlays. The originals come back with their own "Emblem granite" shapes, which were never cut. Their paint is their own from before Compound, unless the paint was changed while compounded (then they all have that paint). Q10-1 asks whether that is right.

### 9.7 Proofs, plots and stencils

- **Proof info bar.**
  - `EngravingTypes.PaintsIn` / `PaintsOnPage` (`EngravingTypes.cs:282, 408`) also read `DeepCarveLinePaint`, so line paint joins the existing "Lithichrome paint: Blue, Gold" line (`ProofInfoBar.cs:186-204`). Black and White count as paint like any other paint.
  - The finish inside adds one line, "Emblem finish: Jet Black, polished", built from `FillsGranite.ReadTag(...)` (`Name`, `Finish`) of shapes with `DeepCarveEmblemRole=granite` and of granite frost panel pieces. They are **not** counted as stone pieces in `PieceSurvey` / `FillsPerPiece`.
  - Hidden originals inside a compounded piece, and leaf overlays, are skipped, so nothing is listed twice.
- **Proof PDF/PNG.** Printed as seen. Nothing to change (`ProofService.Export.cs:203-234`). Leaf lines show the gradient (the overlay).
- **Plot page and stencils** (`PlotPage.cs`):
  - The "Emblem granite" shapes and the leaf overlays have `DeepCarvePlot=omit` and are deleted on the plot copy (`:133-137`).
  - All other fills and colours are already cleared, and every line becomes the thin black cut line (`:64, 71-77`). Paint therefore never reaches a cut file.
  - **One fix is needed:** Optimise ("weld same colour") keys each shape by its colour (`:66-67`, `ColourOf` `:199-204`). With paint and granite on, that would change today's cut output:
    - a granite frost panel would key as `"t"+Fill.Type` (a pattern fill) and weld with granite stone pieces, where today its frost shade keys as `"k"+K`;
    - a painted line would key by its paint, so black emblem lines that weld today would stop welding once painted.

    By the time `ColourOf` runs, the granite tag is already removed (`PlotDraw.ClearGranite`, `:64`) and groups are taken apart (`StripEffects`, `:63`), so the shape cannot be asked "are you in a panel or emblem" then. Fix: read the keys **before** `ClearGranite`, and use the colour the shape **had before it was coloured**:
    - a line-painted shape (valid `DeepCarveLinePaint`, 9.3 undo check): `"c" + was` (the line colour before the paint);
    - a shape for which `EmblemColours.OwnGranite` is true (a granite frost panel piece): `"k" + tag.K`, so a frost panel welds as frost, as today. ("Emblem granite" shapes are deleted by `DeepCarvePlot=omit` before this, `:133-137`.)
    - every other shape: today's `ColourOf`, unchanged. Stone pieces with granite keep today's key.

    This keeps cut files exactly as they are today. Keys are stored by `StaticID` of the plot copies, as now; the pre-read walks `PlotDraw.Deep` before `StripEffects` ungroups. Ungrouping should keep each leaf's `StaticID`; that is not yet checked live, so the safe form is to write the key as a temporary tag on the plot copy (`DeepCarvePlotKey`, removed at the end of `Make`) and have `ColourOf` read that tag first.
  - Convert outlines (`:216-229`) keys by line colour: painted lines simply stay apart. That is harmless.
- **AI/PLT export.** The AI grayscale copy already handles granite (`PlotExport.cs:186-207`). PLT sends coloured lines as they are, so check in a live CorelDRAW what pen numbers HPGL gives them (also true of filled panels today). Added to the live checks of round 4 (9d).

### 9.8 Quote: the paint packet

Owner, Q9-3: "we will for now just count how many colors are on a piece of granite and what colors they are, we will build a packet to send to deep carve and deep carve will do the processing and send a quote back based off of our packet."

So the add-on **does not price paint**. It counts, and DeepCarve prices.

- **New pure class** `Tools\Library\PaintPacket.cs` (no COM in the counting, so it can be self-tested):
  - Input: for each granite stone piece on the page (`WindowQuiet.Stones(page)`, `WindowQuiet.cs:130-152`), the paints on shapes whose middle is on that stone (the same smallest-stone rule as `StoneUnder`). A paint is a valid `DeepCarvePaint` (fill, `StillPainted`) or `DeepCarveLinePaint` (line, 9.3 undo check). Hidden originals, leaf overlays and "Emblem granite" shapes are skipped.
  - Output, one entry per stone piece: `{ piece: "Die", granite: "Jet Black", colours: 2, paints: [ { name: "Gold", kind: "Metallic" }, { name: "White", kind: "Plain" } ] }`. Gold leaf is listed as "Gold leaf", kind "Leaf". A stone with no paint is listed with `colours: 0`, so DeepCarve sees the whole stone.
  - Counted by distinct paint name per stone, nothing else (no sizes, no areas, no emblem count), as the owner asked "for now".
- **Where it goes.** Built at **Request Quote** (`ShapeBuilder\SbQuote.cs`, `SendAsync` `:400`), next to the finishing groups and services already sent, and shown on the Shape Builder page as "Paint: Die 2 colours (Gold, White)". **How DeepCarve receives it is not decided:** the quote calls proven so far (`docs\QuoteIntegration-2026-12-07.md`) have no paint field, and the add-on only sends what was proven on the site. Until DeepCarve has a field or call for it, the packet is **built, shown, logged and saved with the stone** (its `shapebuilder.quotes` entry), and the page says "Paint is not on the quote yet: DeepCarve will price it from the paint packet." No new site call is made in this plan. See Q10-4.
- The same packet can later go with an order change (`SbOrderChange.cs`); not planned now.

### 9.9 UI

All of it is in the **DeepCarve window** (5.2). There is no separate window and no "Colour emblem" button.

- **Emblem tab** (emblems, compounded pieces, and panels):
  - Paint (list: No paint, the shop's emblem paints, Show every paint).
  - Which lines (All / Outside only / Inside only), single emblem only.
  - Granite: words only, the stone's granite and which stone; **Match the stone** when they differ (9.4).
  - Finish inside (list: No granite inside, then the finishes the stone's granite has a picture for).
  - Refit (link, shown only when the inside no longer matches the emblem's outline).
  - Compound emblems / Uncompound emblems (navy), as in 9.6.
  - The tab opens with the selection's current paint and finish selected; a mixed selection shows *Mixed*.
- **Panel tab** (panels): the **Rebuild** block of 9.5 (Lines, Line width, Corners, Make rectangle, Cut as, Rebuild panel, Save as shop standard).
- **Fields and messages:** each change is one undo step, "DeepCarve: Paint", "DeepCarve: Finish inside", "DeepCarve: Rebuild panel" (`WindowPanel`, `ToolKit.Run` or the tool's own single step). Locked shapes and layers refuse them, as every window change (`TouchesSelection`). Refusals in plain words: "Select an emblem or a panel."
- **Selection rules:** emblems and panels only (`Emblems.IsEmblem`, `IsSet`, built panels). With lettering or plain lines in the selection the window shows the Mixed part, as today.
- **Toolbar:** the **Emblems** drop-down keeps Mark as emblem, Not an emblem, Compound emblems, Uncompound emblems (5.1).
- **Help:** a "Paint and finish" part and a "Rebuild a panel" part in `ui\help\emblems.md`; a line in `ui\help\paints-finishes.md` saying paint on an emblem goes on its lines and Black and White are now in the list; the DeepCarve window help gets the Emblem tab.

### 9.10 Tests

- **Self-test** (`EmblemSelfTest`):
  - The `emblems.paints` setting: parsing, unknown names skipped, and the default list.
  - Black and White are in `FillsPaints.All`; `ExactColor` never returns kind `"Plain"` (a K100 or K0 shape without a tag is not paint).
  - Reading and writing `DeepCarveLinePaint`, including `was`.
  - The plot weld key rule as a pure function: line paint tag in, `"c"+was` out; granite frost tag in, `"k"+K` out; nothing in, today's key.
  - `PaintPacket`: two stones, paints on each, a paint on no stone, the same paint twice on one stone (counted once), leaf named as leaf, a stone with no paint listed with 0.
  - `DeepCarvePanelBuild`: write and read; reading old panels from ring specs (no ring, single, single-frost, double), from `DeepCarvePanelShape` (scallop) and from `DeepCarvePanelEdges` (outline); unreadable values fall back to the defaults.
  - Window kinds (`WindowSelfTest`): emblem alone, emblem + panel, two panels, emblem + text, compounded piece, piece + emblem give the parts of 5.2.
- **CorelDRAW probe** (`EmblemProbe`, blank document, never a real order file):
  1. Paint a 3-curve rose Gold. Every line is `#82743D` and tagged. Ctrl+Z leaves a tag that is then ignored.
  2. Put the rose on a Jet Black stone piece and pick Polished inside. There is one "Emblem granite" shape at the back, Jet Black polished, with `DeepCarveGranite` and plot-omit, and the lines are unchanged. Change the finish to Steeled: same shape, still Jet Black.
  3. Change the stone to Imperial Gray with a Granite tab click: the rose's inside becomes Imperial Gray, still Steeled.
  4. Move the rose onto a second stone of another granite: the window offers Match the stone; nothing changes until it is pressed.
  5. Gold leaf on the rose: a leaf overlay with the gradient on each line, plot-omit; the plot page has only the black cut lines.
  6. Compound the rose with a painted panel: every line of the piece has the rose's paint, the joined outside line too, and the panel's granite part is cut under the rose.
  7. Change the compounded piece's paint, then Uncompound: no warning, and the originals carry the new paint.
  8. On the plot page there are no granite or leaf shapes, every line is black, and Optimise welds no granite panel piece into a stone piece. Compare the Optimise result of the same drawing with and without paint and finish: the cut shapes are the same.
  9. A filled double-line panel: Rebuild as Single line: one ring left, its paint kept, the frost piece keeps its granite and finish; Ctrl+Z once brings back the double line. Rebuild as Sunk panel: no rings, `DeepCarveEngrave = Sunk panel`. A scalloped rectangle panel with Corners Square: square corners. The shop's `panels.defaults` is unchanged after all of these.
  10. Run Panels swap on a granite panel, then rebuild: the frost piece keeps its granite (new finish after the swap, tag written) and the rings keep their paint.
  11. Paint the "IHS" text in an emblem, then pick a finish inside: the finish goes on (the paint tag is on the text, not the group).
  12. A one-curve emblem: "Outside line only" asks to break apart; Ctrl+Z once takes back the colouring only, a second Ctrl+Z the break apart.
  13. The paint packet for a page with two stones, Gold and White on the die and nothing on the base: "Die 2 (Gold, White)", "Base 0".

### 9.11 Open questions for the owner

Answered (revision 4, owner 2026-12-08 late night; section 8):
- **Q9-1 Paint list:** yes, Black and White go in the main Paint tool too (9.2).
- **Q9-2 One granite or several:** no different granite colours, only different textures; and the granite is the stone's (9.4).
- **Q9-3 Quote:** count the paint colours on each granite piece and which; a packet for DeepCarve, which prices it (9.8).
- **Q9-4 Joined outside line:** the compounded emblem is all one paint (9.6).
- **Q9-5 Gold leaf on lines:** OK, filled with the gradient (9.3, leaf overlay).

Still open:
- **Q9-6 One-curve emblems.** A line's colour covers the whole curve. To paint only the outside line of an emblem drawn as one curve, DeepCarve must break it apart first (asked each time, its own undo step). Is that OK? Outline-only panels are never broken apart, so their paint always goes on all their lines.
- **Q10-1 After Uncompound.** The pieces come back with the paint they had before Compound, unless the paint was changed while they were compounded (then they all keep the new paint). Is that right, or should Uncompound always give each one back its own old paint?
- **Q10-2 Sunk panel.** Planned as the panel area with no lines, marked "Sunk panel" for the proof, with the finish you pick inside. Does a sunk panel need anything else drawn (a line around its edge, a different depth or cut)?
- **Q10-3 "Take off rounds".** Planned as: scalloped corners and rounded rectangle corners become square; a panel drawn with a rounded or arched top becomes a rectangle only with **Make rectangle**. Is that what you meant by rounds, or something else (for example the round ends of a serpentine panel)?
- **Q10-4 Paint packet.** How should DeepCarve receive the packet: a field on the quote, a note, or a file? Until that is set up on DeepCarve's side, the add-on builds and shows it but does not send it.
- **Q10-5 Emblem on two stones.** An emblem whose middle is on one stone but which hangs over another takes the granite of the stone under its middle. Is that OK, or should it be refused or split?

## 10. Owner's answers, round 2 (2026-12-08 late night) — these override anything above
- **Q9-6 (paint only the outside line of a one-curve emblem):** owner did not understand the question. Decision: **no
  break-apart**; the paint always goes on the whole emblem (all its lines). Nothing to ask again unless the owner wants it.
- **Q10-1 Paint after Uncompound:** either is fine: **offer both** in the floating panel when uncompounding: "Take back its
  old paint" (default) or "Keep the compounded paint".
- **Q10-2 Sunk panel look:** **no lines**, and a **very light shadow on the inside** of the panel.
- **Q10-3 Take off rounds:** **yes, square corners**.
- **Q10-4 Paint packet:** **one field per paint colour**, each with the **total square inches** that paint covers (helps
  price leafing). Sent to DeepCarve as part of the quote packet.
- **Q10-5 Emblem across two stones:** it belongs to the stone it is **50% or more** on (by area).

## 11. Build spec (2026-12-09) — binding for the 6 rounds

Sections 8, 9 and 10 override sections 1-7, and 10 overrides 9. This section follows them and is the build contract. Paths are relative to `src\DeepCarveForCorel\` unless noted. Every comment cites the owner and the date (for example `// owner, 2026-12-08: whole emblem painted, no break-apart`). The word is always **paint**. No vendor emblem tool or data is opened or copied; Monu-Cad demo data is read-only.

**Rules for every round**
- Each CorelDRAW change is **one undo step**: `Pieces.RunQuiet` (`Pieces.cs:301`) for Compound, Uncompound and rebuilds; `WindowPanel` "DeepCarve: <label>" for window fields. Never a `ToolKit.Run` inside another.
- The user's shapes are never lost. Work on copies; a `finally` deletes every temporary shape; on failure "Could not <do it>: <reason>. Nothing was changed."
- Build check: `tools\check-build.ps1 -Name emblems` prints 7 OK lines; `node --check` on every changed `.js`; `node ui\shapebuilder\sb-selftest.js` and `node ui\proof3d\p3-selftest.js` pass.
- Pure code (no COM) goes in `*Rules` / static helpers with self-tests in `Tools\Library\EmblemSelfTest.cs` (namespace `DeepCarve.Corel.Tools`, `internal static List<string> SelfTest()`), added once to the list at `tools\check-build.ps1:59`.
- Code only: no install, no CorelDRAW, no real `%LOCALAPPDATA%` files, no production writes.

### 11.1 Tags (all through `ToolKit.SetTag` / `GetTag`, added to the tag list comment at `Tools\ToolKit.cs:198-236`)

| Tag | On | Values |
|---|---|---|
| `DeepCarveEmblem` | emblem / set group / originals sub-group / made line | `1`, `set`, `original`, `part` |
| `DeepCarveEmblemRole` | made or helper shape | `detail`, `outer`, `granite`, `leaf` |
| `DeepCarveEmblemSet` | set group | new `Guid.ToString("N")` |
| `DeepCarveEmblemOrder` | set group | per original, bottom to top: layer name and anchor (0/1) joined by a bar, entries by `;` (2.3); bar, `;` and backslash escaped |
| `DeepCarveEmblemParts` | set group | node counts of made parts, `;`-separated, in child order |
| `DeepCarveEmblemPaint` | set group | the piece's one paint name, empty = no paint (round 5) |
| `DeepCarveEmblemAnchor` | neighbour shape | `<set id>:<n>` |
| `DeepCarveEmblemVersion` | set group | `1` |
| `DeepCarveLinePaint` | painted line leaf | JSON `{"paint","type","was"}` (9.3) |
| `DeepCarvePanelBuild` | frost piece or outline | JSON of `PanelsOptions` (round 6) |
| `DeepCarvePanel` | panel shadow (new value) | `shadow` (round 6) |

**What counts as one emblem (member).** `Emblems.Members(ShapeRange)`: each top-level shape or group tagged `DeepCarveEmblem=1` is one member. A **built panel** (owner Q2) is one member made of every top-level shape with the same `DeepCarvePanelId` (`PanelsModel.IdTag`); it needs no mark and keeps all its panel tags. A set group is one member only for Uncompound.

### 11.2 Round 1: Mark

Files:
- New `Tools\Library\Emblems.cs`: constants above; `IsEmblem(Shape)` (`1` or built panel), `IsSet`, `IsOriginal`, `IsPart`; pure `IsEmblemValue(string)`, `IsSetValue`, `IsOriginalValue` (null / unknown = false); `Members(ShapeRange)`; `Mark(ShapeRange, bool on)`.
- New `Tools\Library\EmblemTools.cs` (pattern `LibraryTools.cs:14-22`), `Group = "Emblems"`, its own toolbar drop-down (owner Q1): `emblems.mark` "Mark as emblem" (Ctrl takes the mark off), `emblems.unmark` "Not an emblem", `emblems.compound` "Compound emblems", `emblems.uncompound` "Uncompound emblems". `Settings()`: `emblems.paints` (round 5).
- `Tools\ToolCatalog.cs` after `:194`: `Add("emblems", EmblemTools.Tools, EmblemTools.Settings);`. Toolbar wiring: `AppUI.xslt`, `make-workspace.ps1`, `DeepCarveMenu.cs`, tooltip and glyph in `Workspace\ToolsToolbarHost.cs:35-60`. `MyButtons.ButtonCaption`: "Emblem", "Not emblem", "Compound", "Uncompound".
- `ToolKit.Leaves` (`ToolKit.cs:268`): does not walk into a group tagged `DeepCarveEmblem=original`. Review every caller (`grep ToolKit.Leaves`) and list any that must still see them (save-grayscale and Bring back must: they use `FillsGranite.PageShapes`, check).
- `Tools\Library\MonuCadImport.cs:187` and `:276`: `ToolKit.SetTag(s, Emblems.Tag, "1")` on each drawn "Emblem" group (owner Q3).
- Mark refuses locked shapes, granite pieces and mark layers: "A granite piece can't be an emblem. Leave it out of the selection."
- Help stub `ui\help\emblems.md` and its `index.json` entry.

Self-tests: tag value parsing; `Members` grouping rule as a pure function over `(id, mark, panelId)` rows.

### 11.3 Round 2: Compound and Uncompound, plain

`Emblems.Compound()` and `Emblems.Uncompound(ShapeRange, bool keepPiecePaint)` in new `Tools\Library\EmblemCompound.cs`; pure helpers in `Tools\Library\EmblemRules.cs`.
- Gather and refusals as section 3 steps 1-3 (locked, PowerClip, granite piece, bitmap or artistic media, mark layer, master layer, different pages, already a set: "Uncompound it first, then compound all of them together").
- Order: `EmblemRules.Sort(IList<(int Layer, int Z, int Pick)>)` (layer rank from `ArrangeShapes.LayersBottomUp`, then `ZOrder` descending; ties keep selection order).
- Touching (owner Q4): box test, then silhouette intersect. `EmblemRules.Clusters(int n, IList<(int,int)> links)` returns the largest cluster; the others are left out with "The cross does not touch the others, so it was left out." Refuse only when fewer than two touch: "Select two or more emblems that touch."
- Made parts this round are plain copies of each member (tagged `part`/`detail`). Originals sub-group, anchors, order tag, layer moves, select the result: section 3 steps 15-17. Failure path: steps 22-23.
- Uncompound: section 4 steps 1-2, 4-7 (no warnings yet). Accepts a lone `original` sub-group. Layers looked up by name on the page the piece is on now.
- Order tag: `EmblemRules.WriteOrder(list)` / `ReadOrder(text, childCount, out string problem)` never throws.

Self-tests: sort (two layers, ties, empty, one item); clusters (one alone, two pairs, all touching); order tag round trip with `|`, `;`, `\` in layer names, a wrong count, a missing field, version `2` refused with a message.

### 11.4 Round 3: Clipping

- `LinesGeometry.OuterOutline(Curve)` (new internal, next to `OuterSubPaths` `:345`): a new curve of the closed subpaths inside no other closed subpath.
- `Emblems.Silhouette(member)`: closed subpaths only, then `OuterOutline`, unioned with `WeldEx` union; text through a converted copy. Empty: "The cross has no closed outer line, so DeepCarve can't tell where it covers the others. Close its outline first." (owner Q8).
- Cover, line clipping last crossing first, fill / stroke split, edge sorting (drop / seam / outer), joined outline as a line only at the back with the top member's line thickness and colour: section 3 steps 7-14, as written.
- Leftover pieces shorter than 0.01 in are dropped.
- Pure 2-D twin in `EmblemRules`: `ClipPolyline(points, polygon)` (split at all crossings, keep pieces whose midpoint is outside) and `SortEdge(edgePiece, cover, below)` returning `Drop`, `Seam` or `Outer`.

Self-tests: a square cut by a 32-gon circle (pieces, lengths within 0.001); a line crossing the cover three times; three polygons sorted into drop / seam / outer, the top member included.

### 11.5 Round 4: Polish

- Uncompound checks (section 4 step 3): effect on the group, node counts against `DeepCarveEmblemParts`, line colour against the set's `DeepCarveEmblemPaint` (round 5). One `ToolDialogs.Confirm`; No changes nothing.
- Size question above 5,000 leaves or 200,000 nodes; `RPC_E_SERVERFAULT` retry with Optimization off.
- `EmblemProbe.Run(Document)` (section 6.2, blank document it makes and closes unsaved), not run by the build.
- Help, docs and change log as section 5.

### 11.6 Round 5: Paint, finish inside, DeepCarve window, paint packet

**Paint** (section 10: **the whole emblem is painted**; there is no "Which lines" and no break-apart).
- `Tools\Fills\FillsPaints.cs`: add Black `#000000` and White `#FFFFFF`, kind `"Plain"`, at the **end** of `All` so no position changes; `ExactColor` skips kind `"Plain"` (owner Q9-1). Check callers that count `All` (the "21 Lithichrome" text, palette file).
- New `Tools\Library\EmblemColours.cs`: `PaintLines(Shape emblem, Paint p)` (every line leaf: `Outline.Color`, `DeepCarveLinePaint` with `was`; text leaves filled with `FillsPaints.Put`, tag on the text only); `NoPaint`; leaf overlay for Gold / Silver / Copper leaf (`Outline.ConvertToObject`, leaf gradient, role `leaf`, `DeepCarvePlot=omit`, just in front of its line); `LinePaintOf(Shape)` trusts the tag only while the colour matches; `OwnGranite(Shape)`.
- Pure: `EmblemColours.ParseLinePaint(json)`, `WriteLinePaint`, `ShopPaints(string setting)` (default `Black|White|Gold|Silver|Bronze|Gold leaf`, unknown names skipped).
- Filled panel rings: `FillsPaints.Put` + `DeepCarvePaint` (they are areas).
- `FillsPaints.PaintSelection`: emblem branch paints lines, never a fill.

**Which stone** (owner Q10-5: the stone it is **50% or more** on, by area).
- New `Tools\Library\EmblemStone.cs`: `Under(Shape emblem, List<Shape> stones)` — the emblem's silhouette area; for each stone whose box meets it, the area of silhouette ∩ stone curve (`WeldEx` intersect, `Math.Abs(Curve.Area)`), temporary curves deleted.
- Pure `EmblemStone.Pick(double emblemArea, IList<(string Key, double Overlap, double StoneArea)>)`: the stone with overlap ≥ 50% of the emblem's area (a tie: the smaller stone); none at 50%: the largest overlap; no overlap: null. `WindowQuiet.StoneUnder` (letters) is **not** changed.

**Finish inside**: 9.4 as written, with `EmblemStone.Under` in place of `StoneUnder`. "Emblem granite" shape, `FillsGranite.Put` then `WriteTag`, `DeepCarvePlot=omit`; Refit; Match the stone; `FillsActions.Apply` refills emblem granite on changed stones; swap and whole-page loops skip `OwnGranite` shapes.

**Compound and paint** (replaces 9.6 where they differ).
- At Compound the **made parts** take the top emblem's paint; the originals are **not** repainted. The set gets `DeepCarveEmblemPaint`.
- A paint change on a compounded piece paints the made parts and updates `DeepCarveEmblemPaint`; the hidden originals keep their own paint.
- Uncompound offers (owner Q10-1) **"Take back its old paint"** (default) or **"Keep the compounded paint"**. In the DeepCarve window these are two choices under the Uncompound button. The toolbar uses the default and says "Each emblem took back its old paint. To keep the piece's paint, uncompound from the DeepCarve window." Keep: `PaintLines` on each original with the set's paint, inside the same undo step.

**DeepCarve window.**
- `Docker\WindowRead.cs` / `WindowRead.Kinds.cs`: new fact `Emblem` (`IsEmblem` or `IsSet`); emblem data: paint (or *Mixed*), stone granite and stone name, finish, `canCompound` with reason, `isSet`, `refit`, `mismatch`.
- `Tools\Window\WindowKinds.cs`: `Emblem = "emblem"` in `All`; `Part` returns it after `Piece`, before `Panel`; `Classify`: emblems alone or with panels → `emblem`; only panels → `panel` (with a new Emblem tab); emblem with text or lines → `mixed`.
- `Tools\Window\WindowAllow.cs`: `RunIds` += `emblems.compound`, `emblems.uncompound`; `SetFields` += `emblem.paint` "Paint", `emblem.finish` "Finish inside", `emblem.refit` "Refit", `emblem.match` "Match the stone", `emblem.uncompound` "Uncompound emblems" (value `old` / `keep`).
- `Docker\WindowPanel.cs`: those fields, each one undo step, `TouchesSelection` true.
- `ui\window\views\emblem.js` (new, pattern `views\panel.js`), registered in `ui\window\window.js` / `window.html`. Words: "Paint", "No paint", "Show every paint", "Granite: Jet Black (from the Die)", "No stone under this emblem: put it on a granite piece first", "Finish inside", "No granite inside", "Refit", "Match the stone", "Compound emblems", "Uncompound emblems", "Take back its old paint", "Keep the compounded paint", "One paint for the piece: Gold (from the rose)". `ui\window\mock.js` gets an emblem and a compounded piece. `docs\DeepCarve-Window-Menus.md` updated.

**Proof and plot**: 9.7 as written. Pure `EmblemRules.PlotKey(linePaintTag, graniteTag, today)`.

**Paint packet** (owner Q10-4: one field per paint colour with its **total square inches**).
- New `Tools\Library\PaintPacket.cs`.
  - Pure: `PaintPacket.Add(Dictionary<string, PaintUse> totals, string paint, double sqIn)` and `Totals(...)` → list sorted by name, rounded to 0.1 sq in, zero entries dropped. `LineArea(length, width)` = length × width.
  - Area of a use: a fill paint (`DeepCarvePaint`, `StillPainted`) = `|Curve.Area|` of the shape (text read through a converted copy); a line paint (`DeepCarveLinePaint`, valid) = `Curve.Length × Outline.Width`; leaf keeps its own name ("Gold leaf"). Leaf overlays, "Emblem granite" shapes and hidden originals are skipped (the compounded piece counts its made parts with the set's paint).
  - Which stone: each painted top-level shape (an emblem counts as a whole) goes to `EmblemStone.Under` (50% rule); lettering uses the same rule. A paint on no stone is logged and left out.
  - `ForPiece(string pieceKey)`: read only through `ToolKit.Look` on the drawing in front; finds the stone parts on stone pages (not face pages: `SbLinks.Mark(page) == null`; no previews, no end views) whose key matches, counts the paint on them, and returns `IList<PaintUse>`. Never throws: an empty list on any problem, with a log line `paint packet: ...`.
  - **Piece key** = the key the Shape Builder already uses for one piece of a stone (`BandKeys.PieceKeyOf` in `Tools\Bands\BandKeys.cs`; it was written out in `ShapesBand.cs` until the band builder plan moved it, 2026-12-14): from the part's `DeepCarveShape` tag, `stone + "|" + (pieceId ?? first part of partId before "-" ?? part)`. A single stone's piece is `"<stone>|main"`. One pure helper `PaintPacket.PieceKeyOf(JObject tag)` with a self-test on single-stone, assembly (`p2`), and wing (`p2-wingL`) tags.
- New `ShapeBuilder\PaintCount.cs`, **exactly** the shape the Pricing branch defines, in namespace `DeepCarve.Corel.ShapeBuilder`:
  ```csharp
  internal static class PaintCount { internal static Func<string /*pieceKey*/, IList<PaintUse>> Source; }
  internal sealed class PaintUse { public string Paint; public double SquareInches; }
  ```
  No other member and no other file in `ShapeBuilder\` is changed on this branch (Pricing owns `SbQuote.cs` and the quote packet).
- `AddonRuntime.EnsureStarted()`: first line inside the lock, `ShapeBuilder.PaintCount.Source = Tools.PaintPacket.ForPiece;` (comment: owner, 2026-12-09, paint packet for the quote).

Self-tests: shop paint list; Black / White present and `ExactColor` ignores them; line paint tag round trip; `EmblemStone.Pick` (70/30 → first; 50/50 → smaller stone; 40/35/25 → largest; none → null); `PlotKey`; packet totals (same paint on two shapes added, line area, rounding, zero dropped); `PieceKeyOf`; `WindowSelfTest` new cases (emblem alone, emblem + panel, two panels, emblem + text → mixed, compounded piece).

### 11.7 Round 6: Panel rebuild in the DeepCarve window

- `Tools\Panels\PanelsOptions.cs`: `Types` += `sunk`; `ToJson` / `FromJson`. `Tools\Window\WindowContract.cs:79`: `("sunk", "Sunk panel")`.
- `PanelsBuilder` writes `DeepCarvePanelBuild` on every build; `PanelsModel.CopiedTags` += `DeepCarvePanelBuild`, `DeepCarveLinePaint`.
- Pure `PanelsOptions.ReadOld(ringSpecs, shapeTag, edgesTag, defaults)` for panels without the tag (9.5 step 2).
- **Sunk panel** (owner Q10-2: **no lines, a very light shadow inside**): the panel area with no rings (as `frost`), tagged `DeepCarveEngrave = Sunk panel`, finish inside as chosen. Shadow: one fill-only shape = panel area minus the panel area moved right and down by `d`, so a thin band shows along the top and left inside edges. Pure `PanelsOptions.ShadowOffset(w, h)` = 3% of the smaller side, kept between 0.05 and 0.15 in. Filled CMYK K 12, no outline, tagged `DeepCarvePanel=shadow`, same `DeepCarvePanelId`, `DeepCarvePlot=omit`, `Pieces.PieceTag=0`. A rebuild deletes and remakes it; a lined style deletes it.
- **Corners Square** (owner Q10-3: take off rounds = square corners): scallop off, rectangle corner radii set to 0. A curve with drawn rounds offers **Make rectangle** ("The arched or rounded top becomes square.").
- Rebuild block on the Panel tab (`ui\window\views\panel.js`): Lines, Line width, Steeled band / Bar, Corners, Make rectangle, Cut as, **Rebuild panel**, small **Save as shop standard**. Shows the selected panel's own values. `WindowAllow.PanelActions["panels"]` += `rebuild` (options passed, saved defaults untouched); field `panel.rebuild` "Rebuild panel". "Uncompound first" on a panel inside a compounded piece.
- Colours survive: 9.5 step 5 (rings keep paint, frost granite refitted with `Put` + `WriteTag`, `PanelsSwap` granite branch).

Self-tests: `DeepCarvePanelBuild` round trip; `ReadOld` (no ring, single, single-frost, double, scallop, outline, unreadable → defaults); `ShadowOffset` (small, large, clamps); `sunk` is a known type.

### 11.8 Risks

- **Hidden originals** may show in CorelDRAW's own DXF / PDF export, and may count for Align, snapping and the group box (live check, round 4).
- **Tools that walk groups themselves** (Panels, Lines checks) each need the `original` skip.
- **Built panel as a member** is several loose shapes; grouping them into the originals sub-group must keep their `DeepCarvePanelId` so Panels finds them after Uncompound.
- **Booleans not tried live** (`WeldEx`, `GetIntersections`, `MoveToLayer` in groups).
- **Paint area is an estimate** (line length × width); the help page says so.
- **PaintCount.Source** uses COM: Pricing calls it on the UI thread. It never throws.
- **Merge**: `PaintCount.cs` must stay byte-for-byte the shape above; no edits to `SbQuote.cs` on this branch.
- **Black and White** in `FillsPaints.All`: guarded by `ExactColor` skipping `"Plain"`.
- **Shadow shape** carries `DeepCarvePanel=shadow`, a new value; every Panels reader of that tag must treat it as neither panel, ring nor outline.
