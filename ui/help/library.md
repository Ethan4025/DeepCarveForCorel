# Shop library: templates and emblems

The shop library keeps your **monument templates** and **emblems** in one folder, so anyone in the shop can place them on a drawing. Open it on the **Library** tab of the DeepCarve Orders docker. The same tools are in the **Library** drop-down of the DeepCarve Tools toolbar (and the DeepCarve menu): **Place from library**, **Save as template**, **Save as emblem**, **Replace emblem** and **Resize template**.

## Where the library lives

- The library has a folder of its own: **Documents\DeepCarve\Library** on this PC, beside the Etchings folder (which the library never lists).
- To share one library with every PC in the shop, put it on a network folder and set **Settings > Shop > Folders on this PC > Shop library folder** to that folder on each PC.
- When the folder can't be reached (a network drive that is off, for example), the tab says *Can't reach the shop library folder* and the folder's path.

Inside the library folder:

- **Monuments** and **Emblems**, each with one folder per group of designs.
- Each design is three files with the same name: the drawing (**.cdr**), its picture (**.png**) and its details (**.json**: number, name, folder, tags, sizes, lettering, where it came from). No prices and no customer details are kept.
- **Old versions** (inside each folder): when a design is saved again, the earlier files are kept here as *number v1*, *number v2* and so on.
- **Deleted**: a deleted design is moved here. Nothing is erased; move it back in Explorer to bring it back.

## The starting folders

The first time the library is opened, it makes these folders. They are only a start: rename, add or remove folders in Explorer, and the tab shows what is there. A folder you remove stays removed.

- Monuments: Uprights, Slants, Flats, Bevels, Benches, Companions, Singles, Infants, Cremation, Monu-Cad.
- Emblems: Religious, Floral, Military, Hobbies, Animals, Borders & Panels, Patriotic, Monu-Cad.

## Finding a design

- Switch between **Monuments** and **Emblems** at the top.
- Pick a folder (or **All**), or type in the search box: it looks in the design number, the name and the tags.
- Click a card to see its details: size, main piece, lettering, where it came from.
- **Refresh** reads the folder again (after someone else saved a design, or you changed folders in Explorer).

## Placing a design

- Click a card, then **Place**. The design comes onto the page in front, centered and selected, as one [[Ctrl+Z]].
- **An emblem** asks for its height first (it starts at the height it was saved). 0 keeps the size it was drawn. It is scaled evenly.
- **Gray until a granite is picked.** A template comes in gray. Click a granite (Granite tab) with it selected and the granite goes on.

## Saving a design

Only a DeepCarve admin can save, replace or delete designs in the shop library. Everyone can look and place.

1. Select the design in CorelDRAW: for a template, the whole stone (its pieces, lettering and art).
2. On the Library tab, click **Save selection as template** or **Save selection as emblem**.
3. Check the **Design number**, type a name and tags if you like, pick the folder, and click **Save**.

- **Design numbers.** For now the design number is the name of the file the design came from (the Monu-Cad file, or the drawing). Type over it when needed. It becomes the file name; characters Windows does not allow become a dash.
- Your drawing is not changed: a copy is made gray, pictured and saved.
- Saving a number that is already there asks first, and keeps the earlier one in **Old versions**.

## Replacing an emblem

Select the emblem on the drawing, click an emblem card, then **Replace selected emblem**. The new emblem takes the old one's place and height. [[Ctrl+Z]] brings the old one back.

## Resizing a template

Select any part of a placed template, type the new **Width** and **Height** of its main piece and click **Resize**.

- Other pieces (bases, for example) take the new width, keep their height, and stay touching.
- Lettering and panels keep their size; they only move.
- **Emblems keep their size when the stone gets smaller, and grow with it when it gets larger.** When the stone gets wider but shorter (or the other way), emblems keep their size.
- Other art (borders, bands, lines) is stretched: check it afterwards.
- A stone from the Shape Builder is not resized here: change its size in the Shape Builder.

## Monu-Cad designs stay in the shop

Anything that came from Monu-Cad (an imported drawing or emblem) is marked **Shop only**. It is for use in this shop only and is never sent anywhere. The mark stays when the design is saved again.

DeepCarve does not send the library anywhere yet. Sharing designs with the online design tool will come later; Shop only designs will never be part of it.
