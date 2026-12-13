# Import Flexi

Brings one sign-shop file into CorelDRAW, true size: a **FlexiSIGN** document (**.fs**), or a file a sign program exported: **EPS** (**.eps**, also Gerber OMEGA's EPS export), a **plot file** (**.plt**) or a **CASmate** file (**.scv**). It is the **Import Flexi** button on the **Library** tab of the DeepCarve Orders docker, next to Import Monu-Cad, and the **Library** drop-down of the DeepCarve Tools toolbar (also in the DeepCarve menu). One file at a time; to convert a whole folder, use the sign-file converter.

- **One shape.** Everything in the file comes in as one shape of cutting outlines with no fill: each layer of the file is one curve, grouped when there are several (the group is named after the file). Ungroup it to work on the parts.
- **Where it goes.** With one granite piece selected, on the middle of that piece; otherwise on the middle of the page. With no drawing open, a new one is made, the size of the design plus 2 in on each side. The whole import is one [[Ctrl+Z]].
- **Nothing is marked.** Nothing becomes a granite piece or an emblem by itself: use **Mark as granite piece** or **Mark as emblem** where it fits. To keep it for next time, use **Save selection as emblem** or **Save selection as template** on the Library tab (see [Shop library](#library)).
- **Open outlines.** Loose pieces whose ends meet are joined into closed outlines. Any that stay open are left open, and the message after the import says how many: close them before cutting.

## What is left out

The message after the import lists what the file had that does not come in:

- **Live text** with no outlines saved in the file (CASmate text, and Flexi text boxes that were never drawn). The message lists the words, so you can set them again in your own font.
- **Pictures** (bitmaps) and **dimension lines**.

Gerber OMEGA's own job files (.gsp) are not read: export the job from OMEGA as EPS, then import that.
