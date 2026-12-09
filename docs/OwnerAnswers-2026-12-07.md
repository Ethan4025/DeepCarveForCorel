# Owner answers (2026-12-07, afternoon)

These are the owner's answers to the 18 open questions, plus 4 follow-ups. Each is written as a decision to build.

## Install
1. **Wait.** Install today's work together with the price change, when CorelDRAW is closed.

## Prices and quotes
2. **Finishing match** (`docs\FinishingMatch-2026-12-07.md`) is OK as the plan. Its own 18 questions are still
   open. Many of them can be settled by reading the finishing lists for every item type (beta, and production read-only).
3. **Starburst is a service, not a finish.** Like Dusted, it is part of the design, not part of the granite.
   - It stays with the granite textures in the Shape Builder, as a look only, with no price line there.
   - At upload, the add-on measures the square feet the Starburst takes up on the design, prices it with the Starburst
     service, and adds it to that piece's quote.
   - Only Starburst becomes a service for now. Later, some granite fills will map to services as well as finishes.
   - The service name still has to be found on the site.
4. **Customer on a quote** = the funeral home or retailer that will receive it. No quote is made when the stone already
   belongs to an order.
5. **Keeping the design tool and DeepCarve in step:**
   - If an **order** is changed in DeepCarve, the design tool lets you know.
   - If an **order's** design is changed in the design tool, it makes a **change request** in DeepCarve.
   - If it is only a **quote**, a change in the design tool makes a **new quote revision**.
   - When a revision is made and someone has added finishing, services or discounts on the site, **ask each time**
     whether to keep them.
6. **Quote link in the drawing:** the owner sees no need for it. The drawing is uploaded as a file on the quote.
   Keep the link per PC and find the quote on the site; do not write it into the .cdr.
7. **Copied stones:** each stone in the drawing is **its own quote line**, so a copied stone gets its own new id.
8. Beta's $0 for 2" Margins Polish is not right, but it is the beta site. Production is correct.
9. DeepCarve should not delete quotes on its own. Treat Q-0002-26-2074 going missing as a beta quirk.
10. **Production look is allowed** (read only). Production does not match beta. The company can change the price lists,
    so the add-on should refresh them at every sign-in, or at least once a week.

## Shape Builder and settings
11. **Admin and shapes:**
    - Only an Admin can save new shapes.
    - A user whose permissions include the pricing settings can edit shapes and make new ones.
    - For everyone else, the shape Save and edit controls are **hidden**.
12. **Panels tab:** inches only (drop mm).
    **Granite size boxes:** also accept feet-and-inches typed as `1' - 6"` or with a dash, such as `1-8`, `2-6` or `3-4`
    (feet, then inches). This replaces the overnight rule that refused `3'6`.
13. **Shape Builder "Ft-in":** keep it, as a toggle in Settings: **Inches** or **Ft - Inch**.
14. **Four on/off settings:** OK to move them to the shared reader. This is cleanup only; nothing changes for the user.

## To try in CorelDRAW
15. **3D Proof Save Picture** may be tried on a real order, but only one already in the **completed orders** list.
16. **Place inscription:**
    - Names will later follow a template from the Library menu. Those templates are not made yet.
    - For now, place plain text, one copy for each name, with three separate text boxes:
      - first name;
      - last name;
      - date 1 stacked over date 2.
17. **Chip tones on gray faces:** OK, go ahead.
18. **Lettering outward contour:** OK. Still to do together.

## Later the same afternoon
- The production tab now has the right account. Read-only look done: production's finishing lists match beta's, plus
  "Etched" and "Sandblast Design" groups, and the item types Bench Top, Bench Leg, Corner Post and Granite Vase
  (Metal Vases too). See docs\FinishingMatch-2026-12-07.md section 8.
- **Starburst service:** add it in DeepCarve with **Gemstone Memorials** as the supplier, priced **$120 per square
  foot** with a **$200 minimum charge**, for **all** item types.
- **Change request:** in DeepCarve's order list, an order's Actions menu has **Change Request** (and Addition Request).
  It opens the order's edit screen in "modify" mode. Use the same request from the add-on when an order's design
  changes.
- The owner left for the day. Anything else: decide from what DeepCarve shows, and list the questions in
  docs\Afternoon-2026-12-07.md for the owner to review.

## 2026-12-08, answers to the round 7 questions
1. **Beta test quote for a funeral home** (save only, then archive): yes.
2. **Change requests on beta** (one from the site's own screen, one from a test build, each then declined): yes.
3. **A funeral home with no contacts** is usable, with its own name and e-mail on the quote: yes.
4. **"Changed in DeepCarve" also covers status changes:** yes.
5. "Should Copy Change Request also open that order's change request page in DeepCarve?": the owner did not
   understand the question. Asked again in plain words; not built until answered.
6. **Starburst price:** no measuring. The site's square-feet basis would take the whole piece, so instead:
   **$350 per instance**, covering any Starburst design. Done on 2026-12-08 on production (12 item types) and beta
   (8): the Starburst service is now Per piece, rate **350** on every item type, minimum charge **350**, description
   "Starburst anywhere in the design: one flat price per piece that has it (quantity 1)". Read back from DeepCarve's
   own price answer on both sites.
   - Read as: each piece (quote line) that has any Starburst on it gets one Starburst at quantity 1 = $350. Two
     Starburst designs on the same piece are still one $350.
7. Question 5 asked again in plain words ("should Copy Change Request also open the order's Change Request page in
   your browser, so you only have to paste?"): **yes**. Page: `{web}/admin/orders/order-list/edit/<order number>?mode=modify`.
   Built together with the change request rebuild from the beta capture (QuoteIntegration section 17).

## 2026-12-08, Monu-Cad import (handoff from the converter session)
- Build Monu-Cad import into the add-on's **Library** tab. Single files only; bulk conversion stays in the standalone
  converter (Documents\Monu-Cad Converted), which also feeds an .svg library for the online design tool.
- **One button, decided by file type:** .mcd = monument, .mcc = emblem.
- Monument: the outermost outlines become granite pieces; everything inside is lettering or emblem/art.
  **Piece type left unset.**
- Pieces come in **grayscale, with the fill the add-on already uses for polished granite** (the shop's polish shade).
  Set Grayscale stays as it is.
- Lettering: keep Monu-Cad's letter outlines plus the hidden text layer, and **always warn that the lettering may have
  shifted in the import**.
- Follow-up answers (after the design pass):
  - Open die/base outlines that the import can close along a shared edge: **mark them as granite pieces**, and list
    them in the warning.
  - Lettering: **filled like cut lettering** (the shop's Lettering shade, letter holes kept).
  - Imported lettering **counts** in Letter count and the proof info bar (use the hidden words).

## 2026-12-08 night, answers to "what next" (owner going to bed: build without asking, review in the morning)
1. **Beta checks: do them** (change request test send from the add-on's own body + deny; one funeral home quote with no
   contact, then archive; read-only list/status checks; a true new revision of a test quote). Beta only.
2. **Pictures (which DeepCarve slot gets which file):**
   - Ceramic: the **photo** goes in **Original Photo**. The **cropped image with a vector shape masking it** is the
     **print file** (Production Ceramic), as a **PDF**. A **PNG or other light file** goes in the **proof** (Ceramic Design).
   - Etching: the **color picture** goes in **Original Photo**. The **black-and-white BMP** goes in the **Etching proof**.
     The shop prepares etching images in **PhotoGrave** (not against doing it in CorelDRAW): there is a **design copy**
     and a **processed copy from PhotoGrave**. (Read as: design copy = the BMP for the Etching proof; the processed
     PhotoGrave copy = Production Etching.)
   - Owner asked whether CorelDRAW can make BMP files: yes (1-bit black-and-white BMP export).
3. **Linked face pages:** "It seems to work now." Owner will report more issues.
4. **Toolbar:** keep **one row** for now. NEW: a **button picker** -- a list of every menu item that can be a button,
   and a selection panel where the user picks which buttons are on their screen. At least: **Family name text**,
   **Name and dates text**, **Epitaph text** tools. Name and dates text **recognizes typed dates** and changes the format,
   e.g. 10-8-26 -> **OCTOBER 08, 2026** or **OCT. 8, 2026**, or other formats like **year only**.
5. **Sandblast and etching pricing:** Sandblast is **included on the front** and **extra for additional faces**. We can send
   DeepCarve the **square inches** of what is used, but **DeepCarve handles the pricing**. Etchings have a set cost in
   the **services price menu**: look it up and build a configuration: **per corner etching**, **premade scenes**, and
   **per custom square inch** maybe.
6. **Lettering style tool** (replaces "lettering outward contour"): the owner builds styles in CorelDRAW; the tool saves
   a style and puts it on other lettering. A style keeps: **granite fill in the letters**, **outline / contour**,
   **bevel / shading**. Part of it: **check the letters after the outlines are made, so they did not merge together**;
   if they merged, **ask the user** whether to space the letters out (add spacing between letters) and remake the style,
   or leave it as is. Later: inspect what the owner built and rebuild the process with the tool.
7. **Shape Builder Admin:** the owner will check every category.
8. **Settings docker cleanup: yes.** Also send the owner the **menu items of the floating DeepCarve window** and **what
   must be selected** to see each part.
9. Later (not now): panels, emblems and library. If inclined: a **plan** for tools to templatize monuments and emblems
   and how they work with our library.
## 2026-12-08 morning, answers to the 6 questions in the chat summary
(The chat listed 6 questions; the owner answered them in that order.)
1. **Etching BMP method:** "I don't understand." Ask again in plain words.
2. **Is 6 buttons enough?** "No." Remove the 6-button limit.
3. **Which face is the front (sandblast included):** "The one the shape builder imports first is the primary face."
4. **More date formats** ("Feb. 03, 1931" as a 9th format): "Yes."
5. **Try "Etched" / "Sandblast Design" finishing on a production quote:** "Yes" (done in Test org only).
6. **Templates plan questions:** "I don't see them, make a list of questions." Give them as a plain list in chat.
Still unanswered: sandblast square inches (service or note), Custom Corner, SEP./SEPT., Place inscription text.

## 2026-12-08 afternoon: faces, layout, 3D, assemblies
Owner: "Do we have the ability to apply the 2D drawing on the 3D model, also the linkage is not working again when I
have multiple faces, the main page does not display any of the faces when imported, and I would also like on the main
page for all of the pieces to show up where they would be on the monument in like a box unfolding view with the primary
face as the center. I would also like to build assemblies in the 3D builder and show the assemblies on the artboard
meaning being able to put a tablet or slant on top of a base."
Answers to follow-up questions:
1. Unfolded box: front (primary) in the center, top above, bottom below, left end left, right end right, **back to the
   right of the right end**.
2. Slant / bevel / base: the **slant face / bevel top** is the primary face (Shape Builder sends it first).
3. Assemblies: the top piece sits **centered front-to-back** on the base by default; changeable per assembly.
4. Order: **fix linking + build the unfolded layout first**; plan assemblies in detail and build them next round.

## 2026-12-08 evening: build assemblies; 3D proof from the 2D drawing
Owner: "Let's build the 3D assemblies, and can we show a 3D proof from our 2D drawing?"
1. **3D from 2D:** Shape Builder stones only (the design drawn on the face pages / main-page face views shows on the 3D
   stone; make it load by itself). Not plain CorelDRAW drawings.
2. **Dies per base:** "Any number" (several dies on one base, each with its own position).
3. **Sub-base:** yes (die, base, sub-base stacked; centered by default).
4. **Slant on a base:** centered front-to-back by default (same as a tablet), setback can be typed.
(Earlier: top piece centered front-to-back by default, changeable per assembly.)

5. **Setback** is measured from the **front edge** of the piece below (owner, 2026-12-08 evening). Already how it works; no change.

## 2026-12-08 night: emblem editor (combine emblems and panels)
Owner: "Can we plan out an emblem editor, I want to be able to combine emblems and panels automatically, and move them back
apart automatically. ... Whatever emblem or panel is on the lower layer would be the one that gets clipped, and whichever one
is on a higher layer is the one that would clip into the one below it ... it would take the compounded shape and just clip
together the outermost compounded lines and then join them together ... click on the emblem individually and drag it off,
and then it would break those lines back apart and restore them to how they were originally."
Answers to the follow-up questions:
1. "Layer": answered "Yes" (to "stacking order or separate CorelDRAW layers?"). Plan: use the drawing's real top-to-bottom
   order, which covers both (a higher CorelDRAW layer is above a lower one; inside one layer, front is above back).
2. Gap/outline around the top emblem where it cuts in: **No**.
3. **Combine only after clicking a button.** While combined they **move as one group**. An **Uncompound** button splits them
   back apart and restores the originals.
4. What counts: **anything marked as an emblem** (a mark the user sets; emblems and panels alike).
Emblem plan questions (docs\Emblem-Editor-Plan.md section 8): own toolbar; Panels-tool panels count as emblems and stay
panels; Import Monu-Cad marks emblems; Combine does the rest when one does not touch; "pen" not understood (re-asked);
both copies move with the combined piece; names "Compound emblems" / "Uncompound emblems"; refuse open-line emblems.
Emblem Q5: the joined outside line matches the **top emblem** (thickness and colour).

## 2026-12-08 late night: test feedback + emblem paint/granite answers
Test feedback (with a screenshot of Shape Builder's Front view vs the artboard):
- "the margin is not showing on the artboard from the front view and I would like the chamfers to be jointed on the drawing.
  We should basically show the drawing on the artboard the same way we do in the 2D shape builder."
- "I did link it and the text is still not showing up on the 3D model" (the log shows the 3D Proof was never opened: the
  owner means the Shape Builder's own 3D view).
- "the quote that was sent to the deep carve quote did not include the finishing, or the base (and the base finishing)"
  (log: "quote Q-2189-26-0002 made (2 lines, 0 finishing)").
Emblem editor:
- No separate "Colour emblem" window: put the options in the **floating dynamic panel** (the selection-aware docker). With a
  panel and emblem(s), or several emblems, or several panels selected, the panel offers **Compound**.
- With a panel selected, the floating panel can **rebuild the panel**: take off rounds, double outline -> single, sunk panel, etc.
- An emblem **inherits the granite colour of the piece it is on**; only the **texture/finish** can change (Polished, Dusted,
  Steeled, Sawn ...), not the colour.
- When compounded, all emblems and panels take the **same paint colour**.
Answers Q9-1..5: (1) Yes, add Black and White to the main Paint tool. (2) No different granite colours, only different
textures. (3) Quote: for now count how many paint colours are on each piece of granite and which colours; build a packet
for DeepCarve, which processes it and sends a quote back. (4) The compounded emblem is all one paint colour. (5) Gold leaf
on lines is OK as long as it is filled with the gradient.

Quote, standard finishes (asked 2026-12-08): "It should send everything that is not standard." Faces at their standard finish are NOT sent (setting shapebuilder.quote.standardFaces=true would send them); chamfers, margins and changed finishes are sent.

## 2026-12-08 late night 2: emblem answers + new test feedback (see docs\Emblem-Editor-Plan.md section 10)
Emblem: no break-apart (whole emblem painted); Uncompound offers old paint (default) or compounded paint; sunk panel = no
lines + very light inner shadow; take off rounds = square corners; paint packet = one field per colour with total sq in
covered; emblem across two stones belongs to the one it is 50%+ on.
Feedback: convex/tapered sides make the stone bigger than its size; Family name button says the font is not installed:
settings need a drop-down of installed fonts; the Shape Builder list shows only one piece: open the whole project and import
all faces of the project at once; an Engravable on/off toggle per face (off = no face page/link, still shown in the assembled
view on the main page); the 3D view must show the engraving and export the 3D model with engraving and artwork for AR;
band builder: bands must go all the way across and follow the top curve; a position drop-down (middle, bottom, left, right,
top) and a "Contour" check box (follow odd sides when checked, straight when not). Photos of bands sent (vertical polished
band at the left of a die; leaf band under a serp top following the curve; panel bands on bases).

## 2026-12-09: Pricing docker
Owner: "We need a way to map the finishing in the design tool to the finishing in DeepCarve, can you make a new pricing docker
that will handle this, we could also do a weekly sync of the pricing and download a local copy of all of the pricing so we
can send a complete package to DeepCarve (this might be the way to go). In the docker we only need to map colors and finishes
and services, all of the formulas, and other fields we will need to store locally but do not need to configure. If I did not
previously send you the pricing calculations document I can and you should be able to take the pricing from DeepCarve."
The pricing calculations document was found later: C:\Users\Ethan\Downloads\Calculation_Formulas.pdf (SbSiteFormulas.cs uses it; noted 2026-12-09). Plan: docs\Pricing-Docker-Plan.md.
Pricing answers (2026-12-09, docs\Pricing-Docker-Plan.md section D): package later on DeepCarve, quote note for now;
package = all info needed to quote; French Curve/Gothic = Half Serp; tapered/convex/concave ends to be added in DeepCarve at
1.5x Straight Side for all finishing categories; Base Straight Side and 2" Margins exist in DeepCarve's finishing table
(fix our lookup); anyone may change matches; formulas document saved in docs.

## 2026-12-09: update checker and installer
Owner: check for updates every time CorelDRAW opens; fetch the needed files; installer points to the repo. Keep it private
("Can we set up a password for it? I do not want to make it public ... when we are finished building it we can host on
DeepCarve"). Flow: ask, then install when CorelDRAW closes. Publishing: every round for now (beta); after beta, version 1
and the owner approves each release.
Decision: a second PRIVATE repo Ethan4025/DeepCarveForCorel-Releases holds only installers + version info (no source). The
"password" is a fine-grained GitHub token, read-only, limited to that one repo, made by the owner and put in
tools\update-key.txt (git-ignored); the build embeds it. Later the source switches to deepcarve.online.

## 2026-12-09: answers to docs\Night-Queue.md "Questions" 1-7
1. Engravable off: a face page it already has stays and stays linked: **"Yes"** (kept as built).
2. Pricing: **"ok"**: the quote note is still sent when this PC cannot remember the quote; 12 hours wait after a failed
   price copy stays. Base top: **"a base flat top is fine"**: a Base's top is now DeepCarve's **Flat Top**
   (PricingMapDefaults.BaseTopGroups: Flat Top, else Face when DeepCarve has no Base Flat Top rate; Bevel and Flush tops
   stay Face). Tablet 2" Margins: **"you can set the price to 0, there are no 2" margins on a tablet"**: a 2" margin on a
   Tablet is no charge (PricingMapDefaults.NoCharge): never asked of DeepCarve, never held back or "Not on the quote",
   never "DeepCarve has no Tablet rate for 2" Margins"; only the quote line's log line names it ("left off quietly ... No
   charge"). The Pricing window shows the row as "Built in: No charge (not sent)". A Base 2" margin is sent as before.
3. Custom Corner: **"Yes, but rename it to Custom Corner etching, there is no such thing as Starburst lettering"**.
   - A corner etching is priced as **Custom Corner etching** (once per piece with an etching, $350 in the quote note),
     which replaces "Laser Etching - Corner Artwork". Corner Artwork gets the count only when Custom Corner etching is set
     to Not sent in the Pricing window.
   - The add-on shows and sends the name "Custom Corner etching" (Settings default, the Pricing window row, quote note,
     help, self-tests). A Custom Corner saved in Settings under the old name now reads Custom Corner etching. DeepCarve's
     service is found by "Custom Corner etching", else its old names "Laser Etching - Custom Corner" or "Custom Corner"
     (the quote row keeps DeepCarve's own name so DeepCarve can match it). Rename the service on DeepCarve when convenient.
   - No Starburst lettering: a text (or a shape tagged with a lettering role) never counts as Starburst, whatever its
     fill; lettering is only ever measured as sandblast. The Starburst help no longer mentions lettering.
     OrderChange's Starburst diff (DeepCarve's Starburst service row on an order) is a different thing and is unchanged.
4. Templates: emblems grow only when the stone gets both wider and taller, by the smaller growth: **"OK"** (kept).
5. Emblems: **"Yes"**: keep the name "Rebuild panel"; the paint area estimate (line length x width) is OK.
6. Toolbar: the 7 questions in docs\Toolbar-Plan.md: **"I will look later"** (nothing built).
7. Design numbers: **"they are mostly all Flexi files and I will send them later"** (nothing built). Note: the shop
   library will likely need to import Flexi files; the Flexi / sign files converter (Documents\Sign Files Converted:
   .fs/.plt/EPS/CASmate to DXF/SVG) is the starting point when the files arrive.
