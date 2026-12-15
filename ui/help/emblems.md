# Emblems

The **Emblems** drop-down of the DeepCarve Tools toolbar (also in the DeepCarve menu) tells DeepCarve which shapes are emblems: a rose, a cross, praying hands, a panel. Emblems that touch can be **compounded** into one piece: the higher one covers the lower one, and their outside edges join into one outline. **Uncompound** gives them back exactly as they were.

You can do the same from the **DeepCarve window**: select emblems (or a compounded piece) and it shows the **Emblem** tab, with Compound emblems or Uncompound emblems. A panel has an **Emblem** tab too.

## Mark as emblem

Select the emblems and click **Mark as emblem**. Each selected shape or group counts as **one** emblem, so group the parts of an emblem first. The mark is a label saved in the drawing: nothing on the drawing changes, and it is one [[Ctrl+Z]].

- **Panels** built with the Panels tools count as emblems without a mark, and they stay panels: every Panels tool still works on them.
- **Import Monu-Cad** marks the emblems it brings in by itself.
- An emblem needs a **closed outer line**. A shape made only of open lines is refused, because DeepCarve can't tell where it covers other emblems: close its outline first, then mark it.
- A **granite piece** can't be an emblem, and neither can a locked shape or anything on DeepCarve's own mark layers (joint lines, check marks, the proof info bar). Leave them out of the selection; nothing is marked until the whole selection can be.

## Not an emblem

Select the shapes and click **Not an emblem** (or hold **Ctrl** while clicking **Mark as emblem**) to take the mark off. A panel built with the Panels tools always counts as an emblem, so it is left as it is.

## Compound emblems

Select two or more emblems that touch (a cross on a rose, an emblem on a panel) and click **Compound emblems**, on the drop-down or in the Emblem tab of the DeepCarve window. They become **one piece** that moves, sizes and turns as one. It is one [[Ctrl+Z]].

- **The higher one wins.** Where a higher emblem (in the drawing's stacking order and layers) sits on a lower one, the lower one's lines and fill are cut away under it. The top emblem keeps all its inside detail.
- **One outline.** The outside edges of all of them become one joined outline, with no gap and no line drawn twice. It takes the line width and colour of the top emblem. Where an emblem's edge runs across a lower emblem, that edge stays as a line of the piece.
- Your own emblems are kept **hidden inside the piece**, untouched, and are left off plot pages. Uncompound gives them back exactly.
- An emblem that does **not touch** the others is left out, and DeepCarve names it. With fewer than two that touch, nothing is compounded.
- While compounded, the whole piece sits on the **top emblem's layer**.
- **Very detailed art** (more than 5,000 lines or 200,000 points, as big traced emblems can be) is asked about first, because compounding it can take a minute or two. **Cancel** changes nothing.
- Refused (nothing changes): locked shapes, granite pieces, pictures, PowerClips, artistic media lines, shapes on a master layer, emblems on different pages, and a piece that is already compounded (uncompound it first, then compound all of them together).

**Example.** A rose sits on a panel, and a small cross sits on the rose. Select all three and click Compound emblems. The panel's lines stop where the rose starts, the rose's lines stop where the cross starts, and one outline runs around the outside of all three. Move or size the piece as one. Later, Uncompound emblems gives back the panel, the rose and the cross, each on its own layer and in its own place.

## Uncompound emblems

Select the compounded piece and click **Uncompound emblems**. The emblems come back exactly as they were, each on its own layer and in its own place in the stacking order, and they are still marked as emblems. Any move, size or turn you gave the piece is carried over to them. It is one [[Ctrl+Z]].

- In the DeepCarve window you choose the paint first: **Take back its old paint** (the default) or **Keep the compounded paint**. The toolbar always takes back the old paint. (The choice shows once a piece has a paint of its own.)
- **DeepCarve asks first** (one question; **Cancel** changes nothing) when:
  - the piece has an **effect** on it: an envelope, a perspective or a distortion may change the emblems that come back; a drop shadow, inner shadow, lens, contour, blend, extrude or bevel is simply lost;
  - the piece was **edited** after it was compounded (nodes added or deleted, a part deleted or added, or, once the piece has a paint of its own, a line colour put on by hand from CorelDRAW's palette): Uncompound brings back the emblems as they were, so those edits are lost. DeepCarve can't see nodes that were only dragged, or a fill colour changed, so check the piece yourself before you uncompound it;
  - DeepCarve can't tell which layer and place each emblem came from: they still come back, on the piece's layer, in front.
- If the piece was taken apart with CorelDRAW's own Ungroup, select what is left of it (or the hidden emblems in the Object Manager) and click **Uncompound emblems** to bring them back.
- If the emblems' own layer is gone from this page (or is locked), they stay on the piece's layer and DeepCarve says so.

## Paint and finish inside

*Added 2026-12-09 (round 5).* Select an emblem or a compounded piece and open the **Emblem** tab of the DeepCarve window.

- **Paint** is the emblem's line colour, and it goes on the **whole** emblem: every line, the rings of a panel, and its lettering. Pick **No paint** to take it off; the lines get back the colour they had. The list starts with the shop's emblem paints (Settings > Colors > *Emblem paints*); **Show every paint** adds the rest. **Paint > Paint or gold leaf** on the toolbar paints a selected emblem the same way.
- **Gold leaf**, **Silver leaf** and **Copper leaf** show as a metallic gradient over the lines. The gradient is for the proof only: plot pages leave it out.
- A **compounded piece** has one paint. Changing it paints the piece's own lines; the emblems hidden inside keep theirs until you uncompound.
- **Granite inside** always comes from the stone the emblem sits on: the stone it covers 50% or more of, by area. The tab says which, for example *Granite: Jet Black (from the Die)*. You only pick the **Finish inside** (Polished, Steeled, Dusted ...). **No granite inside** takes it off.
- If the emblem is on no stone, the tab says *No stone under this emblem: put it on a granite piece first*.
- **Refit** shows when the emblem changed shape: it makes the granite inside fit again. **Match the stone** shows when the emblem was moved onto another granite. Putting granite on a stone with the Granite tools changes the granite inside the emblems on it too.
- The quote counts the paint on each stone piece: each paint colour with its square inches. For lines this is the line length times the line width, so it is an estimate.
- Each change is one Ctrl+Z.

## Shape carving

*Added 2026-12-15.* Under **Shape carving** on the Emblems drop-down: **Shape carve** turns a black-and-white emblem's white areas into carve areas, a heatmap (dark is deep) and blast stage outlines; **Carve form** picks each area's form (Radial, Reverse radial, Wave: slope, Wave: ripples, Wave: along its length, Flip deep side); **Remake heatmap** and **Use touched-up heatmap** make it again. See [Shape carving](#shape-carving).

## Good to know

- Moving, sizing, turning and mirroring a compounded piece is never an edit: it never makes Uncompound ask.
- The hidden emblems are inside the piece. CorelDRAW's own export (DXF, PDF) and Align may still see them; use DeepCarve's plot tools for cutting files, which leave them out.
