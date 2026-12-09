# Granite pieces (snapping, joint lines, moving with a piece)

Added 2026-12-03. Snap together (On / Off) and Redraw joint lines are in the **Shapes** drop-down, section **Granite pieces**; Mark as granite piece and Not a granite piece are in the **Granite** drop-down, section **Pieces** (since 2026-12-06; also in the DeepCarve menu). The automatic part runs on every drawing once any DeepCarve toolbar or docker has loaded (`DocumentEvents.Start` calls `Pieces.Start()`), so the toolbar does not need to stay visible.

Code: `src\DeepCarveForCorel\Tools\Pieces\` (`Pieces.cs` reading the drawing, joint lines and the tools' work, `Pieces.Watch.cs` the events: watching moves, telling a move from Undo, the follow-up after a move, and tidying joint lines when shapes are made or deleted (split out 2026-12-07), `PiecesGeometry.cs` the box rules with `SelfTest()`, `PiecesTools.cs` the tools and presets) and the per-drawing events in `Tools\DocumentEvents.cs`. User article: `ui\help\snapping.md`.

## What is a piece

Top-level shapes only:
- a stone shape builder part (`DeepCarveShape` tag; not the live preview),
- a shape marked `DeepCarvePiece` = `1` (**Mark as granite piece**),
- a shape with granite on it (`DeepCarveGranite`), or a group whose granite part is half or more of it (an inserted vase).

`DeepCarvePiece` = `0` (**Not a granite piece**) means never a piece. Ctrl on either mark tool clears the mark. A granite shape lying half or more on a larger piece (a polished face inset) is not a piece: it rides on that piece.

## Riders

Anything half or more (by bounding box) on a piece moves with the smallest such piece; a piece resting on the top edge of another moves with the one below, and so on, so the base carries the margin, the die, the vases and their lettering. Never moved: locked shapes, shapes on locked, hidden or master layers, joint lines, the proof info bar (`DeepCarveProofInfo`) and guidelines. Riders follow a move only, never a resize or rotate.

## How a move is caught

`DocumentEvents` raises `ShapeMoved`, `ShapeTransformed`, `ShapeCreated`, `ShapesDeleted` and `Activated` per drawing (hooked on open/new, unhooked on close). On selection change the selected pieces and their riders are noted; after a move, about 120 ms later at Background priority (retried while a mouse button is down), a move where every selected shape moved by the same amount with no size or angle change is handled in one `ToolKit.Run` step. DeepCarve's own tools are not seen (ToolKit.Run turns events off); `ToolKit.Run` calls `DocumentEvents.ToolFinishedNow(doc)` afterwards so the note is taken again.

**Undo.** The follow-up (riders, snap, joint lines) is a second undo step after the user's move: Ctrl+Z first undoes the follow-up, then the move. A move counts as Undo only when it exactly reverses the last move (or its snap) and the follow-up is no longer as it was left (`LastMove` per drawing, `LooksLikeUndo`). So a nudge back is not mistaken for Undo.

## Snapping

The lowest moved pieces are checked against fixed pieces below that overlap them sideways. Within the snap distance (above, or slightly sunk in), the whole moved group is set exactly on the piece below. With centering on, it is also centered, but only when its middle is already in the middle third of the piece below. A piece that was resting on that same piece is kept off it only for a deliberate lift (`|dy| > |dx|`); a sideways slide with some drift snaps back down.

Boxes, not true outlines: a serp or rounded top counts at its box top; a rotated shape uses its rotated box.

## Joint lines

0.5 pt, 20% gray, only along the touching part of the edges (top-to-bottom and side-by-side joints). Each is named "Joint line" and tagged `DeepCarveJoint` = `1`, `DeepCarveJointOf` = the two piece ids, and `DeepCarvePlot` = `omit`. They live on a **"Joint lines"** layer per page: printable and visible, locked except while DeepCarve edits it (the active layer is put back). Older joint lines on design layers are recognized and replaced at the next redraw.

- Redrawn only when they would change (no empty undo steps).
- After a delete: only joint lines whose pieces are gone or no longer pieces are removed. After a paste or duplicate of a piece: only missing joint lines are added. Undo/Redo of these steps sets nothing else off.
- Never plotted: `PlotDraw.AlwaysOff` (joint tag or the layer) drops them from plot pages and cut exports; the Plot tab does not list them and the plot page does not count them. Public check: `Pieces.IsJoint(Shape)`.
- Not covered (no CorelDRAW event): a piece losing its granite or being ungrouped without a delete keeps its joint lines until the next move or **Redraw joint lines**.

## Tools

| Id | Caption | Notes |
|---|---|---|
| `shapes.pieces-snap` | Snap together: On / Off (was Snap pieces together, toolbar round 3) | Toggle; the caption follows the setting (refreshed on every read and when `tools.json` changes) |
| `shapes.pieces-mark` | Mark as granite piece | Ctrl: clear the mark |
| `shapes.pieces-unmark` | Not a granite piece (was Not a piece; Granite > Pieces since 2026-12-06) | Ctrl: clear the mark |
| `shapes.pieces-joints` | Redraw joint lines | Removes them when joint lines are off |

## Presets (Settings page, Shapes)

| Key | Label | Default |
|---|---|---|
| `shapes.pieces-snap` | Snap together (was Snap pieces together; key kept, 2026-12-07) | on |
| `shapes.pieces-snap-distance` | Snap distance | 1.0 in (0.05 to 12) |
| `shapes.pieces-center` | Center tablets when snapping | on |
| `shapes.pieces-joints` | Show joint lines | on |
| `shapes.pieces-move` | Move items with their granite piece | on |

The on/off presets are SettingDefs with Unit `on/off` (shown as switches); `Pieces.On` reads both 1/0 and true/false.

## Not tried in CorelDRAW yet

Whether ShapeMove/ShapeTransform reach a .NET add-on and how often per gesture, whether Undo/Redo raise ShapeMove, event order, and how the 120 ms wait feels while dragging and nudging.

## Added 2026-12-04

`PieceRoles` (piece types with a stacking level) feeds `PieceItem.Level`; Snap only drops a piece onto a lower
level. A JSON `DeepCarvePiece` tag counts as marked. See `docs/tools/shapes.md` and `ui/help/stone-pieces.md`.
