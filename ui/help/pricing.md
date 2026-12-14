# DeepCarve Pricing

The **DeepCarve Pricing** docker matches the names the add-on uses to DeepCarve's names: our granite colours, our finishes, edges and additions, and our services. **Request Quote** in the Shape Builder sends each one under its DeepCarve name. DeepCarve's price is the price: nothing in this docker sets or shows a price.

## Opening it

- **DeepCarve > Pricing**.
- **Window > Dockers > DeepCarve Pricing**.

## The copy of DeepCarve's price lists

The docker reads its DeepCarve names from a copy of DeepCarve's price lists kept on this PC. The add-on makes the copy by itself when you sign in to DeepCarve and the last copy is a week old or more. **Sync now** makes one straight away.

- The copy only **reads** DeepCarve. It never changes anything in DeepCarve.
- If a copy fails (no connection, signed out, DeepCarve busy), the copy you had stays in use. The top line says what happened. After a failed copy, the next copy at sign-in waits 12 hours; **Sync now** can always try again.
- If CorelDRAW stays open and signed in for more than a week, no new copy is made until the next sign-in, or until you press **Sync now**.
- The copy is never used to work out a price.

## The three tabs

**Colours**, **Finishes** and **Services** each list our names, one row each. A row's colour shows where it stands:

- **Red: Not matched.** The add-on has no DeepCarve name for it. A quote sends it as "Add in DeepCarve" with the reason. Up to three suggestions are shown under the row. A suggestion is only used when you click it.
- **Yellow: Built in.** The add-on's own rule finds a DeepCarve name, shown in the drop-down.
- **Green: Shop table.** Someone in your shop picked the DeepCarve name. It wins over the built-in rule.

Not matched rows come first, then built in, then the shop table. On the Finishes tab, the **Item type** list shows one item type at a time.

## Changing a row

Pick a DeepCarve name in the row's drop-down. The list shows DeepCarve's names only. On the Finishes tab it shows only the finishing DeepCarve has a rate for, for that item type. When a group has no rate for an item type, the row says so: "DeepCarve has no (item type) rate for (group)".

- **Not sent: add it on the quote in DeepCarve** keeps it off the quote. The quote says to add it in DeepCarve.
- **Back to the built-in rule** removes your shop's row.

Anyone in the shop may change a row. The table is kept in the shop folder, so every PC uses the same one. If another PC changed the table after yours read it, you are asked to make your change again. When the shop folder cannot be reached, the change is refused.

If DeepCarve renames a group, the row follows it and says "DeepCarve renamed this".

## Built-in rules worth knowing

- A **French Curve** or **Gothic** top is sent as a **Half Serp Top**.
- A **Base**'s top is sent as DeepCarve's **Flat Top** (as **Face** only when DeepCarve has no Base rate for Flat Top).
- A **2" margin on a Tablet** costs nothing: there are no 2" margins on a tablet. It is never sent to DeepCarve and never listed as left off; the row says *Built in: No charge (not sent)*. A 2" margin on a Base is sent as **2" Margins** as before.
- A corner etching is priced as **Custom Corner etching** (once per piece with an etching), not as Laser Etching - Corner Artwork (Corner Artwork only when Custom Corner etching is Not sent here, or DeepCarve has no Custom Corner etching priced by count). See the Shape Builder help.
- A tablet end that is not straight (tapered, convex or concave) is sent as DeepCarve's **Tapered Sides** when DeepCarve has it. Until then it is sent as a plain **Straight Side**, and the quote's details note says "x 1.5 Straight Side (owner rule)" against that side only. This also applies if you match a tapered end to Straight Side yourself. The add-on never multiplies a price.
- A **sunk band** made with the Band tool is sent as DeepCarve's **Sunk Band** service at its running length in linear feet, one row per band (a band wrapped round the corners once, its whole run round the faces). A band with **Shape carved** ticked in the Band window goes on **Sunk Band, Shape Carved** instead, so it can have its own price. DeepCarve must price both by the linear foot. The shop rates in Settings are only said in the note.
- When no row has been set at all, quotes work exactly as they did before this docker.

## The quote's details note

When **Request Quote** makes or changes a quote, the add-on adds one note to it in DeepCarve. The note lists everything needed to quote the project: each piece's item type, size, granite and supplier, the finishing with quantities, what was left off and why, the services, and the paint. Square-foot finishes show the granite area, linear-foot finishes show the length of each side in feet, and the price key is the Price Matrix column from DeepCarve's formulas (for example 6inchprice). It never holds customer details or prices. If the note cannot be added, the quote is still made and the Shape Builder says so.

To turn the note off, set **shapebuilder.quote.packageNote** to false in Settings.
