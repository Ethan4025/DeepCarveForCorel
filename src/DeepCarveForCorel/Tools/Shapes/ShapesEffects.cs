using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>The Shapes effects: a simple 3-D look, a faded reflection, and arcs through three points.</summary>
    internal static class ShapesEffects
    {
        /// <summary>Extrudes each selected shape (and each piece inside selected groups) backwards, shaded
        /// from 30% gray to black. The shapes stay editable: Effects > Clear Extrude takes it off again.</summary>
        public static void ThreeD(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the shapes or lettering to give a 3-D look.");
            int done = 0, skipped = 0;
            ToolKit.Run("3-D look", d =>
            {
                sel.GetBoundingBox(out double x, out double y, out double w, out double h);
                double reach = Math.Max(w, h);
                // one vanishing point for the whole selection, up and to the right, so every piece recedes alike
                double vpx = x + w / 2 + reach, vpy = y + h / 2 + reach;
                foreach (var s in Leaves(sel))
                {
                    try
                    {
                        s.CreateExtrude(cdrExtrudeType.cdrExtrudeSmallBack, cdrExtrudeVPType.cdrVPLockedToPage, vpx, vpy, 8,
                                        cdrExtrudeShading.cdrExtrudeColorShading, ToolKit.Gray(30), ToolKit.Gray(100));
                        done++;
                    }
                    catch (Exception ex) { skipped++; Log.Write("tools: shapes 3-D skipped a " + s.Type + ": " + ex.Message); }
                }
            });
            if (done == 0) throw new ToolStop("None of the selected shapes can take a 3-D look (bitmaps and shapes that already have an effect cannot).");
            if (skipped > 0) ToolDialogs.Info("3-D look", "Done. " + skipped + (skipped == 1 ? " shape was" : " shapes were") + " left as they were (bitmaps and shapes that already have an effect cannot take it).");
        }

        /// <summary>A mirrored copy of the selection just below it, fading out downwards. The original is not changed.</summary>
        public static void Reflection(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the artwork to reflect.");
            foreach (Shape s in sel)
                if (s.Locked) throw new ToolStop("Part of the selection is locked. Unlock it, then try again.");
            double strength = ToolSettings.Number("shapes.reflection-opacity");
            if (a.Ctrl)
            {
                var v = ToolDialogs.AskNumber("Reflection", "How strong the reflection is at the top (it fades to nothing at the bottom).",
                                              strength, "%", 1, 100);
                if (v == null) return;
                strength = v.Value;                         // the typed value is used now, even when the shop file has its own
                ToolSettings.RememberNumber("shapes.reflection-opacity", strength);   // this PC only
            }
            int opacity = (int)Math.Round(Math.Max(1, Math.Min(100, strength)));
            ToolKit.Run("Reflection", d =>
            {
                var bottom = sel.BottomY;
                var copy = sel.Duplicate(0, 0);
                Shape r;
                try
                {
                    r = copy.Count > 1 ? copy.Group() : copy[1];
                    r.Flip(cdrFlipAxes.cdrFlipVertical);
                    r.Move(0, bottom - r.TopY);
                    r.Name = "Reflection";
                }
                catch
                {
                    try { copy.Delete(); } catch { }                      // never leave a stray copy over the artwork
                    throw;
                }
                Fade(r, opacity);
                try { d.ClearSelection(); r.CreateSelection(); } catch { }
            });
        }

        // transparent at the bottom, (100 - opacity)% transparent at the top
        private static void Fade(Shape r, int opacity)
        {
            try { r.Transparency.ApplyFountainTransparency(100, 100 - opacity, cdrFountainFillType.cdrLinearFountainFill, 90); return; }
            catch (Exception ex) { Log.Write("tools: shapes reflection fades piece by piece: " + ex.Message); }
            foreach (var s in Leaves(r))
            {
                try { s.Transparency.ApplyFountainTransparency(100, 100 - opacity, cdrFountainFillType.cdrLinearFountainFill, 90); }
                catch (Exception ex) { Log.Write("tools: shapes reflection piece not faded: " + ex.Message); }
            }
        }

        /// <summary>
        /// Click three points on the page; draws a circular arc that starts at the first, passes through the
        /// second and ends at the third, with a small cross on its centre (Shift: a big one; Ctrl: none).
        /// Esc, or 30 seconds without a click, stops quietly.
        /// </summary>
        public static void ArcByClicks(ToolArgs a)
        {
            _ = ToolKit.Doc;                                             // stops with a note when no drawing is open
            var pts = ToolKit.Look(d =>
            {
                var list = new List<(double X, double Y)>();
                for (int i = 0; i < 3; i++)
                {
                    if (d.GetUserClick(out double x, out double y, out int _, 30, true, cdrCursorShape.cdrCursorSmallcrosshair) != 0) return null;
                    list.Add((x, y));
                }
                return list;
            });
            if (pts == null) return;
            DrawArc("Three click arc", pts[0], pts[1], pts[2], a.Ctrl ? 0 : a.Shift ? 2 : 0.25);
        }

        /// <summary>Draws an arc through the centres of three selected circles (the two farthest apart are its ends).</summary>
        public static void ArcByCircles(ToolArgs a)
        {
            var sel = ToolKit.Selection(3, "Select the three circles the arc goes through.");
            if (sel.Count != 3) throw new ToolStop("Select exactly three circles (" + sel.Count + " objects are selected).");
            var c = ToolKit.Look(d => sel.Shapes.Cast<Shape>().Select(s => (X: s.CenterX, Y: s.CenterY)).ToList());
            // the ends are the pair farthest apart; the third centre is the point the arc passes through
            int mid = Enumerable.Range(0, 3).OrderBy(i =>
            {
                var p = c[(i + 1) % 3]; var q = c[(i + 2) % 3];
                return -ShapesPath.Dist(p.X, p.Y, q.X, q.Y);
            }).First();
            var start = c[(mid + 1) % 3]; var end = c[(mid + 2) % 3];
            if (start.X > end.X) (start, end) = (end, start);
            DrawArc("Three circle arc", start, c[mid], end, 0);
        }

        // the arc (and a cross of this size on its centre, 0 = none) on the active layer, as one undo step
        private static void DrawArc(string undo, (double X, double Y) p1, (double X, double Y) p2, (double X, double Y) p3, double marker)
        {
            if (ShapesPath.Dist(p1.X, p1.Y, p3.X, p3.Y) < 1e-6) throw new ToolStop("The first and last points are the same: there is no arc to draw.");
            ToolKit.Run(undo, d =>
            {
                var layer = d.ActiveLayer;
                if (layer == null || !layer.Editable || ShapesPreview.IsPreviewLayer(layer))
                    throw new ToolStop("The active layer is locked. Pick another layer in Object Manager and try again.");
                var arc = layer.CreateCurve(new ShapesPath().MoveTo(p1.X, p1.Y).ArcThrough(p2.X, p2.Y, p3.X, p3.Y).ToCurve(d));
                arc.Name = "Arc";
                d.ClearSelection();
                arc.AddToSelection();
                if (marker > 0 && ShapesPath.Circle(p1.X, p1.Y, p2.X, p2.Y, p3.X, p3.Y, out var cx, out var cy, out _))
                {
                    double m = marker / 2;
                    var cross = new ShapesPath().MoveTo(cx - m, cy).LineTo(cx + m, cy).MoveTo(cx, cy - m).LineTo(cx, cy + m);
                    var mark = layer.CreateCurve(cross.ToCurve(d));
                    mark.Name = "Arc center";
                    mark.AddToSelection();
                }
            });
        }

        /// <summary>The shapes themselves, with groups opened up to the pieces inside.</summary>
        private static IEnumerable<Shape> Leaves(ShapeRange r)
        {
            foreach (Shape s in r) foreach (var leaf in Leaves(s)) yield return leaf;
        }

        private static IEnumerable<Shape> Leaves(Shape s)
        {
            if (s.Type != cdrShapeType.cdrGroupShape) { yield return s; yield break; }
            foreach (Shape child in s.Shapes) foreach (var leaf in Leaves(child)) yield return leaf;
        }
    }
}
