# 3D Proof

The **3D Proof** docker shows the stones in the drawing in 3D, in their granite and finishes. It is a viewer: it never changes the drawing. Its only settings are the carving depths (**Settings > Proofs > 3D carving**).

## Opening it

- **DeepCarve > 3D Proof**.
- **Window > Dockers > 3D Proof**.

It opens on the drawing in front and shows its stones straight away. Click **Load Again** after you change a stone, change a face page design or open another drawing.

## Which stones it shows

Every stone that **Place in CorelDRAW** (in the [Shape Builder](#shape-builder)) drew in the drawing, all together:

- A base is at the bottom. Dies, slants, bevels and other upright pieces stand on it (on the ground when there is no base). Your shop's own item types count as a base when their name has the word Base in it. A sub-base (its item type or name says Sub-base) goes under the base: sub-base, then base, then die.
- A stone built with its own base, a ledger, a flush marker or a bench stands on the ground beside them.
- A stone copied on the page shows once. Face pages are not stones.
- A stone made with the old Shapes tab is left out, with a note. Open it in the Shape Builder and press **Update** to show it.
- Up to 8 stones show at once.

The top line says what is shown and the size of the whole set, length × width × height.

## The designs on the stone

Each face page's design shows on its matching side of the stone: front, back, both ends, the top, recessed wing faces, and sloping or curved faces. It sits where you drew it on the face page, at true size, as seen from outside the stone (the back reads the right way round from behind).

- The designs are read when you click **Load Again**, or open the 3D Proof from **DeepCarve > 3D Proof**. When CorelDRAW opens with the 3D Proof already open, the stones show plain until you click **Load Again**.
- Each design is copied into a temporary document and saved there as a picture. Your drawing is not changed, and nothing goes on the undo list.
- Anything drawn past the edge of the face is cut off, as it would be on the stone.
- The notes under the view say which faces carry a design, and why a design was left off.

## Carved into the stone

Lettering and panels look cut into the granite, or standing out of it, by their engraving type, here, in the Shape Builder's 3D view and in the AR files:

- **V sunk** (and lettering with no type, painted or leafed letters): a V cut, 1/8 in deep. **U sunk**: round bottomed. **Skin cut**: 1/16 in.
- **Sunk panel** and **Framed panel** (and a sunk panel from the Panels tools): sunk 1/4 in with a flat floor. **Double sinkage**: two steps. Lettering inside a sunk panel is cut from the panel's floor; **Polish letter in panel** stays at the face, standing out of the panel.
- **Round raised**, **Square raised** and **Raised panel** stand out 1/8 in; **Bas-relief** 1/4 in and **High relief** 1/2 in; **Shape carving** is sunk 3/16 in with a rounded form.
- An emblem made with **Emblems > Shape carve** sinks by its own heatmap instead: dark is deep, 3/8 in at the darkest, each area with the form picked for it. See [Shape carving](#shape-carving).
- **Dusted**, frost panels and bands, etchings and pictures are the face itself: colour only.
- Gold, silver and copper leaf shine like metal (fully in the AR files; a little less here, where there is nothing for the metal to reflect).

The depths are starting values: change them in **Settings > Proofs > 3D carving** (each has **Reset**). Switch **Show the engraving carved** off there to see the designs flat. The stone itself is not cut: the carving is drawn by light and shade, so at a very low angle a deep panel looks less deep than it is. When a design's carving cannot be read, it is shown flat and a note says so.

A design is left off, with a note, when:

- **The page no longer fits its face.** The face outline was resized or the stone changed. Update the face pages from the Shape Builder, then click **Load Again**.
- **The design does not match the stone any more.** The stone was changed in the Shape Builder after its face pages were made. Update the stone, then click **Load Again**.
- **The design cannot be placed on that surface.** Rock pitch and the narrow faces round a shaped edge do not carry a design. On a stone with recessed wings on the back, the back page's design shows on the main back only.
- **The design could not be lined up exactly.** The 3D Proof checks every design against the stone's own face and leaves it off rather than show it in the wrong place.

## Looking around

- Drag to turn. Scroll, or pinch on a touch screen, to zoom.
- **Front**, **Back**, **Left End**, **Right End** and **Top** turn to that side. **Reset View** goes back to the first view, from the front corner.

## Status

- **Reading** and **Building** (amber): the stones are being read from the drawing and built.
- **Waiting** (amber): the 3D Proof is behind another docker tab. The stones are built when it is on screen: click its tab.
- **Shown** (green): the stones are on screen. Notes under the view say what was left out and why.
- **Not shown** (red): the reason is in the middle of the view. Fix it, then click **Load Again**.
- **Saving** and **Making** (amber): the picture or the AR files are being made and saved.
- **Saved** (green): done. The line under the view says where.
- **Saved here** (amber): the picture is saved as a proof but did not go up to DeepCarve. The line under the view says why.
- **Not saved** (red): the line under the view says why.
- **Locked** (red): the 3D Proof needs an active DeepCarve subscription. Sign in from the note at the top.

## Save Picture

**Save Picture** saves the view as you have turned it as a picture, and makes it a **new proof version** of the order (v3 after v2, as **Make proof** in DeepCarve Orders does). It is uploaded to DeepCarve straight away, into the order's documents as a **Design Proof**.

- The view is 2400 × 1800 pixels on white, with a small line under it (2400 × 1881 in all) that gives the order number, the stone names and "Colors are approximate".
- It is listed with the order's proofs in DeepCarve Orders, with the note "3D proof", and is kept in the order's proofs folder and the local documents folder like any other proof.
- When the upload does not work (no connection, for example), the picture is still saved. Upload it from the order's proofs in DeepCarve Orders.
- When DeepCarve could not record the new proof on the order, nothing is uploaded, as with **Make proof**. The picture is still saved; upload it from the order's proofs in DeepCarve Orders.
- It is refused when no stone is shown, when the drawing was not saved from its order (open the order in **DeepCarve Orders** and save the drawing there), and when you are not signed in to DeepCarve.
- Turn and zoom first: the picture shows exactly what is on screen.

## Make AR file

**Make AR file** saves the stones, at their real size, as two files the customer can look at in their own room with a phone or tablet:

- **.usdz** for an iPhone or iPad.
- **.glb** for an Android phone.

Both go in the order's **proofs\3D** folder, which then opens so you can attach them to an e-mail or text. A file there is never replaced: the next files get (2), (3) and so on. (The Shape Builder's own **Export 3D** and **Save STEP** save in the order's **3D** folder instead: see [Shape Builder](#shape-builder).)

### Add to approval

With **Add to approval** ticked (beside Make AR file; on at first), the **.glb** is also added to the order's documents in DeepCarve, as part of what the customer approves: into the order's **3D Model** place when DeepCarve has one, otherwise into **Design Proof**. The .usdz stays on this PC. The note under the view says where it went, or why it did not go (not signed in, or DeepCarve did not take the file). A file that did not go up is still saved in proofs\3D. Untick it to keep the files on this PC only.

Note: until deepcarve.online takes 3D files in an order's documents, it answers that it does not take this kind of file; the files stay saved here. The picture for the approval is **Save Picture**, which goes up as a new proof version.

How the customer opens them:

- **iPhone or iPad:** tap the .usdz file in Mail, Messages or Files. It opens in AR Quick Look; tap **AR** to place the stone in the room. It shows at real size; pinching changes the size, and tapping 100% puts it back.
- **Android:** open the .glb file. Most phones show it in a 3D viewer; placing it in the room depends on the phone.

The granite colors and the designs are close to the drawing, not exact. The designs look carved in the AR files too (see Carved into the stone). When the carving would make a file over 15 MB, it is made with the designs flat and the note says so; a file still over 15 MB is refused (very large granite pictures or many face designs).

If a stone's 3D shape has a small gap in its surface, the note under the view says so in amber ("Tablet is not quite closed: 1 small gap in its surface..."). The files are still saved; a 3D printer or an AR viewer may show the gap. A stone's bottom where it stands on another stone is left out of the files on purpose and is not counted.

## When it does not work

- **Open the order's drawing first.** No drawing is open.
- **This drawing has no stone from the Shape Builder yet.** Build one in the Shape Builder and press **Place in CorelDRAW**.
- **The 3D view is not available on this PC.** The graphics card gave no 3D. Restart CorelDRAW; if it keeps happening, update the graphics driver.
- **The 3D Proof does not match this Shape Builder.** Tell DeepCarve support.
- **The drawing in front changed.** Another drawing was brought to the front, or the stones changed, after they were shown. Click **Load Again**, then save.
- **The drawing changed since it was shown.** A stone was updated from the Shape Builder (a new granite or size, for example) or a face page's design was changed after the stones were shown, so **Save Picture** and **Make AR file** would save an old picture. Click **Load Again**, then save.
- **Open the order in DeepCarve Orders first.** The picture needs the order's pieces. Open the order in DeepCarve Orders, then click **Save Picture** again.
- **The AR file did not pass its check.** Try again; if it keeps happening, tell DeepCarve support.
