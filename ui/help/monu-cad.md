# Import Monu-Cad

Brings one Monu-Cad file into CorelDRAW: a monument drawing (**.mcd**) or an emblem (**.mcc**). It is the **Import Monu-Cad** button on the **Library** tab of the DeepCarve Orders docker, and the **Library** drop-down of the DeepCarve Tools toolbar (also in the DeepCarve menu). One file at a time; to convert a whole folder of Monu-Cad files, use the Monu-Cad converter.

The file goes on the drawing in front, its granite pieces centered on the page. With no drawing open, a new one is made, the size of the drawing plus 2 in on each side, with the whole drawing centered on it. Everything it brings in is selected afterwards, so one drag moves it. The whole import is one [[Ctrl+Z]].

## A monument drawing (.mcd)

- **Granite pieces.** The outermost outlines of the stone become granite pieces, in the shop's polished shade, with no piece type (set one with **Set piece type** if you want). Letter count calls them Piece 1, Piece 2 and so on with the size, as for any piece with no name.
- **Open outlines.** A die or base that Monu-Cad drew as an open line ending on another piece is closed along the shared edge (the same way **Repair DXF import** does it) and marked as a granite piece too. The message after the import lists each one by size: check them against the Monu-Cad drawing. An outline that cannot be closed stays a line, named *Monu-Cad open outline*: close it and use **Mark as granite piece** if it is granite. When the drawing has no closed outline at all, only the open lines that reach the edge of the drawing are closed; long lines inside the stone (panel lines, double arcs) come in as art.
- **Lettering** comes in filled like cut lettering, in the shop's Lettering shade, with the letter holes kept. Each lettering block is its own shape, named *Lettering:* and its words. It counts in **Letter count** and the **proof info bar** by its words, and the family name and names and dates choices apply to it.
- **The words** of every line are also on a hidden, locked layer named **LETTERING_TEXT** (Monu-Cad's own name), left off plots and never counted, so nothing counts twice.
- **Art** (the stone's carving lines) comes in as cutting lines, one shape per piece it lies on, so it moves with that piece. **Emblems** come in as one group each, already marked as emblems (see [Emblems](#emblems)).

## An emblem (.mcc)

The emblem comes in as one shape (a group when it has more than one outline), named *Emblem* and the file name, with no granite piece, already marked as an emblem (see [Emblems](#emblems)). With one granite piece selected, it goes on the middle of that piece; otherwise on the middle of the page.

To keep it for next time, select it and use **Save selection as emblem** on the Library tab: the design number is filled in from the Monu-Cad file's name, and it is marked **Shop only** (used in this shop, never synced). See [Shop library](#library). A Monu-Cad drawing can be saved the same way with **Save selection as template**.

## Always check the lettering before cutting

Monu-Cad's letter spacing may shift in the import. After every drawing, the message says so first: check the spacing of every line against the Monu-Cad drawing before cutting. The message then lists what Monu-Cad's file itself was missing (a font, a letter in a font, an emblem), the outlines that were closed or stay open, and what came in. The same words stay on the Library tab.

## The Monu-Cad fonts

The lettering is drawn with Monu-Cad's own fonts, read from your Monu-Cad's **Fonts** folder (the one with *Mcfonts.lst* in it). They are only read, never copied, and never included with DeepCarve.
- The folder is found by itself: next to the file (or a folder above it), else the **Monu-Cad fonts folder** setting, else a Monu-Cad install on drive C or in Program Files.
- Set it in **Settings > Shop > Folders on this PC > Monu-Cad fonts folder** (this PC only). It says *Read only* when it is a Monu-Cad Fonts folder; any other folder is refused.
- When a font is missing, its lettering is not drawn and not counted (a frame round that lettering still comes in, as a line); its words are still on the LETTERING_TEXT layer. Set the folder, take the import back with [[Ctrl+Z]] and import again.
