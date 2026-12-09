# Blastable lines

Lettering and art that are too thin cannot be sandblasted: the stencil tears or the stroke washes out. **Check for blastable lines** (Lines drop-down, section Check, also in the DeepCarve menu) finds those spots before the design goes to the shop floor.

## How to use it

1. Select the lettering and art to check, or select nothing to check the whole page.
2. Click **Check for blastable lines**.
3. Every part narrower than the **thinnest blastable line** (0.08 in to start with) is filled in **red and circled**; outlines thinner than that are drawn in **orange**. The marks go on a layer called **Thin lines**. That layer does not print, it is never plotted, and your artwork is never changed. A note says how many thin parts were found.
4. Make the thin parts wider: **Lines > Contour** (a plain number grows), or **Match stencil stroke width** (see [Lines tools](#lines)).
5. Check again. When you check the whole page, the old marks are cleared first; when you check a selection, only the marks inside it are cleared. Delete the **Thin lines** layer when you are done.

## What is checked

- Dark shapes and text (black or near black). Light filled shapes such as granite, white or steeled panels are skipped, outlines included. *Shift: check shapes of every color.*
- The holes inside a letter are taken into account, so the ring of an *O* is measured, not the whole disc.
- Sharp points (narrower than about 37 degrees) are marked too, because their tips really are thinner than the minimum.
- Outlines with no fill that are thinner than the minimum count as thin lines. Hairline cutting lines (0.005 in or less) do not.
- Left out: layers named **Notes**, layers that do not print, and the stone preview.
- Shapes that cannot be measured (open lines, some effects) are counted in the note; **Mark open lines** and **Effects > Hide effects** help with those.

## Changing the minimum

Hold [[Ctrl]] while clicking the tool to type a new thinnest line; it is saved. It is also in [Settings](#settings) under Lines (*Thinnest blastable line*). Until you set it, the check uses the **stencil stroke width** of *Match stencil stroke width* (0.08 in to start with), so the two stay matched.

## Before a proof or plot file

When you save a proof or a plot file from the DeepCarve Orders docker, the selected artwork is checked first. If something is found, a **Check the artwork** box lists it:
- parts narrower than the thinnest blastable line,
- outlines thinner than that,
- for plot files, shapes that are not closed (a cutter cannot follow them).

Press **Back** to fix the drawing, or **Save proof anyway** / **Save plot file anyway** to go on. The check never changes the drawing.

## Getting artwork ready to blast

- **Plot > Make cuttable** flattens the effects of the selection for good (lenses, shadows, extrusions, bevels, see-through; blends and contours become plain shapes; text stays text), then makes cut shapes. See [Plot tools](#plot-tools).
- **Effects > Hide effects** only hides shadows, the Chisel bevel look and plain see-through so you can check the bare artwork; **Show effects** puts them back. **Effects > Remove bevels** takes only the bevels off. See [Effects](#effects).
