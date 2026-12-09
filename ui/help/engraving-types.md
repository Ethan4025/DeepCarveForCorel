# Engraving types

An engraving type says **how** a letter, line or panel is cut into the stone. Marking it on the design means the [proof info bar](#info-bar) lists it and the shop floor knows how to cut it.

## The types

| Type | What it is | Shade it gets |
|---|---|---|
| Skin cut | A shallow cut that only takes off the polished skin | Lettering (cut) (K100, black) |
| U sunk | Lettering cut in with a rounded bottom | Lettering (cut) (K100, black) |
| V sunk | Lettering cut in with a V-shaped bottom | Lettering (cut) (K100, black) |
| Dusted letter in polish | The letter is dusted in polished stone | Dusted shade |
| Polish letter in panel | The letter stays polished inside a steeled panel | Polished shade |
| Dusted outline letter | A dusted band inside the edge of the letter; the inside stays polished | Band Dusted shade, inside Polished shade |
| Polish outline letter | A polished band inside the edge of the letter; the inside is dusted | Band Polished shade, inside Dusted shade |

More cut and carving types follow the first seven in the list: V-tooled, Round raised, Square raised, Double outline, Dusted inlaid, Dusted edge, Polished inlaid, Polished edge, Dusted, Outline dusted, Double sinkage, Raised panel, Sunk panel, Framed panel, Screen (lace) panel, Shape carving, Bas-relief, High relief, Laser etching, Hand diamond etching and Color etching. Most are marks only; V-tooled and Double sinkage get lettering (cut) black (K100), Dusted and Dusted inlaid get the Dusted shade. Dusted is its own finish with its own shade, a clearer light blue gray than Steeled (a plain gray, K15, with Finish shades on Gray). Dusted edge, Dusted, Outline dusted and Dusted inlaid were called Frost edge, Frosted, Outline frosted and Frost inlaid until 2026-12-06; drawings and proofs that use the old names still read as the new ones. Sandblast sunk is the same cut as V sunk: it was merged into V sunk (2026-12-06), and drawings marked Sandblast sunk read as V sunk everywhere (checks, letter count, proofs, lists).

Paint and leaf (Lithichrome paint, Gold, Silver and Copper leaf) are not engraving types: they go on with **Paint > Paint or gold leaf** and are listed on the proof beside the cut type (see [Paints, leaf and finishes](#paints-finishes)). The bas-relief look and etched panels keep their own mark too, so a carving keeps its cut type.

The shop can add its own types in the DeepCarve Settings docker under **Engraving** (*The shop's own engraving types*, one per line; see [Settings](#settings)). They come after the built-in types in the list. They are marks only: they do not change how the shape looks.

## Engraving by fill color

The shop can give each fill color an engraving type in the DeepCarve Settings docker, **Engraving > Engraving by fill color**: for example Lettering (cut) black = V sunk, Gold leaf = U sunk. The color can be a finish (its shade, blue or gray), a paint color, a CMYK color or any #RRGGBB color.

- The finish picker, the Paint tool and the lettering tools set the type from the table when they fill shapes, and the checks read it, so lettering with no type of its own counts as its color's type.
- **Engraving by fill color** (Lettering drop-down, section Engraving) sets it on the selection, or on the whole page when nothing is selected. One [[Ctrl+Z]].
- **A type you set by hand always wins.** A type from the table is marked as coming from the color and follows the color when the fill changes. **Set engraving type** replaces it with your own, and the color no longer changes it (on that shape, and on anything inside a group you typed).
- **Clear engraving type** does not remove a type that only comes from the color: change the color or the table.
- Dusted letters have the Dusted shade since 2026-12-06 (the Steeled shade before). A row for the Steeled shade does not cover them: add a row for Dusted.

## The tools

All on the **Lettering** drop-down, section **Engraving** (also in the DeepCarve menu). Each is one [[Ctrl+Z]].

**Set engraving type** asks the type for the selected lettering, lines or panels. The box *Also give it the matching finish shade* (on to start with) gives them the shade in the table above, so granite shows the right finish. Picking an outline type builds the outline letters (below). The type you picked last is offered first next time.

**Dusted outline letter** cuts a band inside the edge of each selected letter: the band is dusted, the inside stays polished. *Hold Ctrl to change the band width first.*

**Polish outline letter** cuts a band inside the edge of each selected letter: the band stays polished, the inside is dusted. *Hold Ctrl to change the band width first, Shift to also make the panel the lettering sits in steeled.* Shift only changes a real panel (one built with the Panels tools, or a closed shape sitting inside a clearly larger one); it never repaints a granite piece. When no panel is found, nothing is repainted and a note says so.

**Edit Outlined Letters**: outline letters cannot be typed in directly. Select an outline letter and click this tool: the band and inside are taken away and the original words are shown and selected, ready to edit. When you are done, select the words and click **Edit Outlined Letters** again: the outline letter is built again with the same type.

**Show engraving types** lists the types, paints and looks marked on this page and how many objects have each. *Hold Ctrl to also select every marked object.*

**Clear engraving type** takes the type off the selection. Outline letters go back to the original lettering.

## How outline letters are made

- The band is the **Outline letter band width** inside the letter's edge (0.10 in to start with, in [Settings](#settings) under Engraving, or Ctrl on either outline tool).
- The result is one group holding the band, the inside and the **original lettering**, which is kept hidden at the back. The hidden words are marked to stay off plot pages, and plot files saved from the DeepCarve Orders docker leave them out.
- Running an outline tool again on the group builds it again (after a new band width or a new type).
- If some strokes are too thin for the band, those letters become band only, and a note says how many letters or letter parts to check.

## Tips

- Mark the type when you set the lettering, so the proof is complete.
- For Skin cut, U sunk, V sunk, Dusted letter in polish and Polish letter in panel the tool marks the shape and gives it its finish shade; draw the lettering as usual.
- An order service named like an engraving type (for example "V Sunk") is also listed on the proof info bar.
