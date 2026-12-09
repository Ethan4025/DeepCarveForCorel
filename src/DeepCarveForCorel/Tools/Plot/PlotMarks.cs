using System;
using System.Collections.Generic;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The plot marks drawn around the selection: alignment ticks, a box and marks around a line of lettering,
    /// corner brackets, and the cutting outline. The selected artwork is never deleted: marks are
    /// added beside it.
    /// </summary>
    internal static class PlotMarks
    {
        private static double Outline => ToolSettings.Number("plot.outline");
        private static double MarkLength => ToolSettings.Number("plot.mark-length");
        private static double MarkGap => ToolSettings.Number("plot.mark-gap");

        // the layer new marks go on: the selection's own layer
        private static Layer LayerOf(ShapeRange sel)
        {
            try { return sel[1].Layer; } catch { return ToolKit.Doc.ActiveLayer; }
        }

        /// <summary>Four red ticks around the selection, grouped with it so they move together.</summary>
        public static void Alignment()
        {
            var sel = ToolKit.Selection(1, "Select the artwork to mark first.");
            ToolKit.Run("Alignment marks", doc =>
            {
                var marks = PlotDraw.Ticks(LayerOf(sel), PlotBox.Of(sel), MarkGap, MarkLength, PlotDraw.Red, Outline);
                var all = new List<Shape>();
                foreach (Shape s in sel) all.Add(s);
                all.AddRange(marks);
                if (PlotDraw.Group(all) == null) PlotDraw.Group(marks);
            });
        }

        /// <summary>Four corner brackets around the selection (the selection stays as it is).</summary>
        public static void Corners()
        {
            var sel = ToolKit.Selection(1, "Select the artwork to put corner brackets around first.");
            ToolKit.Run("Corner brackets", doc =>
                PlotDraw.Group(PlotDraw.Corners(doc, LayerOf(sel), PlotBox.Of(sel), MarkGap, MarkLength, PlotDraw.Black, Outline)));
        }

        /// <summary>A thin black outline and no fill on the selection (inside groups too; pictures are skipped).</summary>
        public static int CuttingOutline()
        {
            var sel = ToolKit.Selection(1, "Select the shapes to outline for cutting first.");
            return ToolKit.Run("Cutting outline", doc =>
            {
                int n = 0;
                foreach (var s in PlotDraw.Deep(sel))
                {
                    if (s.Type == cdrShapeType.cdrGroupShape || PlotDraw.IsPicture(s)) continue;
                    try { PlotDraw.Pen(s, PlotDraw.Black, Outline); n++; } catch (Exception ex) { Log.Write("tools: cutting outline skipped: " + ex.Message); }
                }
                return n;
            });
        }
    }
}
