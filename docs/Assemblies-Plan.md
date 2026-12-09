# Assemblies plan: a tablet or slant on a base (2026-12-08)

Owner: "build assemblies in the 3D builder and show the assemblies on the artboard, meaning being able to put a tablet
or slant on top of a base." Agreed order: fix face linking and the unfolded layout first, build assemblies next.
Default placement (owner): the top piece sits **centered front-to-back** on the base, changeable per assembly.

## What already exists
- **3D Proof** already stacks separate Shape Builder stones in the drawing: bases at the bottom, dies (tablet, slant,
  bevel...) on top, centered both ways; ledgers and benches 12" to the right. The rule is fixed: you cannot pick which
  base, an offset or a setback (Proof3DStone.cs, ui\proof3d\p3-stack.js).
- **3D Proof** also puts each face page's design on the 3D stone (as pictures), after Load Again. Left out today: edge /
  chamfer strips and rock pitch faces. The Shape Builder's own 3D view shows granite only, no designs.
- **The add-on's drawing code** already draws several parts of one stone at their positions (front view and end view)
  and links faces per part (part ids such as base, die). Only the built-in Columbarium uses this today.
- **Shape Builder** makes one piece per item type. There is no "put this on that" yet.

## The plan
1. **Shape Builder: an Assembly.** A new "Add piece" step in the builder: the first piece (for example the tablet), then
   "Add a base under it" (or "Put a piece on top"). Each piece keeps its own item type, granite, finish and sizes.
   - Placement per piece on top: left-right offset (default 0, centered) and setback from the base's front edge
     (default centered front-to-back). Typed in inches, shown live in 3D.
   - Part ids: `base`, `die` (or `tablet` / `slant`), `cap`; they stay fixed so face links survive changes.
2. **3D:** the builder's own 3D view shows the whole assembly (it can already draw parts at positions).
3. **Artboard:** Put in CorelDRAW draws the assembly as it stands: the die on top of the base in the front view, the end
   view showing the setback. One stone id for the assembly, one part per piece.
4. **Face pages and the unfolded box:** each piece gets its own face pages and its own net on the main page; the die's
   front is the primary face of the assembly.
5. **3D Proof:** reads the placement from the stone instead of the fixed rule (separate stones keep the old rule).
6. **Quote:** one DeepCarve line per piece (die line, base line), as today for separate stones; services and finishing
   stay on each piece's own line.

## Questions for later (not needed for the linking fix)
1. Can an assembly have two dies on one base (side by side)? Or one die only?
2. Should a sub-base (base under the base) be allowed?
3. Should the base polish margin (the strip around the die on top of the base) come out of the setback automatically?
4. For a slant on a base: centered too, or flush to the back by default?

## Built in round 14 (owner, 2026-12-08; code only, not yet tried in CorelDRAW)
- An assembly is ONE stone (one stone id) with N pieces: any number of dies on a base, a base on a sub-base (questions
  1 and 2 above: yes). It makes one DeepCarve quote with one line per piece, each in its own item type.
- The contract between the page and the add-on: docs\ShapeBuilder_Bridge.md section 12 (A1-A5). A stone with no
  `stack` key behaves exactly as before.
- Add-on side (SbDraw, SbQuote, SbSiteBook, SbArt, SbOrderChange): each part tagged with its own item type, piece,
  piece role, primary and position; the die is the main part; each piece's finish grid and totals on its own main part;
  part matching by part id; sub-base piece type; one quote line per piece with its own brackets, weight formula,
  finishing, services and sandblast rules; a revision that adds or removes a piece is refused (lines are not added to
  a quote from here).
- 3D Proof side: docs\Proof3D.md, "Round 14".
- Still open (docs\Later.md, "Assemblies"): the setback measured from the front or the back; designs on rounded edges;
  adding lines to an existing quote; separate stones as an option.
