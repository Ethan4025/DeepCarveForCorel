# Granite tools

The **Granite** drop-down on the DeepCarve Tools toolbar (also in the DeepCarve menu) and two tabs of this docker turn a shop-shade design (the gray design) into a granite picture and back: the **Granite** tab picks and applies the granite, and the **Finishes & colors** tab holds the finish swatches and the paint colors.

## The finish shades

Each shape's finish comes from its flat shade. Since December 2026 the shades are muted blue grays (darker for each finish, in the same order as before); the shop can go back to the plain grays in DeepCarve Settings (**Finish shades**: Blue or Gray). Drawings made with the old grays keep working: both are read the same way. Shapes already drawn keep their color; a shape takes the shade in use when it is given a finish again, or when its granite is put back and it goes to grayscale again.

| Shade (blue / old gray) | Finish |
|---|---|
| Black (K100) | Lettering (cut): lettering and V-cuts stay black |
| C37 M22 Y0 K39 / K50 | Starburst (the darkest shade) |
| C25 M15 Y0 K31 / K40 | Sawn (the granite's Sawn picture, a fine frosted look) |
| C17 M10 Y0 K24 / K30 | Polished |
| C10 M6 Y0 K16 / K20 | Rock Pitch: on a base or sub-base the long base strip (across on a wide shape, down otherwise); on a tablet, slant, cap and every other top piece the granite's rock face photo, one picture over the face |
| C20 M8 Y0 K8 / K15 | Dusted (dusted lettering; a clearer light blue, between Steeled and Rock Pitch; it shows the Steeled granite picture) |
| C6 M3 Y0 K8 / K10 | Steeled (the lightest shade; a very fine grain, a little brighter than Sawn) |
| White (K0) | White: stays white |

**The pictures** (owner, December 2026): **Sawn** shows the granite's Sawn picture, tiled. **Steeled** (and Dusted) shows a picture DeepCarve makes from it, a little brighter, with a very fine grain, in the granite's own colors; it is made the first time it is needed, kept in `Documents\DeepCarve\Granite Fills\Steeled`, and made again when the granite's pictures change (if it cannot be made, the Sawn picture stands in). A granite with only a Polished picture (the Gemstone granites the Shape Builder adds) takes its Steeled picture from the Sawn picture of the granite of the same name in the Granite textures, as its Sawn does; only when there is none is it made from the Polished picture. **Rock Pitch** on a **Base** or **Sub-base** (and a columbarium's base part) is the long base strip, as before; on every other piece it is the granite's rock face photo, laid over the face in its own proportion (never squashed, never repeated; the part of it that does not fit the face is cut off). A drawing made before this keeps its fills; giving a shape its finish again, or applying the granite again, puts on the new picture.

Left alone: shapes in any other color; bevel and drop-shadow parts; black or white shapes with transparency; anything on a layer named **Notes**.

A shape remembers its granite. Give it another finish shade (say the Polished shade to the Starburst shade) and it takes the new finish the next time granite is applied.

## The Granite tab

- **Granite to apply**: the granite you picked last, with **Apply** (the navy button) to put it on the selection again.
- **Any selected shape**: a granite you click goes on the selected granite shapes in their finish, as always. When nothing selected is granite stone yet (an imported face, color artwork, another picture), each selected shape that can take a fill, also inside groups, becomes a granite piece in its own finish, or Polished when it has none. The note says how many were turned into granite pieces. When the selection already holds granite stone (the whole memorial selected), it only swaps the granite: artwork, emblems and colored text stay as they are (select one by itself to turn it into granite). Never turned into granite by a granite click: painted or leafed shapes, finish swatches, see-through shapes, shapes with no fill (outlines, margin guides), black cut lettering and locked shapes. Use a finish to turn those into granite. With nothing selected, only the finish shades on the page get granite.
- **Favorites**: click the star on any granite to keep it here; click the star again to remove it. Drag favorites to change their order. The slider sizes the pictures.
- **Library**: grouped by color (Black, Gray, White, Pink, Red, Brown, Gold & tan, Blue, Green, Multi & other). Click a color to open or close it; the open colors are remembered on this PC. Click a granite to put it on the selected shapes. Search finds the name, the search words and the size ("12" finds every 12-inch granite) in every color, and shows each color with a match open. Hover a granite to see its size, its color and any missing finishes.
- **Color group**: right-click a granite (or click its ⋯) to move it to another color. This is saved for the whole shop. Gemstone granites take their color from the Gemstone list; the others from a color word in the name, else from their picture. **Back to … (worked out)** undoes the shop's choice.
- **New color group**: at the bottom of the Color group list. Type a name (up to 30 letters, not the name of another color group) and pick a dot color, then **Make group and move**: the granite moves into the new group. Your shop's groups show after the built-in colors, in the order they were made, and are in every granite's Color group list. A new group shows even with no granites in it yet.
- **Rename or remove groups**: also in the Color group list (or click the ⋯ beside one of your groups). Rename a group or change its dot: its granites stay in it. **Remove group** asks first, then puts its granites back in the color DeepCarve worked out for them. The built-in colors can't be renamed or removed. Like Color group, your groups are saved for the whole shop.
- **This drawing**: Set Grayscale, Bring back granite, Which granite?, Forget granite (below; the same names as in the drop-down's This drawing section), and **Granite per piece** (see [Paints, leaf and finishes](#paints-finishes)). Which granite? and Granite per piece are on this tab only, not in the drop-down.
- **Granite library**: Add a granite, Reload library, and **Granite settings**, which opens the Granite section of [Settings](#settings).

## The Finishes & colors tab

The finishes and paint colors have their own tab, next to the Granite tab.

- **Granite finish**: Polished, Steeled, Dusted, Sawn, Rock Pitch and Starburst, the same words as the Shape Builder (Dusted is the drawing's own, for dusted lettering); the dot under each shows its flat shade. Click one to give every selected shape that finish, granite or not (color artwork, black and white shapes, pictures, painted lettering and text too). Granite shapes keep their granite in the new finish; the others get the granite you picked in the Granite tab and become granite shapes. With no granite picked yet they get the finish's shade, and the granite goes on when you apply one. It asks before changing black cut lettering. Text stays text, so you can make raised or polished letters. Each swatch shows the granite you picked last in the Granite tab. See [Paints, leaf and finishes](#paints-finishes).
- **Paint colors**: the Lithichrome colors, the metallic paints, and gold, silver and copper leaf. Click a color to paint the selected lettering or carving. **Take the paint off** puts its finish shade back (black for cut lettering; a finish comes back in the shade in use). Granite pieces keep their granite. The proof lists the paint next to the cut type. (The paint colors replaced the old stain colors.)
- **More**: **Finish swatch**, **Which granite?**, **Save paint palette**, and a button back to the Granite tab.

## The tools

The granite picker is the **Granite** tab of this docker; the drop-down has no entry for it. Open the tab with **DeepCarve > Show DeepCarve Tools docker**.

**Apply last granite** puts the granite you used last on the selected shapes (when nothing selected is granite stone yet, the selected shapes become granite pieces). With nothing selected it asks before doing the whole page. If no granite has been picked yet, it opens the Granite tab so you can pick one.

**Which granite?** (on the Granite and Finishes & colors tabs) shows the granite, finish and paint of the one selected shape, for example "Bahama Blue — Polished".

The finishes (Polished, Steeled, Dusted, Sawn, Rock Pitch, Starburst) are the swatches of the Finishes & colors tab; they are not in the drop-down. The paint and leaf colors are in the **Paint** drop-down (see [Paints, leaf and finishes](#paints-finishes)).

**Set Grayscale** (was To grayscale on this tab) turns the granite on every page into its finish shade and makes the lettering black, for a much smaller file. Every shape remembers its granite and where its tiles were. Painted lettering (Lithichrome color or leaf) also turns black, even if it never had granite, and gets its paint back with **Bring back**. Locked shapes stay locked.

Drawings made with the old stain colors still open and work. When the granite goes on again or comes back, a colored stain becomes the matching paint color (Blue becomes Lithichrome Blue, Gold Leaf becomes Gold leaf). Black, gray and white stains stay as they are.

**Bring back granite** puts the remembered granite back on every page, tiles where they were, and the paint back on grayed painted lettering. It lists what it could not do, for example "No Sawn finish for Absolute Black: 3 shapes left gray."

**Forget granite** takes the granite marks off the selected shapes. Their color stays.

**Make black-and-white page** makes a new page called "Black and white" after the current one: every fill that is not black becomes white, for fax and copier. The original page is not changed.

**Tile sample into shape**: select a small sample and the shape to fill. The sample is repeated inside the shape, starting at its top-left corner.

**Add a granite**
1. First click: a new drawing with six named boxes (Polished, Sawn, Starburst, Rock Pitch on top pieces (a rock face photo), and Rock Pitch on bases, across and down). Steeled and Dusted are made a little brighter from the Sawn picture, so they have no box of their own.
2. Put the granite picture into each box. Size the Polished box to one tile.
3. Click again with that drawing open. Type a name and, if you like, search words, and pick its color group (or leave *Worked out from the picture*).

New granites are saved in `Documents\DeepCarve\Granite Fills`. The granite textures in `Documents\DeepCarve\Granite Textures` are only read, never changed. **Add a granite** is the one way to add a granite swatch (the Settings granite library has the same button); the shop's Gemstone granites are added by the shop setup.

**Pieces** (section of the drop-down): **Mark as granite piece**, **Not a granite piece**, **Set piece type** and **Insert in another granite**. See [Pieces that snap together](#snapping) and [Piece types, bands, vases and benches](#stone-pieces).

## Automatic

- **Opening** a drawing saved in gray with granite marks asks "Bring back the granite?". **Bring back** does it.
- **Saving** a drawing with granite asks whether to save it in grayscale (much smaller file): **Save in grayscale** or **Keep the granite**; the answer is kept for that drawing until CorelDRAW closes.
- **After saving**, the granite comes back on screen.

Each of these can be turned off in [Settings](#settings) under Granite.

## Presets

New granite resolution (150 px/in) and Granite tile size (12 in) are in [Settings](#settings) under Granite, with the granite library folders.

## See also

- [Pieces that snap together](#snapping): granite pieces snap onto the piece below.
- [Shape Builder](#shape-builder): puts pieces in the drawing with their granite and finishes.
- [Paints, leaf and finishes](#paints-finishes): the Paint drop-down, Finish swatch, Granite per piece and the Gemstone granites.
