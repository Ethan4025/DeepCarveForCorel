using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Scaling artwork by a measuring line: the user draws a straight line across something whose real
    /// size is known (or across a stroke), selects it with the artwork, and the tool scales both so the
    /// line has the right length. Units are inches only while the tool runs (ToolKit.Run puts them back).
    /// </summary>
    internal static class ArrangeSize
    {
        internal const string LengthKey = "arrange.line-length";
        private const string DeleteKey = "arrange.true-size.delete-line";
        private const string NeedBoth = "Select the measuring line and the artwork first.";

        /// <summary>True size from a line: asks the real length, can straighten the line and delete it.</summary>
        internal static void TrueSize()
        {
            var sel = ToolKit.Selection(2, NeedBoth);
            var line = FindLine(sel);
            double length = 0, angle = 0;
            ToolKit.Look(d => { Measure(line, out length, out angle); return 0; });
            if (length < 1e-6) throw new ToolStop("The measuring line has no length. Draw it across the dimension you know.");

            var r = ToolDialogs.Form("True size from a line",
                "The line is " + ToolDialogs.Num(length) + " in now. How long should it be?",
                new FormField { Key = "len", Label = "Real length", Kind = "length", Value = Math.Round(length, 3), Min = 0.001, Max = 10000 },
                new FormField { Key = "straight", Label = "Straighten the line", Kind = "choice", Options = new[] { "No", "Horizontal", "Vertical" },
                                Value = SuggestStraighten(angle), Help = "Turns the line and the artwork together so the line lies level or upright." },
                new FormField { Key = "delete", Label = "Delete the line afterwards", Kind = "check", Value = ToolSettings.Flag(DeleteKey, false) });
            if (r == null) return;
            var target = (double)r["len"];
            var straighten = (int)r["straight"];
            var delete = (bool)r["delete"];
            ToolSettings.SetFlag(DeleteKey, delete);

            ToolKit.Run("True size", d =>
            {
                if (straighten != 0) Straighten(sel, line, straighten == 1);
                ScaleTo(sel, line, target);
                if (delete) line.Delete();
            });
            Log.Write("tools: true size, line " + ToolDialogs.Num(length) + " in -> " + ToolDialogs.Num(target) + " in");
        }

        /// <summary>Scale so the line is the preset length (0.09 in). Ctrl: change the preset first.</summary>
        internal static void LineTo(ToolArgs a)
        {
            var target = ToolSettings.Number(LengthKey);
            if (a.Ctrl)
            {
                var v = ToolDialogs.AskNumber("Line length", "Scale the artwork so the selected line is this long:", target, "in", 0.001, 100);
                if (v == null) return;
                target = v.Value;
                ToolSettings.SetNumber(LengthKey, target);
            }
            var sel = ToolKit.Selection(2, NeedBoth);
            var line = FindLine(sel);
            ToolKit.Run("Scale to the line", d => ScaleTo(sel, line, target));
            Log.Write("tools: scaled to a " + ToolDialogs.Num(target) + " in line");
        }

        // The measuring line among the selected objects: an open, single-path curve (2 nodes preferred).
        private static Shape FindLine(ShapeRange sel)
        {
            var lines = new List<Shape>();
            foreach (var s in ArrangeShapes.List(sel))
            {
                try
                {
                    if (s.Type != cdrShapeType.cdrCurveShape) continue;
                    var c = s.Curve;
                    if (c.SubPaths.Count == 1 && !c.Closed && c.Nodes.Count <= 3) lines.Add(s);
                }
                catch { }
            }
            var straight = lines.Where(s => s.Curve.Nodes.Count == 2).ToList();
            if (straight.Count > 0) lines = straight;
            if (lines.Count == 0) throw new ToolStop("No measuring line is selected. Draw a straight line across the dimension, then select it and the artwork.");
            if (lines.Count > 1) throw new ToolStop("More than one straight line is selected. Select one measuring line and the artwork.");
            return lines[0];
        }

        // length (start node to end node) and angle (degrees, 0..180) of the line, in the drawing's current units
        private static void Measure(Shape line, out double length, out double angle)
        {
            var path = line.Curve.SubPaths[1];
            double x1 = path.StartNode.PositionX, y1 = path.StartNode.PositionY;
            double x2 = path.EndNode.PositionX, y2 = path.EndNode.PositionY;
            length = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
            angle = Math.Atan2(y2 - y1, x2 - x1) * 180 / Math.PI;
            if (angle < 0) angle += 180;
            if (angle >= 180) angle -= 180;
        }

        // 1 = horizontal when the line is within 10° of level, 2 = vertical within 10° of upright, else 0
        private static int SuggestStraighten(double angle)
        {
            if (Math.Min(angle, 180 - angle) <= 10) return 1;
            if (Math.Abs(angle - 90) <= 10) return 2;
            return 0;
        }

        // turns everything about the line's middle, the smallest way, so the line is level (or upright)
        private static void Straighten(ShapeRange sel, Shape line, bool horizontal)
        {
            Measure(line, out _, out var angle);
            var turn = (horizontal ? 0 : 90) - angle;
            while (turn > 90) turn -= 180;
            while (turn <= -90) turn += 180;
            if (Math.Abs(turn) < 1e-9) return;
            var path = line.Curve.SubPaths[1];
            var cx = (path.StartNode.PositionX + path.EndNode.PositionX) / 2;
            var cy = (path.StartNode.PositionY + path.EndNode.PositionY) / 2;
            sel.RotateEx(turn, cx, cy);
        }

        // scales the whole selection (text sizes too) about its centre so the line is target long
        private static void ScaleTo(ShapeRange sel, Shape line, double target)
        {
            Measure(line, out var length, out _);
            if (length < 1e-6) throw new ToolStop("The measuring line has no length. Draw it across the dimension you know.");
            var f = target / length;
            sel.GetBoundingBox(out var x, out var y, out var w, out var h, false);
            sel.StretchEx(x + w / 2, y + h / 2, f, f, true);
        }
    }
}
