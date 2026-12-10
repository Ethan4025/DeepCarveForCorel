# Orders and order drawings

## Signing in

Open **Settings > DeepCarve account > Sign in** (or the **Sign in** button on the Orders tab). DeepCarve's own sign-in page opens in a small window. Your password is typed there and is never read or kept by DeepCarve for CorelDRAW. The window closes by itself once you are signed in.

- **Signed in**: the Orders tab lists your DeepCarve orders. **Refresh** reads them again (they are kept for two minutes).
- **Signed out**: the Orders tab shows SAMPLE orders and says so. Sample orders are never mixed with real ones.
- The docker and DeepCarve Files are signed in separately.
- **Coming later:** once DeepCarve turns it on, the DeepCarve tools will need a sign-in with an active DeepCarve subscription. Without one they will say *Sign in to DeepCarve with an active subscription to use the DeepCarve tools.* CorelDRAW, your drawings and saving will never be blocked, and the tools will keep working for a while without internet after the last good sign-in (two weeks unless DeepCarve sets otherwise). Signing in may also bring in your shop's setup from DeepCarve; your current settings are backed up first. None of this is on yet.

## Finding an order

The list shows Order, Organization, Received, Pieces and Proof (the proof version, such as v2: how many times a proof came back for changes; a dash when none has). The status is always a word with its color:

| Status | Meaning |
|---|---|
| Draft | Not sent yet |
| Pending | Waiting |
| Proof in process | A proof is being made |
| Needs revision | Changes asked for |
| Rejected | Turned down |
| Approved | Ready to make |

Those are the SAMPLE orders' statuses (signed out). **Signed in, each order shows its own status in DeepCarve:**

| Status | Meaning |
|---|---|
| Revise (amber) | Changes asked for |
| Design uploaded (blue) | The design is in DeepCarve |
| Confirmed (navy) | The order is confirmed |
| Production, Ready to Ship, Ready to Deliver (teal) | Being made, then ready to go |
| Delivered (green) | Done |

The status filter lists the statuses your orders have. Draft shows only when DeepCarve gives an order no status.

Use the search box and the category tabs to narrow the list. An order is known by its Order ID and piece number, for example `0002-26-0052-2`.

## Changed in DeepCarve

When an order you have opened on this PC was changed in DeepCarve since you last opened it, its row shows **Changed in DeepCarve** (amber) under the family name. Point at it to see what changed. Open the order: its details show the same words at the top, for example *Item 1 Bevel: size 24 x 10 x 12 → 30 x 10 x 12*, *Item 2 Base: granite Georgia Grey → Jet Black*, *Item 1 Bevel: Starburst added*, *Item 3 Base added*, *Status: Revise to Confirmed* or *The inscription was changed (names, dates or epitaph).* Opening the order saves it as seen, so the row loses the notice; **OK** hides the words.

Notices come from the order list and order details the add-on already reads (sign-in, Refresh, opening an order); nothing extra is asked of DeepCarve. The pieces (type, size, quantity, granite, finishing and services), the order's status and the inscription are compared. A status change shows in the words the order list uses, for example *Status: Production to Ready to Ship*. When this PC (the Orders docker or DeepCarve Files) uploaded a proof to the order and the order then moves to **Design uploaded**, that is your own doing, so there is no notice; any other status change after an upload is still told. Changes to notes, documents and prices do not raise a notice. The first time you open an order on this PC there is no notice: that is what the add-on compares with next time. An inscription change shows only when you open the order. A change you first see in the order's details when you open it is not shown again on its row at the next Refresh. In the Shape Builder, an order drawing in front shows **Changed in DeepCarve** beside the order. DeepCarve Files shows no notices. This PC keeps only the pieces' types, sizes, quantities, granite, finishing and services of the last 500 orders you opened, each order's status word, and a fingerprint of the inscription (not its words), never a name, date, email or price. That list stays on this PC: **Save shop setup** leaves it out.

## Change request

When the design of a stone that belongs to an order changes in the add-on, ask DeepCarve to change the order with a **change request**, as DeepCarve's own order list > Actions > **Change Request** does. Nothing on the order changes until DeepCarve accepts the request.

- **From the Shape Builder.** With an order's drawing in front, the button at the end of the steps reads **Request Change** (not Request Quote: a stone on an order makes no quote). It is navy when the stone differs from its order item in the order list the add-on last read, and an outline when it matches (point at it to see why). Put the stone in CorelDRAW (or Update it) first.
- **After a new proof.** When you save and upload proof v2 or later for an order that is **Confirmed** or **Production**, a small window asks *Proof v3 is on order N. Send DeepCarve a change request?* **Request Change** opens the window below; **Not now** does nothing. There is no such question for **Revise** or **Design uploaded**.
- **Orders that left production.** DeepCarve takes no change request for an order in **Ready to Ship**, **Ready to Deliver**, **Delivered** or later. The add-on says so before any window: *This order has left production, so DeepCarve won't take a change request.* After a new proof for such an order, those words are added to the end of the proof's saved and uploaded note. If DeepCarve itself refuses a request, the add-on shows DeepCarve's own words, or *DeepCarve refused the change request (409).* when it gives none.
- **The window** (*Ask DeepCarve to change order N*) reads the order from DeepCarve and lists what differs: *What*, *On the order*, *In this drawing* (size, granite and whether the piece has Starburst on its face pages, *Yes* or *None*: Starburst is one flat price per piece; for a proof, the proof version). A piece with no face pages in CorelDRAW has no Starburst to compare, so its Starburst is left out of the list and the window says so. Finishing is not compared: change it in DeepCarve. If the order has more than one item the stone could be, it first asks **Which order item is this stone?**; the answer is remembered for that stone on this PC.
- **Reason for the change** is filled in for you and can be changed; DeepCarve needs one, so the navy button cannot be pressed while it is empty.
- **Sending is not switched on yet.** Until it is, the window shows **Copy only** (amber) and the navy button is **Copy Change Request**: it copies the reason and the list of changes, sends nothing, and opens the order's **Change Request** page in DeepCarve in your web browser: *Copied. DeepCarve's Change Request page is opening: paste the reason there, make the same changes, then press Submit Change Request.* Paste into *Reason for Change*, make the same changes there (DeepCarve builds the request from the changes made on its page), and press **Submit Change Request**. If the page cannot be opened, open the order list > Actions > **Change Request** yourself. If the add-on cannot reach the clipboard, the window copies the reason itself first and then opens the page; if that copy fails too, copy the reason from the window. A window that opened as Copy only always copies, even if sending is turned on while it is open.
- When an Admin has turned on **Send change requests to DeepCarve** (Settings > Shop > DeepCarve orders, on that PC), the navy button is **Send Change Request** and the add-on sends it itself, the same way DeepCarve's own Change Request page does: *Change request ORR-... sent for order N. DeepCarve will review it.* The add-on never sets a new price: the request keeps the order's prices, and when it is sent it also lists each changed piece's granite price (for a size or granite change), its services price (for a Starburst change) and the Memorial Cost as *Price to be set by DeepCarve* (those lines are not shown in the window), and DeepCarve prices the change. A new granite is sent as a change only: the order keeps its own granite until DeepCarve sets the new one. Only DeepCarve approves or denies a request. If the order was changed in DeepCarve while the window was open, nothing is sent and the window shows the new list. The same changes are never sent twice, and if this PC already has a request waiting for the order it asks before sending another. If DeepCarve's answer cannot be read (or DeepCarve's gateway answers 502, 503 or 504), the window says DeepCarve may have the request: check the order's change requests in DeepCarve first. If it is not there, press the button again: it asks *Send another one?* before it sends.
- This PC keeps only the request's number, a fingerprint of the changes and which order item each stone piece is. Never a name, email or price.
- Making a change request (copy or send) needs an active DeepCarve subscription, like the other DeepCarve tools.

## The order drawing

Each order has **one drawing**: one CorelDRAW drawing per order, saved as `Documents\DeepCarve\Orders\<order>\<order>.cdr` (the Orders folder follows the DeepCarve folder setting in [Settings](#settings) under Shop & folders). The order's proofs and plot files are saved in the same folder.

- The **drawing** button in the order's header bar opens the order's drawing (or brings it to the front). The line under the navy button says *Drawing open: <order>.cdr* or *Drawing not open*.
- The navy button is the order's main work: **Make proof**, or **Make plot file** when the Proof / Plot switch is on Plot.
- Switch to another order's drawing and the docker follows.
- **Back** returns to the list. **Previous / Next** only browse.
- [[Ctrl+S]] saves the drawing as usual.
- The **Design time** card under the order's heading is the [time tracker](#time-tracker).

## Place inscription

Signed in, an order's **Inscription** box shows the names, dates, wedding date and epitaph typed on the order in DeepCarve, with the order's date format. **Place inscription** puts them into the order's drawing as DeepCarve lettering:

- The family name, then each person as three separate texts in their own column (side by side for a couple): the first name, the last name, and the date of birth over the date of death (one text, two lines); then the wedding date (*Married June 18, 1955*) and the epitaph, top to bottom. This is plain text for now: name templates from the Library menu will come later.
- The epitaph follows its **placement** on the order: *Top* puts it above the names, under the family name; *Bottom* puts it centered at the bottom of the stone (or page); anything else, or none, puts it below the names and the wedding date.
- Each text gets its lettering role (Family name, Names and dates, Epitaph) and the shop's font and letter height for that role ([Settings](#settings) > Lettering), as the **Add lettering** tools do.
- Dates are written in the order's date format, with English month names: *Month D, YYYY* gives *February 3, 1931*, *Mon. DD, YYYY* gives *Feb. 03, 1931* (September is *Sept. 03, 1931*), *MM/DD/YYYY* gives *02/03/1931* and *YYYY (year only)* gives *1931*. No date format, or any other, is written as *Month D, YYYY*. **Format dates** can then write them in this PC's format. A living person gets the birth date alone. A middle initial gets a period; the first name text holds the first and middle names and a maiden name in parentheses; the last name text is placed even when it is the family name.
- It goes on the selected stone or panel, or the middle of the page when nothing is selected. It is read fresh from DeepCarve each time.
- **Placing it twice:** when this order's inscription is already on the selected stone (or on the page, with nothing selected), DeepCarve asks *Place inscription again?* **Leave it** places nothing; **Place another copy** places a second copy. Only lettering placed by Place inscription from 2026-12-07 on is found.
- It only adds new text. **Edit > Undo** ([[Ctrl+Z]]) takes all of it off in one step.
- It is refused, with the reason, when you are signed out (sample orders), the drawing in front is another order's, no drawing is open, the order has no inscription in DeepCarve, the selection holds lettering, a font is not installed, DeepCarve is locked (no active subscription), or another DeepCarve tool is still waiting for clicks or an answer (*Wait: DeepCarve is busy*).

## Autosave

Open order drawings are saved automatically every few minutes ([Settings](#settings) > Order drawings: *Save order drawings automatically* and *Save every*). Only the order's own drawing is saved, in place. Other drawings are never touched. It waits while you are typing with the Text tool and saves within half a minute after you pick another tool. If the Text tool stays picked with no text being edited, the save waits about 5 more minutes and then goes ahead; it never saves while you are typing in a text.

## DeepCarve Files

**DeepCarve Files** is a separate window with the same order screens that can stay on top of other programs (**Pin**). An order's **Order folder** list shows everything kept in its folder: the drawing, proofs, plot files, pictures and its **3D files** (the order's `3D` folder, where the Shape Builder's Export 3D and Save STEP save; marked **3D file**, kept on this PC only and not uploaded to DeepCarve yet), each with **Open** and **Show in folder**. Drag proof and plot files in from Windows folders (or **Choose file**); they are copied, unchanged, into the order's folder. A photo or other picture dragged in, pasted or added with **+ Add picture** is asked about first (Ceramic or Etching, then which kind), in DeepCarve Files and in the docker alike: see [Ceramic and etching pictures](#pictures). Drag a piece's saved proof or plot file, or any file of the order's folder, out of the window onto the CorelDRAW drawing (imported where dropped), a folder or an email. More > Settings > Window and files > **Local documents folder** sets where a copy of every proof and plot file is kept (Choose folder: this PC, another drive or a network location). It does not need CorelDRAW. Open it from the DeepCarve Orders docker's ⋯ menu or **DeepCarve > DeepCarve Files** in CorelDRAW's menu bar.

DeepCarve Files has DeepCarve's own top bar in place of the Windows title bar, and the DeepCarve wave logo on the taskbar and its shortcuts:

- **Move** the window by dragging the top bar (its blank part or the logo). Drag it to a screen edge to snap it, as with any window. **Double-click** the top bar to fill the screen, and again to go back.
- **Resize** it from any edge or corner. It opens where you left it, at the size you left it.
- At the right of the top bar: **More** (⋯), **Pin**, **Minimize** and **Exit**. Pin pressed (filled, navy) keeps the window above other programs; this PC remembers it. Exit closes DeepCarve Files, as does Alt+F4.
- **More** holds the sign-in state (**Signed in** with a green dot, **Signed out** with a gray dot; click it for Settings > DeepCarve account) and **Settings**, then Refresh orders and the rest.

## Stage tabs

The tabs after **Orders** (Plotting, and any others set up in Settings > Stage tabs) list the line items at one step of the production Kanban, with their files: see [Stage tabs](#stage-tabs). They take the place of the old Proofs and Plot tabs.

## See also

- [Stage tabs](#stage-tabs)
- [Proofs](#proofs)
- [Time tracker](#time-tracker)
- [Plot files](#plot-files)
- [Ceramic and etching pictures](#pictures)
