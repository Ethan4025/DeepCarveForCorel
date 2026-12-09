# Panels tools

The **Panels** drop-down on the DeepCarve Tools toolbar (also in the DeepCarve menu) and the **Panels** tab of this docker. Every tool is one [[Ctrl+Z]].

## The Panels tab

**Sizes** on this tab are in inches. Type whole numbers and decimals only, like `12` or `1.5`; fractions and typed units (`1/8`, `6mm`) are refused. (The old in / mm choice is gone: a saved mm choice now shows inches, and the saved sizes are the same.)

**Standard panels**: the settings for building a panel.

| Setting | What it does |
|---|---|
| Type | Steeled panel only, Single line, Single line and steeled band, Double line, Sunk panel (no lines and a very light shadow inside; added 2026-12-09) |
| Line Width | Width of each black line (0.09 in) |
| Steeled band | The outer steeled band (Single line and steeled band) |
| Bar line | The steeled bar between the two lines (Double line) |
| Scallop corners, Radius | Rounded-in corners |
| To inside | Builds the lines inward, so the outer edge stays on your shape |
| Filled panel | On: solid steeled and black pieces. Off: one outline for cutting |
| Re-create panel | Replaces the panel shape with a rectangle. Turn off for arched or serpentine panels |
| Offset | Builds the panel this far outside (+) or inside (−) the selected shape |
| Text spacing | From the baseline of one line to the capital height of the next (0.375 in) |
| Panel spacing | Above the first line and below the last. Empty = the text spacing |
| End spacing, F / E | F: the margin at each end (empty = the tallest capital height). E: the whole panel width |

**Build panel** (navy) builds with what is on screen. **Save as defaults** keeps the values for next time and for the toolbar.

**Spacing** and **Text**: see the tools below.

## The tools

The panel options are on the **Panels** tab of this docker; the drop-down has no separate entry for them. Hold [[Ctrl]] on **Build panel** to open the tab, or use **DeepCarve > Show DeepCarve Tools docker**.

**Build panel** builds a panel around the selection with the **saved** settings. *Ctrl: open the Panels tab.*
- Select the lettering, a panel shape, or both.
- Paragraph text and text with several lines is first split into single lines.
- Lettering outside a panel gets a new panel and its lines are respaced (the top line stays put).
- Lettering already inside a panel is not moved.
- Select an old panel's pieces with it to rebuild that panel. You are asked before any piece DeepCarve did not build is removed.

**Horizontal / Vertical** (Spacing section; once Space across / Space down) set an exact gap between the selected objects. The leftmost (or topmost) stays; the others move.
- Horizontal, between: Objects, Left edges, Centers or Right edges (0.25 in).
- Vertical, between: Objects, Top edges, Centers, Bottom edges, Text top or Text bottom (0.5 in). For lettering, Objects measures from the baseline of the upper line to the capital height of the lower one. Text top: capital height to capital height. Text bottom: baseline to baseline.
- *Ctrl: type the gap first.*

**Space between points** (once Space evenly between 2 clicks): click two points on the drawing; the selected objects are spaced evenly between them. [[Esc]] stops.

**Split into lines** (was Split lettering into lines, and before that Split text into lines) turns paragraph text and text with several lines into one text object per line, each where its line was, with the same font, size and alignment.

## Fit and check

These are also buttons in the **Fit and check** section of the Panels tab.

**Panels keep their line width**: after you stretch or resize a built panel (or one marked with Set panel kind), its hard lines and steeled bands are made again at their own width and its outline gets its width back, as one [[Ctrl+Z]] (*Keep panel line width*). Panels inside a group are fixed in the same group. Turn it off in Settings.

**Fit panel to names** resizes each selected panel around its lettering, with the end and top/bottom margins from Settings, and keeps the panel inside the proportion ranges below. Lines keep their width, a rectangle keeps its corner radius and a scalloped panel is scalloped again.
- **Names and dates panels**: a fixed margin, 1 in at each end and 0.5 in above and below.
- **Epitaph panels**: a fixed margin, 1 in at each end and 0.5 in above and below (their own settings).
- **Family name panels**: the margins grow with the family name's letter height: half a letter at each end (never less than 0.75 in) and a quarter of a letter above and below (never less than 0.375 in). A 3 in family name gets 1.5 in at the ends and 0.75 in above and below.

**Swap polished and steeled: piece and all inside** switches the selected piece and every steeled or polished shape inside its outline: panels, steeled lines and lettering. A steeled panel with polished letters becomes a polished panel with dusted letters, and back (dusted letters become polished; polished letters become dusted, with the Dusted shade). Letters with the same finish as the panel under them (for example V-cut letters on the polished face) are switched too, and V sunk, skin cut and the shop's own cut types keep their names. Only the plain letter types change name with the finish (Dusted letter in polish, Polish letter in panel), so the proof info bar is right. Hard lines, locked shapes and granite pictures are left alone. Outline, double outline, inlaid and edge letters and steeled emblems are left as they are, with a note: build them again in the other style. This is what the old **Swap polish and frost** button and menu item (now **Swap polished and steeled**) do.

**Swap polished and steeled: this piece only** switches polished and steeled on the selected piece only (or the shapes inside a selected group), on the finish shades and on granite. The lettering in it stays as it is. Locked pieces stop the tool with a message.

**Painted letters are never swapped.** Both swaps change only granite fills (polished, steeled and the finish shades). Anything with a paint fill is left exactly as it is: Lithichrome paint colors, metallic paints, and gold, silver and copper leaf, whether it was put on with the Paint tool or by hand in one of its colors. The message says how many painted shapes were left alone.

Both swaps are one [[Ctrl+Z]] each and say what they skipped.

**Check panel proportions** finds family-name, names-and-dates and epitaph panels whose lettering is too crowded or lost in the panel, selects them and says why. With nothing selected it asks before checking the whole page. It also runs before every proof (see [Layout check](#layout-check)).

**Set panel kind** marks any shape as a family-name panel, a names-and-dates panel or an epitaph panel (or clears the mark). A marked shape can be checked, fitted and swapped and keeps its line width.

How DeepCarve tells which kind a panel is:
1. The mark from **Set panel kind** comes first.
2. Then the lettering inside: lettering made with **Names and dates** makes a names-and-dates panel; otherwise lettering made with **Lettering > Family name** makes a family-name panel; a panel holding only lettering made with **Epitaph** is an epitaph panel.
3. Only when neither tells, it guesses: one line is a family-name panel, more lines are names and dates.

| Panel | Lettering width | Lettering height |
|---|---|---|
| Family name | 60 to 88% of the inside | 35 to 75% |
| Names and dates | 50 to 88% | 45 to 85% |
| Epitaph | 45 to 85% | 40 to 85% |

## Special panels

**Bas-relief look** adds soft shadow and highlight copies behind the selected carving and groups them with it, so it looks carved in relief on the proof. The copies are never plotted and the carving keeps its own cut type. *Ctrl: set the depth first.* Run it again on the group to take the look off. Pictures need tracing first (Bitmaps > Outline Trace); granite pieces are left alone.

**Etched portrait panel** turns one selected photo into a gray-on-black etching preview, saved in `Documents\DeepCarve\Library\Etchings`, on a black rectangle, rounded rectangle, oval or no panel. It is marked Laser etching or Hand diamond etching for the proof. The original photo stays hidden in the group and is never plotted. It warns when the granite under it is too light to etch.

**Mark for the quote** marks the selected design or etching on a stone's face page for Request Quote: **Sandblast design**, **Corner etching**, **Premade etched scene** or **Custom etching**; *Not on the quote* takes the mark off. It is one undo step. Mark one corner etching, scene or custom etching at a time (group a design made of several shapes first). What each mark sends is in [Shape Builder, Request Quote](#shape-builder).

## Presets

[Settings](#settings) > **Panels**: Horizontal gap (0.25 in), Vertical gap (0.5 in), *Panels keep their line width*, the Fit panel margins (names and dates and epitaph: 1 in at the ends, 0.5 in top and bottom, each their own; family name: 0.5 and 0.25 of the letter height, at least 0.75 in and 0.375 in), the twelve proportion limits (four each for family name, names and dates, and epitaph panels), and the bas-relief and etched panel settings.

## See also

- [Lettering tools](#lettering) to size the lines first.
- [Engraving types](#engraving-types): Polish letter in panel.
