# Proof info bar

Every proof saved from CorelDRAW gets a navy frame around the **whole** artwork and an info bar with the order's details, so the customer and the shop always see what was approved. It is drawn while the proof is exported and taken away again afterwards: your drawing is left as it was, with no extra undo step and no unsaved-changes mark.

## What it shows

- Order number
- Family name
- Organization
- Proof version and date, with the revision: *Proof v3 · revision 2*
- Designer: the name of the DeepCarve account that is signed in (never an email address)
- The **granite table**: all the granite information together (see below)
- The **overall rise** of stacked pieces, in inches (with feet and inches beside it)
- Optional: the **letters per piece** (Settings > Proofs > *Info bar: letter count per piece*, off to start with)
- Notes typed on the proof screen (up to 12 lines)
- The **customer approval** block: the shop's heading, sentence, lines to sign and footer sentence (see below)
- "DeepCarve for CorelDRAW" and its version

### The granite table

A navy header row, **COLOR | SIZE (IN) · ITEM | FINISHING & SERVICES**, then one row per granite piece, white and light blue in turn:

- **Color:** the piece's granite, for example *Jet Black*.
- **Size (in) · item:** width × thickness × height in inches, for example *24 × 8 × 24*, with the piece name in bold under it (*Tablet*). The size is measured from the drawing (Settings > Proofs > *Info bar: sizes measured from the drawing*, on); when that is off, or the piece is not in the drawing, the order's size is used. The thickness is shown when the drawing or the order has it (for example from Set piece type or the Shape Builder); without it the size is width × height.
- **Finishing & services:** that piece's finishes and services, one per line: a Shape Builder piece's face finishes (*Polished (Front)*), edges (*Serp Top – Polish (Top)*), corners and additions, the order's finish (left off when a line above already names it), the services ordered for the piece (*Laser Etching – Corner Artwork*) and what is marked on the piece in the drawing: [engraving types](#engraving-types), paints with their colors (*Lithichrome paint – Blue, Gold*), leaf and finish swatches. Empty when the piece has none (a plain base). A long list shows its first 7 lines and then *+ 3 more (see order)*.

Each piece in the drawing is matched to the order's piece of the same name: first the exact name (*Base* with *Base*, never with *Sub Base*), then a name inside the other (*Vase 1* with *Granite Vase*); when one piece and one order item are left over, they are taken to be the same piece. An order item that is not in the drawing still gets its own row, with the order's size. On a Shape Builder piece with several parts, each part's finishes go on the row of the drawn piece with that part's name (the base's on the *Base* row).

Engraving marked in the artwork that does not sit on any granite piece goes on the only row, or, when there are more rows, on a last **Whole order** row. A paint color already listed on a piece's row is not listed again.

Granite, finishes and services come from the order in DeepCarve. A detail the order does not have is left out, never guessed. If the order has not been read yet and nothing is in the drawing, the bar says *Order details not loaded* (with any engraving marked in the artwork listed under it): open the order on the Orders tab, then make the proof again.

### The approval block

One approval block for the whole shop, set in [Settings](#settings) > **Proofs**, group *Proof info bar*, under *Customer approval*. Until you change them, the starting wording below is used.

- *Approval heading* (starts as **CUSTOMER APPROVAL**)
- *Approval sentence* (starts as *Please check spelling, dates, sizes and layout. Sign to approve this proof as shown.*)
- *Lines to sign*: the lines the customer signs or fills in, typed one per line in the list box (starts as *Signature* and *Date*; for example *Signature*, *Printed name*, *Date* and *Dealer*; type a name twice for two lines, such as *Signature* twice and then *Date* for two family members; at most 8)
- *Approval footer*: a small sentence under the block (starts as *Approve through email or sign and return to your local dealer. Ask for changes with the buttons in the proof email.*). The printed customer proof sheet ends with the same sentence, so the two always match.
- *Where the approval sits*: **Right column** (beside the granite table, the lines to sign one under the other) or **Along the bottom** (across the whole width of the bar, the lines to sign side by side, the footer sentence along the bottom edge)

Leave the heading, the sentence or the footer empty to leave it off; leave the lines to sign empty for no signature lines.

## How it is laid out

- Wide artwork gets the bar **underneath**. With the approval in the right column: three columns, the order, the granite table, then the notes and approval. With the approval along the bottom: the order and notes beside the granite table, and the approval strip under both.
- Tall artwork (a vase, a narrow tablet) gets one column on the **right**, whichever place is chosen: the order, the table, the notes, then the approval.
- The text grows with the artwork, so it prints at about 9 pt on a letter page. The font is Geist when it is installed, otherwise Arial.

## Seeing it before you save

- On the proof screen of the DeepCarve Orders docker, **Info bar** (beside Preview and Print) shows the bar in CorelDRAW around the artwork. Press it again to hide it. Leaving the proof screen hides it too.
- **Plot > Preview proof info bar** (section Proof, also in the DeepCarve menu) shows or hides the bar around the selection, or around the whole page when nothing is selected. On an order's drawing it uses that order and the next proof version.

While it is shown, the bar sits on its own locked layer, **DeepCarve proof info**, so you cannot draw on it by accident. Hide it before you go on designing. A bar that is still showing is never saved into a proof twice.

## When it is added

- Only for proofs made from the artwork in CorelDRAW. A proof file picked from a folder (for example in DeepCarve Files) is saved as it is.
- The saved proof file gets the bar, and that same file is what goes into the order's documents in DeepCarve.
- It is **never** on plot pages or in plot files, even if a preview is still showing.
- If the bar cannot be drawn, the proof is still saved, without it.

## Turning it off

[Settings](#settings) > **Proofs** > *Add info bar to proofs* (on to start with). The preview tools still work when it is off. *Info bar: sizes measured from the drawing* (on), *Info bar: letter count per piece* (off) and the approval settings are in the same section.
