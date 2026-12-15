# Shape carving

*Added 2026-12-15.* Shape carving sandblasts the areas of an emblem to different depths, so the emblem looks shaped in the stone. DeepCarve reads a black-and-white emblem, makes a **heatmap** of how deep each spot is cut, and uses it in the 3D Proof and for the stencil's **blast stages**. Everything is on the **Emblems** drop-down of the DeepCarve Tools toolbar (and the DeepCarve menu), under **Shape carving**.

## Shape carve an emblem

1. Put the emblem on its face page: black lines on white, such as a rose or a dove from the library. Its lines must be **closed**. A gap lets an area run out into the face, and that area is not carved.
2. Select the emblem and click **Shape carve**.
3. Each **white area inside the black lines** becomes a **carve area**: a see-through shape over the emblem, on the layer *Shape carve areas*. The black lines stay at the face, and so does the white outside the emblem.
4. Every area starts as **Radial**. DeepCarve then makes the heatmap and the blast stages.

It is one [[Ctrl+Z]]. Click **Shape carve** on an emblem that is carved already, and DeepCarve asks before it makes the areas again. The forms you picked go back to Radial.

## Pick each area's form

Select one or more carve areas, then click a form under **Carve form**. The heatmap and the blast stages are made again each time, and each change is one [[Ctrl+Z]]. Each form has its own colour on the drawing.

| Form | What it looks like |
|---|---|
| **Radial** (blue) | Deepest in the middle of the area, rising round to the face at its black line. |
| **Reverse radial** (orange) | Deepest at the black line, rising round to the face in the middle. The area looks domed. |
| **Wave: slope** (green) | Deep along one side, rising evenly to the face at the other. DeepCarve asks which way the deep side faces: 0 = right, 90 = up, 180 = left, 270 = down. |
| **Wave: ripples** (teal) | Deep, then shallow, then deep again across the area, like folds in a ribbon. DeepCarve asks which way they run and how many. The shallow parts stay a quarter of the depth down. |
| **Wave: along its length** (purple) | Deep at one end of the area, following its shape round a bend (a stem, a ribbon), and rising to the face at the other end. |

**Flip deep side** turns the selected areas round. Radial and Reverse radial swap, a slope's deep side moves to the other side, the other end of an area along its length becomes deep, and ripples start the other way.

## The heatmap

The heatmap is a gray picture on the layer *Shape carve heatmap*, over the emblem. It is a little see-through, so the emblem shows under it.

- **Dark is deep, white is the face.** Black is the deepest cut: 3/8 in, set in **Settings > Engraving** as *Shape carving: deepest cut*. The heatmap keeps the depth it was made with. Make it again to use a new setting.
- It is never printed and plot pages leave it out.
- DeepCarve keeps the heatmap's file in the DeepCarve folder, in *Shape carve*. The 3D views read that file.

**Touch it up.** You can paint on the heatmap in CorelDRAW or Corel PHOTO-PAINT: darker cuts deeper, lighter cuts shallower. Then select it and click **Use touched-up heatmap**. That makes it the carving's heatmap for the 3D Proof, and the blast stages are made again from it. Keep it straight: a turned heatmap is refused. Clicking a form or **Remake heatmap** later makes the heatmap again from the areas, over your touch-ups.

**Remake heatmap.** After you move an area's nodes, or delete an area you do not want carved, click **Remake heatmap** with the emblem, an area or the heatmap selected. With nothing selected, every shape carving on the page is made again.

## Blast stages

The heatmap is split into **4 blast stages** (set in **Settings > Engraving** as *Shape carving: blast stages*). Each stage is an outline on its own layer, *Shape carve stage 1*, *Shape carve stage 2* and so on, ready to cut as a stencil:

- **Stage 1** is every carve area.
- **Stage 2** is the parts deeper than a quarter of the deepest cut, **stage 3** deeper than half, and **stage 4** deeper than three quarters.

Each blast through a stage sinks what is open a quarter of the depth more, so the deepest parts get every blast. The stage layers are printed. Hide the ones you are not cutting.

## In the 3D Proof

The 3D Proof, the Shape Builder's 3D view and the AR files (.glb and .usdz) sink the emblem by its heatmap, on top of any other carving on the face. The carve areas, the heatmap picture and the stage outlines are not drawn on the stone. As with all 3D carving, the stone itself is not cut: the depth is drawn with light and shade. See [3D Proof](#3d-proof).

- Keep the *Shape carve heatmap* layer **visible**. A hidden heatmap is not carved.
- If you move the emblem and its heatmap while their face page is not in front, click **Load Again** with the face page in front, or click **Remake heatmap**.
- On another PC the heatmap's file may be missing, and the emblem then shows flat. Select the heatmap and click **Use touched-up heatmap** to write the file again.
