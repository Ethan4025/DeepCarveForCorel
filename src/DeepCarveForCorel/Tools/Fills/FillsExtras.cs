using System;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>The two extra fill tools: the black-and-white copy of a page and tiling a sample into a shape.</summary>
    internal static class FillsExtras
    {
        /// <summary>The most copies "Tile a sample into a shape" makes before asking for a bigger sample.</summary>
        private const int MaxCopies = 2500;

        /// <summary>
        /// A black-and-white (fax / copier) version of the current page on a NEW page after it, named
        /// "Black and white": every fill that is not black becomes white. The original page is not touched.
        /// </summary>
        public static void BlackAndWhite()
        {
            ToolKit.Run("Black-and-white copy", d =>
            {
                var page = d.ActivePage;
                var copy = d.InsertPagesEx(1, false, page.Index, page.SizeWidth, page.SizeHeight);
                copy.Name = FreeName(d);
                Layer blank = null;
                foreach (Layer l in copy.Layers) if (!l.IsSpecialLayer && !l.Master) { blank = l; break; }
                int shapes = 0;
                foreach (Layer l in page.Layers)
                {
                    if (l.IsSpecialLayer || l.Master || l.Shapes.Count == 0) continue;
                    Layer target;
                    if (blank != null) { target = blank; target.Name = l.Name; blank = null; }
                    else target = copy.CreateLayer(l.Name);
                    var made = l.Shapes.All().CopyToLayer(target);
                    var locked = FillsGranite.UnlockAll(FillsActions.List(made));
                    try { foreach (var s in FillsGranite.Parts(FillsActions.List(made))) { Whiten(s); shapes++; } }
                    finally { FillsGranite.Relock(locked); }
                }
                copy.Activate();
                Log.Write("tools: black-and-white copy, " + shapes + " shapes");
            });
        }

        // black stays black, every other fill becomes white; the copy forgets its granite (it must never come back here)
        private static void Whiten(Shape s)
        {
            try { FillsGranite.WriteTag(s, null); } catch { }
            try
            {
                if (!s.CanHaveFill || s.Fill.Type == cdrFillType.cdrNoFill || IsBlack(s)) return;
                s.Fill.ApplyUniformFill(ToolKit.Gray(0));
            }
            catch (Exception ex) { Log.Write("tools: black-and-white skipped a shape: " + ex.Message); }
        }

        private static bool IsBlack(Shape s)
        {
            if (ToolKit.GrayK(s) == 100) return true;
            try
            {
                if (s.Fill.Type != cdrFillType.cdrUniformFill) return false;
                var c = s.Fill.UniformColor;
                if (string.Equals(c.Name, "Black", StringComparison.OrdinalIgnoreCase)) return true;
                return c.Type == cdrColorType.cdrColorRGB && c.RGBRed == 0 && c.RGBGreen == 0 && c.RGBBlue == 0;
            }
            catch { return false; }
        }

        private static string FreeName(Document d)
        {
            var name = FillsGranite.CopyPageName;
            for (int i = 2; Exists(d, name); i++) name = FillsGranite.CopyPageName + " " + i;
            return name;
        }

        private static bool Exists(Document d, string name)
        {
            foreach (Page p in d.Pages) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// Repeats the smaller of two selected shapes (the sample) inside the bigger one (the target) as a PowerClip,
        /// starting at the target's top-left corner. The sample itself stays where it was.
        /// </summary>
        public static void TileInto()
        {
            var sel = ToolKit.Selection(2, "Select the small sample, then the shape to fill.");
            if (sel.Count != 2) throw new ToolStop("Select exactly two shapes: the small sample and the shape to fill.");
            Shape a = sel[1], b = sel[2];
            var plan = ToolKit.Look(d =>
            {
                Box(a, out var ax, out var ay, out var aw, out var ah);
                Box(b, out var bx, out var by, out var bw, out var bh);
                bool aIsTile = aw * ah <= bw * bh;
                var tile = aIsTile ? a : b;
                var target = aIsTile ? b : a;
                Box(tile, out var tx, out var ty, out var tw, out var th);
                Box(target, out var gx, out var gy, out var gw, out var gh);
                if (tw <= 0.001 || th <= 0.001) throw new ToolStop("The sample has no size.");
                if (target.Type == cdrShapeType.cdrGroupShape)
                    throw new ToolStop("The shape to fill is a group. Combine or ungroup it first: a group can't hold a PowerClip.");
                int cols = (int)Math.Ceiling(gw / tw - 1e-9), rows = (int)Math.Ceiling(gh / th - 1e-9);
                if ((long)cols * rows > MaxCopies)
                    throw new ToolStop("The sample is too small for that shape (" + ((long)cols * rows) + " copies). Use a bigger sample.");
                return new { tile, target, cols, rows, tw, th, dx = gx - tx, dy = (gy + gh) - (ty + th) };
            });
            ToolKit.Run("Tile a sample into a shape", d =>
            {
                var copies = ToolKit.App.CreateShapeRange();
                for (int r = 0; r < plan.rows; r++)
                    for (int c = 0; c < plan.cols; c++)
                        copies.Add(plan.tile.Duplicate(plan.dx + c * plan.tw, plan.dy - r * plan.th));
                var group = copies.Count == 1 ? copies[1] : copies.Group();
                group.AddToPowerClip(plan.target, cdrTriState.cdrFalse);
                Log.Write("tools: tiled a sample " + plan.cols + " x " + plan.rows);
            });
        }

        private static void Box(Shape s, out double x, out double y, out double w, out double h)
        {
            s.GetBoundingBox(out x, out y, out w, out h);
        }
    }
}
