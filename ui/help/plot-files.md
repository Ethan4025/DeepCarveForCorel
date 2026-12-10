# Plot files

Plot files are what the shop cuts stencils from. They are saved per piece, once the order is approved.

## Saving plot files

1. Open the order and set the Proof / Plot switch on the order to **Plot**. Approved orders open on Plot by themselves. Signed-in orders show their own DeepCarve status (see [Orders](#orders)), which has no Approved, so for now only the SAMPLE orders do that.
2. Each piece shows a drop box for each plot file it needs. How many depends on the piece's services: DeepCarve says which services need a second plot file, and that arrives with the order.
3. Drop the artwork on a box, or select it and click **Use selection**.
4. Choose the format: SVG, PDF, DXF, PLT or EPS. PDFs turn text into curves; SVG keeps live fonts.
5. The artwork is checked first: a **Check the artwork** box lists parts too thin to blast and shapes that are not closed (see [Blastable lines](#blastable)). Press **Back** to fix the drawing, or **Save plot file anyway**.
6. **Save plot file** saves it. **Add plot file** adds another box when a piece needs more.

Plot files never include the joint lines between granite pieces, the proof info bar, or the hidden words inside outline letters.

Plot files are saved in the order's folder, beside its drawing, and a copy goes in the local documents folder (`<folder>\<order>\Piece 2`; see [Proofs](#proofs)). Each saved file shows its real name and format with **Place in drawing** and **Show in folder**.

## Plot files in DeepCarve

When you are signed in, each saved plot file is then added to the order's documents in DeepCarve, under **Cut File**. The saved file shows its state as a word and a color:

- **Uploaded to DeepCarve** (green): it is in the order's documents.
- **Saved here only** (amber): DeepCarve does not take this file (DeepCarve takes PDF, SVG and DXF; not PLT or EPS). It stays on this PC, in the order's folder and in the local documents folder.
- **Saved, not uploaded**: not signed in, no connection, or DeepCarve refused it. The reason is shown under the file. Press **Upload** to try again.

An SVG from CorelDRAW can hold pictures and links that DeepCarve does not take. For the upload only, a clean copy without them goes up; the message then says that pictures in the SVG were left out. The saved SVG on this PC is not changed. A file over 25 MB is not uploaded. A plot file saved for a SAMPLE order (signed out) is never uploaded.

Drag a plot file's row out onto the CorelDRAW drawing (it is imported where you drop it), a folder or an email to use the file itself.

## Plot files in the shop

The Plot tab was removed (2026-12-09). In its place, a [stage tab](#stage-tabs) linked to the Kanban's Plotting step (the **Plotting** tab, made on the first start) lists the line items at plotting with their Cut File files, to drag onto the cutter's program or open. A piece's own saved plot files are still on its order screen.

## Making the artwork ready

Use the [Plot tools](#plot-tools) to make the plot page (thin black outlines, pictures and effects removed), add marks and export. The [Lines tools](#lines) help turn artwork into clean, cuttable shapes.

Time spent on plot work is **not** counted by the [time tracker](#time-tracker).

## Not connected yet

DeepCarve has no plot queue to send plot files to: they go into the order's documents (Cut File) only, and the piece's stage in DeepCarve does not change.

The rules for how many plot files a service needs are listed in [Settings](#settings) under Plot files per piece.
