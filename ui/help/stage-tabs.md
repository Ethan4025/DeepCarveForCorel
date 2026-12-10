# Stage tabs

A stage tab lists the line items that are at one step of DeepCarve's production Kanban (for example Plotting, Etching or Milling), with the files of that step's buckets. It shows nothing else: a line item leaves the tab when it moves on in DeepCarve.

Stage tabs are set up per PC in **Settings > Stage tabs**. The DeepCarve Orders docker and DeepCarve Files on the same PC show the same stage tabs. They sit right after **Orders**. They replace the old Proofs and Plot tabs (proofs are still made from the order screen and **DeepCarve > Make proof**).

## Setting up a tab

1. Open **Settings > Stage tabs**.
2. **Production stages from**: **DeepCarve** or **DeepCarve beta**. DeepCarve (deepcarve.online) does not have the production Kanban yet, so for now choose **DeepCarve beta**. Beta has its own sign-in: **Sign in** opens beta's sign-in page. Only the stage tabs use beta; orders, proofs and everything else stay on DeepCarve.
3. **Add tab**, type its name (this is what the tab says), and pick its **Step** from the Kanban steps. Choosing a step first fills in the name.
4. **Buckets > Choose**: tick the document types whose files the tab should show, for example **Cut File** for plotting or **Production Etching** for etching. The list comes from DeepCarve's document types, grouped as DeepCarve groups them. A type that is not listed can be typed in.
5. **Save**. The tabs are built again at once.

Use the arrows to change the order of the tabs, and **Remove** to take one away (it goes when you press Save). **Refresh every** sets how often an open tab reads the list again (60 seconds unless changed).

On the first start after this update there is one tab, **Plotting**, linked to the step named Plotting with the **Cut File** bucket.

If a step is renamed on the Kanban, the tab keeps working as long as the step is the same one; if a step is gone, the tab says **Step not found** with a link to Settings. DeepCarve and DeepCarve beta number their steps separately, so after switching **Production stages from** a tab finds its step on the other one by its name.

Tabs saved in the Orders docker show up in DeepCarve Files (and the other way round) the next time that window is clicked or shown.

## Using a stage tab

- Each row is one line item: its number, family name, days (hover for "days at this step" or "days since the last change"), a **Blocked** tag when DeepCarve shows one, then the colour, type and size, and the customer.
- Under it, each bucket lists its files. **Drag a file out** onto the CorelDRAW drawing, the desktop, a folder or another program (such as a CAM program). **Double-click** (or Enter) opens it in its program; kinds that Windows should not run are shown in their folder instead. Files are downloaded from DeepCarve first into the order's folder under *Stage files*. A copy there that was changed on this PC is never written over: DeepCarve's file is downloaded beside it as "name (2)"; if the mouse button was let go meanwhile, the message says "The file is ready. Drag it again."
- The bucket buttons at the top hide or show a bucket's files on this PC.
- **Drop a file on a line item** (from a Windows folder or the desktop) to add it to that order's documents in DeepCarve: you are asked first (the question names the file, the bucket, the order and the site, deepcarve.online or beta.deepcarve.online), and when the tab has more than one bucket you pick which one. If the stage tabs were switched to the other site in Settings meanwhile, nothing is uploaded: press Refresh. Files over 25 MB are refused.
- **Refresh** reads the list now; the tab also reads it again by itself while it is on screen.
- **Next** moves a line item on to its next step. You are asked first: "Move ... from ... to its next step on ...?" (the question names the line item, the step and the site). DeepCarve knows the next step: each line item follows its own workflow. After it moved, the list is read again and the row leaves the tab. If the stage tabs were switched to the other site in Settings meanwhile, nothing is moved: press Refresh.
  - *This item was changed by someone else. The list was refreshed; try again.*: someone moved or changed the line item after your list was read. Look at the row again and press Next once more if it is still there.
  - *DeepCarve did not move ...*: DeepCarve refused, and its reason is shown (for example the step needs a sign-off or a Quality Check pass, or the line item is blocked). Do that one on the Kanban in DeepCarve. Next here only moves a line item on; sign-off, Quality Check with a photo, sending back and skipping a hold are done on the Kanban.
  - If DeepCarve took too long to answer, look at the refreshed list before pressing Next again.

## Messages

- **Sign in to beta.deepcarve.online**: beta's sign-in is needed (it is separate from DeepCarve's).
- **No production Kanban on deepcarve.online yet**: the stage tabs are set to DeepCarve, which has no Kanban yet. Choose DeepCarve beta in Settings > Stage tabs. (This is what the first Plotting tab shows until beta is chosen.)
- **Only the first ... line items at this step are shown**: a very long list was cut short.
- **Nothing at Plotting right now**: no line item is at that step.
- **Could not reach ...**: no connection; press Retry.
- **This item was changed by someone else. The list was refreshed; try again.**: see Next above.

Stage tabs need a DeepCarve subscription for uploading and moving line items, as the other DeepCarve actions do.

## See also

- [Plot files](#plot-files)
- [Proofs](#proofs)
- [Settings](#settings)
