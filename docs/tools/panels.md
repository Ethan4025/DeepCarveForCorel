# Panels and spacing

The **Panels** drop-down on the DeepCarve Tools toolbar and the **Panels** tab of the DeepCarve Tools docker.
All numbers are inches. Every tool is one undo step (Ctrl+Z).

Code: `src\DeepCarveForCorel\Tools\Panels\` (PanelsTools, PanelsPanel, PanelsBuilder, PanelsSpacing,
PanelsText, PanelsOptions) and `ui\tools\panels.js`.

## Panels tab

The Panels tab of the DeepCarve Tools docker (the old "Panel options…" drop-down entry was removed on 2026-12-03; Ctrl on Build panel opens the tab). It has three parts.

**Units**: inches only (owner answer 12, 2026-12-07: the in / mm choice was dropped; a saved "mm" is read as inches).
Values are saved in inches. Boxes take whole numbers and decimals only (`12`, `1.5`); fractions and typed units
(`1/8`, `6mm`) are refused (ui\common\length.js).

**Standard panels**: the settings for Build panel.

| Setting | Default | What it does |
|---|---|---|
| Type | Single line | Steeled panel only (was Steeled line; key `frost`), Single line (plus a hard line), Single line and steeled band (was Single line with steeled band; plus an outer steeled band; key `single-frost`), Double line (hard line, steeled bar, hard line) |
| Line Width (was Hard line; key `Hard`) | 0.09 | Width of each black line |
| Steeled band | 0.125 | The outer steeled band (Single line and steeled band only; key `Frost`) |
| Bar line | 0.25 | The steeled bar between the two lines (Double line only) |
| Scallop corners, Radius | off, 0.75 | Concave quarter-round corners |
| To inside | off | Builds the lines inward, so the outer edge stays on your shape |
| Filled panel | on | Separate solid pieces: Steeled shade and K100 black lines. Off: one combined outline curve (0.003 in black, no fill) for cutting |
| Re-create panel | on | Replaces the panel shape with its bounding rectangle. Turn it off for arched or serpentine panels |
| Offset | 0 | Builds the panel this far outside (+) or inside (−) the selected shape. The shape is kept |
| Text spacing | 0.375 | From the baseline of one line to the cap height of the next |
| Panel spacing | auto | Space above the first line and below the last. Empty = the text spacing |
| End spacing, F/E | auto, F | F: the margin at each end. Empty = the largest cap height. E: the value is the whole panel width |

**Build panel** builds with what is on screen. **Save as defaults** keeps the values for next time and
for Build panel on the toolbar.

**Spacing**: a gap and a choice for each direction, with **Horizontal** and **Vertical** buttons
(they also save the gap and choice for the toolbar tools), **Space between points**, and
**Split into lines**.

## Build panel

Builds a panel with the **saved** settings around the selection.

- Paragraph text and text with several lines is first split into single lines. That stays, but Ctrl+Z
  undoes the whole build.
- A selected closed shape becomes a panel. Concentric shapes (an old panel's steeled panel, lines and bands) are
  merged: the old pieces are removed and the panel is rebuilt, so you can run it again on a panel to change it.
  If any of the pieces to be removed were not made by DeepCarve, you are asked first.
- To inside and Offset apply to selected shapes. Around lettering the lines always go outward.
- Lettering that is not inside a panel gets a new rectangular panel around it. Its lines are respaced by
  the text spacing; the top line stays put. Margins: panel spacing above the cap height of the first line
  and below the baseline of the last; end spacing beyond the widest line.
- Lettering already inside a panel is not moved.
- The new pieces go just behind the lettering, and are selected afterwards.

Keys: **Ctrl** opens the panel to change the settings.

Pieces are tagged `DeepCarvePanel` ("panel", "ring" or "outline") so a rebuild knows them.

## Horizontal / Vertical (was Space across / Space down)

Sets an exact gap between the selected objects (at least two). The leftmost (across) or topmost (down)
object stays; the others move in that direction only.

- Across: between Objects (right edge to left edge), Left edges, Centers or Right edges. Default 0.25.
- Down: between Objects, Top edges, Centers, Bottom edges, Text top or Text bottom. Default 0.5.
  For lettering, Objects measures from the baseline of the upper line to the cap height of the lower one.
  Text top: cap height to cap height. Text bottom: baseline to baseline. Other objects use their box.

The toolbar tools use the saved gap and choice. Keys: **Ctrl** asks for the gap, saves it, then spaces.
Presets: `panels.space-across` (0.25, "Horizontal gap"), `panels.space-down` (0.5, "Vertical gap"), on the Settings page (Panels) too; the Settings find box still finds the old words.

## Space between points (was Space evenly between 2 clicks; id `panels.spread`)

Click two points on the drawing: the selected objects are spaced evenly between them, across when the
clicks are further apart sideways, otherwise down. Down, lettering counts from cap height to baseline, so
the baselines come out even. One object is centered between the clicks. Esc, or 30 seconds without a
click, stops quietly. If the objects are bigger than the space, they overlap and you are told.

## Split into lines (was Split lettering into lines)

Turns paragraph text and multi-line text into one artistic text object per line, each where its line
was, with the same font, size and alignment. Blank lines are dropped. Single-line artistic text is left alone.

## What we do differently from the old design add-on

- **Text top, Text bottom and Units work.** In the old add-on these controls did nothing.
- **Cap height is measured**, from a capital H in the line's own font and size, and baselines are read from
  the text, so spacing is right for any font.
- **Only old panel pieces are removed** on a rebuild: pieces we built, or plain gray, black or unfilled
  shapes, and you are asked before any piece we did not build is removed (for example a stone outline
  that happens to be centered on the panel). A plain shape you build on with offset 0 becomes the panel;
  a granite, color or picture shape is kept and the panel is built on a copy of it.
- **Nothing half-done on a bad selection**: groups, pictures, PowerClips, locked objects, open lines, text
  on a path and lines that do not fit inside the shape are reported before anything changes.
- **A too-narrow fixed width** (E) widens the panel to fit the lettering and says so, instead of cutting
  into the lettering.
- **Wrapped paragraph lines keep their place**: wraps become line breaks before the text is converted.
- Settings are kept in DeepCarve's own settings file, never in another program's folders.

## Added 2026-12-04

Help: `ui/help/panels.md` (Fit and check, Special panels). Code: `Tools/Panels/Panels{Model,LineWidth,Check,Fit,Swap,Kind}.cs`,
special panels in `Tools/Fills/FillsRelief.cs` and `FillsEtch.cs`.

- **Keep line width** (`PanelsLineWidth`, setting `panels.keep-line-width`): after a resize of a built or marked panel,
  rings and cutting outlines are rebuilt at their tagged widths (DeepCarvePanelRing / Edges / Line), one undo step
  "Keep panel line width". Grouped panels are rebuilt inside their group (`PanelsModel.Place`).
- **panels.check** (`PanelsCheck.Check(ShapeRange|Page)`, also run by ProofPreflight), **panels.fit**, **panels.swap-finish**,
  **panels.kind** (DeepCarvePanelKind). Proportion ranges and fit margins are settings.
- **panels.bas-relief** and **panels.etched** (section Special panels) tag a look (DeepCarveLook), not a cut type.
- **panels.quote-art** (section Special panels, round 11, `ShapeBuilder/SbArt.cs`): Mark for the quote. Tags the selected
  top-level shapes `DeepCarveQuoteArt` = sandblast / etch-corner / etch-scene / etch-custom (or takes it off), one undo
  step. Refused off a stone's face page, and for more than one shape as a corner etching or scene (group first).
  Read at Request Quote by `SbServices.Find`.
- The Panels tab has a "Fit and check" section (`ui/tools/panels.js`).

## Round 4, 2026-12-04: panel kind from lettering, fit margins, two swaps

Help: `ui/help/panels.md` (Fit and check). Code: `PanelsKind.FromRoles` / `RoleOf`, `PanelUnit.Kind`, `PanelsFit.cs`, `PanelsSwap.cs`.

- **Panel kind** order: the Set panel kind mark (DeepCarvePanelKind), then the lettering's `DeepCarveLetterRole` tag
  (family = family-name panel; names or dates = names-and-dates panel; written by the Lettering > Add lettering tools),
  then the old guess (one line = family name). Epitaph-only or untagged lettering falls back to the guess.
- **Fit panel to names** margins: names and dates keep `panels.fit-side` (1 in) and `panels.fit-top` (0.5 in).
  Family name panels scale with the family name's cap height: `panels.fit-family-side` (0.5 x height, at least
  `panels.fit-family-side-min` 0.75 in) and `panels.fit-family-top` (0.25 x height, at least `panels.fit-family-top-min`
  0.375 in). The fitted size still stays inside the proportion ranges.
- **panels.swap-finish** "Swap polished and steeled: this piece" (Round 4 only; since Round 5 below this is **panels.swap-finish-piece**, and **panels.swap-finish** is "piece and all inside"): only the selected shapes (or a selected group's shapes);
  no longer swaps the lettering inside. Stops on a locked piece.
- **panels.swap-finish-inside** (new; since Round 5 the same as **panels.swap-finish**, hidden id removed 2026-12-06, T1) "Swap polished and steeled: piece and all inside": the selected piece and every
  steeled or polished shape inside its outline. Skips hard lines, locked shapes, pictures and lettering with the same
  finish as its panel. Both are one undo step and keep granite, letter-style and engraving-type handling.
- All Panels settings (proportion ranges, margins) are shared through the shop settings folder when one is set.
- Panels tab buttons: "Swap: this piece" and "Swap: piece and all inside" (`ui/tools/panels.js`).

## Round 5, 2026-12-04: swap keeps paint, epitaph panels

Help: `ui/help/panels.md` (Fit and check). Code: `PanelsSwap.cs`, `PanelsTools.cs`, `PanelsModel.cs` (`PanelUnit.Epitaph`,
`IsKind`, `Words`), `PanelsKind.cs`, `PanelsCheck.cs`, `PanelsFit.cs`.

- Tool ids (owner, 2026-12-04): **panels.swap-finish** is now "Swap polished and steeled: piece and all inside" (saved
  toolbars and menus that have the old "Swap polish and frost" get it; captions renamed 2026-12-05, ids unchanged). New
  **panels.swap-finish-piece** "Swap polished and steeled: this piece only". **panels.swap-finish-inside** ran piece and all inside but was unlisted
  (`Group = null`, so the drop-down showed it once); the hidden id was removed 2026-12-06 (T1). The Panels tab buttons use
  panels.swap-finish-piece and panels.swap-finish (`ui/tools/panels.js`).
- **What is swapped**: every shape with a granite fill (Steeled, Dusted or Polished finish, enum Frost / Dusted / Polish, keys 10/15/30: the gray or the blue shade), lettering included,
  also letters with the same finish as their panel (V-cut on the polished face), and every cut type except the layered ones
  (dusted/polish outline, double outline, outline dusted, inlaid, edge: note "rebuild them"). Steeled and Dusted become
  Polished; Polished becomes Dusted on lettering and Steeled on anything else (`PanelsSwap.Other`, 2026-12-06). The engraving type is
  renamed only when it names the finish (none, Dusted letter in polish, Polish letter in panel).
- **Paint is never swapped**: `PanelsSwap.PaintOwner` (private) = the DeepCarvePaint tag or a paint/leaf engraving type
  on the shape or a group around it, or a uniform RGB fill in one of `FillsPaints.All` flat colors, or a fountain fill
  whose start or end color is a leaf gradient's first/last stop. Checked before the finish, so a painted letter that
  still carries a granite tag is left alone. The note counts painted shapes or groups once each. "this piece only" on
  only painted shapes stops with a plain message.
- **Epitaph panel** (`PanelUnit.Epitaph` = "epitaph", DeepCarvePanelKind): lettering whose only role is epitaph.
  Role order in `PanelsKind.FromRoles`: names or dates → names and dates; else family → family name; else epitaph →
  epitaph. Set panel kind offers Family name / Names and dates / Epitaph / Clear mark.
  Settings: `panels.check-epitaph-wmin` 45, `-wmax` 85, `-hmin` 40, `-hmax` 85 (%); `panels.fit-epitaph-side` 1.0 in,
  `panels.fit-epitaph-top` 0.5 in.
