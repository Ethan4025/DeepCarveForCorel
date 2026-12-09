# Lettering tools

The **Lettering** drop-down on the DeepCarve Tools toolbar (also in the DeepCarve menu) and the **Lettering** tab of this docker. All sizes are inches. Every change is one [[Ctrl+Z]].

## The Lettering tab

**Add lettering**: **Family name**, **Names and dates** and **Epitaph** put the shop's font for that kind of lettering on the selected text, or ask for the words and place them when nothing (or a panel) is selected. Names and dates writes typed dates (10-8-26, Oct 8 2026) in one date format, and **Format dates** does the same to names and dates already on the drawing (see [My buttons and dates](#my-buttons)). See [Add lettering](#lettering-checks). To put a whole order's inscription in at once, use **Place inscription** in the order (see [Orders](#orders)).

**Letter Size**
- Pick a size from the list or type one in inches (a whole number or a decimal, like `1` or `1.25`), then **Apply** (navy). Each selected text is scaled so its capital **H** is exactly that tall.
- **Key character**: the letter that is measured. H unless you change it.
- **One line of capitals already in curves**: for lettering that is no longer text. The whole selection is scaled together so its tallest letter is the chosen height.
- **Add to list / Remove from list** change the size list.
- Under the buttons: the letter size (capital height) of the selected text now.

**Quick edit**
- Select one line of an inscription, then **Find lines**. Every line centered in the same column is listed, top to bottom.
- Type in a box: that line changes in the drawing a moment after you stop typing. It keeps its font, size, center and baseline. Each change is one [[Ctrl+Z]].
- The word next to each box says Updating…, Updated or Not updated.
- An empty box is never sent: delete a line in the drawing if you mean to.
- **Refresh** reads the lines again. After switching drawings, click **Find lines** again.

**Lettering styles**
- A lettering style keeps the look of a sample you built in CorelDRAW: the fill in the letters (a granite from the library, a finish shade or a plain color), the outlines around the letters (or inside them), a solid shadow, and the chisel bevel.
- **Save from selection**: select the sample (the letters together with their outline shapes, or letters with a CorelDRAW contour or bevel on them) and give the style a name. The note after saving lists what could not be read or kept (for example CorelDRAW's own Bevel effect, a drop shadow, or a fountain fill); Apply leaves those as they are. CorelDRAW's own Bevel effect cannot be read, so when the sample has one the save window asks: **Leave the bevel out**, or **Use the shop's Chisel bevel** (0.03 in, 45 degrees) in its place. A Chisel bevel (Effects) on the sample is read as it is. A name already used is only replaced when you say Replace.
- Each saved style is listed with **Apply** (puts it on the selected lettering, one [[Ctrl+Z]]), **Rename** and **Delete** (asks first). Point at a style to see what it holds. Styles are kept one file each in Documents\DeepCarve\Lettering styles; a deleted or replaced style is moved to the Deleted folder there, not thrown away.
- Apply keeps text as text (its words, its kind of lettering and Letter count stay the same): the outlines are made from its shape and grouped with it. Apply again on that group remakes it (the old outlines are taken off first). Outline letters made by the cut presets are taken apart first.
- After the outlines are made, Apply checks whether neighboring letters ran together in the outline. If they did, pick **Space the letters out and remake** (more letter spacing, a step at a time, up to 4 tries) or **Leave it as is**. Only lettering that is still text can be spaced out.
- **Check for merged letters** does the same check on the selected lettering: a lettering style group, or lettering with an outline shape close around it, a copy of its words with a thick outline pen behind it, a CorelDRAW contour, or an outline pen. Each lettering block is checked on its own. It offers to space the letters out only for a lettering style group made by Apply, all of one saved style; other lettering is only reported. The check shows up once in Edit > Undo; it changes nothing.
- Letters count as one when a small mark sits just above another (the dot of an i, the dots of an umlaut, a colon). A letter tucked under another (an o under the bar of a T) is its own letter, so its outline running into the T is reported.

## The tools

The Lettering tab opens from **Lettering > Styles > Lettering styles**, or in this docker (**DeepCarve > Show DeepCarve Tools docker**, then the **Lettering** tab).

**Outlines** (the top section)
- **Steeled outline**: the Steeled shade on each selected object and a solid black band behind it (0.08 in). *Ctrl: change the width. Shift: Shadow outline instead.*
- **Dusted outline**: the same, with the Dusted shade on the face (the same shade as the Dusted outline letter band, a clearer light blue than Steeled).
- **Shadow outline**: a solid black shadow behind each selected object, down and to the right (0.06 in). Black faces become steeled so the shadow shows. *Ctrl: change the depth.*

**Set Letter Size** asks the size (the capital height) and sizes the selected text, like the tab.

**Styles**: **Save lettering style**, **Apply lettering style** (asks which style), **Check for merged letters** and **Lettering styles** (opens the list on the Lettering tab), as described above.

**Deselect lettering** (was Deselect text): keeps everything selected except the lettering (text objects).

**Weld letters**: for lettering in curves whose holes (the inside of O, A, B, R…) became separate filled pieces. Welds each hole back into its letter. Works on the selection only.

**Chisel bevel (V-cut look)** and **Remove bevels** are in the **Effects** drop-down: see [Effects](#effects).

**Engraving** tools (Set engraving type, Dusted outline letter, Polish outline letter, Edit Outlined Letters, Show engraving types, Clear engraving type): see [Engraving types](#engraving-types).

**Add lettering**, **Fonts**, **Check**, **Cut presets** and **Lot number** (Family name, Names and dates, Epitaph, Apply font set, Edit font sets, Edit font groups, Font Sizes, Check lettering, Cut-type advisor, Letter count, V sunk, Double outline, Polished edge, Lot number ...): see [Font sets, lettering checks and lot numbers](#lettering-checks).

Paint and leaf are in their own **Paint** drop-down (Paint or gold leaf, Leaf, Take the paint off, Save paint palette): see [Paints, leaf and finishes](#paints-finishes).

**Raised and textured letters**: select the text and click a finish in the Finishes & colors tab of the DeepCarve Tools docker, for example Polished letters on a Rock Pitch die. The text stays text. See [Granite tools](#granite).

## Presets

Steeled and dusted outline width, Shadow depth, Outline letter band width and the shop's own engraving types are in [Settings](#settings) under Lettering.
