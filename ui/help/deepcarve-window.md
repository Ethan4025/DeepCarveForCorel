# The DeepCarve window

The **DeepCarve** window shows the settings of whatever is selected in the drawing, and changes as soon as the selection changes: a granite piece, lettering, a panel, lines and shapes, or nothing (the page and the current order). There are no Apply buttons. A change goes on when you finish it, and each change is one Undo (Ctrl+Z takes it back).

## Showing and hiding it

- Click the **DeepCarve window** button on the DeepCarve Tools toolbar. It looks pressed while the window is showing; its tooltip says **On** or **Off**. Click it again to hide the window.
- It is also in **Window > Dockers > DeepCarve** and in the DeepCarve menu (**Show DeepCarve window**), and **Arrange > Edit artboard** opens it too.
- The window **floats**: it never docks at the side of CorelDRAW. Drag its title bar to move it and drag an edge to make it bigger or smaller (it can be made as narrow as 280 px). It stays above CorelDRAW but not above other programs, hides when CorelDRAW is minimized, and is not in the Windows taskbar.
- The first time, it opens near the right side of CorelDRAW. After that it opens where you left it, at the size you left it, on this PC. If that screen is no longer there, it opens near the right side of CorelDRAW again.
- Its **X** hides it, the same as the toolbar button. If it was showing when you closed CorelDRAW, it shows again the next time CorelDRAW starts (when the DeepCarve Tools toolbar is showing). If it was left bigger than the screen it opens on, it is made to fit.
- While a CorelDRAW or DeepCarve dialog is open, the window waits: nothing in it can be changed until the dialog is closed.
- Showing the window does not take the keyboard from CorelDRAW. Click into the window to type in its boxes, and click the drawing to go back to CorelDRAW's keys.
- The orders docker is now called **DeepCarve Orders**. It works the same as before.

## How the boxes work

- A number box applies when you press **Enter** or **Tab**, click somewhere else, or stop typing for **1 second**. Each change is one Undo, never one per key.
- **Esc** puts the old number back before it applies.
- The **Up** and **Down** arrow keys change the number a little (hold **Shift** for 10 times as much).
- Size boxes take inches as whole numbers and decimals only: `12`, `1.5`, `.5` or `1.5"`. Fractions (`1 1/2`), feet and inches, mm and cm are refused with *Type a number like 1.5.* and the box gets its old value back. Percent and degree boxes take `90%` and `12°`.
- If a number can't be used, the box goes back to its old value and the bottom line says why in red, for example **Can't change: Type a width between 0.01 and 500 in.**
- When several objects are selected and a value is not the same on all of them, the box is empty and says **Mixed**. Typing a number puts it on all of them.
- A very big selection (more than 400 parts, for example a large group of traced art) is not read part by part, so CorelDRAW stays quick: its values say **Mixed** and a slower check says **Too many to check**.
- While you type in a box, the window never writes over it. If you click another shape before the number has gone on, it is **not** put on the new shape: the bottom line says **Selection changed; not applied**.
- When you go back to the drawing, the window leaves the keyboard alone: it never takes it back from CorelDRAW. A number you had half typed in a box still goes on after 1 second.
- While the Text tool is picked (typing names), the window waits and does not change. It catches up as soon as you pick another tool, or as soon as you click into the window itself.
- Drop-downs, buttons, granite and finish tiles go on as soon as you click them.

The bottom line of the window shows what is selected on the left (for example **1 text object · 6 letters**) and the last change on the right (**Changed: Letter Size**) for 2 seconds.

## Status words

A status is always a word and a color, never a color alone: green (**Fits**, **Fine**, **On**, **Open**, **Sent**), orange-yellow (**Crowded**, **Not sent**, **2 open**, **3 families**, **Over by 7**, **Unlocked**), red (**Too small**, **Problems**, **Can't change**) and gray (**Off**, **Checking…**, **No order**, **Locked**, **Locked layer**, **Too many to check**). **Checking…** shows for a moment while a slower check runs.

The small round **?** buttons open a short explanation. Esc or a click anywhere else closes it. Pictures (contour corners, node types) show their name when you point at them.

## Size and position (every object)

Every selection with an object has the same **Size and position** block (in its own **Size** tab):

- **W** and **H**, with the **lock** beside H. Closed and navy is **Locked**: W and H change together and keep the proportions. Open and orange-yellow is **Unlocked**: they change on their own. Click the lock to switch. The window remembers it on this PC.
- **X** and **Y**, and the **From** grid of 9 points: the point that stays put when the size changes, and the point X and Y are measured to. Remembered on this PC.
- **Rotate** in degrees, and **Flip horizontal** and **Flip vertical** (the two picture buttons beside it).
- Panels grow and shrink from their middle, so a panel has no From grid; X and Y are the middle of the panel, and the Line Width stays the same.

A selection of different kinds of objects (for example shapes and text), a picture, a PowerClip, or more than 200 shapes shows only this block. The bottom line says what is selected, for example **Mixed: 3 shapes, 2 text** or **Many shapes: 1,240**.

## Nothing selected

**Page** tab:

- **Preset**: the shop's page sizes (Shop proof 11 x 8.5 in, Letter 8.5 x 11 in, Tabloid 11 x 17 in to start; change the list in Settings > Shop > DeepCarve window > Page sizes). **Fit page to artwork** fits the page to everything on it. **Custom** shows when the page is none of the presets.
- **W**, **H**, and **Portrait** / **Landscape**.
- **Set Grayscale** turns the granite pictures gray; it looks pressed while they are gray. Click it again to bring the granite back.
- **Make proof** (navy).

**Order** tab (it only reads; nothing here changes the order):

- **Order no.** with its status word (gray **No order** when the drawing is not part of an order), **Family**, **Monument** and the **Proof** word. The **Proof** word changes as soon as a proof is made.
- While you are signed in, the status word is the order's own status in DeepCarve, in the same words as the order list and nearly the same colors: **Revise** (amber), **Design uploaded** (blue), **Confirmed** (navy), **Production**, **Ready to Ship** and **Ready to Deliver** (teal), **Delivered** (green).
- **Open in DeepCarve Orders docker** (navy) and **Size and area**.

## A granite piece

**Granite** tab:

- **Granite color**: the search box is on top. Under it come **Favorites**, then one group per color, in the same groups and order as the Granite tab (Black, Gray, White, Pink, Red, Brown, Gold & tan, Blue, Green, Multi & other, then the shop's own groups). Click a color to open or close it; typing in the search box opens every group with a match.
- Click a granite to put it on the selected piece at once. With several pieces selected it goes on **all** of them, in one Undo. **Now:** says the granite they have (**mixed** when they differ).
- **Finish (face)**: Polished, Steeled, Dusted, Sawn, Rock Pitch, Starburst. Click one to put it on.

**Size** tab: **Width**, **Thickness** and **Height** of the piece, the Size and position block, and **Edit Shape** (navy), which opens the Shape Builder (the DeepCarve menu's **Shape Builder**) with this stone.

**Piece** tab: the piece **Type** (its thickness comes with it) and **Thickness**; **Snap together** On or Off with its status word; **Redraw joint lines**; **Isometric proof view** (navy). If only some of the selected pieces can take a piece type, the bottom line says how many changed, for example **2 of 3 changed**.

## Text and lettering

**Font** tab:

- **Font** and **Style**. The Style list shows only the styles that font really has; it is grayed when the font has one style.
- **Letter Size** (the capital height on the stone), **Width** (%) and **Slant** (°).
- **Font set**: pick one to put the shop's font set on the selected lettering.
- **Smallest size**: green **Fits** or red **Too small** for the cut picked.
- **Split into lines** (navy).

**Cut** tab:

- **Cut**: the engraving type. It goes on when you pick it. **Round raised** and **Square raised** letters stand up from the stone, so they show the granite of the stone under them: leave **Letters show the stone's granite** on (the line under it names the granite).
- **Paint**: pick a paint or leaf to put it on; **No paint** takes it off.

**Spacing** tab:

- **Letter space**, **Kerning** (only when 2 letters are picked with the Text tool), **Line spacing** and **Baseline shift**.
- **Align**: five buttons with CorelDRAW's own words (point at one to see its name): **Left**, **Center**, **Right**, **Full justify** (every line but the last fills the width) and **Force justify** (every line fills the width, the last one too). The current one is shown pressed; when the selected texts are aligned differently, none is. It works on artistic and paragraph text and on several texts at once, and one Undo puts it back.
- **Panel spacing**: **Horizontal** and **Vertical**, each with its own gap box beside it (the gaps are kept on this PC, as before). Vertical is measured from the baseline of one line to the tops of the letters below.
- **Space between points**: click it, then click two points on the drawing. The selected lines are spaced evenly between them. The window says **Click two points on the drawing** while it waits.

**Role** tab:

- **Lettering role**: **Family name**, **Names and dates** or **Epitaph**. Clicking a role only marks the selected text with it; it does not change the font.
- **Check**: the **Lettering** word and the **Fonts used** word.
- **Letter count**: the letters on this page, counted by role. There are no limits until the shop sets them in Settings > Lettering > Letter limits. With a limit set, a count over it turns orange-yellow and says **Over by** how many. Point at a count to see the shop's number.
- **Check lettering** (navy).

**Size** tab: the Size and position block.

## A panel

When a panel and its own lettering are selected together, the window shows the panel.

**Panel** tab: the panel **Kind** (Family, Names, Epitaph), the **Proportions** word (checked by itself each time you click the panel; its ? says how full it is), **Fit panel to names**, and the **Rebuild** block (2026-12-09). The Rebuild block starts on the selected panel's own values:

- **Lines**: Steeled panel only, Single line, Single line and steeled band, Double line, or **Sunk panel** (no lines and a very light shadow inside).
- **Line width**, and **Steeled band** or **Bar** when the style has one.
- **Corners**: **Square** takes off the rounds; **Scalloped** with its **Scallop size**. A drawn curve (an arched top) keeps its outline unless you tick **Make rectangle**.
- **Cut as**: **Filled (steeled and lines)** or **Cutting outline only**.
- **Rebuild panel** (navy): builds the selected panel again with these values. One Ctrl+Z (Rebuild panel) takes it back. The lettering is not moved. A panel inside a compounded piece: uncompound it first.
- **Save as shop standard**: makes these lines what **Build panel** on the toolbar uses from now on. It is the only button here that changes the shop's saved panel options.

**Size** tab:

- **Margin**: **Ends** and **Top and bottom**. These are the same numbers as in Settings: changing them here changes them for every panel of that kind, for the whole shop. Family name margins are a number of letter heights (**× letter**).
- The Size and position block (from the middle).
- (The Panel lines fields and Edit Panel that were here moved to the Panel tab's Rebuild block on 2026-12-09: they changed the shop's saved options instead of the selected panel.)

**Finish** tab: click a finish to put it on. The **lock** beside it: **Locked**, the whole panel changes finish together; **Unlocked**, only the picked section changes. One section at a time works on a double outline panel; on other panels the lock stays Locked.

**Emblem** tab: **Paint** and **Finish inside**, as for emblems below, and **Compound emblems**: a panel counts as an emblem, so select it with the emblems on it and click **Compound emblems** here (see [Emblems](#emblems)).

## Emblems

When emblems (marked with **Mark as emblem**) or a compounded piece are selected, alone or with panels, the window shows the emblem. With lettering or plain lines in the selection it shows only Size and position.

**Emblem** tab: **Paint** (the whole emblem's line colour; the shop's emblem paints first, **Show every paint** for the rest) and **Finish inside** (the granite inside is always the stone's, you pick only the finish), with **Refit** and **Match the stone** when they are needed (see [Emblems](#emblems)). Then plain words for what is selected, and:

- **Compound emblems** (navy) with two or more emblems or panels selected: puts the ones that touch together as one piece. Grayed, with the reason, when it can't.
- **Uncompound emblems** (navy) with a compounded piece selected: gives the emblems back exactly. Once a piece has a paint of its own you choose first: **Take back its old paint** (the default) or **Keep the compounded paint**.
- When DeepCarve asks a question first and you click **Cancel**, the bottom line says **Nothing was changed**.

**Size** tab: the Size and position block.

## Lines and shapes

**Stroke** tab: the **Stroke** width; the **Color** swatch (click it for any color) and its hex box (#RRGGBB); the open-lines word with **Select open lines**; **Stroke to Shape** and **Remove stacked duplicates**; **Set stroke width** (navy, the shop's width).

**Contour** tab:

- The **Contour** box: a plain number grows the shape outward; a minus sign in front (`-0.015`) shrinks it inward. It starts on the last size used (the first time, the shop's Contour size from Settings).
- The **corner button** beside it shows the corner the contour gets: Square, Round or Bevel. Click it to see the other two and pick one. It starts on the last one used (Square the first time).
- **Include holes**: on, the contour goes around every outline, outer and inner (a P gets a line around the outside and around its hole); off, only the outermost outline. The little P shows it.
- **Keep the original**: on, the contour is a new shape and the original stays; off, the shape itself changes. Like the other Contour choices, it is remembered on this PC only (never in a shop setup file).
- **Apply contour** (navy) runs Contour with these values, without its dialog.

**Nodes** tab:

- **Node type** pictures: **Cusp**, **Smooth**, **Symmetric**. The type the picked nodes have now is navy. Click one to put it on the nodes picked with the Shape tool.
- **Edit nodes**: **Join**, **Break**, **Straight**, **Curved**. Each is one Undo with its own name (for example **DeepCarve: Join**); the node types are **DeepCarve: Node type**.
- These are grayed with **Pick nodes with the Shape tool** until nodes are picked. Picking nodes with the Shape tool opens this tab by itself.
- **Nodes** (the count), **Tolerance** and **Remove extra nodes** (navy).

**Size** tab: the Size and position block and **Mirror copy**.

A **group** shows the gray word **Ungroup first** on the Contour and Nodes tabs; ungroup it to use them.

## When changes are refused

- **Locked layer**: a shape on a locked layer, or a locked object, shows its values grayed. Unlock it in CorelDRAW to change it here.
- **Locked** with a **Sign in** button: no active DeepCarve subscription. The window still shows the values but makes no changes.
- While a DeepCarve tool is running, the window keeps the last view grayed and catches up when the tool is done.
- **Open or start a drawing.** shows when no drawing is open.
- These choices can be changed with a shape on a locked layer picked: the contour size, corner, *Include holes* and *Keep the original*, the panel spacing gaps, the panel margins and *Snap together*. They stay clear (not grayed) while the rest is grayed. The contour and gap choices are kept on this PC, so they can also be changed while DeepCarve is **Locked**. The panel margins and *Snap together* are the same as in Settings and are the whole shop's, so like Settings they need DeepCarve signed in.
