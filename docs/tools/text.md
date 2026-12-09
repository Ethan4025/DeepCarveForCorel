# Lettering tools (first called Text)

The **Lettering** drop-down of the DeepCarve Tools toolbar (named Text until 2026-12-03; tool ids keep `text.*`), and the **Lettering** tab of the DeepCarve Tools docker. Engraving types and outline letters are in the same drop-down: see `engraving.md`. Remove bevels: see `extras.md`.
All sizes are inches. Every change to the drawing is one Ctrl+Z.

Code: `src/DeepCarveForCorel/Tools/Lettering/` (TextTools.cs, TextGeometry.cs, TextFontMetrics.cs, LetteringPanel.cs, beside the Lettering*.cs files; they were in `Tools/Text/` until 2026-12-07) and `ui/tools/lettering.js`.

## Lettering tab

The Lettering tab of the DeepCarve Tools docker (the old "Size and edit lettering…" drop-down entry was removed on 2026-12-03).

**Letter Size** (was Size by cap height)
- Pick a size from the list (.5, .75, 1, 1.25, 1.5 in at first) or type one (1 1/4, 12mm also work), then **Apply**.
  Each selected text is scaled so its capital **H** is exactly that tall (true letter height).
- **Key character**: the letter that is measured (H unless you change it). Remembered.
- **Add to list / Remove** edit the size list. Remembered.
- **One line of capitals already in curves**: for lettering that is no longer text. The whole selection is scaled
  together so its tallest letter is the chosen height.
- Under the buttons the panel shows the selected text's letter size (capital height) now (an estimate read from the font file; it says
  so when it cannot tell).

**Quick edit**
- Select one line of an inscription and click **Find lines**. Every text line centered in the same column (within
  0.1 in of the same center, stacked with no gap bigger than three line heights) is listed top to bottom, each in its own box.
- Typing in a box changes that line in the drawing about 0.3 s after you stop typing. Each change is one undo step.
  The line keeps its font and size, its horizontal center and its baseline. Status shows as a word: Updating…, Updated, Not updated.
- **Refresh** reads the lines again (for example after you moved or retyped something in the drawing).
- An empty box is not sent: a line is never blanked by accident. Delete a line in the drawing if you mean to.
- The lines belong to the drawing they were found in: after switching drawings, edits are refused until you click
  Find lines again (so a line in another drawing is never overwritten). Locked lines and linked paragraph frames are not edited.

## Size

**Set Letter Size** (was Set cap height…; id `text.cap-height`) Asks the Letter Size (capital height) (the remembered size list, or another typed size; the last one used is offered)
and scales each selected text so its capital H (the key character) is exactly that tall. Text inside groups is sized too.
Tick "one line of capitals already converted to curves" for lettering in curves (ticked for you when no text is selected):
then the tallest letter is used. Texts whose font has no H, locked texts and paragraph text flowing through linked
frames are left alone and counted in a note.

How it measures: a copy of the text holding only the key character is turned upright, converted to curves, measured and
deleted, so the font, size, stretching and any scaling of the text all count. The text is scaled around its center and
stays editable text.

## Outlines (the first section of the Lettering menu since 2026-12-06)

**Steeled outline** (first called Frosted outline; id `text.frosted`) — fills each selected object with the Steeled shade, takes its outline off, and puts a solid black
(K100) band behind it reaching the preset width past the lettering (rounded corners). Groups get one band around all their parts.
- Keys: **Ctrl** change the width (preset `text.frosted`, 0.08 in). **Shift** Shadow outline instead.

**Dusted outline** (`text.dusted`, added 2026-12-06) — the same tool as Steeled outline with the Dusted shade on the face (`TextTools.DustedFinish` = `GraniteFinish.Dusted`, key 15, the Dusted finish since 2026-12-06; the same shade as the Dusted outline letter engraving type's band. It was the Steeled shade, Frost K10, before). Same width preset (`text.frosted`).

**Shadow outline** (was Shadow lettering; id `text.shadow`) — a solid black shadow shape behind each selected object, reaching the shadow depth down and to the
right (the outline swept along the diagonal). Faces that were black get the Steeled shade so the shadow shows; other faces keep their fill.
- Keys: **Ctrl** change the depth (preset `text.shadow-depth`, 0.06 in).

**Chisel bevel** (Effects menu since 2026-12-06; id `text.bevel`) — gives the text and the black (K100) shapes of the selection (also inside groups) CorelDRAW's Bevel effect,
soft edge to the center, lit from the top left, so they look V-cut. Where the Bevel effect cannot be made, a bevel-only
extrude lit from the top left is used. Objects that take neither are left as they were and counted in a note.

## Selection

**Leave text out of the selection** — deselects the text and keeps everything else selected. Changes nothing in the drawing.
Says so when there is no text, or when everything selected is text.

## Repair

**Weld letters** (was Rebuild letters with holes, then Fix letters with loose holes; id `text.rebuild-holes`) — for lettering in curves whose holes (the inside of O, A, B, R…) became separate filled
pieces. A piece lying inside another piece is put back as a hole of the smallest piece around it (it takes the letter's
fill and outline and is combined into it), so the hole cuts through again. A piece inside a hole (an island) stays a
separate shape. Works on the **selection only**, piece sets per layer and per group (pieces are never pulled out of their
group). Asks first when there are more than 200 pieces. Ends with a note: "Welded 5 letters with 7 holes."
A piece that would take more than three holes is a panel or border around the lettering, not a letter: it is left as it was
and the lettering inside it is rebuilt on its own (the note says so). A panel holding only one to three letters can still be
mistaken for a letter, so select the letters without their panel. Locked pieces are left as they were.

## Presets (Settings page, Lettering)

| Key | Label | Default |
|---|---|---|
| `text.frosted` | Steeled and dusted outline width | 0.08 in |
| `text.shadow-depth` | Shadow depth | 0.06 in |

Remembered without being presets: the size list (`text.sizes`), the last cap height (`text.cap-height`) and the key character (`text.key-char`).

## What we do differently from the old design add-on

- Rebuilding letters with holes works on the selection only (the old add-on did the whole page), asks first above 200
  pieces, and does not merge lettering into the panel or border around it.
- Steeled outline, Dusted outline and Shadow outline skip locked objects instead of half-changing them.
- Every tool is one undo step and runs in inches without changing your ruler units; a failed tool always gives the screen back.
- Cap height sizing measures the real lettering in CorelDRAW (stretching and scaling included) and also works on lettering
  already in curves.
- Quick edit never blanks a line, keeps each line's baseline as well as its center, and each edit is its own undo step.
- Shadow outline makes a plain black shape (no live extrude to break apart before cutting), and a black face is
  turned to steeled so the shadow can be seen.
- Cancelling a question always just stops the tool.

## Added 2026-12-04

Help: `ui/help/lettering-checks.md`, `ui/help/paints-finishes.md`. Code: `Tools/Lettering/`, `Tools/Fills/FillsPaints.cs`.

- Fonts: lettering.font-set, lettering.font-sets-edit, lettering.font-min (starters `ui/data/font-sets.json`,
  `ui/data/font-minimums.json`; shop copies in `Documents/DeepCarve/Lettering/`; review notes `docs/Font_Sets_For_Review.md`).
- Check: lettering.check (`LetteringCheck.Check(ShapeRange, bool)`, also in ProofPreflight), lettering.cut-advice,
  lettering.count (`LetteringCount.ForPiece`, hooked into the proof info bar by `LetteringCount.Hook()`).
- Cut presets: lettering.preset-v-sunk, -double-polished, -double-frosted ("Double outline (dusted letter)" since 2026-12-06; style tag "dusted letter"; its inside has the Dusted shade, the Steeled shade before), -polished-edge, -fits. lettering.preset-sandblast was removed 2026-12-06: Sandblast sunk is read as V sunk (`EngravingTypes.Current`; old tags are not rewritten; the shop setting `lettering.min-sandblast-sunk` is no longer used).
- Paint: lettering.paint, lettering.paint-palette (DeepCarvePaint tag; paint types are not engraving types). In the Paint drop-down since 2026-12-06 (ids unchanged).
- Lot number: lettering.lot-number (DeepCarveLotNumber; settings lot font/corner/alignment/paint are text/choice SettingDefs).

## Round 4, 2026-12-04: Add lettering, font groups, count rule, lot number

Help: `ui/help/lettering-checks.md`, `ui/help/lettering.md`, `ui/help/settings.md`. Code: `Tools/Lettering/LetteringRoleTools.cs`,
`LetteringGroups.cs`, `LetteringRoles.cs`, `LetteringCount.cs`, `LotNumber.cs`, `LetteringData.cs`.

- **Add lettering** (new section): lettering.role-family "Family name", lettering.role-names "Names and dates",
  lettering.role-epitaph "Epitaph". Selected text gets the role's font (and its height only with
  `lettering.role-use-height` on); with nothing or a panel selected it asks for the words and centers them on the panel
  or page. Tags `DeepCarveLetterRole` = family / names / dates / epitaph (`LetteringRoles.RoleTag`). Fonts and heights:
  `lettering.role-font-*` (MLC Roman Bold SS, MLC Classic Roman SR, MLC Classic Roman SR, MLC Vermarco SR) and
  `lettering.role-height-*` (3, 1.5, 1.25, 0.875 in). Missing font: the tool stops and names it. Also buttons on the
  Lettering tab (`ui/tools/lettering.js`).
- **Font groups** (`ui/data/font-groups.json`, lettering.font-groups-edit "Edit font groups"): line fonts 0.375,
  roman and gothic 0.5, script 0.75, Old English and detailed 0.75, outline/shadow/art 1, broad and triple outline 1.5 in;
  each a setting `lettering.group-min.<name>`. Most specific match wins; on a tie the larger size. Order for a font:
  its own value (font-minimums.json), the low end of a size range in its name, a design-family entry, its group.
  `ui/data/font-minimums.json` is now an empty exceptions list.
- **Cut minimums**: skin cut 0.675, U sunk 0.675, V sunk 0.75 in.
- **Letter count rule** `lettering.count-rule` (choice): No spaces, commas or periods (default) / Letters and digits
  only / Everything but spaces. The three old switches are off the Settings page; their saved values apply only until
  a rule is chosen (since Round 6 as a carried-over rule, see there).
- **Lot number** defaults: MLC Vermarco SR, 0.675 in, all capitals (`lettering.lot-caps`), bottom right, 0.5 in from
  the edges. Corner and alignment are choice settings.
- **Shop files**: font-sets.json, font-groups.json and font-minimums.json resolve through `ToolSettings.ShopFile`
  to `<shop folder>\Lettering\` on every read and write when a shop settings folder is set.

## Round 5, 2026-12-04: letter pricing (taken out 2026-12-06, see Round 6)

Help: `ui/help/lettering-checks.md` (Letter pricing), `ui/help/settings.md`. Code: `Tools/Lettering/LetteringPrice.cs`
(new), `LetteringCount.cs` (`Summary`), `LetteringTools.cs` (lettering.count).

- Settings (group Lettering, after the Letter count rule): `lettering.price-free` (letters, 0),
  `lettering.price-per-letter` ($, 0), `lettering.price-family` and `lettering.price-names` (choice: Count with the
  rest / Leave out of the count / Charge a different rate; default Count with the rest), `lettering.price-family-rate`
  and `lettering.price-names-rate` ($, 0). Shop-wide when a shop folder is set. The Settings page shows "$" before the
  box and two decimals for Unit "$" (`ui/app.js`).
- Part of each line: `DeepCarveLetterRole` tag, else `LetteringRoles.Guess`; a mixed names-and-dates text that could
  not be split is sorted line by line (a date line counts as dates). The parts of a text add up to its own count
  (the Letter count rule decides what is a letter). Lettering not on a piece is listed but not priced.
- Charge: epitaph and other at the normal price; family name and names-and-dates each counted with the rest, left out,
  or at their own rate. Free letters come off the normal-price letters first, then family-rate, then names-rate.
- **lettering.count** output: per piece, then "By part", left-out parts, letters counted, free letters taken off, and a
  "Charge" list (one line per part) with "Letter charge total"; with no price set it says nothing is charged.
  `LetteringCount.Summary` gives the same totals in one line (not yet shown on the proof info bar, which uses the
  per-piece counter).

## Round 6, 2026-12-06: letter pricing taken out, counting kept

Owner: "We do not need the price of letters, we just need to count them and know how to count them correctly."
Code: `Tools/Lettering/LetteringParts.cs` (new; replaces `LetteringPrice.cs`, deleted), `LetteringCount.cs`,
`LetteringTools.cs` (lettering.count). Help: `ui/help/lettering-checks.md` (How a letter is counted).

- Removed: every price and $ (free letters, price per letter, the "Charge a different rate" choice and its rates).
  `lettering.price-free`, `-per-letter`, `-family-rate`, `-names-rate` are no longer read; saved values stay in the
  files untouched.
- Settings, Letter count (all shop-wide when a shop folder is set):
  - `lettering.count-rule` (choice, label "Marks that count", unchanged values): No spaces, commas or periods
    (default) / Letters and digits only / Everything but spaces. While no rule is saved, the old on/off switches
    carry over (`LetteringCount.CarriedRule`, also the rule's default on the Settings page; nothing is written):
    `lettering.count-commas` or `-periods` on = Everything but spaces, else No spaces, commas or periods. Not exact
    in two cases no rule matches: only one of commas/periods on (the other now counts too), and
    `lettering.count-spaces` on (spaces never count now). Owner to confirm those two cases are OK.
  - `lettering.count-family` (choice, label "Family name"): Count / Leave out.
  - `lettering.count-names` (choice, label "Names and dates"): Count / Leave out.
  - Carry-over: while a new key has no saved value, the old `lettering.price-family` / `lettering.price-names` decides
    ("Leave out of the count" = Leave out; "Count with the rest" and "Charge a different rate" = Count), and it is also
    the new key's default on the Settings page. Nothing is written to the files for this.
- Epitaph and other lettering always count; lettering not on a piece is listed but never counted.
- **lettering.count** output: per piece ("Die: 57 letters (49 counted)" when a part is left out; "Not on a piece: 5
  letters (not counted)"), "Letters counted", "By part" (left-out parts marked), then "How letters are counted" (the
  rule, family name, names and dates, always/never counted, lettering in curves).
- Proof info bar: `LetteringCount.ForPiece` counts only, and leaves out the family name or names and dates when the
  shop does (role guess per piece, only when a part is left out). `LetteringCount.Summary` is counts only.
