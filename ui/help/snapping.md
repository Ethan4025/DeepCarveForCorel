# Pieces that snap together

A monument is built from pieces that sit on each other: a die on a base, a tablet on a die, vases on the base. DeepCarve snaps them together so they always touch, draws a thin joint line where they meet, and moves what belongs to a piece along with it.

## What counts as a piece

Any **granite piece** or **vase**: a die, base, margin, tablet, slant, marker, vase and so on. A shape is a piece when:
- it was made by the [Shape Builder](#shape-builder) or the old stone shape builder (a stone being previewed does not count), or
- it has granite on it (a group such as an inserted vase counts when its granite part is half or more of it), or
- it was **marked as a granite piece** by hand (see the tools below).

Everything else (lettering, art, panels, backgrounds) is not a piece, but it can ride on one. A shape **marked Not a granite piece** is never a piece, even with granite on it. A granite shape lying half or more on top of a larger piece (a polished face inset, for example) rides on that piece instead of being a piece itself.

Only objects at the top level of the page are looked at: a piece inside a group of the whole design does not count unless the group itself is a piece.

## How snapping works

1. Drag a piece and let go with its bottom **close to the top of another piece** it overlaps left to right.
2. It drops straight onto the piece below, so its bottom sits exactly on that piece's top. The pieces touch; they do not overlap.
3. Let go further away and nothing happens: the piece stays where you put it.

How close counts as "close" is the **snap distance** (1 in to start with). Make it larger if pieces do not snap when you expect them to, smaller if they snap when you do not want them to.

**Sliding and lifting** a piece that already sits on another:
- **Slide it sideways** along the piece below (drag or nudge left or right) and it snaps back down onto it, even if it drifted up or down a little. The joint stays closed.
- **Lift it mostly straight up** and it stays where you let go, so you can take a die off its base.

**Centering**: with *Center tablets when snapping* on, a snapped piece is also centered left to right on the piece below, but only when its middle is already in the **middle third** of that piece. Let it go off to one side (a vase at the end of a base) and it stays where you put it.

Snapping, joint lines and moving with a piece look at each object's box (its outer edges), not its exact outline. That is right for flat tops and bottoms; a serp or rounded top counts at its highest point.

## Joint lines

Where two pieces touch, a very thin light gray line (0.5 pt, 20% gray) is drawn along the touching edge only, so the joint shows on the proof.

- Joint lines sit on a layer of their own called **Joint lines** on each page. The layer is **locked**, so clicking the seam between a die and its base picks the piece, never the line. The layer prints, so the joints show on proofs.
- Joint lines are **always left off plot pages** and cut files, and they are not listed as "left off" items on the Plot tab.
- They are redrawn after each move, only where something changed.
- **Delete a piece** and its joint lines go with it. **Paste or duplicate** a piece and it gets its joint lines.
- If a piece loses its granite or is taken out of a group, its old joint lines stay until the next move or **Redraw joint lines**.

## What moves with a piece

When you move a piece, everything that is **50% or more on or over it** moves with it: its lettering, art, panels, emblems and any pieces sitting on it (and what sits on those).

- Move the **base** and the die (and everything on the die) comes along.
- Move the **die** and its lettering comes along; the base stays.
- Items that are **locked**, on a locked or hidden layer, joint lines, guidelines and the [proof info bar](#info-bar) never move.

## What it does not do

Snapping and riding only happen when you **move** a piece (drag or nudge). Resizing or turning a piece never snaps or moves anything else.

## Undo

Your move and DeepCarve's follow-up are **two undo steps**:
1. The first [[Ctrl+Z]] takes back the follow-up: the snap, the items that rode along and the joint lines. The piece goes back to where you let it go, and its lettering goes back too.
2. The second [[Ctrl+Z]] takes back your own move.

Nudging a piece one way and then back moves its lettering both times; only a real Undo is treated as Undo.

## The tools

**Snap together: On / Off** and **Redraw joint lines** are in the **Shapes** drop-down, section **Granite pieces**; the mark tools are in the **Granite** drop-down, section **Pieces** (both also in the DeepCarve menu):

- **Snap together: On / Off**: turns snapping on or off. The caption shows which it is, and follows the switch in Settings.
- **Mark as granite piece**: the selected shapes become pieces: they snap, get joint lines and carry what sits on them.
- **Not a granite piece**: the selected shapes are never pieces. They still move with the piece they sit on.
- On either mark tool, hold [[Ctrl]] to **clear** the mark, so the shape is decided automatically again.
- **Redraw joint lines**: draws the joint lines on this page again (or takes them away when joint lines are off).

Snapping works whenever a DeepCarve toolbar or docker has been opened in this CorelDRAW session; the toolbar does not have to stay visible.

## Settings

In [Settings](#settings), under **Shapes**:

| Setting | What it does | To start with |
|---|---|---|
| Snap together | On or off (the same as the toolbar toggle Snap together: On / Off and the DeepCarve window's Snap together) | On |
| Snap distance | How close a piece's bottom must come to the top of the piece below | 1 in |
| Center tablets when snapping | Center a snapped piece when its middle is already in the middle third | On |
| Show joint lines | The thin gray line where pieces touch | On |
| Move items with their granite piece | Moving a piece moves what sits half or more on it | On |

## Tips

- To select everything a box touches, hold [[Alt]] while you drag the selection box. See [Tips and shortcuts](#tips).
- To place a piece freely for a moment, turn snapping off with the toolbar toggle and back on after.

## Piece types

Pieces given a type with **Granite > Set piece type** snap in stacking order: a base never lands on a tablet, and a tablet skips a nearer cap to reach its base. See [Piece types, bands, vases and benches](#stone-pieces).
