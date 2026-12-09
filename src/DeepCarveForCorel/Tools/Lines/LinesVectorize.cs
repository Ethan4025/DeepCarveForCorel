using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using static DeepCarve.Corel.Tools.LinesGeometry;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// "Make cuttable": a bitmap, artistic media strokes and thick outlines become solid vector
    /// shapes a cutter can follow. Steps: effects flattened (since toolbar round 2: what Remove effects did, text kept),
    /// line-art trace of bitmaps, release artistic media, thick outlines to shapes, weld everything, remove the tiny bits,
    /// reduce nodes, shop grayscale.
    /// </summary>
    internal static class LinesVectorize
    {
        private const string Title = "Make cuttable";

        private enum Kind { Bitmap, Media, Thick, Filled, Thin, Text, PowerClip }

        internal static void Run(ToolArgs a)
        {
            bool keepBitmap = a.Ctrl;
            double min = ToolSettings.Number("lines.vectorize-min");
            double cleanup = ToolSettings.Number("lines.cleanup");
            double tol = ToolSettings.Number("lines.reduce");
            var sel = ToolKit.Selection(1, "Select the picture or artwork to make cuttable first.");
            var nothingMsg = "Nothing to vectorize: select a picture, artistic media strokes, or lines with an outline of " + LinesTools.In(min) + " or more.";

            // Effects on the selection (shadows, bevels, lenses, see-through, blends, contours, envelopes) are flattened
            // first, in the same undo step: what Remove effects did before toolbar round 2 (text stays text, as always here)
            int effects = ToolKit.Look(d => ExtrasEffects.CutEffects(sel));
            List<(Shape shape, Kind kind)> plan = null;
            if (effects == 0)
            {
                plan = ToolKit.Look(d => Leaves(sel).Select(s => (shape: s, kind: KindOf(s, min))).ToList());
                if (!Vectorizable(plan)) throw new ToolStop(nothingMsg);
            }

            int thin = 0, text = 0, clips = 0, forgot = 0;
            int small = 0, before = 0, after = 0;
            string flattened = null;
            GrayResult res = null;
            ToolKit.Run(Title, d =>
            {
                if (effects > 0)
                {
                    flattened = ExtrasEffects.FlattenForCut(sel);
                    // separating a blend or contour can change what is selected: the selection as it is now
                    ShapeRange now = null;
                    try { now = d.SelectionRange; } catch { }
                    var from = now != null && now.Count > 0 ? now : sel;
                    plan = Leaves(from).Where(Alive).Select(s => (shape: s, kind: KindOf(s, min))).ToList();
                    if (!Vectorizable(plan)) return;
                }
                thin = plan.Count(p => p.kind == Kind.Thin); text = plan.Count(p => p.kind == Kind.Text); clips = plan.Count(p => p.kind == Kind.PowerClip);
                // effects hidden by Hide effects on the shapes made cuttable are dropped with them (review 2026-12-06), so a
                // later Show effects does not put shadows or bevels back on cut-ready pieces; shapes left as they were keep theirs
                forgot = EffectsToggle.Forget(plan.Where(p => p.kind != Kind.Thin && p.kind != Kind.Text && p.kind != Kind.PowerClip).Select(p => p.shape), walk: false);
                var parts = new List<Shape>();
                foreach (var (s, kind) in plan)
                {
                    switch (kind)
                    {
                        case Kind.Bitmap: parts.AddRange(Trace(s, keepBitmap)); break;
                        case Kind.Media: parts.AddRange(Leaves(Range(ReleaseMedia(s)))); break;
                        case Kind.Thick: parts.AddRange(OutlineToParts(s)); break;
                        case Kind.Filled: parts.Add(s); break;
                    }
                }

                var pieces = new List<Shape>();
                foreach (var w in Weld(parts.Where(ToCurves).ToList())) pieces.AddRange(Break(w));

                foreach (var p in pieces.ToList())
                {
                    var b = BoxOf(p);
                    if (b.W < cleanup && b.H < cleanup) { p.Delete(); pieces.Remove(p); small++; }
                }
                foreach (var p in pieces)
                {
                    before += p.Curve.Nodes.Count;
                    after += LinesTools.ReduceNodes(p, tol);
                }
                res = Grayscale(pieces);
                forgot += EffectsToggle.Forget(res.Shapes, walk: false);
                if (forgot > 0 || ToolKit.GetDocTag(d, EffectsToggle.DocTag) != null) EffectsToggle.Sync(d);
                if (res.Shapes.Count > 0) Range(res.Shapes).CreateSelection();
            }, fast: effects == 0);   // taking effects off (CorelDRAW's extrudes and blends) needs the screen updates on
            if (res == null)
            {
                // only effects were taken off: nothing else in the selection needed making cuttable
                Log.Write("tools: lines.vectorize effects only: " + flattened);
                ToolDialogs.Info(Title, (flattened ?? "") + "\n\n" + nothingMsg);
                return;
            }
            Log.Write("tools: lines.vectorize pieces " + res.Pieces + ", counters " + res.Counters + ", small removed " + small + ", nodes " + before + " -> " + after
                      + (flattened != null ? "; " + flattened : ""));

            var notes = new List<string>();
            if (flattened != null) notes.Add(flattened);
            notes.Add("Made " + (res.Pieces + res.Counters) + " cuttable shapes" + (small > 0 ? " and removed " + small + " tiny bits under " + LinesTools.In(cleanup) : "") + ".");
            if (thin > 0) notes.Add(thin + (thin == 1 ? " line thinner than " : " lines thinner than ") + LinesTools.In(min) + (thin == 1 ? " was" : " were") + " left as " + (thin == 1 ? "it was" : "they were") + ".");
            if (text > 0) notes.Add("Text was left as text.");
            if (forgot > 0) notes.Add("Effects hidden with Hide effects on these shapes were dropped: Show effects will not put them back.");
            if (clips > 0) notes.Add(clips + (clips == 1 ? " PowerClip was" : " PowerClips were") + " left as before.");
            var gray = LinesTools.GrayNote(res);
            if (gray.Length > 0) notes.Add(gray);
            ToolDialogs.Info(Title, string.Join("\n\n", notes));
        }

        private static bool Vectorizable(List<(Shape shape, Kind kind)> plan) =>
            plan.Any(p => p.kind == Kind.Bitmap || p.kind == Kind.Media || p.kind == Kind.Thick);

        private static Kind KindOf(Shape s, double min)
        {
            if (IsBitmap(s)) return Kind.Bitmap;
            if (IsMedia(s)) return Kind.Media;
            if (ToolKit.IsText(s)) return Kind.Text;
            if (HasPowerClip(s)) return Kind.PowerClip;    // welding it would lose its contents
            if (OutlineWidth(s) >= min) return Kind.Thick;
            return HasFill(s) ? Kind.Filled : Kind.Thin;
        }

        /// <summary>A line-art trace of the bitmap: its dark areas as shapes (white areas are dropped).</summary>
        private static List<Shape> Trace(Shape bitmap, bool keepBitmap)
        {
            var ts = bitmap.Bitmap.Trace(cdrTraceType.cdrTraceLineArt, DeleteOriginalObject: !keepBitmap, RemoveBackground: true, RemoveEntireBackColor: true);
            try { ts.SetColorMode(cdrColorType.cdrColorBlackAndWhite); } catch (Exception ex) { Log.Write("tools: lines trace colour mode: " + ex.Message); }
            try { ts.RemoveOverlap = true; ts.MergeAdjacentObjects = true; } catch { }
            var traced = Leaves(ts.Finish());
            var dark = new List<Shape>();
            foreach (var p in traced)
            {
                if (IsDark(p)) dark.Add(p);
                else p.Delete();    // the white of the bitmap, not artwork
            }
            return dark;
        }

        /// <summary>A thick outline as a shape, plus the shape's own fill when it has one.</summary>
        private static List<Shape> OutlineToParts(Shape s)
        {
            var parts = new List<Shape>();
            bool filled = HasFill(s);
            var obj = s.Outline.ConvertToObject();
            if (obj != null) parts.Add(obj);
            if (Alive(s) && (obj == null || s.StaticID != obj.StaticID))
            {
                if (filled) { try { s.Outline.SetNoOutline(); } catch { } parts.Add(s); }
                else s.Delete();    // nothing left of it but an invisible path: its line is now `obj`
            }
            return parts;
        }

        /// <summary>Welds the parts into one shape. A part that can't be welded (an open line) is kept on its own.</summary>
        private static List<Shape> Weld(List<Shape> parts)
        {
            var result = new List<Shape>();
            Shape acc = null;
            foreach (var p in parts)
            {
                if (!AllClosed(p.Curve)) { result.Add(p); continue; }
                if (acc == null) { acc = p; continue; }
                try { acc = p.Weld(acc); }
                catch (Exception ex) { Log.Write("tools: lines weld failed: " + ex.Message); result.Add(p); }
            }
            if (acc != null) result.Insert(0, acc);
            return result;
        }
    }
}
