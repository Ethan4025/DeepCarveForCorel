# The DeepCarve window: every part, and what to select to see it

Written 2026-12-08 (Round 11, owner answer 8) from the code itself: ui\window\window.js and ui\window\views\*.js (what
the window shows) and src\DeepCarveForCorel\Tools\Window\WindowKinds.cs and Docker\WindowRead.cs (how the add-on decides
what is selected). It was not tried in CorelDRAW for this list. The old mockup (docs\previews\selection-window.html)
was only used for the list of differences at the end.

The DeepCarve window is the floating window that changes with the selection. Show or hide it with the **DeepCarve
window** button on the DeepCarve Tools toolbar (also Window > Dockers > DeepCarve, the DeepCarve menu's **Show DeepCarve
window**, and Arrange > **Edit artboard**, which only opens it and never hides it).

## What you select decides which part shows

The window looks at everything selected and shows ONE part. The first rule that fits wins.

| What is selected | Part the window shows | Tabs |
|---|---|---|
| No drawing open | (none) | No tabs. It says *Open or start a drawing.* |
| Nothing (click on an empty spot of the page) | **Nothing selected** | Page, Order |
| More than 200 objects | **Many** | Size only |
| A picture (bitmap), PowerClip or OLE object is among the selected objects (selected itself, not inside a group) | **Mixed** | Size only |
| Only granite pieces (a base, tablet, cap... marked as a piece, given a piece type, or a stone part with granite or a finish shade), or a group made only of pieces | **Granite piece** | Granite, Size, Piece |
| A granite piece together with anything that is not a piece | **Mixed** | Size only |
| Emblems (marked with Mark as emblem), a compounded piece or a loose part of one, alone or with panels (round 4, 2026-12-09) | **Emblem** | Emblem, Size |
| An emblem together with lettering or plain lines or shapes | **Mixed** | Size only (the Emblems block shows under it) |
| A panel (a panel shape, or a ring or cutting outline the Panels tools built), alone or with lettering (any text or outlined letters, its own or not) | **Panel** | Panel, Size, Finish, Emblem |
| A panel together with plain lines or shapes | **Mixed** | Size only |
| Only lettering: text objects, and/or outlined letters (letters in curves that carry a lettering role, or a lettering engraving type) | **Lettering** | Font, Cut, Spacing, Role, Size |
| Only plain lines and shapes (curves, rectangles, ellipses, polygons), or any group that is not all granite pieces | **Lines and shapes** | Stroke, Contour, Nodes, Size |
| Lettering together with plain lines or shapes | **Mixed** | Size only |

Things to know about these rules:
- **A group counts as lines and shapes**, even a group of lettering (for example lettering grouped with its outline by
  Apply lettering style) or a group with a picture or PowerClip inside. Only a group made only of granite pieces shows
  the Granite piece part. Ungroup it, or select inside the group (Ctrl+click), to get the Lettering part. On a group the
  Contour and Nodes tabs are grayed with **Ungroup first**.
- **Outlined letters** (converted to curves) show the Lettering part when they carry a lettering role (Family name, Names
  and dates, Epitaph) or a lettering engraving type. Without either, they are plain shapes and show Lines and shapes. On
  outlined letters the Font tab has no font to read, so Font, Style and the sizes show empty or *Mixed*.
- **Granite pieces win** over everything else: one piece plus one other thing is Mixed, not a piece.
- **Emblems come next** (emblem plan 5.2, round 4, 2026-12-09): a marked emblem group shows the Emblem part, not Lines and
  shapes. Only the selected objects themselves are looked at: a shape picked inside a group with Ctrl+click is not an
  emblem by itself. A panel built with the Panels tools counts as an emblem but stays a panel: panels alone show the Panel
  part, which has an Emblem tab. A hand-drawn panel marked as an emblem stays a panel too, so sizing it keeps its line
  width (review 2026-12-09). A loose made part left by a hand Ungroup reads "part of a compounded piece" in the footer.
- While the **Text tool** is picked (typing), the window waits and does not change until you pick another tool or click
  into the window.
- The window opens on the tab you used last for that part (remembered on this PC). Picking nodes with the Shape tool
  opens the Nodes tab by itself.

## Notes that can show above the tabs (any part)

| Note | When it shows |
|---|---|
| **Locked** + *Sign in to DeepCarve to make changes.* + **Sign in** button | No active DeepCarve subscription. Values still show; changes are refused, except the choices kept on this PC (Contour size, Include holes, corner, Keep the original, and the two spacing gaps). |
| **Locked layer** + *Unlock it in CorelDRAW to change the drawing here.* | A selected object, or its layer, is locked. Only the remembered choices still change (Contour size, Include holes, corner, Keep the original, the two spacing gaps, the panel margins, Snap together). |
| A gray line saying what is running | A DeepCarve tool is running, or waiting for clicks on the drawing (Space between points). |

The bottom line always shows what is selected on the left (for example *1 text object · 6 letters*, *2 granite pieces*,
*1 panel · 2 text objects*, *3 shapes, 1 group*, *Mixed: 3 shapes, 2 text*, *Many shapes: 1,240*) and the last change on
the right (*Changed: Letter Size*), or *Units: in*.

## Nothing selected

**Page tab**

| Item | What it does | Extra condition |
|---|---|---|
| Preset (drop-down) | Page size from the shop's list (Settings > Shop > DeepCarve window > Page sizes). *Fit page to artwork* is in this list. | *Custom* is at the end of the list but cannot be picked; it shows as chosen when the page is none of the presets. |
| W, H | Page width and height | |
| Orientation: Portrait / Landscape | Turns the page | |
| **Set Grayscale** | Turns the granite pictures gray | Shows pressed while the drawing is gray; clicking it then runs **Bring back granite**. |
| **Make proof** (navy) | Makes the proof | |

**Order tab** (only reads; changes nothing)

| Item | What it shows | Extra condition |
|---|---|---|
| Order no. + status word | The order number and its DeepCarve status (Revise, Design uploaded, Confirmed, Production...) | Gray **No order** and *This drawing is not part of an order.* when the drawing is not an order's drawing. |
| Family | Family name | Only when the order has one |
| Monument | The monument | Only when the order has one |
| Proof | Proof word (for example Not sent) | |
| **Open in DeepCarve Orders docker** (navy) | Opens the order in the DeepCarve Orders docker | |
| **Size and area** | Runs Size and area | |

## Granite piece

Select one or more granite pieces (nothing else).

**Granite tab**

| Item | What it does | Extra condition |
|---|---|---|
| Granite color: *Find a granite* box | Filters the list; opens every group with a match | |
| Favorites, then one group per color | Click a group name to open or close it; click a granite to put it on | With several pieces, it goes on all of them in one Undo. *Now:* says the granite they have (*mixed* when they differ). The ? explains. |
| Finish (face): Polished, Steeled, Dusted, Sawn, Rock Pitch, Starburst | Puts the finish on the piece | |

**Size tab**

| Item | What it does | Extra condition |
|---|---|---|
| Piece size: Width, Thickness, Height | The piece's real size | |
| Size and position block | See *Size and position* below | |
| **Edit Shape** (navy) | Opens the Shape Builder with this stone | |

**Piece tab**

| Item | What it does | Extra condition |
|---|---|---|
| Type (drop-down) | Piece type; its thickness comes with it | Shows *Not a piece type* when the pieces differ or have none. The bottom line says *2 of 3 changed* when only some could take it. |
| Thickness | Piece thickness | |
| Snap together: On / Off + status word | Whole shop setting | Still works on a locked layer |
| **Redraw joint lines** | Redraws the joint lines | |
| **Isometric proof view** (navy) | Makes the isometric view | |

## Lettering

Select only text, or only outlined letters with a role or lettering engraving type, or both.

**Font tab**

| Item | What it does | Extra condition |
|---|---|---|
| Font | Font of the selected text | The full font list is read the first time you open the drop-down. Empty on outlined letters. |
| Style | The styles that font really has | Grayed when the font has one style |
| Letter Size | Capital height on the stone | |
| Width (%), Slant (°) | | |
| Font set (drop-down) | Puts a font set on the selected lettering | It starts on the last font set used on this PC, not the set of the text selected. |
| Smallest size: Check word | Green *Fits* or red *Too small* for the cut | Comes a moment later (*Checking*) |
| **Split into lines** (navy) | Runs Split into lines | |

**Cut tab**

| Item | What it does | Extra condition |
|---|---|---|
| Cut (drop-down) | Engraving type. The ? explains raised letters. | |
| Letters show the stone's granite (check box) + the stone's granite name | Raised letters take the granite of the stone under them | Only when Cut is **Round raised** or **Square raised** |
| Paint (drop-down) | Puts a paint or leaf on; *No paint* takes it off | |

**Spacing tab**

| Item | What it does | Extra condition |
|---|---|---|
| Letter space (%) | | |
| Kerning (%) | Space between 2 letters | Only works when exactly 2 letters of one text are picked with the Text tool; otherwise grayed with *Pick 2 letters*. |
| Line spacing (%), Baseline shift (%) | | |
| Align: Left, Center, Right, Full justify, Force justify (5 picture buttons) | | None shows pressed when the texts differ |
| Panel spacing: **Horizontal** + gap box, **Vertical** + gap box | Spaces the selected lines; the gaps are kept on this PC. The ? explains. | The gap boxes still change on a locked layer |
| **Space between points** + ? | Click two points on the drawing; the lines are spaced evenly between them | The window waits while you click |

**Role tab**

| Item | What it does | Extra condition |
|---|---|---|
| Lettering role: Family name, Names and dates, Epitaph (round buttons) | Marks the selected lettering with the role (font unchanged). The ? explains. | |
| Check: Lettering word, Fonts used word | The lettering check and how many font families | Come a moment later |
| Letter count: Family name, Names and dates, Epitaph | Letters on this page by role | Orange-yellow **Over by** only when a limit is set (Settings > Lettering > Letter limits) |
| **Check lettering** (navy) | Runs Check lettering | |

**Size tab**: the Size and position block.

## Panel

Select a panel, alone or with lettering (a panel and any text or outlined letters together still show the Panel part).

**Panel tab**

| Item | What it does | Extra condition |
|---|---|---|
| Kind: Family / Names / Epitaph | What the panel is for | |
| Proportions: Check word + ? | How full the panel is (the ? says the fill) | Checked by itself each time you click the panel |
| **Fit panel to names** | Runs Fit panel to names | |
| **Rebuild** block (round 6, 2026-12-09) | Shows the **selected panel's own** lines (how it was built; an older panel is read from its pieces). Changes stay on the page until Rebuild panel. | A panel in a compounded piece says "Uncompound first". A panel in a group says to ungroup it first. |
| Lines: Steeled panel only, Single line, Single line and steeled band, Double line, **Sunk panel** | Double outline to single = pick Single line. Sunk panel: no lines, and a very light shadow inside (owner Q10-2). | |
| Line width; Steeled band or Bar | The line, the band or the bar | Only for the styles that have them |
| Corners: **Square** / **Scalloped** (+ Scallop size) | Square takes off the rounds (owner Q10-3): a rounded or scalloped rectangle is rebuilt with square corners. A rounded rectangle also offers **Rounded** (keep them). | A drawn curve offers **As drawn** / Scalloped instead |
| **Make rectangle** | "The arched or rounded top becomes square." The panel is rebuilt on its box. | Only on a drawn curve |
| Cut as: **Filled (steeled and lines)** / **Cutting outline only** | | |
| **Rebuild panel** (navy) | Builds the selected panel again with these values. One Ctrl+Z ("DeepCarve: Rebuild panel"). Its paint, its granite inside, its kind and its id stay. The lettering is not moved. | |
| *Save as shop standard* (small link) | Makes these lines the shop's saved panel options (what Build panel on the toolbar uses) | The only window button that changes them |

**Size tab**

| Item | What it does | Extra condition |
|---|---|---|
| Margin: Ends, Top and bottom + ? | Same numbers as Settings, for every panel of that kind, whole shop | Family name margins are in letter heights (*× letter*). Still change on a locked layer. |
| Size and position block (from the middle) + ? | No From grid on a panel | |

**Finish tab**

| Item | What it does | Extra condition |
|---|---|---|
| Finish tiles | Puts the finish on | |
| Lock: **Locked** / **Unlocked** + ? | Locked: whole panel. Unlocked: only the picked section. | Can only be unlocked on a **double outline** panel; on others it stays Locked and grayed. |

## Lines and shapes

Select plain lines or shapes, or a group.

**Stroke tab**

| Item | What it does | Extra condition |
|---|---|---|
| Stroke | Stroke width | |
| Color: swatch + hex box (#RRGGBB) | Any stroke color | |
| Open-lines word + **Select open lines** | Counts and selects open lines | The button is grayed when there are no open lines |
| **Stroke to Shape**, **Remove stacked duplicates** | | |
| **Set stroke width** (navy) | The shop's stroke width | |

**Contour tab**

| Item | What it does | Extra condition |
|---|---|---|
| Contour box | A plain number grows outward; a minus sign shrinks inward | Grayed with **Ungroup first** on a group |
| Corner button (Square, Round, Bevel) | Click it to pick another corner | Same |
| Include holes + ? and the little P picture | Around every outline, or only the outside | Same |
| Keep the original | New shape, or change the shape itself | Same |
| **Apply contour** (navy) | Runs Contour with these values, no dialog | Same |

**Nodes tab**

| Item | What it does | Extra condition |
|---|---|---|
| Node type: Cusp, Smooth, Symmetric (pictures) | Sets the picked nodes' type | Only with nodes picked with the **Shape tool**; otherwise grayed with *Pick nodes with the Shape tool*. Grayed with **Ungroup first** on a group. |
| Edit nodes: Join, Break, Straight, Curved (pictures) | | Same |
| Nodes (count), Tolerance | | |
| **Remove extra nodes** (navy) | | Grayed on a group |

**Size tab**: the Size and position block and **Mirror copy**.

## Mixed and Many

Size tab only, with the Size and position block. See the first table for when they show.

## Emblem part and Emblem tab (emblem plan rounds 2, 4 and 5, 2026-12-09)

The **Emblem** part (tabs Emblem, Size) shows for emblems or a compounded piece, alone or with panels; the **Panel** part
has an **Emblem** tab too. The Emblem tab starts with plain words for what is selected, then the items below. On other
parts (for example an emblem with lettering: Mixed) the same items show as an **Emblems** block under the open tab.
Up to 60 selected objects are read for it (more: *Too many shapes are selected to check the emblems*). Paint and Finish
inside (round 5) show for up to 12 selected objects; each change is one Ctrl+Z (*DeepCarve: Paint* ...).

| Item | When it shows | What it does |
|---|---|---|
| **Paint** | On the Emblem tab (not the Emblems block), 1 to 12 objects with an emblem or a compounded piece (round 5, 2026-12-09) | The emblem's line colour, on the **whole** emblem (owner, 2026-12-08: no break-apart): every line, the rings of a panel, and its text. **No paint** first, then the shop's emblem paints (Settings > Colors > *Emblem paints*, default Black, White, Gold, Silver, Bronze, Gold leaf). **Show every paint** adds the rest of the paint list. Shows *Mixed* when the emblems differ. On a compounded piece it paints the made parts and says *One paint for the piece: Gold.* (set field `emblem.paint` = the paint name, `""` = No paint) |
| *Granite: Jet Black (from the Die)* | Same | The granite of the stone the emblem is 50% or more on, by area (owner Q10-5). *No stone under this emblem: put it on a granite piece first* when it is on none. |
| **Finish inside** | Same | **No granite inside**, then the finishes the stone's granite has pictures for (Polished, Steeled, Dusted, Sawn, Rock Pitch, Starburst). Only the finish is picked: the granite is always the stone's (owner, revision 4). Grayed with no stone under it. (`emblem.finish`) |
| **Refit** | The emblem's outline changed since its granite inside was made | Makes the granite inside fit the outline again, keeping its finish (`emblem.refit`). |
| **Match the stone** | The granite inside is not the stone's (the emblem was moved to another stone) | Gives it the stone's granite, keeping its finish (`emblem.match`). Granite put on a stone with the Granite tools refills the emblems on it by itself. |
| **Compound emblems** (navy) | 2 or more emblems or panels, no compounded piece (owner, revision 4) | Runs Compound emblems. Grayed with *Select two or more emblems or panels to compound them.* for one emblem. Emblems that don't touch are left out and named on the bottom line. |
| Paint: **Take back its old paint** / **Keep the compounded paint** | A compounded piece is selected | The paint the emblems get back (owner Q10-1). Starts on *Take back its old paint* each time. |
| **Uncompound emblems** (navy) | A compounded piece is selected | Takes it apart with the paint choice above (set field `emblem.uncompound` = `old` / `keep`). First it asks ONE question when the piece has an effect on it, was edited since it was compounded, or its layer and place record is damaged (round 4); **Cancel** changes nothing and the bottom line says *Nothing was changed*. |

## Size and position (the block on every Size tab)

| Item | What it does | Extra condition |
|---|---|---|
| W, H + lock | Locked (navy): W and H change together. Unlocked (orange-yellow): on their own. | Remembered on this PC |
| X, Y | Position | On a panel: the middle of the panel |
| From (9 points) | The point that stays put | Not on a panel (panels grow from the middle) |
| Rotate (°), Flip horizontal, Flip vertical | | |

## Differences from the old mockup (docs\previews\selection-window.html)

| Mockup | The real window now |
|---|---|
| Order tab button *Open in DeepCarve docker* | **Open in DeepCarve Orders docker** (the docker was renamed) |
| Piece Size tab button *Open in Shape Builder* | **Edit Shape** (owner's name, 2026-12-07) |
| Panel Size tab button *Rebuild panel* | **Edit Panel** (owner's name, 2026-12-07). Round 6 (2026-12-09, emblem plan 9.5): the Panel lines fields and this button moved to the Panel tab's Rebuild block as **Rebuild panel**; they no longer change the shop's saved options. |
| Align: 4 words (Left, Center, Right, Full) | 5 picture buttons: Left, Center, Right, Full justify, **Force justify** |
| Kerning with 2 letters picked with the Shape tool | 2 letters picked with the **Text tool** |
| Baseline shift in inches | Baseline shift in **%** |
| Raised cut: a line of text only | A check box, **Letters show the stone's granite**, and the stone's granite name |
| Set Grayscale: a plain button | A pressed-looking toggle; pressed, it brings the granite back |
| Order status words like *Open* | The order's own DeepCarve status (Revise, Design uploaded, Confirmed, Production, Ready to Ship, Ready to Deliver, Delivered) or **No order** |
| Five parts only | Also **Mixed** and **Many** (Size only), *Open or start a drawing.*, and the Locked, Locked layer and busy notes |
| Bottom line *1 piece selected*, *3 curves · 148 nodes*, *1 panel · lettering inside: 2 lines*, *Click a shape to see its settings* | *1 granite piece*, *3 shapes*, *1 panel · 2 text objects*, *Nothing selected* |
| A group is not mentioned | A group shows Lines and shapes, with **Ungroup first** on Contour and Nodes |

Also seen while reading (not changed in this batch): the window still uses the one-character three dots (U+2026) in two
places, the *Find a granite* box's placeholder (ui\window\views\piece.js) and the gray **Checking** word
(ui\window\status.js). House style says not to; left for a window batch so this one stayed on Settings.
