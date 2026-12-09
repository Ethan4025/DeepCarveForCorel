# Arrange tools

The **Arrange** drop-down on the DeepCarve Tools toolbar (also in the DeepCarve menu). Every tool that changes the drawing is one [[Ctrl+Z]] and puts your ruler units back afterwards.

## Copy and flip

**Mirror copy** copies the selection and flips the copy across the center of the largest object behind it (the die or panel it sits on). Text moves to its mirrored place but stays readable. *Ctrl: click the object to mirror on.*

**Reverse layout** flips the whole selection left to right across its own center. Text stays readable.

## Size

**True size from a line**: draw a straight line across a size you know, select it and the artwork, then run it. Type the real length in inches, as a whole number or a decimal (`42` or `1.5`); you can also straighten the line and delete it afterwards. The line and artwork are scaled together.

**Scale to line**: the same, without questions. Select a line drawn across a stroke and the artwork; both are scaled so the line is the saved length (0.09 in to start with: *Stroke line length* in [Settings](#settings) under Arrange). *Ctrl: change the length.*

## Page

**Edit artboard** opens the [DeepCarve window](#deepcarve-window). With nothing selected it shows the page (its size, the page sizes and Fit page to artwork) and the order; with something selected it shows that. It only opens the window; hide it again with the window button on the toolbar or its X.

## Layers

**Each object on its own layer** puts each selected object on a new layer of its own, in the same stacking order.

**Merge layers into one** moves everything on the page onto one layer, keeping the stacking order. It asks first if a layer is hidden or locked.

**Delete empty layers** deletes the empty layers of the page.

## Automatic

- Page 1 of every new drawing is named with today's date.
- When a drawing opens, its window zooms to show the whole page. Turn this off in [Settings](#settings) under Arrange (*Zoom to the page when a drawing opens*).

## The old Macros drop-down

The Macros drop-down is gone. Its layer tools are here in Arrange. The page tools (revision page, dated page name, fit page to artwork, square page) were removed in December 2026; page 1 of a new drawing is still named with the date. Moving, nudging, turning, growing and shrinking, wireframe view, deleting guidelines and redrawing the screen are CorelDRAW's own tools (arrow keys, the Transform docker, the View menu), so DeepCarve does not repeat them.
