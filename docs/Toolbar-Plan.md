# Plan: a new row of square buttons (owner, 2026-12-09)

You asked for a new row of square buttons in the workspace, with new icons, grouped where it makes sense, and a plan
first. This is that plan. **Nothing in CorelDRAW has changed yet.** Once you approve it (or mark changes), the buttons get
wired in.

- **See it:** open `docs\toolbar-preview.html` in a browser. It shows the row at real size, with tooltips and the menus.
- **The icons:** `ui\icons\toolbar\<name>.svg` (31 drawings, all new and our own). PNG files at 16, 24, 32 and 48 px are
  in `ui\icons\toolbar\png`, and a `.ico` for each (all four sizes) is in `ui\icons\toolbar\ico`.
- **Remake them after a change:** `tools\make-toolbar-icons.ps1` (PNG and .ico) and `node tools\make-toolbar-preview.js`
  (the preview page). The list of buttons is in `ui\icons\toolbar\toolbar-plan.json`.

## The row

- A new toolbar, **DeepCarve Quick**, sits **under** today's DeepCarve row. It does not replace it.
- Every button is a true **32 x 32 square** with a 24 px icon and a 2 px gap. Thin lines separate the groups.
- 31 buttons, about **1,120 px** wide. That leaves about 800 px free on a 1920 px screen, and it still fits a 1366 px
  laptop screen.
- Each icon is a navy line drawing with **one colour per group**, so the groups are easy to tell apart.

## Left to right, in the order a job is done

| Group | Buttons (type) | What it is for |
|---|---|---|
| **1. Job** (teal) | Orders (toggle), DeepCarve window (toggle), Monu-Cad library (flyout), Artboard (plain) | Start the job: find the order, bring in a drawing, set the stone size. |
| **2. Shape** (blue) | Shape Builder (plain), Build panel (split), Shapes (flyout), Snap together (toggle) | Draw the stone and its panels. |
| **3. Lettering** (purple) | Add lettering (split), Letter size (plain), Outlines (split), Spacing (flyout), Font set (split), Check lettering (split) | Names, dates, epitaph and how they look. |
| **4. Art and finish** (amber) | Granite (split), Grayscale (toggle), Paint (split), Bevel (split), Effects (toggle), Etching picture (split) | Colour, finish and the etching picture. |
| **5. Clean lines** (green) | Stroke to Shape (plain), Stroke width (split), Line check (split) | Make the lines blastable. |
| **6. Proof** (rose) | Make proof (plain), Size and area (split), 3D Proof (plain) | Show the customer, and get the square feet. |
| **7. Send** (orange) | Make cuttable (split), Plot page (plain), Marks (split), Export (split), Plot file (plain) | Get it to the cutter. Plot file is the last step. |

### What is in each menu

- **Monu-Cad library:** Monu-Cad drawing, Monu-Cad emblem. Shop use only (your answer 10). Templates and emblems go here
  later.
- **Build panel:** Fit to names, Panel kind, Check proportions, Split into lines, Swap polished and steeled.
- **Shapes:** 3-D look, Reflection, Arc (top), Arc (bottom), Border, Vase, Isometric view.
- **Add lettering:** Family name (the face), Names and dates, Epitaph, Lot number.
- **Outlines:** Steeled (the face), Dusted, Shadow, Cut presets.
- **Spacing:** Horizontal, Vertical, Between points.
- **Font set:** Apply (the face), Font sizes, Edit font sets.
- **Check lettering:** Letter count, Cut-type advisor, Merged letters.
- **Granite:** Apply last granite (the face), Pieces, Finish swatch, Tile sample.
- **Grayscale:** pressed = set grayscale; released = bring back the granite.
- **Paint:** Paint or gold leaf (the face), Gold, Silver, Copper, Take paint off.
- **Bevel:** Chisel (the face), V-cut look, Remove bevels.
- **Etching picture:** makes the black-and-white etching picture from the selected photo (your answer 1b). Menu: Etched
  portrait panel, Bas-relief look.
- **Stroke width:** Match stencil, Contour.
- **Line check:** Check for blastable lines (the face), Open lines, Stacked duplicates, Small pieces, Repair DXF, Extra
  nodes.
- **Size and area:** the size and the square feet, which feed the sandblast price ($151 per sq ft, $280 minimum, your
  answer 2). Menu: Preview proof info bar.
- **Make cuttable:** Gray design from outlines.
- **Marks:** Alignment marks (the face), Corner brackets, Cutting outline.
- **Export:** PDF (the face), PLT, AI, JPEG, Quick print, Open exports folder.

## The four button types, and why

- **Plain (8):** one click runs one command. Used when there is only one thing to do.
- **Toggle (5):** stays pressed (navy tint) while it is on. Used for things you switch on and off, so you can see at a
  glance whether they are on. Orders and the DeepCarve window are CorelDRAW's own toggle buttons, so they work even before
  the add-on has loaded.
- **Split (15):** the face always runs the same everyday command. A small grey triangle in the corner (or a right-click)
  opens a short menu of related commands. Used so one square holds a family of commands without getting wider. The face
  never changes to "the last one used", so a button always does the same thing.
- **Flyout (3):** a navy triangle in the corner; any click opens a strip of choices. Used only where there is no single
  everyday choice (Monu-Cad library, Shapes, Spacing).

Splits show the menu by a corner triangle instead of a separate arrow strip, so every button stays a true square.

## What changes from today

- **New:** the DeepCarve Quick row under today's row.
- **Moves:** the DeepCarve window switch moves from today's row into the Job group.
- **My buttons:** new PCs start with an empty list, because Add lettering already covers Family name, Names and dates and
  Epitaph. The picker stays for each shop's own extras. Shops that already have My buttons keep theirs.
- **Stays:** the logo, Help, Settings, My buttons, the DeepCarve menu and Window > Dockers.
- **The 11 drop-downs stay** for one release as the full list of every command. You decide later whether to remove them.
- **Only in the drop-downs** (not on the new row): Forget granite, Add a granite, Black-and-white page, Save paint
  palette, Panel styles, Bench, Sundial, Redraw joint lines, Engraving tools, Weld letters, Deselect lettering, Band
  tools, Mirror, Reverse, True size, Scale to line, Own layers, Check layout, About.
- **New tools later** go into an existing split or flyout first. A new group goes at the right-hand end, before Send.

## Icons

- 31 new drawings on a 24 x 24 grid, 1.75 px round lines, navy #173C79 with one accent colour per group, on a clear
  background. Checked by eye at 16, 24, 32 and 48 px, on light and dark.
- Some reuse our own earlier drawings: the Granite drop, the Paint brush, the Build panel frame, the Plot cut path, and
  the old Orders list, Proof page and Files folder icons. No other company's icons, art or fonts were copied or looked at.
- The menu items inside splits and flyouts do not have their own small icons yet (about 35 more). They come after you
  approve the row.

## Questions for you

1. Should the new row sit **under** today's row (as planned), or replace it?
2. Is **Grayscale** right as one on/off button (pressed = grayscale), or do you want two buttons?
3. Is **Plot file** right as the last button in Send, or should it be near Orders in Job?
4. Is **Family name** the right everyday face for Add lettering?
5. Should split buttons always run the same command (as planned), or switch to the last one you used?
6. Any button to **move, merge or drop**? Anything missing that you use every day?
7. Should we remove the 11 drop-downs from today's row after one release, or keep them?

## What to try

1. Open `docs\toolbar-preview.html` and walk a normal job left to right: Orders, Artboard, Shape Builder, Add lettering,
   Granite, Stroke to Shape, Make proof, Export, Plot file. Each should be one click on a button face.
2. Hover each button to read its tooltip; right-click a split button to see its menu.
3. Look at the icon table at 16 px: say which icons are hard to tell apart.
4. Answer the questions above. Wiring the row into CorelDRAW starts after that.
