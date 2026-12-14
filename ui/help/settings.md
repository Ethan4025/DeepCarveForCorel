# Settings

The design tool settings have their own docker: **DeepCarve Settings**. Open it with:
- **DeepCarve > Settings** in CorelDRAW's menu bar,
- **Window > Dockers > DeepCarve Settings**,
- the cog at the end of the **DeepCarve Tools** toolbar,
- the cog at the top of the **DeepCarve Tools** docker: it opens the tab that goes with the tab you are on (Granite, Finishes > Engraving, Panels, Lettering, Plot); the Shape Builder's cog opens **Stones › Shape Builder**,
- **Open settings** on the DeepCarve Orders docker's Settings page.

The **DeepCarve** docker's own Settings page keeps the things that belong to it: your [stage tabs](#stage-tabs), your DeepCarve account, order drawing autosave and the CorelDRAW workspace, and the plot files per piece. The DeepCarve Settings docker links to it (**Open ›**, on the Shop and Proofs tabs).

*Coming later:* once DeepCarve turns it on, changing settings will need a sign-in with an active DeepCarve subscription (looking at them will not), and signing in may bring in your shop's setup from DeepCarve, after a backup of your current settings. See [Orders and order drawings](#orders), *Signing in*. None of this is on yet.

## Finding a setting

- The settings are on ten **tabs**, named for what is being set up: **Shop**, **Lettering**, **Engraving**, **Panels**, **Stones**, **Granite**, **Checks**, **Plot**, **Proofs** and **Updates**. The docker opens on the tab you used last.
- Each setting shows a short name and its box; **Reset** shows once it has been changed. A small round **?** after a name opens a line that says what it does (and, after a group's title, what uses the group). Click it again, or press Esc, to close it. Only one is open at a time. Settings that need no explanation have no **?**.
- The **find box** at the top searches every tab at once: a setting's short name, its longer name, its **?** text and full help, its group and its tab. Every word you type must be found. The matches are listed under their tab's name, each with where it lives (for example *Lettering › Smallest letter sizes › By cut type*), and each tab shows how many it has. **Open tab** goes to that tab.
- A few settings only show when the one above them is on or set, for example *Snap distance* under *Snap together*. The find box always finds them.

## Whole shop or This PC

- The tag beside a group (or a single setting) says where it is kept: **Whole shop** (in the shop settings folder when one is set, so every PC that uses it has the same value; until a folder is set it stays on this PC) or **This PC** (only on this PC, even when the shop shares its settings). When a group mixes the two, the group shows the one most of its settings have, and only the others carry their own tag. **Cannot be changed here** marks lists that are built in.
- *The shop's own engraving types* (Engraving tab) are **Whole shop**: a change there changes the list on every PC of the shop, like the color table that uses them.
- These are **Whole shop** values too, wherever you change them: the Ctrl presets of the Plot, Lettering and Lines tools, the Plot convert minimum, and the panel margins and *Extra node allowance* (also in the DeepCarve window). A change on one PC changes them for every PC of the shop.
- A size typed in a tool's own box (molding height, the Band window, vase, bench, sundial, insert, isometric view, reflection strength) is remembered on this PC only, never in the shop settings file. When the shop settings file has a value for the same setting, that value comes back the next time; the size you typed is still used for that one drawing.

## Changing a setting

- A change is saved at once. The setting shows *Saved*, and so does the bar at the bottom.
- **Reset** puts the starting value back (hold the pointer on it to see that value). It only shows on a setting that is not at its starting value. On a folder, Reset goes back to the usual folder; on a list, it removes them all (it asks first).
- A number out of range turns red while you type and says the allowed range under it, for example *Must be 0.1 to 24 in.* It is not saved until it is in range.
- A folder setting has **Choose folder**: pick a folder on this PC, another drive or a network location, or type the whole path. The word beside it says how the folder is doing: **Ready** (green), **Not found** or **Can't save here** (red, with what to do).

## The tabs

**Shop**: the shop settings folder, the shop setup file, the folders on this PC, CorelDRAW, the DeepCarve window and (for an Admin account) DeepCarve orders.
- Type a folder that every PC can reach, for example on the shop's network drive, in **Folder** under *Shop settings folder* (or **Choose folder**). **Clear** goes back to this PC only.
- The word beside it says where the settings are: **Shared** (green: shared with everyone who uses this folder), **This PC** (only on this PC), or **Can't reach** (the shared folder can't be reached: DeepCarve uses the last copy and saves your changes there when the folder is back). The line under it says the same in a sentence.
- While a folder is set, every **Whole shop** setting is read from and saved to `DeepCarve shop settings.json` in it, and a change on one PC shows on the others within a few seconds. So are the font sets, font groups and per-font sizes (in its `Lettering` folder).
- A new shop folder starts empty: each PC keeps its own values until someone clicks **Copy this PC's settings to the shop**. Only settings the shop has no value for yet are copied.
- **Reset** on a Whole shop setting puts the starting value back for everyone.
- **Folders on this PC**: the DeepCarve folder, the local documents folder (every proof and plot file you save is also kept there, in a folder for each order and piece), Exports and the Shape Builder folder. Empty (or Reset) means the usual folder in `Documents\DeepCarve`. When you change the DeepCarve folder, order drawings already saved in the old one stay there and still open from there.
- **Monu-Cad fonts folder** (same group, this PC only): your own Monu-Cad's Fonts folder (with *Mcfonts.lst*), for the lettering of [Import Monu-Cad](#monu-cad). It is only read: nothing is saved there and nothing is copied, so it says *Read only*, and a folder without *Mcfonts.lst* is refused. Empty means found by itself (next to the Monu-Cad file, else a Monu-Cad install on drive C or in Program Files).
- **DeepCarve Files** uses the local documents folder too, unless it has its own (DeepCarve Files > More > Settings, where it says Ready or Can't save here). DeepCarve Files keeps a few things for itself: its own sign-in (it signs in apart from CorelDRAW), *Keep this window on top* and where its window sits.
- **CorelDRAW**: *Zoom to page on open*, *Date new pages* (page 1 of a new drawing is named with today's date), and the link to your DeepCarve account and the CorelDRAW workspace.
- **DeepCarve window**: *Page sizes*, the list the [DeepCarve window](#deepcarve-window) offers when nothing is selected (separated by semicolons), and a link to the letter limits on the Lettering tab. A developer PC also sees *DeepCarve window checks* here.
- **DeepCarve orders** (shown to an Admin DeepCarve account, and to anyone while it is on, so it can be turned off): *Send change requests to DeepCarve*, off to start, on this PC only. Off, Request Change and the question after a new proof copy the change request and open the order's Change Request page in DeepCarve, and send nothing; on, the add-on sends it itself, whoever is signed in on this PC. Only an Admin account can turn it on; anyone can turn it off.

**Lettering**: the font and letter height for Family name, Names, Dates and Epitaph, and under Dates the *Date format* (this PC only; see [My buttons and dates](#my-buttons)); the **Letter count** (which marks count, and whether the family name and the names and dates are counted or left out); the **Letter limits** the DeepCarve window's Role tab checks (0 means no limit); the lot number; the lettering looks (steeled outline width, shadow depth); and the smallest letter sizes, by cut type and by kind of font. The font sets, font groups and smallest size per font are lists kept as files: **Open the Lettering tab** of DeepCarve Tools to change them. See [Lettering tools](#lettering) and [Font sets and lettering checks](#lettering-checks).

**Engraving**: **Engraving by fill color** (the color table, see below), the shop's own engraving types (one per line), the outline letter band width, the finish picker and finish swatches, bas-relief and etching, and the built-in finish shades and paint colors for reference. **Finish shades** (Blue or Gray) picks the flat color each finish gets with no granite picture: muted blue grays, or the plain grays used before. Shapes already drawn keep their color; a shape takes the shade in use when it is given a finish again, or when its granite is put back and it goes to grayscale again. See [Engraving types](#engraving-types).

**Panels**: the Horizontal and Vertical gaps (spacing), *Panels keep their line width*, and the Fit to panel margins (names and dates and epitaph in inches; family name as a part of its letter height, with a smallest size). See [Panels tools](#panels).

**Stones**: Gap to the next stone, Reflection strength, the granite piece settings (*Snap together* and its distance, *Center tablets when snapping*, *Show joint lines*, *Move items with their granite piece*), bands, moldings, the isometric view, inserts, setting notes and sundials, the Shape Builder, and **Quote: sandblast, etching and bands** (the DeepCarve services that Mark for the quote and Request Quote use, the sunk band and shape carved band services by the linear foot and their shop rates, the small scene size, and the $0 finishing switch). See [Pieces that snap together](#snapping), [Piece types, bands, vases and benches](#stone-pieces) and [Shape Builder](#shape-builder).

**Granite**: the granite library folders (each marked *Read only*, *Saves here* or *Not found*, with **Add a granite** and **Reload library**), what a new granite gets, the questions the granite tools ask (each with Reset), and a link to the Granite tab for the color groups. See [Granite tools](#granite).

**Checks**: the lettering checks (size check, cut-type advisor, font mix), the thinnest blastable line, how much of its panel the lettering should fill (least to most, width and height), and the layout check before a proof.

**Plot**: the line tools (stroke width, stencil stroke, contour size, stroke line length), the cleanup tools, the plot page presets, pictures and quick print, and every PDF choice. See [Lines tools](#lines) and [Plot tools](#plot-tools).

**Proofs**: the proof info bar (including the letter count per piece), 3D carving (how deep each engraving type looks in the 3D Proof, the Shape Builder 3D view and the AR files; see [3D Proof](#3d-proof)), design time, and the link to order drawing autosave and the plot files per piece. How letters are counted is on the Lettering tab, under **Letter count**. See [Proof info bar](#info-bar) and [Time tracker](#time-tracker).

**Updates** (the last tab): the DeepCarve version on this PC, **Check for updates when CorelDRAW opens**, **Check now** with the last result, and **Update** (with **What's new**) when a newer version is ready. See [Updates](#updates).

A new tool setting always shows up: when it has no place of its own yet, it is under **More settings** on the tab it fits best.

## The shop setup file

One file, `DeepCarve shop setup.dcsetup`, holds all of a shop's settings, so a new PC can be set up the same way in one step. The company file a shop downloads from the DeepCarve site includes one; when it sits next to **DeepCarveSetup.exe**, the setup applies it by itself and says so at the end.

On the **Shop** tab, under **Shop setup file**:
- **Save shop setup** writes the file: every tool setting and tool window value (molding height, band sizes and so on), the engraving types and color table, the granite and finish settings, plot, proof and lettering settings, and the shop settings. Settings of tools that were taken out of DeepCarve (like the Weed border margin) are left out.
- It also holds the shop's font sets, font groups, smallest size per font and granite color groups. It never holds your sign-in, email or user name, window places, recent files or last-opened items, caches or logs, and never the records of proofs, plot files, DeepCarve Files or design time. Folders inside your own Windows user folder are left out (they would be wrong on another PC); folders on a network drive or another drive are kept.
- Settings at their starting value on the PC that saves the file are written as "starting value", so a PC that loads it goes back to the starting value too and matches the shop. Settings kept for one PC only (like the shop settings folder) are only in the file when they were changed.
- **Load shop setup** reads a file and first shows what it will change: the date of the setup, how many settings it has and how many are different from this PC now. Nothing changes until you click **Apply the shop setup**. Settings that are not in the file stay as they are. When nothing would change, nothing is saved and no copy is made.
- A shop file whose folder can't be reached (a network drive that is not connected yet) is left out and counted; the other settings are still applied. If DeepCarve Files is open and the file has DeepCarve Files' settings, close DeepCarve Files first.
- Before it applies the file, DeepCarve saves a dated copy of the settings you have now, next to them, in a folder named *Settings before shop setup* with the date and time. **Put back the settings from before** puts back only what the shop setup changed; anything you changed since stays. A copy DeepCarveSetup made goes back into this PC's own settings only, never into the shop settings folder.
- When this PC shares the shop's settings, the Whole shop settings in the file are saved in the shop settings folder, so they change on every PC of the shop. Font sets, font groups and granite color groups the shop settings folder already has are kept.
- A file that is not a DeepCarve shop setup is refused, and nothing is changed.

## Engraving by fill color

A shop-wide table: each row is a **color** and the **engraving type** shapes filled with that color get (Skin cut, U sunk, V sunk, or one of the shop's own types, listed after *the shop's own* in the drop-down).

- The color can be a **finish** (Lettering (cut) black, Polished shade ...: matches the shade whether it is blue or gray), a **paint color** (Lithichrome, metallic or leaf), a **CMYK color**, or **any color** typed as #RRGGBB or picked.
- **Add row** adds it; **Edit** changes a row; **Remove** takes it out; the type list on a row changes it at once. One row per color. The first matching row wins. **Reset** removes every row (it asks first).
- DeepCarve applies the table by itself when the finish picker, the Paint tool or the lettering tools (Add lettering, restyle) fill shapes. The lettering checks, the cut-type advisor, the info bar, letter count and **Show engraving types** read the table too, so a shape with no type of its own counts as its color's type.
- **Apply now to The selection / This page**, or the **Engraving by fill color** tool on the Lettering tab, sets the type on shapes that are already drawn. It is one undo step.
- **A type set by hand always wins.** A type from the table is marked as coming from the color: when the fill changes, the type follows the new color, or goes away when the new color is not in the table. **Set engraving type** replaces that mark with your own type, and then the color no longer changes it, on that shape and on anything inside a group you typed.
- Granite pieces, stone shapes, outline letter parts and lot numbers are never given a type from the table.
- **Clear engraving type** removes types set by hand; a type that only comes from the color stays until the color or the table changes.

## Where settings are kept

On this PC, in `%LOCALAPPDATA%\DeepCarveForCorel` (tools.json for the tools, time\time.json for the time tracker). With a shop settings folder set, the Whole shop settings are in that folder, and a last good copy stays on this PC for when the folder can't be reached. Your DeepCarve password is never kept.
