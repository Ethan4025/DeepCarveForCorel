# Owner answers: stage tabs (2026-12-09)

The owner's request: update DeepCarve Files and the CorelDRAW docker. Remove the Proofs tab; replace the Plot tab with
tabs the user adds on each PC, each named in Settings and tied to one step of the production Kanban (the steps are
dynamic on DeepCarve), showing only the line items at that step, with the files of the document types ("buckets")
chosen in Settings, to drag out or open.

## Answers

1. **Proofs**: the Proofs tab is removed; making proofs stays where it is (the order screen), and DeepCarve > Make proof was added.
2. **Files into a bucket**: dropping a file on a line item uploads it into that order's bucket (after a confirm).
3. **Next**: a Next button that asks first ("Move X from A to B?").
4. **Buckets**: a tab can have several buckets; one row per line item, with each bucket's files in the row.
5. **Beta**: a switch in Settings (DeepCarve or DeepCarve beta) until deepcarve.online has the Kanban.

## Built that way (branch stage-tabs)

- Settings > Stage tabs; stage-tabs.json per PC (%LOCALAPPDATA%\DeepCarveForCorel), shared by the docker and DeepCarve Files.
- The first start makes one tab, Plotting, with the Cut File bucket. proofs.json and plots.json are read-only and untouched.
- Next is built but off: DeepCarve's call for moving a line item is not known yet.

## Still to answer

1. **Next**: may we capture the call the Kanban makes when a card is moved on beta (one move of a test line item), so Next can be turned on?
2. **Days**: should the days count from when the line item reached the step, from the order date, or from the due date? (Now: reached the step when DeepCarve sends it, else the last change.)
3. **Shop setup file**: should the stage tabs go into the shop setup file so every PC gets the same tabs, or stay per PC?
4. **Drop confirm**: ask every time, or only the first time per tab?
5. **Batching**: should a tab be able to link to the Kanban's Batching card too? (Left out for now.)
6. **Files at the top**: the chosen buckets show at the top as buttons that hide or show each bucket's files; the files are dragged from each line item's row. Did you want a strip of files at the top of the tab instead (or as well)?
7. **First start**: while deepcarve.online has no Kanban, should the Plotting tab start on DeepCarve beta? (Now it starts on DeepCarve and says to choose beta.)

## After the reviews (2026-12-10)

- A step id is kept with the server it came from; on the other server a tab finds its step by name.
- Opening, dragging, uploading and Next send the server of the list shown, and are refused when Settings has switched servers since. The upload question names the site.
- Next no longer names the next step (each line item's workflow decides it): "Move X from Plotting to its next step?".
- Long stage lists follow the answer's pagination (or read to an empty page) and say so when cut short.
- A downloaded stage file changed on this PC is never written over; DeepCarve's file goes beside it as "name (2)".
- stage-tabs.json: one lock for both programs, a temporary file per save, an unreadable file kept as stage-tabs.json.bad, and a save without settings refused.
- The tab strip is read again when a window gets focus, so tabs saved in the other program show up.
