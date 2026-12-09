# Menu review: shorter menus and easier navigation (2026-12-06)

> **Update 2026-12-06:** the owner's notes on the mockup were carried out in the real toolbar (Granite, Paint, Panels, Lettering, Shapes, Design, Library, Lines, Plot, Arrange); see the change log in `ui\index.html` and `docs\Later.md`. This review and the mockup still describe the earlier proposal and were not rewritten.

This review covers the **workspace**: the DeepCarve Tools toolbar, its drop-down menus and the DeepCarve menu bar. The dockers are left out. Nothing in the project has been changed. The visual mockup is in `docs\previews\menus-proposal.html`.

The review uses three sources:
- a read-only inventory of every catalog in `src\DeepCarveForCorel\Tools`, plus `ToolsToolbarHost.cs`, `DeepCarveMenu.cs`, `AppUI.xslt` and `make-workspace.ps1`;
- CorelDRAW 2026's own interface files (`DrawUI.xml`, `DrawUI.items.xml`), read only;
- our API dump `docs\vgcore-api.txt`.

How often each tool is used ("daily", "weekly", "rare") is an **estimate**. Nobody has measured it. The `tool:` lines in the DeepCarve log could be counted to check it before anything moves (see section C).

> **Count correction.** The first inventory table said Granite 21, Panels 11, total 134. When I recounted against the catalogs, Granite has **22** visible entries (the 5 finishes and 3 leaf colors are built in loops) and Panels has **12**. The real total is **136** visible entries plus the one hidden id (`panels.swap-finish-inside`). This document uses 136.

---

## A. Are there other button types? Yes. We use two of them today.

What we use today:
1. **One hosted WPF control** (`wpfhost`) that fills the whole DeepCarve Tools toolbar and draws its own drop-down menus.
2. **One menu-bar menu** (DeepCarve) whose entries call our code through the `DeepCarveMenuDS` data source.

CorelDRAW 2026 builds its own interface from about 50 item types. Its file holds 2,328 plain buttons, 1,725 toggle buttons, 1,088 number boxes and 749 drop-down lists, and so on. Every one of these types is declared the same way our `AppUI.xslt` already declares things: an `itemData` entry tied to a data source. So all of them are open to us.

| Button type (CorelDRAW name) | What it looks like | What it would be good for in DeepCarve | Tested from our add-on? |
|---|---|---|---|
| **Plain button** (`button`) | One icon, icon + word, or word only | Daily one-click tools: Apply last granite, Build panel, Fit panel to names, Make proof, Cutting outline | Yes. The DeepCarve menu bar entries are this type |
| **Toggle button** (`checkButton`) | Looks pressed while On | On/Off settings: Snap pieces together, Preview proof info bar, Grayscale (instead of the two lines "Granite to grayscale" and "Bring back granite"), show/hide the new selection window | Yes, for showing and hiding dockers. Binding it to our own value is untested |
| **Split button** (`buttonFlyoutPair`) | The left part runs the main action. A small arrow opens the variants | Make plot page (arrow: with die marks), Export PDF (arrow: PLT, JPEG, AI…), Build panel (arrow: panel options, Set panel kind), Space across (arrow: type a new gap) | No. CorelDRAW uses it for Open with the recent-files list |
| **"Last used" button** (`idButton`) | Like a split button, but the face changes to the last option picked | Finish (shows Polished after you pick Polished), Add lettering (Family name / Names and dates / Epitaph), Cut type (V sunk, Sandblast…), Check | No. CorelDRAW uses it on the callout and object-property bars |
| **Flyout** (`flyout`, `toolFlyout`) | A small button bar that pops out to the side, with a corner triangle as in the toolbox | Families of related buttons: the ornament tools (bands, columns, vases), the export types | Yes for `flyout` (the DeepCarve menu entry is one). The toolbox style `toolFlyout` is untested |
| **Native menu drop-down** (`flyout` to a `menu`) | A real CorelDRAW menu under a button | Could replace our drawn menus, but it has **no section headings**. Headings would have to be faked with grayed lines | No |
| **Number box, drop-down list, text box, slider, color swatches** (`spinner`, `comboBoxEx`, `editBox`, `slider`, `paletteGridEx`) | CorelDRAW's own fields with units and arrows | A gap box next to Space across, an outline-width box, a granite drop-down. These mostly belong in the selection window, not on the toolbar | No |
| **Right-click menu entries** (added to the Pick tool's right-click menu) | Entries in the canvas right-click menu that hide themselves unless they apply | "Set piece type…" only on a piece, "Set panel kind…" only on a panel, "Set engraving type…" only on lettering | No |
| **Property Bar items** | Items on CorelDRAW's Property Bar for one kind of selection | An add-on **cannot** add a "granite piece selected" mode. It can only add to CorelDRAW's existing modes (curve, text…). The bar is already crowded, so this is not recommended | No |
| **Status bar text** (`statusText`) | A short line at the bottom of the window | "Granite piece: Jet Black, Polished" | No |
| **Keyboard shortcuts** | Shortcut keys in Tools > Customization | Only native items can have one. **None of our tools can get a shortcut today**, because they live inside the drawn menus and CorelDRAW sees the whole toolbar as one item | Shortcut table seen in DeepCarve.cdws |
| **Floating toolbars and dockers** | Any toolbar or docker can be dragged out to float and docked again, and the place is saved in the workspace | The new selection window (a docker), or a small "DeepCarve Daily" bar that floats near the drawing | Yes for dockers |

**In short:** today one hosted control is the whole toolbar, so CorelDRAW sees one item. That has three costs:
- the shop cannot move, remove or add single DeepCarve buttons with Tools > Customization;
- no DeepCarve tool can have a keyboard shortcut;
- an On/Off setting cannot show a pressed state on the toolbar.

Native buttons fix all three. The price is more setup work for each button: a GUID, an `AppUI.xslt` entry, a data-source member and an icon. Our drawn menus are still the best choice for long lists, because only they have section headings.

---

## B. Proposal

### B1. The idea in one picture

Use **two toolbars** instead of one:

1. **DeepCarve** (today's hosted control, kept): the group drop-downs, made shorter and regrouped. There are **8 groups** instead of 7, because Lettering is split into **Lettering** and **Cut**. It adds a **Check** split button that gathers every check, keeps the (?) Help button, and turns the cog into a split button whose arrow holds the one-time **Setup** items. These two split buttons are drawn by our own hosted control, the same way the group menus are drawn today, so they need no new CorelDRAW item type and carry no add-on risk.
2. **DeepCarve Daily** (new, **native CorelDRAW buttons**): about 23 buttons for the daily work. Each one can be customized, can have a keyboard shortcut, and shows a pressed state where it is a toggle. It sits next to the first toolbar on a wide screen, under it on a narrow one, and the shop can float it or turn it off.

Every function stays reachable from its group menu. The Daily bar is a second, faster path. Nothing becomes reachable only from the Daily bar, the right-click menu or the selection window. There are two small exceptions, in B6.

### B2. Group menus, before and after

The first count is every tool in the group. The second count, in brackets, is the lines you scan at the top level, where a group uses a submenu (marked ▸).

| Group | Before | After | What changed |
|---|---|---|---|
| Granite | 22 entries, 6 sections | **16**, 3 sections | Paint (5) moves to Cut. "Make black-and-white page" moves to Plot. Add a granite… and Add Gemstone granites move to Setup. The two "Swap polished and steeled" entries come in from Panels. GRANITE FINISH and FINISHES become one FINISH section |
| Panels | 12, 5 sections | **9**, 3 sections | Swap ×2 moves to Granite. Check panel proportions moves to Check. Split text into lines moves to Lettering. Knock out lettering comes in from Lines |
| Lettering | 33, 10 sections | **9**, 2 sections | Split into Lettering and Cut. Checks move to Check. Deselect text moves to Arrange. Font-set editing and Save paint palette move to Setup |
| **Cut** (new) | – | **21** (19 lines), 4 sections | Engraving types, cut presets, outline letters, the proof-look effects and paint/leaf. The three leaf colors sit in one "Leaf ▸" submenu |
| Shapes | 23, 6 sections | **21** (11 lines), 3 sections | The ornaments (bands, columns, vases, benches; 11 tools) go into a "More shapes ▸" submenu. The two arc tools move to Lines |
| Lines | 17, 5 sections | **16**, 4 sections | Arc ×2 comes in. Check for blastable lines and Mark open shapes move to Check. Knock out lettering moves to Panels |
| Plot | 16, 5 sections | **14**, 3 sections | "Make plot page with die marks" is folded into Make plot page: Ctrl+click, or the arrow on the Daily bar. PLOT PAGE and MARKS become one section, so Make plot page is not alone under a heading. Box around lettering line moves to Lettering. Size and area moves to Check. Make black-and-white page comes in. PROOF and DEEPCARVE become one PROOF section |
| Arrange | 13, 6 sections | **13**, 5 sections | Deselect text comes in next to Invert selection. Check the layout moves to Check |
| **Check** (new split button) | – | **9**, 3 sections | Every check in one place. Clicking the button runs the last check used (Check lettering the first time) |
| **Setup** (cog arrow, new) | – | **6** | Add a granite…, Add Gemstone granites, Save paint palette, Edit font sets, Edit font groups, Smallest size per font… |
| **Total** | **136** | **134** | Two lines are merged, and nothing is removed (see B6) |

**Longest menu: 33 lines before, 19 after.** No section has a single entry any more, except where a submenu line stands for a whole family.

### B3. The new menus, item by item

(The tag in brackets shows where an item came from. Items without a tag stay where they are.)

**GRANITE (16)**
- GRANITE: Apply last granite · Which granite? · Granite per piece… · Tile sample into shape
- FINISH: Polished · Steeled · Sawn · Rock Pitch · Starburst · Swap polished and steeled: piece and all inside *(Panels)* · Swap polished and steeled: this piece only *(Panels)* · Finishes & colors tab… · Finish swatch…
- THIS DRAWING: Granite to grayscale · Bring back granite · Forget granite

**PANELS (9)**
- BUILD: Build panel · Fit panel to names · Set panel kind… *(from CHECK)* · Knock out lettering *(Lines)*
- SPACING: Space across · Space down · Space evenly between 2 clicks
- SPECIAL PANELS: Bas-relief look · Etched portrait panel…

**LETTERING (9)**
- ADD LETTERING: Family name · Names and dates · Epitaph · Apply font set… · Lot number…
- ADJUST: Set cap height… · Split text into lines *(Panels)* · Box around lettering line *(Plot)* · Fix letters with loose holes

**CUT (21, new)**
- CUT TYPE: Set engraving type… · Clear engraving type · Engraving by fill color · V sunk · Sandblast sunk
- OUTLINE LETTERS: Double outline (polished letter) · Double outline (steeled letter) · Polished edge · Outline that fits the spot · Dusted outline letter · Polish outline letter · Edit outline letter words
- PROOF LOOK: Steeled outline · Shadow lettering · Chisel bevel (V-cut look) · Remove bevels
- PAINT: Paint or gold leaf… · Leaf ▸ (Gold leaf, Silver leaf, Copper leaf) *(Granite)* · Take the paint off *(Granite)*

**SHAPES (21, 11 lines)**
- GRANITE PIECES: Open Shape Builder · Set piece type… · Mark as granite piece · Not a piece · Snap pieces together (shown with a check mark when On) · Redraw joint lines · Isometric proof view… · Insert in another granite…
- EFFECTS: 3-D look · Reflection
- More shapes ▸
  - BANDS AND BORDERS: Band section box · Build band… · Border or molding…
  - COLUMNS AND ORNAMENTS: Column or pilaster… · Canopy… · Buttress… · Acanthus leaf
  - VASES AND BENCHES: Vase or urn… · Bench… · Cremation bench… · Sundial…

**LINES (16)**
- WIDTH: Set outline width · Match stencil stroke width · Bolder · Thinner
- DRAW: Arc through 3 clicks *(Shapes)* · Arc through 3 circles *(Shapes)*
- MAKE CUTTABLE: Gray design from outlines · Make cuttable · Outline to shape · Remove extra nodes · Break up brush strokes
- FIX: Select open lines · Remove stacked duplicates · Remove effects · Delete small pieces… · Repair DXF import

**PLOT (14)**
- PLOT PAGE AND MARKS: Make plot page (Ctrl: with die marks) · Alignment marks · Weed border · Corner brackets · Cutting outline
- EXPORT: Export PDF · Export plotter file (PLT) · Export picture (JPEG) · Export for Illustrator (AI) · Make black-and-white page *(Granite)* · Quick print… · Open exports folder
- PROOF: Make proof · Preview proof info bar (check mark when shown)

**ARRANGE (13)**
- COPY AND FLIP: Mirror copy · Reverse layout
- SELECT: Invert selection · Deselect text *(Lettering)*
- SIZE: True size from a line… · Scale to stroke line
- PAGES: Revision page · Name page with today's date · Fit page to artwork · Square page (whole inches)
- LAYERS: Each object on own layer · Merge layers into one · Delete empty layers

**CHECK (9, split button)**
- LETTERING: Check lettering · Cut-type advisor · Count letters per piece · Show engraving types
- LAYOUT: Check panel proportions · Check the layout · Size and area
- LINES: Check for blastable lines · Mark open shapes

**SETUP (6, arrow on the cog; clicking the cog still opens Settings)**
- Add a granite… · Add Gemstone granites · Save paint palette · Edit font sets · Edit font groups · Smallest size per font…

### B4. The new DeepCarve Daily toolbar (native buttons)

`+` marks a split or "last used" button, with the arrow contents in brackets. `[T]` marks a toggle that looks pressed while On. The tooltip always says the state in words, for example "Snap pieces together: On".

| Area | Buttons |
|---|---|
| Granite | Apply last granite · **+Finish** (last finish used; arrow: Polished, Steeled, Sawn, Rock Pitch, Starburst, Swap polished and steeled ×2) · **[T] Grayscale** (pressed = granite to grayscale; press again = bring back granite) |
| Panels | **+Build panel** (arrow: Panel options…, Set panel kind…) · Fit panel to names · **+Space across** (arrow: type a new gap…) · **+Space down** (arrow: type a new gap…) |
| Lettering | **+Add lettering** (last used; arrow: Family name, Names and dates, Epitaph) · Set cap height… · Split text into lines · **+Cut type** (last used; arrow: V sunk, Sandblast sunk, Double outline ×2, Polished edge, Outline that fits the spot, Set engraving type…) |
| Shapes | Open Shape Builder · Set piece type… · **[T] Snap pieces together** |
| Lines | **+Set outline width** (arrow: type a width…) |
| Plot | **+Make plot page** (arrow: with die marks) · Alignment marks · Cutting outline · **+Export PDF** (arrow: PLT, JPEG, AI, Black-and-white page, Quick print…, Open exports folder) · Make proof · **[T] Proof info bar** |
| Arrange | Mirror copy |
| Window | **[T] Selection window** (shows or hides the new floating window) |

That is 23 buttons, shown as icons only at CorelDRAW's medium size. Each one can be given a keyboard shortcut in Tools > Customization. If the owner wants starting shortcuts, they should be picked after checking for clashes with CorelDRAW's own keys.

The Ctrl and Shift click options keep working on the Daily bar and in the menus. The arrows only make the most common ones visible.

### B5. Right-click menu and the selection window

**Right-click menu (Pick tool).** Entries show only when they apply. They are additions; the same items stay in the menus.

| When this is selected | Right-click shows |
|---|---|
| A granite piece | Set piece type… · Which granite? · Open in Shape Builder (built pieces only) |
| A panel | Set panel kind… · Fit panel to names |
| Lettering | Family name / Names and dates / Epitaph (set role) · Set engraving type… · Set cap height… |

**Selection window** (the separate request). In phase 1 these items stay in the menus as well. After the window has been used for a while, the owner may choose to remove some of them from the menus, which would shorten them further:
- piece: granite, finish, piece type
- panel: panel kind, fit
- lettering: role, font, cap height, engraving type
- lines and shapes: outline width, bolder/thinner (offset)
- nothing selected: page size and the current order

If the owner chooses to remove them from the menus later, about 12 more lines would come out (Set piece type…, Set panel kind…, the three roles, Set cap height…, Set engraving type…, Which granite?, Set outline width, Bolder, Thinner, Fit panel to names).

### B6. What is merged, moved out, or flagged

- **Merged (2 lines):**
  - Granite > "Paint color…" and Lettering > "Paint or gold leaf…" run the same code, so only one is kept: "Paint or gold leaf…" in Cut > Paint.
  - "Make plot page with die marks" becomes Ctrl+click on Make plot page, plus the arrow on the Daily bar.
- **Nothing is removed.** The ornaments and leaf colors move into submenus. The one-time items move to the Setup arrow on the cog.
- **Duplicates kept on purpose:**
  - "Open Shape Builder" stays in Shapes and on the menu bar.
  - Lines > "Gray design from outlines" with Shift and Plot > "Cutting outline" stay as two paths. Both are in common use.
- **Captions that sound alike.** Renaming them needs the owner's yes, and no rename is part of this proposal:
  - "Steeled outline" (proof look) vs "Double outline (steeled letter)" vs "Dusted outline letter". A possible rename is "Steeled letter with black band (proof only)".
  - GRANITE FINISH and FINISHES are now one section, so that pair is solved.
- **The menu bar** (DeepCarve) gets two new entries: Cut and Check. It also gets "Show selection window" (a toggle with a check mark). Its group entries open the same new menus.

---

## C. Risks and what needs the owner's yes

### Risks

1. **Native buttons are more work for each button.** Each Daily button needs a GUID, an `AppUI.xslt` entry, a member on `DeepCarveMenuDS` and an icon. That is about 23 icons at 16 and 24 px, in light and dark themes. Icons are the biggest single job.
2. **Split buttons, "last used" buttons and toggles tied to our own values are untested from an add-on.** A one-day test in CorelDRAW should come first: one split button, one `idButton` and one `checkButton` tied to "Snap pieces together". If a type does not work, its fallback is a plain button plus the item in the group menu.
3. **Toggle state must stay true.**
   - "Grayscale" has to read the drawing's real state, which can change after Undo, when switching drawings, or when a file is opened. The data source must call `UpdateListeners` each time, or the button will look On while the drawing is in color.
   - "Snap pieces together" can also be changed from the docker, which has the same need.
4. **Workspace updates.** A toolbar layout added through `UserUI.xslt` reaches a workspace only once.
   - `make-workspace.ps1 -Update` must add the Daily toolbar without wiping the shop's own layout.
   - An F8 reset, or switching workspaces, removes it. The setup should re-add it.
5. **Customization cuts both ways.** Once buttons are native, a person can remove one by accident. The group menus remain the safety net, which is why every function stays in a menu.
6. **Muscle memory.** Moving 25 items between groups, mostly out of Lettering, will slow regular users for a week or two. The "came from" tags in the mockup and a short "what moved" note in Help would ease it.
7. **The usage estimates are guesses.** Count the `tool:` lines in the DeepCarve log first, so daily buttons are chosen from facts.
8. **Right-click entries** are untested. CorelDRAW has one right-click menu for every selection, so each entry must hide itself. A wrong rule shows "Set panel kind…" on lettering.
9. **Screen width.** Two toolbars on one row need about 1,250 px with icons only. On a narrow screen the Daily bar wraps to a second row, or can float.

### Needs the owner's yes

- [ ] Two toolbars (DeepCarve groups plus the new **DeepCarve Daily** with native buttons), or keep one toolbar and only shorten the menus.
- [ ] The 23 buttons chosen for the Daily bar (B4). Add or remove any of them.
- [ ] Splitting Lettering into **Lettering** and **Cut**, and the name "Cut".
- [ ] A **Check** button that gathers every check.
- [ ] Moving one-time items to a **Setup** arrow on the cog.
- [ ] Putting the ornaments into a **More shapes ▸** submenu, and the leaf colors into **Leaf ▸**.
- [ ] Folding "Make plot page with die marks" into Ctrl+click and the split arrow.
- [ ] Keeping only one "Paint or gold leaf…" (in Cut).
- [ ] Replacing "Granite to grayscale" / "Bring back granite" on the toolbar with one **Grayscale** toggle. Both lines stay in the Granite menu.
- [ ] Adding right-click entries for piece, panel and lettering.
- [ ] Any caption renames (none are in this proposal).
- [ ] Later: removing items from the menus once the selection window covers them (about 12 lines).
- [ ] Starting keyboard shortcuts, or leaving them for each shop to set.

### Suggested order of work

1. Count real use from the logs.
2. A short test in CorelDRAW: one split button, one "last used" button, one toggle, one right-click entry.
3. Regroup the drawn menus. This is low risk, because it only changes `Group`/`Section` in the catalogs and the hosted control.
4. Build the Daily bar with icons.
5. Add the right-click entries.
6. After the selection window ships, review which menu lines can go.
