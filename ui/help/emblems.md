# Emblems

The **Emblems** drop-down of the DeepCarve Tools toolbar (also in the DeepCarve menu) tells DeepCarve which shapes are emblems: a rose, a cross, praying hands, a panel. Emblems that touch can be compounded into one piece that moves as one, and uncompounded again. Cutting away the lines of a lower emblem that are under a higher one, and joining the outside edges into one outline, is still being built: for now the compounded piece shows the emblems as they are.

## Mark as emblem

Select the emblems and click **Mark as emblem**. Each selected shape or group counts as **one** emblem, so group the parts of an emblem first. The mark is a label saved in the drawing: nothing on the drawing changes, and it is one [[Ctrl+Z]].

- **Panels** built with the Panels tools count as emblems without a mark, and they stay panels: every Panels tool still works on them.
- **Import Monu-Cad** marks the emblems it brings in by itself.
- An emblem needs a **closed outer line**. A shape made only of open lines is refused, because DeepCarve can't tell where it covers other emblems: close its outline first, then mark it.
- A **granite piece** can't be an emblem, and neither can a locked shape or anything on DeepCarve's own mark layers (joint lines, check marks, the proof info bar). Leave them out of the selection; nothing is marked until the whole selection can be.

## Not an emblem

Select the shapes and click **Not an emblem** (or hold **Ctrl** while clicking **Mark as emblem**) to take the mark off. A panel built with the Panels tools always counts as an emblem, so it is left as it is.

## Compound emblems

Select two or more emblems that touch (a cross on a rose, an emblem on a panel) and click **Compound emblems**, on the drop-down or under the tabs of the DeepCarve window. They become **one piece** that moves, sizes and turns as one. It is one [[Ctrl+Z]].

- Your own emblems are kept **hidden inside the piece**, untouched, and are left off plot pages. Uncompound gives them back exactly.
- An emblem that does **not touch** the others is left out, and DeepCarve names it. With fewer than two that touch, nothing is compounded.
- While compounded, the whole piece sits on the **top emblem's layer**.
- Refused (nothing changes): locked shapes, granite pieces, pictures, PowerClips, artistic media lines, shapes on a master layer, emblems on different pages, and a piece that is already compounded (uncompound it first, then compound all of them together).

## Uncompound emblems

Select the compounded piece and click **Uncompound emblems**. The emblems come back exactly as they were, each on its own layer and in its own place in the stacking order, and they are still marked as emblems. It is one [[Ctrl+Z]].

- In the DeepCarve window you choose the paint first: **Take back its old paint** (the default) or **Keep the compounded paint**. The toolbar always takes back the old paint.
- If the piece was taken apart with CorelDRAW's own Ungroup, select the hidden originals (in the Object Manager) and click **Uncompound emblems** to bring them back.
- If the emblems' own layer is gone from this page (or is locked), they stay on the piece's layer and DeepCarve says so.
