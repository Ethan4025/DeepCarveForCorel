# Paints, leaf and finishes

Paint and gold leaf on lettering, finish swatches on faces, and a granite for each piece. Every change is one [[Ctrl+Z]].

## Paint or gold leaf

**Paint > Paint or gold leaf** paints the selected lettering or art:
- the 21 Lithichrome colors, in the shop's exact colors,
- the metallic paints Silver, Gold, SF 80 Gold and Bronze,
- Gold, Silver and Copper leaf, shown as a metallic gradient,
- plain **Black** and **White** (added 2026-12-09, mostly for emblems; they are only paint when picked here, so black K100 lettering stays lettering).

On an emblem the paint is its line colour and goes on the whole emblem (see [Emblems](#emblems)).

The cut type is kept: a V sunk letter that is painted is still V sunk. The [proof info bar](#info-bar) lists the paint next to the cut types, for example *Lithichrome paint: Blue, Gold* or *Gold leaf*. Pick **No paint** to take it off. Granite pieces are never painted: select the lettering only.

Paint and leaf go on only with this tool, not with Set engraving type.

The **Paint** drop-down has **Paint or gold leaf**, a **Leaf** list (**Gold leaf**, **Silver leaf**, **Copper leaf**, one click each), **Take the paint off** (puts the gray back) and **Save paint palette**. The same colors are in the **Paint colors** section of the **Finishes & colors** tab (one swatch per color). They replaced the old stain colors.

## Granite finish on lettering

The finish swatches (Polished, Steeled, Dusted, Sawn, Rock Pitch, Starburst) in the **Finishes & colors** tab give every selected shape a granite finish, granite or not: gray shapes, black and white shapes, color artwork, other pictures, painted lettering and text (also inside groups). Text stays text you can edit. Polished letters on a Rock Pitch die look raised; Dusted letters on the polished face look dusted (Dusted shows the Steeled granite picture and has its own shade).

- A granite shape keeps its granite, in the new finish. Every other shape gets the granite you picked in the **Granite** tab (the granite to apply), as its picture for that finish. From then on it is a granite shape like any other: To grayscale, Bring back, swap and Which granite? work on it.
- No granite picked yet, or the granite has no picture for that finish: the shape gets the finish's shade (the Polished shade, the Steeled shade ...: muted blue grays, or plain grays with Finish shades on Gray) and remembers the finish, so the granite goes on when you apply one. The note says so.
- Painted lettering loses its paint (you chose the finish). Locked shapes are left as they are and counted.
- **Black cut lettering** (100% black): before it is changed you are asked "Change 4 cut letters to Polished? They will be raised (not cut)." **No** keeps the cut letters and still changes the other shapes. **Don't ask me again** turns the question off for the shop; turn it back on in [Settings](#settings) > Granite, *Ask before changing cut lettering to a finish*.
- Every click is one [[Ctrl+Z]].

**Paint > Save paint palette** writes the paints as a CorelDRAW palette to `Documents\DeepCarve\Palettes\DeepCarve paints.xml`. Leaf is a flat color there.

## Finish swatches

**Granite > Finish swatch** (under More) gives the selected shape a finish picture: blued frost, steel-shot frost, stippled, bush-hammered (axed), rock pitch edge or buffed polish. **No finish swatch** puts the shape's finish shade and granite back (a finish comes back in the shade in use). Whole granite pieces are skipped: draw the steeled or Rock Pitch face as its own shape first.

## Granite per piece

**Granite per piece** (a button on the **Granite** tab of the DeepCarve Tools docker) lists the pieces on the page (statue, tablet, base ...) with one granite choice each, and applies them in one step. Only each piece's own granite shades change; lettering and art on a piece are left alone. It uses the selected pieces, or asks before doing the whole page. When the pieces use more than one granite, the proof info bar shows the granite of each piece.

## Gemstone granites

The shop's Gemstone granite photos are added to the DeepCarve granite library by the shop setup (and automatically, when *Add Gemstone granites* is on in [Settings](#settings) under Shapes). There is no menu entry for it any more. To add one granite of your own, use **Granite > Add a granite**. See [Shape Builder](#shape-builder).

## Settings

[Settings](#settings) > **Granite**: *Finish swatch tile size*, and *Ask before changing cut lettering to a finish* (the finish picker's question). The settings of the bas-relief look and the etched panel are under **Panels** (see [Panels tools](#panels)).

## See also

- [Granite tools](#granite), [Engraving types](#engraving-types), [Font sets and lettering checks](#lettering-checks).
