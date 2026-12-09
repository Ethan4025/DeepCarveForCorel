# Lines tools

The **Lines** drop-down on the DeepCarve Tools toolbar (also in the DeepCarve menu). These tools work on outlines, sandblast stencils and cutting files. To hide shadows and other effects for a while, use the **Effects** drop-down; **Plot > Make cuttable** flattens them for good. Sizes are inches, typed as whole numbers or decimals (`0.08` or `.125`). Each tool is one [[Ctrl+Z]].

On tools marked *Ctrl*, hold [[Ctrl]] while clicking to type a new value first. It is saved, then the tool runs.

**Shop grayscale** (used by several tools): pieces are filled black (K100), the holes inside them get the Steeled shade, lines that are not closed get a thin black cutting outline, and text is filled black.

## Width

**Set stroke width**: sets the stroke (outline) of every selected shape to the preset width (0.01 in). Shapes with no outline get a black one. *Ctrl: change the width.*

**Match stencil stroke width**: makes the artwork's strokes the width a stencil needs (0.08 in).
1. Draw a straight line across **one** stroke, starting and ending outside it.
2. Select the line, Shift-select the artwork, then click the tool.
3. The artwork is made thicker or thinner to match, then gets the shop grayscale. The line is kept selected so you can delete it.

*Ctrl: change the stroke width.*

**Contour** grows or shrinks the selected shapes by one size (it replaced Bolder and Thinner). Text becomes curves.
- **Contour size**: a plain number grows the shapes outward (0.015); a minus sign shrinks them inward (-0.015).
- **Include holes**: on, every outline of a shape is contoured, the outside and its holes (a P gets the outside and the hole). Off, only the outermost outline; the holes stay as they were.
- **Corners**: Square, Round or Bevel.
- It starts with the last size, holes and corners used; the first time, with the shop's **Contour size** (0.015 in) and Square. *Ctrl: use the last values without asking.*

## Strokes and nodes

**Gray design from outlines** and **Make cuttable** moved to the **Plot** drop-down (section Ready to cut): see [Plot tools](#plot-tools).

**Stroke to Shape** turns the selected strokes (outlines) into filled shapes. The original fill is kept as its own shape underneath.

**Remove extra nodes** removes nodes the curves do not need, staying within 0.003 in of the shape. *Ctrl: change the tolerance.*

**Break up brush strokes** turns brush (artistic media) strokes into plain shapes.

## Check

**Mark open lines** (was Mark open shapes) puts a red copy, with arrowheads at the ends, of every line that is not closed on a non-printing layer called **Open shapes**. Your artwork is never touched. Delete the layer when you are done.

**Select open lines** selects the lines that are not closed (in the selection, or on the page when nothing is selected).

**Remove stacked duplicates** deletes pieces lying exactly on top of an identical piece. Pieces that still overlap get a blue copy on a non-printing **Overlaps** layer. *Ctrl: deep check, part by part (common in DXF files).*

**Check for blastable lines** finds every part of the lettering and dark artwork narrower than the thinnest line the shop can blast (0.08 in) and marks it in red on a layer called **Thin lines** that does not print. Thin outlines are drawn in orange. It checks the selection, or the page when nothing is selected. Your artwork is never changed.
- Holes inside a letter are taken into account, so the ring of an *O* is measured, not the whole disc.
- Light filled shapes (granite, white or steeled panels) are skipped.
- Outlines thinner than the minimum count as thin lines too; hairline cutting lines (0.005 in or less) do not.
- To fix a thin spot, make it wider (**Contour** with a plain number, or **Match stencil stroke width**), check again, then delete the **Thin lines** layer.

*Ctrl: change the thinnest line. Shift: check shapes of every color, not only dark ones.* More in [Blastable lines](#blastable).

## Clean up

**Delete small pieces** finds pieces smaller than 0.1 in both ways, selects them so you see them, then asks before deleting. Text is never deleted, and you are warned about dots that may be i-dots or periods. *Ctrl: change the size.*

**Repair DXF import** (asks first): merges the page's layers, joins line ends into closed shapes (also pieces drawn with a shared edge, like a wing that stops on the die's side), and applies the shop grayscale. Works on the current page only. Lines that still have a loose end keep a thin black outline: "Mark open lines" shows them.

## Presets

Every width and size above is in [Settings](#settings).
