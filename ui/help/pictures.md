# Ceramic and etching pictures

A photo or other picture for an order (a ceramic portrait, an etching, the customer's own photo) is saved with the order and added to the right place in the order's documents in DeepCarve. This works in the DeepCarve Orders docker in CorelDRAW and in DeepCarve Files.

## Bringing in a picture

Open the order, then do one of these:

- Drag a picture file from a Windows folder onto the order.
- Copy a picture (or a picture file in a Windows folder) and press **Ctrl+V** on the order.
- Click **+ Add picture** (next to the Proof / Plot switch) and choose the file.
- In DeepCarve Files, click **Use for order** beside a picture on the Files tab.

Pictures are JPG, PNG, TIF, BMP, GIF, WebP and HEIC files. The ceramic print PDF is made with **Make ceramic files** (below).

## The two questions

A **New picture** box opens on the order. It always asks:

1. **What is it?** Ceramic, Etching, or Other / just save it.
2. **Which kind?** Production, Proof or Original (Ceramic and Etching only).

The box shows the name the picture will be saved as and where it goes. The last answers are filled in again until DeepCarve closes, but you still choose each time. Press **Save picture** (the navy button) to save it, or **Cancel** (or Esc) to leave it.

| What is it? | Which kind? | The file | Goes into the order's documents as |
|---|---|---|---|
| Ceramic | Original | The customer's photo, as it came | Original Photo |
| Ceramic | Production | The print file: the cropped photo in its shape, as a PDF | Production Ceramic |
| Ceramic | Proof | A light PNG of the print file, for the customer | Ceramic Design |
| Etching | Original | The color picture, as it came | Original Photo |
| Etching | Proof | The design copy: a black-and-white BMP | Etching |
| Etching | Production | The processed copy from PhotoGrave | Production Etching |

## Ceramic files from CorelDRAW

1. Bring the customer's photo in as **Ceramic**, **Original**.
2. In CorelDRAW, crop the photo with a shape: put it inside the shape (**Object > PowerClip > Place inside frame**).
3. Select the shape with the photo in it, then click **Make ceramic files**. It is in the DeepCarve Orders docker in CorelDRAW, on the order, in the **Selection** row under + Add picture (not in DeepCarve Files, which has no drawing to make it from).

DeepCarve saves two files from the selection only:

- `<order> Ceramic Production.pdf`: the print file. Text is turned into curves; a photo finer than 300 dpi is brought down to 300 dpi so the file stays small.
- `<order> Ceramic Proof.png`: a light picture of it for the proof (at most 150 dpi and 1600 pixels on its long side, see-through around the shape).

Both are added to the order's documents (Production Ceramic and Ceramic Design). If no shape holding the photo is found, the picture's own edges are used and the message says so. The files are made from the drawing of the order you are on: if another order's drawing is in front, the message says to open this order's drawing first.

## Etching files

1. Bring the color picture in as **Etching**, **Original**.
2. In CorelDRAW, select the etching picture. In the DeepCarve Orders docker (not in DeepCarve Files), on the order, in the **Selection** row, choose the resolution beside **Make etching BMP** (300 dpi unless you change it; 150 to 600 dpi), then click **Make etching BMP**. It saves `<order> Etching Proof.bmp`: a black-and-white (1-bit) BMP of the selection, added to the order's documents as Etching (the etching proof). CorelDRAW draws the selection in grays; the grays then become black and white dots (error diffusion), so photo shading shows. A very large selection is made at a lower resolution (at most 8000 pixels on the long side, so about 26 inches at 300 dpi); the message says the resolution used and why.
3. Prepare the etching in PhotoGrave, then bring PhotoGrave's processed copy in with **+ Add picture** as **Etching**, **Production**.

The Etching proof is the black-and-white BMP the add-on makes (step 2). It will not look exactly like PhotoGrave's. If you want PhotoGrave's picture as the proof for an order instead, bring it in by hand with **+ Add picture** as **Etching**, **Proof**.

Make ceramic files and Make etching BMP do not change the drawing (nothing to undo), and never replace a file: a second one is numbered.

**Other / just save it** keeps the picture with the order and does not upload it. In DeepCarve Files, with the order on **Proof**, a PNG or JPG answered Other becomes the order's proof, the same way it did before.

## Where it is saved

The picture is copied into the order's folder, under `pictures`, with a clear name: `<order> Ceramic Proof.jpg`, `<order> Etching Production.tif`, and so on. When that name is taken, the new one is numbered: `<order> Ceramic Proof (2).jpg`. A saved picture is never replaced. A second copy goes in the local documents folder (`<folder>\<order>\Whole order`; see [Proofs](#proofs)). The original picture stays where it was.

## Pictures in DeepCarve

When you are signed in, the saved picture is then added to the order's documents in DeepCarve. The **Pictures** list on the order shows each one's state as a word and a color:

- **Uploaded to DeepCarve** (green): it is in the order's documents.
- **Saved here only** (amber): DeepCarve did not take it. It may not take this kind of file yet (TIF, BMP and HEIC are likely refused), the file may be over 25 MB, or the connection failed. The reason is shown under the picture. It stays on this PC; press **Upload** to try again.
- **Saved, not uploaded**: not signed in. Sign in, then press **Upload**.
- **Saved on this PC**: an Other picture. It is not uploaded.

A picture saved for a SAMPLE order (signed out) is never uploaded.

Each picture has **Place in drawing** (in CorelDRAW) or **Open** (in DeepCarve Files), and **Show in folder**. Drag its row onto the CorelDRAW drawing, a folder or an email to use the file itself.
