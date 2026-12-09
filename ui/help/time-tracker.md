# Time tracker

The time tracker counts the design time spent on each order, so the shop knows what a design really took.

## Where it is

Open an order in the **DeepCarve** docker: the **Design time** card is under the order's heading. It shows:

| Box | What it is |
|---|---|
| First design | Time before the order's first proof was saved |
| Revisions | Time after the first proof (changes asked for) |
| Added | Time you added by hand, with a note (minus for corrections) |
| Total | All three together |

Next to the title, a word and a colored dot say what the tracker is doing: **Timing**, **Waiting** (drawing open, no work yet), **Paused**, **Not timed** (plot work), **Not timing** (this order's drawing is not in front) or **Off**. Hover the word for the reason. Your last few added times are listed under the buttons.

The card is in the CorelDRAW docker only, not in DeepCarve Files.

## When it counts

- It times the **order drawing that is in front**. Switch to another order's drawing and it follows.
- **Opening** a drawing does not start it. It starts once real work begins: after the **second change** to the drawing (shapes made, changed, moved or deleted). Changes less than a second and a half apart count as one, and the first 2 seconds after a drawing comes to the front are ignored. Coming back to an order already timed since CorelDRAW started needs only one change.
- It counts only while **CorelDRAW is the program in front**.
- After **5 minutes** with no mouse or keyboard use in CorelDRAW it pauses, and those quiet minutes are not counted. The next change to the drawing starts it again.
- **Plot work is not counted**: time on a page named Plot (Plot 2 ...), changes to shapes on a plot page, the tools of the **Plot** drop-down (except **Gray design from outlines** and **Make cuttable**, which count as design work), and saving a proof or plot file.

## Pause and Resume

**Pause** stops timing the order in front until you press **Resume**. A pause covers only that order: switch to another order's drawing and that order is timed as usual. Resume starts timing again at once, also after an idle pause.

## Adding time

Worked on the order away from the drawing (a phone call with the family, a site visit) or forgot to open it? Press **Add time**, type the **minutes** and a **note** saying what it was for, then **Add**. The note is required.

- To correct a mistake, type minus minutes (for example `-10`), also with a note.
- At most 24 hours (1440 minutes) at a time, and never so much off that the total goes below zero.
- Added time is kept apart from the counted time.

## Sending it to DeepCarve

**Send to DeepCarve** posts the totals as a **note on the order in DeepCarve**, for example:

`Design time: first design 1 h 20 min, revisions 35 min, added 10 min (15 min customer call; -5 min forgot to pause), total 2 h 05 min`

The note shows under the order's **Notes** in DeepCarve with your name and the time. Send it when the proof is approved, or whenever the shop wants the numbers; each press adds a new note. Hover the button to see when it was last sent.

If the note cannot be sent (signed out, DeepCarve did not find the order, or no connection), the card says why and shows the text with a **Copy** button: paste it into the order's notes in DeepCarve yourself. If DeepCarve took too long to answer, look at the order's notes before sending again: the note may already be there.

## First design and revisions

Saving the first [proof](#proofs) of an order on this PC moves it from **First design** to **Revisions** on its own. Proofs saved for SAMPLE orders before CorelDRAW was opened do not count, but a SAMPLE proof saved since CorelDRAW opened does move that order number to **Revisions**. Proofs made on the DeepCarve site or on another PC are not seen, so that order stays on First design here.

## Proof rounds and many revisions

Each work period remembers which proof round it belongs to (first design, revision 1, revision 2 ...). The card lists the time per round. When an order reaches the *Flag orders with this many revisions* setting (4 to start with), the card shows an amber **N revisions** flag. Send to DeepCarve includes the time per revision and the number of proofs. Older time files are filled in once from the proof dates; no time is lost.

## Settings

[Settings](#settings) > **Proofs & time**, under *Time tracker*:
- *Track design time*: on or off (on to start with).
- *Stop after no work for*: the quiet minutes before it pauses (5 to start with, 1 to 60).
- *Flag orders with this many revisions* (4).

## Where it is kept

On this PC, in `%LOCALAPPDATA%\DeepCarveForCorel\time\time.json`, saved every 30 seconds and whenever you pause, switch orders or close a drawing. Several CorelDRAW windows share it safely; a backup `time.json.bak` is kept beside it.
