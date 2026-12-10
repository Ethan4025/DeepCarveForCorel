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
