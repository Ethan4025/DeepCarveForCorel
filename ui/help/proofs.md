# Proofs

A proof is the picture of the design that goes to the customer for approval.

## Making a proof

1. Open the order and its drawing.
2. Select the artwork in CorelDRAW and press **Make proof** (the order's navy button), or drop the artwork on the order. One proof per order is the usual; it can be split into one proof per piece if you ask. **Plot > Make proof** on the toolbar does the same.
3. The confirm screen shows the pieces, the version, the file format (PDF, PNG or JPG), the file name it will save as, notes, and whether to send it to the customer. The artwork is checked first: a **Check the artwork** box lists parts too thin to blast (see [Blastable lines](#blastable)) and what the layout, panel and lettering checks find (see [Layout check](#layout-check)). Press **Back** to fix the drawing, or go on.
4. **Save proof** (or **Save proof anyway** after the check) saves it.

The [proof info bar](#info-bar) is added around the whole proof when it is saved. Press **Info bar** on the confirm screen to see it in CorelDRAW first.

## Where proofs go

- **Saved on this PC first**, in the order's folder (`Documents\DeepCarve\Orders\<order>`).
- **A copy goes in the local documents folder**, by order and piece: `<folder>\<order>\Piece 1`, `Pieces 1-2` or `Whole order`. The folder is `Documents\DeepCarve\Files` unless one is chosen in [Settings](#settings) (Local documents folder; DeepCarve Files has its own under More > Settings > Window and files). It can be on another drive or a network location. A file already there is never replaced.
- **Then added to the order's documents in DeepCarve**, under **Design Proof**, when you are signed in. It works for every order, whether or not the order has a design in DeepCarve. You see it in the order's Documents in DeepCarve.
- The proof file itself goes up, as it was saved: PDF, PNG or JPG.
- A file over 25 MB is not uploaded.

A failed upload never undoes the save. The saved proof shows why it is not in DeepCarve, with **Upload** to try again:

| Message | What to do |
|---|---|
| Not signed in, or the DeepCarve sign-in has run out | Sign in, then Upload |
| DeepCarve did not find this order | Check that the order is in DeepCarve |
| DeepCarve refused the file | Check the file type and size |
| No connection | Try again later |
| DeepCarve does not let this account add documents to this order | Ask the office to check the account in DeepCarve |

**Saved here only** (amber) means DeepCarve does not take this file. The proof is kept on this PC, in the order's folder and in the local documents folder, and the message says why and where. Press **Upload** again once DeepCarve takes the file.

A proof made for a SAMPLE order (signed out) shows **Saved, not uploaded**, with the reason "Saved for a sample order: it cannot be uploaded to DeepCarve." It is never uploaded.

Proof v2 or later uploaded for an order that is Confirmed or in Production asks whether to send DeepCarve a change request (an order that left production gets plain words instead, as DeepCarve takes no change for it): see *Change request* in [Orders and order drawings](#orders).

## The Proofs tab

Lists every saved proof with its order ID, version, format tag (PDF, PNG ...) and upload state (Uploaded to DeepCarve in green, Saved here only in amber, or Saved, not uploaded), with the file name, family, pieces and date under it. Click a proof to open its order: **Place in drawing** and **Show in folder** are on the order's **Saved proofs** list. **Print** on the confirm screen (and on the proof preview) prints the customer proof sheet. The sheet ends with the shop's approval footer, the same sentence as on the proof info bar (see [Proof info bar](#info-bar)); with the footer left empty, the sheet leaves it off.

## Drag a proof out

Drag a saved proof's row out of the docker (or out of DeepCarve Files):

- onto the CorelDRAW drawing: CorelDRAW imports it where you drop it;
- onto a folder, the desktop or an email: you get the file itself (a copy; the saved proof stays where it is).

The copy in the local documents folder is used when there is one. If the file is gone from this PC, a proof uploaded before 2026-12-05 is downloaded from DeepCarve into the local documents folder first (proofs added to the order's documents cannot be downloaded back yet); if the mouse button was let go meanwhile, the message says "The file is ready. Drag it again."

## Not connected yet

- The upload adds the proof to the order's documents; it does not change the order's status or its design.
- The proof email to the customer is not sent yet. The screens say so.

## Time

Saving the first proof of an order moves the [time tracker](#time-tracker) from **First design** to **Revisions**.
