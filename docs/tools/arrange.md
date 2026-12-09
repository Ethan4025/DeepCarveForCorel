# Arrange tools

The **Arrange** drop-down of the DeepCarve Tools toolbar (also in the DeepCarve menu). The **Macros** drop-down was retired in this round: its page, layer and open-by-number tools moved here (the page tools were removed again on 2026-12-06) (their ids keep the `macros.*` names so saved values and test scripts keep working), and the rest was removed (see the end). Code: `src\DeepCarveForCorel\Tools\Arrange\`.
Every tool that changes the drawing is one Ctrl+Z, works in inches while it runs and puts your ruler units back afterwards.

## Arrange

### Copy and flip

**Mirror copy** — Copies the selected objects and flips the copy across the center of the largest object behind them (the die or panel they sit on). Text is moved to its mirrored place but not flipped, so it stays readable; text inside a group is flipped back too. The copies are left selected.
- Ctrl: click the object to mirror on (Esc or waiting 30 seconds cancels).
- Different from the old add-on: if nothing is behind the selection it says so and tells you to Ctrl+click, instead of guessing.

**Reverse layout** — Flips the whole selection left to right across its own center. Text (also inside groups) moves to its mirrored place but stays readable.

### Size

**True size from a line** — Draw a straight line across a dimension you know, select it and the artwork (Shift+click), then run it. It asks:
- Real length (inches, or 3'6", 1 1/2, 120mm, 2.5cm),
- Straighten the line: No / Horizontal / Vertical (suggested from the line's angle), turning the line and artwork together,
- Delete the line afterwards (remembered).
It scales the line and artwork together (text sizes too) about their center.
- Fixed: the old Auto Size left the units changed afterwards; here they are always put back.
- If more than one loose straight line is selected it asks you to select just one, instead of picking one at random.

**Scale to line** (was Scale to stroke line) — Same idea without questions: select a line drawn across a stroke and the artwork; both are scaled so the line is the preset length. The line is kept (delete it yourself).
- Ctrl: change the length. Preset `arrange.line-length` = 0.09 in (Settings > Arrange, *Stroke line length*).
- Fixed: the old ReSizeTo09 failed after resizing (it used the wrong page object).

### Layers

**Each object on its own layer** — Puts each selected object on a new layer of its own (named after the object, or "Object 1", "Object 2"...). The new layers sit where the objects were, so the stacking order does not change. Objects on master layers (they belong to every page) and objects picked inside a group are left alone, and you are told how many.
- (The old Ctrl variant, merge all layers, now does nothing here: use **Merge layers into one**.)

### More layer tools (from the retired Macros drop-down)

**Delete empty layers** — Deletes the empty layers of the active page and says how many. Master, guides, grid and desktop layers are never deleted, and a page always keeps at least one layer.

**Merge layers into one** — Moves everything on the active page onto its bottom layer, renamed "Layer 1", keeping the stacking order, and deletes the emptied layers. If any layer is hidden or locked it asks first (their objects become visible and editable). Locked objects keep their lock.

### Open

*Removed 2026-12-05 (owner):* the Open design by number tool and its Artwork folder setting (`paths.artwork`).
- A drawing that is already open is brought to the front instead of opened twice.
- Import goes onto the active layer; if that layer is locked, hidden or a guides layer it says so instead of failing.
- Not found: offers to show the DeepCarve orders.
- Dropped: the old online download fallback (no network calls) and the separate "Open By Control Number" folder (DeepCarve orders replace it).

## Automatic

**New drawing** — Page 1 of every new drawing is named with today's date. Turn it off with the flag `macros.date-new-pages` = false in `%LOCALAPPDATA%\DeepCarveForCorel\tools.json` (this flag is not on the Settings page). It works on the new drawing itself, never on whichever drawing happens to be active.

**Opened drawing** — The opened drawing's own window zooms to fit its page (in `FillsAuto.Opened`, before the granite question). Flag `tools.zoom-on-open`, on by default, shown on the Settings page under Arrange (*Zoom to the page when a drawing opens*).

## Removed in toolbar round 2 (owner, 2026-12-06)

- **Invert selection** (`arrange.invert`; ArrangeSelect.cs deleted).
- The whole PAGES section: **Revision page** (`arrange.revision`), **Name page with today's date** (`macros.page-date`),
  **Fit page to artwork** (`macros.page-fit`) and **Square page (whole inches)** (`macros.page-square`). Their code is deleted
  (ArrangePages.Revision / Ordered / LayerFor / Square / NameWithDate, ArrangeShapes.PageBackToFront / FreePageName), except
  ArrangePages.FitToArtwork, kept for the DeepCarve window's page preset (the hidden id `macros.page-fit` was removed 2026-12-06, T1), and the
  automatic naming of page 1 of new drawings (`macros.date-new-pages`).
- **Edit artboard** took the PAGES section's place (2026-12-06, with the DeepCarve window): Arrange > Page > Edit artboard
  (`arrange.edit-artboard`) only shows the DeepCarve window (never hides it), and works with a closed subscription.

## Removed with the Macros drop-down (2026-12-03)

These were CorelDRAW built-ins with a DeepCarve button on top, so they were taken out with their three presets (`macros.nudge`, `macros.turn`, `macros.scale`) and `MacrosTransform.cs`:

- the eight nudges (Move up / down / left / right and the diagonals),
- Turn 0.1° left / right and Turn 90° left / right,
- Grow 5% / Shrink 5%,
- Wireframe / enhanced view,
- Delete all guidelines,
- Redraw the screen (DeepCarve tools always redraw when they finish).

Use the arrow keys, the Transform docker and the View menu instead.

## Not carried over

- Close and New (`File.CloseAndNew`): skipped, CorelDRAW's own File > Close and File > New do this.
