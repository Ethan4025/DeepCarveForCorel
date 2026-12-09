# Font sets, lettering checks and lot numbers

More tools on the **Lettering** drop-down (also in the DeepCarve menu). Every change is one [[Ctrl+Z]]; the checks only read the drawing.

## Add lettering

Three tools in the **Add lettering** section, also buttons at the top of the Lettering tab. Each puts on the shop's font for that kind of lettering, set in [Settings](#settings) > Lettering.

| Tool | Font to start with | Letter height |
|---|---|---|
| **Family name** | MLC Roman Bold SS | 3 in |
| **Names and dates** | MLC Classic Roman SR (names and dates) | 1.5 in names, 1.25 in dates |
| **Epitaph** | MLC Vermarco SR | 0.875 in |

- **With text selected**: the text gets the shop font. It keeps its letter height unless *Use the preferred height on selected text* is on. Names and dates goes line by line: lines that look like dates get the dates font.
- **With nothing selected, or a panel selected**: it asks for the words (Names and dates gives 6 lines, Epitaph 4; empty lines are skipped) and places them in the middle of the panel or the page, in the shop font and height.
- The lettering is marked as family name, names, dates or epitaph. Panels use that mark to tell a family-name panel from a names-and-dates panel, and Apply font set uses it instead of guessing.
- Each tool's font is picked in Settings > Lettering from a drop-down of the fonts installed on this computer (type to search). A saved font that this PC does not have says *Not installed on this PC* there.
- If the font is not installed on this PC, the tool stops and names the font. Fonts installed for one Windows user only, and fonts whose file name is written differently (for example *MLCRomanBoldSS-Regular* for *MLC Roman Bold SS*), count as installed.

## Fonts

**Apply font set** puts a proven MLC font set on the selected lettering: one font for the family name, one for the names, one for the dates and one for the epitaph.
- Lettering made with the Add lettering tools keeps its kind. For other lines it guesses: years and dashes are dates, the clearly largest line or one capitalized word is the family name, sentence-like or small lines are the epitaph, everything else is names.
- The box shows the guess for each line (up to 14). Correct it before anything changes.
- A text with several lines gets a font per line. Letter heights are kept.
- If a font of the set is not installed, it asks first.

**Edit font sets** opens the shop's own font sets file (`Documents\DeepCarve\Lettering\font-sets.json`) in Notepad. The first time, it is made from the 15 starter sets.

**Edit font groups** opens the shop's font groups file in Notepad.

**Font groups.** Fonts that need about the same smallest size share one setting:

| Group | Smallest letter height | Why |
|---|---|---|
| Line fonts (Vermarco, Elbreco) | 0.375 in | Just lines: they hold up small |
| Roman and gothic | 0.5 in | |
| Script | 0.75 in | Thin lines |
| Old English and detailed (Lombardic, Uncial) | 0.75 in | Dots and fine details |
| Outline, shadow and art | 1 in | |
| Broad and triple outline | 1.5 in | |

Change a group's size in [Settings](#settings) > Lettering (*Smallest lettering: script* and so on). A font belongs to a group when its name contains one of the group's words; when it fits more than one, the closest match wins. A group added in the file shows in Settings after CorelDRAW restarts.

**Font Sizes** (Lettering drop-down, section Fonts) sets the smallest letter height for one font (the selected text's font is filled in) and shows where its size comes from now. *Hold Ctrl to list the font groups and every font that has its own size.* A font's smallest size is, in this order:
1. its own size from this tool,
2. the size in its name, such as "... .75in-1in" (the low end: here it warns only below 0.75 in),
3. its group.

**Shared with the shop.** The font sets, font groups and per-font sizes are kept in `Documents\DeepCarve\Lettering`. When a [shop settings folder](#settings) is set, they are kept in its `Lettering` folder instead, so every PC uses the same ones (this PC's files are copied there the first time).

## Checks

**Check lettering** looks at the lettering on each granite piece (labels off the stone are left out):
- **Letter size**: letters smaller than their font's smallest size (the message names the font group) or their cut type's minimum: skin cut 0.675 in, U sunk 0.675 in, V sunk 0.75 in. The height is the capital H measured from the font itself, so tails and swashes do not hide a small letter. If a font cannot be read, the height is a guess and the message says "about".
- **Font mix**: more font families on one stone than the shop uses (3 to start with). Sizes, Outlined and Shadow versions of one design count once. It offers **Apply font set**.
- **Cut type**: the cut-type advisor (below).

*Hold Ctrl to also select the lettering it flags.* The same checks run before every proof (see [Layout check](#layout-check)).

**Cut-type advisor** says when a cut type does not suit the granite or the spot, for example V-cut lettering in a panel (put it on the polished face), dusted letters in a steeled panel (they will not show), polished letters with no panel around them, and light-reading cuts on light granite (paint them or use a steeled panel). How light a granite is comes from its Polished picture.

**Letter count** counts the letters on each granite piece of the page, then the letters by part: family name, names and dates (names and dates each shown), epitaph and other lettering. The part comes from the Add lettering tool that made the text; other text is sorted by the same guess the font sets use (a line that reads as a date counts as dates). The [proof info bar](#info-bar) can show the count per piece too.

### How a letter is counted

Set it in Settings > **Lettering** > *Letter count*:
- *Marks that count*: letters and digits always count, spaces never do. **No spaces, commas or periods** (the usual): dashes, &, apostrophes and other marks count; commas and periods do not. **Letters and digits only**: no marks count at all. **Everything but spaces**: every mark counts, commas and periods too. On a PC where no choice was made yet, an older "count commas" or "count periods" switch that was on starts it at Everything but spaces.
- *Family name*: **Count** (the usual) or **Leave out**.
- *Names and dates*: **Count** (the usual) or **Leave out**.

The epitaph and other lettering on the pieces always count. Never counted: lettering beside the pieces (listed as *Not on a piece*), the info bar, lot numbers, joint lines, hidden or Notes layers, and lettering already in curves (the tool says how much there is). A part that is left out is still shown, marked *left out*, and a piece's line says how many of its letters count, for example *Die: 57 letters (49 counted)*. The message ends with the rules it used.

Example, with the usual rule: *O'BRIEN* is 7, *1931 - 2024* is 9, *Mother, Wife.* is 10.

## Cut presets

Section **Cut presets**. Each one tags the lettering with its cut type, so the proof lists it. Granite pieces and panels caught in the selection are left alone, and a note says so.

- **V sunk**: lettering gray plus a chisel bevel.
- **Double outline (polished letter)** and **Double outline (dusted letter)**: a deep outline around the letter. *Hold Ctrl to change the band width first.*
- **Polished edge**: a deep letter with a polished border, for a steeled panel. *Shift: also make the panel steeled.*

Running a preset again on its group builds it again.

## Lot number

**Lot number** puts a typed lot number in a corner of the selected granite piece. You pick the corner, alignment, size, all capitals, font and paint; the starting values come from Settings and the last values used. The shop's starting values: MLC Vermarco SR, 0.675 in tall, all capitals, bottom right corner, 0.5 in from the edges. Change any of them in Settings > Lettering. A new lot number replaces the piece's old one. Lot numbers are never counted or checked as lettering.

## Settings

[Settings](#settings) > **Lettering**: *Most fonts per stone* (3), *Check letter sizes*, *Cut-type advisor*, *Smallest lettering* for each cut type and each font group, the *Letter count* settings (marks that count, family name, names and dates), the fonts and letter heights for Family name, Names, Dates and Epitaph, *Use preferred height* on selected text (off), and the lot number height (0.675 in), distance from the edges (0.5 in), all capitals (on), font (MLC Vermarco SR), corner (bottom right), alignment and paint.

## See also

- [Lettering tools](#lettering), [Engraving types](#engraving-types), [Paints and finishes](#paints-finishes).
