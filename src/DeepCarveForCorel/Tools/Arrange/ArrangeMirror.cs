using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Mirror copy and Reverse the layout: flips left to right but keeps lettering readable. Text is moved
    /// to its mirrored place, not flipped; text inside a group is flipped back after the group is flipped.
    /// </summary>
    internal static class ArrangeMirror
    {
        /// <summary>
        /// Copies the selection and flips the copy across the centre of the largest object behind it
        /// (with Ctrl: the object the user clicks). The copies are left selected.
        /// </summary>
        internal static void MirrorCopy(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the objects to mirror first.");
            double? axis = a.Ctrl ? ClickedAxis(sel) : BehindAxis(sel);
            if (axis == null) return;                           // the click was cancelled
            ToolKit.Run("Mirror copy", d =>
            {
                var copies = sel.Duplicate(0, 0);
                Flip(copies, axis.Value);
                copies.CreateSelection();
            });
        }

        /// <summary>Flips the selection left to right across its own centre, text kept readable.</summary>
        internal static void Reverse()
        {
            var sel = ToolKit.Selection(1, "Select the layout to reverse first.");
            ToolKit.Run("Reverse the layout", d =>
            {
                sel.GetBoundingBox(out var x, out _, out var w, out _, false);
                Flip(sel, x + w / 2);
            });
        }

        /// <summary>Mirrors each shape across the upright line at <paramref name="axisX"/>, text kept readable.</summary>
        internal static void Flip(ShapeRange r, double axisX)
        {
            foreach (var s in ArrangeShapes.List(r))
            {
                var dx = 2 * (axisX - ArrangeShapes.CenterX(s));
                if (ToolKit.IsText(s)) { s.Move(dx, 0); continue; }
                s.Flip(cdrFlipAxes.cdrFlipHorizontal);          // about its own centre
                s.Move(dx, 0);
                foreach (var t in TextInside(s)) t.Flip(cdrFlipAxes.cdrFlipHorizontal);   // readable again, still in its mirrored place
            }
        }

        private static List<Shape> TextInside(Shape s)
        {
            try
            {
                if (s.Type != cdrShapeType.cdrGroupShape) return new List<Shape>();
                return ArrangeShapes.List(s.Shapes.FindShapes(Type: cdrShapeType.cdrTextShape));
            }
            catch { return new List<Shape>(); }
        }

        // The centre of the largest object behind the selection (it overlaps the selection's box).
        private static double? BehindAxis(ShapeRange sel)
        {
            return ToolKit.Look<double?>(d =>
            {
                sel.GetBoundingBox(out var x, out var y, out var w, out var h, false);
                Shape best = null;
                double bestArea = 0;
                foreach (var s in Others(d.ActivePage, sel))
                {
                    ArrangeShapes.Box(s, out var sx, out var sy, out var sw, out var sh);
                    bool overlaps = sx < x + w && sx + sw > x && sy < y + h && sy + sh > y;
                    if (overlaps && sw * sh > bestArea) { best = s; bestArea = sw * sh; }
                }
                if (best == null)
                    throw new ToolStop("Nothing is behind the selection to mirror on. Hold Ctrl and click the object to mirror on.");
                return ArrangeShapes.CenterX(best);
            });
        }

        // Ctrl: the user clicks the object to mirror on (before any change, so the screen is live).
        private static double? ClickedAxis(ShapeRange sel)
        {
            return ToolKit.Look<double?>(d =>
            {
                if (d.GetUserClick(out var x, out var y, out _, 30, true, cdrCursorShape.cdrCursorPick) != 0) return null;
                var page = d.ActivePage;
                Shape hit = null;
                try { hit = Top(page.FindShapeAtPoint(x, y, true)); } catch { }
                if (hit == null || sel.Exists(hit))
                    hit = Others(page, sel).Where(s => Contains(s, x, y)).OrderByDescending(Area).FirstOrDefault();
                if (hit == null) throw new ToolStop("There is no object there to mirror on. Hold Ctrl and click inside the object.");
                return ArrangeShapes.CenterX(hit);
            });
        }

        // the top-level shapes of the page's visible artwork layers that are not selected
        private static IEnumerable<Shape> Others(Page page, ShapeRange sel)
        {
            foreach (var l in ArrangeShapes.LayersBottomUp(page))
            {
                bool visible;
                try { visible = l.Visible; } catch { visible = true; }
                if (!visible) continue;
                foreach (Shape s in l.Shapes)
                    if (!sel.Exists(s)) yield return s;
            }
        }

        private static Shape Top(Shape s)
        {
            for (int guard = 0; s != null && guard < 100; guard++)
            {
                Shape up = null;
                try { up = s.ParentGroup; } catch { }
                if (up == null) return s;
                s = up;
            }
            return s;
        }

        private static bool Contains(Shape s, double px, double py)
        {
            ArrangeShapes.Box(s, out var x, out var y, out var w, out var h);
            return px >= x && px <= x + w && py >= y && py <= y + h;
        }

        private static double Area(Shape s)
        {
            ArrangeShapes.Box(s, out _, out _, out var w, out var h);
            return w * h;
        }
    }
}
