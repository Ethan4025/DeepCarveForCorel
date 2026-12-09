# Layout check

**Arrange > Check layout** (was Check the layout) (section Check, also in the DeepCarve menu) looks at each stone face that has lettering or art on it and says when the layout looks off. It only reads the drawing: nothing changes and there is nothing to undo. It works on the selection, or asks before checking the whole page.

## What it looks at

For each granite piece with lettering or art:
- how much of the face is lettering, how much is ornament and how much is open polished face,
- the **family name**: the text that spells the order's family name (or, when the order is not known, the tallest one-line text), its letter height and how high it sits,
- the margins to the sides, the top and the bottom (following a shaped top),
- how far the block is off center, and whether one side is much heavier than the other.

It flags: **crowded**, **sparse**, **family name too small / too large / too low / too high**, **tight margins**, **too high / too low** (closer than the margin to the shaped top), **off center** and **lopsided**.

## Before every proof

When you save a proof, the **Check the artwork** box lists what these checks find, with the piece's name first:
- the layout check (this page; it can be turned off),
- the [panel proportions](#panels) check (crowded or lost lettering in a panel),
- the [lettering checks](#lettering-checks) (letter sizes, font mix, cut type),
- the [blastable lines](#blastable) check.

They only warn: press **Back** to fix the drawing, or **Save proof anyway**. Plot files get only the blast and open-shape checks.

## Settings

[Settings](#settings) > **Proofs**: *Check layout before a proof* (on), *Layout: crowded above* (60%), *Layout: sparse below* (10%; 0 turns it off), *Family name: smallest / largest letter height* (6% / 25% of the face height), *Family name: lowest / highest position* (50% / 90%), *Layout: smallest side margin* (1.5 in), *Layout: smallest top and bottom margin* (1 in), *Layout: off center by more than* (0.75 in), *Layout: left and right differ by more than* (35%).
