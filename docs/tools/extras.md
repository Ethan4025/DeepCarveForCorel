# Extra tools (Extras)

Added 2026-12-03: tools the shop still missed from the old design add-on. They sit in the normal drop-downs (and the DeepCarve menu); the code is kept together in `src\DeepCarveForCorel\Tools\Extras\` (`ExtrasTools.cs`, `ExtrasEffects.cs`, `Blastable.cs` with `ProofPreflight`, `ExtrasSettings.cs`), plus `ToolPaths` in `Tools\ToolPaths.cs`, `Tools\Plot\PlotExport.cs` and `Tools\Fills\FillsAuto.cs`.

## Remove bevels (`lettering.remove-bevels`, Effects menu)

Selection, or the whole page when nothing is selected. Takes off CorelDRAW Bevel effects, the extrudes our Chisel bevel makes, and bevel parts left behind, as one undo step. Nothing to remove: it says so and makes no undo step.

## Hide effects / Show effects (`extras.effects-toggle`, Effects menu; round 2, 2026-12-06)

Replaced Remove effects (the hidden id `lines.remove-effects` was removed 2026-12-06, T1). Code: `EffectsToggle.cs`. One entry; its caption is worked out each time the drop-down opens (ToolDef.LiveCaption): "Show effects" while the active drawing has the document property `DeepCarveEffectsHidden` = 1, else "Hide effects". Since 2026-12-07 (bugs batch) it is also "Show effects" when the last look at the drawing's objects found hidden effects: `EffectsToggle.Watch` (ToolCatalog.StartHooks) looks again when a drawing is opened, or comes to the front with no look yet, deferred to CorelDRAW's idle time (no COM reads in the event callback), and keeps the answer in memory per drawing (nothing is written to the drawing, so no undo step and no "changed" mark). The last look wins over the document property (so an Undo of Hide, or deleted hidden objects, turn it back to "Hide effects"); the property is used only for a drawing never looked at. Pasting into the drawing in front (fix pass, same night): CorelDRAW's shape created / deleted events only set a flag (no COM read); the next time the caption is asked (the menu opens, the DeepCarve window or Tools docker loads captions) the drawing in front is looked at once and the other drawings' looks are forgotten (looked at again when they come to the front). Pen strokes cost nothing until the menu is opened. A click first compares the records (`DeepCarveHiddenEffects` tags on objects of any non-special layer of any page) with the objects: a hidden record whose effect is missing is still hidden (Show); a record marked showing ("on": true) whose effect is missing means an Undo of Show, or the effect was deleted by hand (the records are kept with the drawing, even days later: owner 2026-12-06, Q9 (b). The user is told "N shadows and N bevels shown earlier are gone (Undo, or deleted by hand)", counted by kind (`EffectsToggle.Gone`), and picks Leave them off, the first (navy) button, which forgets them and hides, or Put them back); a hidden record whose effect is there again means an Undo of Hide (the records are set right, nothing is hidden twice). Hidden records the caption did not know about (objects pasted from another drawing) are asked about too. After every click the document property is set again from the records (`EffectsToggle.Sync`). Why: CorelDRAW's Undo does not take back shape or document properties (SbLinks.cs note), so Show never deletes records; the next Hide replaces them.

- **Hide** (one undo step; not Optimization-fast, because CreateExtrude needs it off): every page's usable layers, inside groups and PowerClips; locked objects, and objects inside a locked group or PowerClip, are skipped and counted; effects on hidden or locked layers are counted in the note. Old records are dropped first, then each object gets a JSON tag {"v":2,"fx":[...]} with exactly what was taken off (v1 tags from before the review read the same: no "on" means hidden).
- **Covered:** drop shadow (type, opacity, feather, feather type and edge, offset, color, perspective angle and stretch, fade, merge mode); inner shadow (opacity, feather, type, edge, offset, color, merge, depth); the Chisel bevel / V sunk look, only when it is a bevel-only extrude made that way (small back, depth 1, vanishing point locked to the shape, object fill shading, no rotation): colors, bevel depth/angle/color, use-extrude-color, vanishing point (as an offset from the object's center) and the three lights; uniform see-through that is not frozen (amount, merge mode, applied to).
- **Not covered, left alone:** lenses (viewpoint and frozen contents are not readable), CorelDRAW's Bevel effect (CustomEffect exposes only EffectID), any other extrude, graded / pattern / texture and frozen see-through. Blends, contours, envelopes and text are never touched.
- **Show** (one undo step): unlocks layer, object and locked parent groups / PowerClip containers for the moment, puts each record back (CreateDropShadow, CreateInnerShadow, CreateExtrude + SetLight, ApplyUniformTransparency) and marks it "on". A hidden record whose effect is already there is dropped. A record that fails stays hidden; the note then offers Keep for next time or Forget (a second undo step "Forget hidden effects"), so the toggle can never get stuck on Show. An object counts as restored only when something was put back; "Nothing was put back" is said when everything was already showing.
- **Other tools:** Make cuttable forgets the records of the shapes it makes cuttable (and of its results), Remove bevels forgets hidden Chisel bevel records in its scope (`EffectsToggle.Forget`, then `Sync`), so Show effects never puts effects back on cut-ready pieces or bevels the user removed.
- Saved in the .cdr (object and document properties), so it survives closing and opening the drawing.

## Make cuttable flattening (`ExtrasEffects.FlattenForCut`)

What Remove effects did, now the first step of Plot > Make cuttable (`lines.vectorize`) when the selection has effects (`CutEffects` > 0): lenses, shadows, extrudes and custom effects cleared, transparency removed, blends and contours made plain shapes, envelopes, distortions and perspective kept as curves. Text stays text. It runs inside Make cuttable's undo step; the note lists what was taken off. Each effect is counted once (blend/contour by its group's StaticID, others by shape and type). Make cuttable never used Remove effects before round 2.

## Check for blastable lines (`lines.blast-check`, Lines > Check)

Looks at the dark artwork and lettering in the selection or on the page. Shift: every color.

- **Measuring:** each filled piece is shrunk by half the minimum and grown back; what does not come back is narrower than the minimum. Lighter shapes lying on a black piece are taken out first (the ring of an O is measured). Corner slivers, hairline outlines (0.005 in or less), the "Notes" layer, non-printing layers and the stone preview layer are ignored. Filled shapes that are not dark are skipped completely (outlines included) unless Shift is held.
- **Minimum:** `lines.blast-min`, default 0.08 in; Ctrl changes it. Until set it follows `lines.stencil` (`Blastable.Min()`), so the two stay matched.
- **Marks:** thin parts filled red and circled, thin outlines orange, on a non-printing layer "Thin lines" (`Blastable.ThinLayer`, never plotted). A page check starts the layer fresh; a selection check only removes marks whose center is inside the selection's box. The artwork is never changed. Sharp points under about 37 degrees are marked too (their tips are really thinner); the report says "thin parts or sharp points" and points to Lines > Contour (with a plain number) or Match stencil stroke width (Blastable.cs, the closing message).
- **Pre-check:** `ProofPreflight.Check(ShapeRange, bool forPlot)` returns plain sentences (thin parts, thin outlines, and with forPlot the open shapes); it never changes the drawing. The docker's `getArtwork` runs it on the selection and the proof / plot screen shows a "Check the artwork" box with "Save proof anyway" / "Save plot file anyway".

## Zoom to the page on open

The opened drawing's own window fits its page (`FillsAuto.Opened`, before the granite question). Flag `tools.zoom-on-open`, on; Settings > Arrange.

## PDF settings (`PlotExport`)

Color and gray pictures at `plot.pdf-dpi` (200), black-and-white at `plot.pdf-mono-dpi` (600). `plot.pdf-shrink` (off) scales a temporary copy onto the page; off keeps the old behavior (the PDF page grows). `plot.pdf-ask-empty` (on) asks before exporting the whole page; with a selection only the selection is exported, at its place on a page of the drawing's size. All on the Settings page under Plot; there is no PDF settings window or Shift/Ctrl variant any more. See `plot.md`.

## Folder locations (`ToolPaths`)

`paths.deepcarve` and `paths.exports` (`paths.artwork` was removed with Open design by number and `paths.inserts` with the Vase insert, both 2026-12-05/06), each on the Settings page with the group that uses it. Order drawings follow the DeepCarve folder (`<DeepCarve folder>\Orders`). The short-lived "Folder locations…" tool (`plot.folders`) was removed in the same round. Details and the table: `plot.md`.

## Not tried in CorelDRAW yet

The shrink-and-grow measuring and curve operations on real lettering, the corner-sliver thresholds, `CustomEffect.EffectID` containing "bevel", the PDF MonoResolution and Downsample flags, and whether ActiveWindow is ready inside the DocumentOpen event.

## Added 2026-12-04

- arrange.layout-check (`LayoutCheck`, settings proofs.layout-*), help `ui/help/layout-check.md`.
- `ProofPreflight` moved to `Tools/Extras/ProofPreflight.cs`; for proofs it runs the layout check, `PanelsCheck.Messages`
  and `LetteringCheck.Check` (called directly). Plot files get the blast and open-shape checks only.
- `PieceSurvey` measures pieces for the proof info bar (W × T × H, overall rise, granite per piece).
- (Removed 2026-12-05: the tool that opened stones drawn by the old design add-on in the Shape Builder, and the old library folder setting. The granite textures are read from `Documents\DeepCarve\Granite Textures`.)
