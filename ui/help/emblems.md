# Emblems

The **Emblems** drop-down of the DeepCarve Tools toolbar (also in the DeepCarve menu) tells DeepCarve which shapes are emblems: a rose, a cross, praying hands, a panel. Later, emblems that overlap can be compounded into one piece: the lines of a lower emblem that are under a higher one are cut away, and the outside edges become one outline. Compounding is still being built; for now the drop-down marks the emblems.

## Mark as emblem

Select the emblems and click **Mark as emblem**. Each selected shape or group counts as **one** emblem, so group the parts of an emblem first. The mark is a label saved in the drawing: nothing on the drawing changes, and it is one [[Ctrl+Z]].

- **Panels** built with the Panels tools count as emblems without a mark, and they stay panels: every Panels tool still works on them.
- **Import Monu-Cad** marks the emblems it brings in by itself.
- An emblem needs a **closed outer line**. A shape made only of open lines is refused, because DeepCarve can't tell where it covers other emblems: close its outline first, then mark it.
- A **granite piece** can't be an emblem, and neither can a locked shape or anything on DeepCarve's own mark layers (joint lines, check marks, the proof info bar). Leave them out of the selection; nothing is marked until the whole selection can be.

## Not an emblem

Select the shapes and click **Not an emblem** (or hold **Ctrl** while clicking **Mark as emblem**) to take the mark off. A panel built with the Panels tools always counts as an emblem, so it is left as it is.
