# Overnight summary (2026-12-09) — read this first

Everything below is installed in CorelDRAW (633 files, all checked) and uploaded to GitHub (private repo
Ethan4025/DeepCarveForCorel). The version before each install is in Documents\DeepCarve\Installed backup 2026-12-09 ...
**Nothing has been tried inside CorelDRAW yet** — your test is the first real check.

## What was installed, in order
1. **Round 17 fixes** (sizing with convex/tapered sides, font drop-down, whole project + Import all faces, Engravable
   switch, bands with position + Contour, engraving in the builder's 3D view, Export 3D .glb/.usdz).
2. **Pricing window** (DeepCarve > Pricing): Colours, Finishes, Services matches; weekly read-only copy of DeepCarve's
   prices on sign-in + Sync now; the quote note with everything needed to quote. Fixed the lookup that missed Base
   Straight Side and 2" Margins (it took the first group with that name; now tries every supplier's group).
3. **Quote rules**: sandblast = family name only uses its price, otherwise square feet at $151 (min $280) sent to DeepCarve
   with a note line; Laser Etching - Custom Corner $350 when the design has an etching.
4. **Update checker**: checks on every CorelDRAW start, asks, installs after you close CorelDRAW. OFF until you make the key.
5. **Small fixes**: SEPT.; Format dates also formats Place-inscription dates; the add-on's own black-and-white picture is the
   Etching proof (it already was; wording fixed).
6. **Templates / shop library** (Library tab): its own folder (Documents\DeepCarve\Library), Save as template / emblem,
   Place, Replace emblem, Resize template, grey until a granite is picked, made-up starting folders, Monu-Cad items shop only.
7. **Emblem editor rounds 1-6** (Emblems drop-down + Emblem/Panel tabs of the DeepCarve window): Mark / Not an emblem,
   Compound / Uncompound, joined outline, paint + granite texture, Black and White paints, paint packet (sq in per colour),
   panel rebuild (sunk panel, square corners).
8. **Toolbar plan + icons** — a PLAN only, not wired in: open docs\toolbar-preview.html and docs\Toolbar-Plan.md.

## Your steps this morning
- Make the read-only update key (docs\Updates.md): GitHub > Settings > Developer settings > Fine-grained tokens, only
  repo DeepCarveForCorel-Releases, Contents: Read-only. Save it in tools\update-key.txt. Then I publish the first beta.
- On DeepCarve: the Sandblast service as a square-foot rate ($151, min $280); "Taper Sides"/"Tapered Sides" rates at 1.5x
  Straight Side (they exist but have no prices); French Curve/Gothic are priced as Half Serp by the add-on.
- Delete Test-org quote Q-2189-26-0001 (you said I can; I'll do it with you, it can't be undone).

## Questions — ANSWERED 2026-12-09 (docs\OwnerAnswers-2026-12-07.md, last section)
1. Engravable off: a face page it already has stays and stays linked. OK? — **Yes** (kept).
2. Pricing: skip the quote note when this PC can't remember the quote? (now: still sent). 12 hours wait after a failed
   price copy — OK? Base top = DeepCarve "Face" or "Flat Top"? Tablet 2" Margins: no supplier lists it on Tablet.
   — **OK** (note still sent, 12 h kept). **Base top = Flat Top** (Face only if DeepCarve has no Base Flat Top). **Tablet
   2" margin = no charge**: never sent, never held back as missing (log line only). Built.
3. Custom Corner: does it replace "Laser Etching - Corner Artwork" for a corner etching, or go on as well? (now: replaces.)
   Starburst lettering also counts in the sandblast area — OK?
   — **Yes, renamed "Custom Corner etching"**: a corner etching is now on Custom Corner etching, not Corner Artwork (Corner
   Artwork only if Custom Corner etching is Not sent); DeepCarve's old names still found. **No Starburst lettering**:
   lettering never counts as Starburst, only as sandblast. Built.
4. Templates: emblems grow only when the stone gets both wider and taller (by the smaller growth) — OK? — **OK**.
5. Emblems: "Edit Panel" is now called "Rebuild panel" — keep the new name? Paint area is an estimate (line length x width).
   — **Yes**, Rebuild panel stays; estimate OK.
6. Toolbar: 7 questions in docs\Toolbar-Plan.md. — Owner will look later.
7. Send the design-number file names when you have them. — Mostly Flexi files, owner sends them later (the shop library
   may need to import Flexi files: see the Flexi / sign files converter in Documents\Sign Files Converted).

## Assumptions to check while testing
- Stones saved before round 17 with convex/tapered sides redraw narrower (to the typed Length).
- Sandblast areas are measured as boxes around each piece of lettering/art, in inches.
- Leaf (gold/silver/copper) on lines shows as a gradient on the proof only; plots cut the line.
- Uncompound can't notice nodes that were only dragged by hand.
