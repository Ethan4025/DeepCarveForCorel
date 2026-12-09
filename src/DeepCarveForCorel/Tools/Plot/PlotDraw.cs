using System;
using System.Collections.Generic;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>A bounding box in inches (x, y = bottom left), as CorelDRAW gives it.</summary>
    internal readonly struct PlotBox
    {
        public readonly double X, Y, W, H;
        public PlotBox(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; }
        public double Right => X + W;
        public double Top => Y + H;
        public double CX => X + W / 2;
        public double CY => Y + H / 2;
        /// <summary>The same box grown by <paramref name="d"/> on every side.</summary>
        public PlotBox Grow(double d) => new PlotBox(X - d, Y - d, W + 2 * d, H + 2 * d);
        public bool Overlaps(PlotBox o) => X <= o.Right && o.X <= Right && Y <= o.Top && o.Y <= Top;

        public static PlotBox Of(ShapeRange r) { r.GetBoundingBox(out double x, out double y, out double w, out double h); return new PlotBox(x, y, w, h); }
        public static PlotBox Of(Shape s) { s.GetBoundingBox(out double x, out double y, out double w, out double h); return new PlotBox(x, y, w, h); }
    }

    /// <summary>
    /// Drawing helpers of the Plot tools: hairlines, ticks and brackets, walking every shape inside groups and
    /// PowerClips, and the plot tags. Everything here expects the drawing in inches (inside ToolKit.Run).
    /// </summary>
    internal static class PlotDraw
    {
        /// <summary>The tag that keeps a shape off the plot page: "omit". "keep" overrides an older drawing's "PlotPage" property.</summary>
        public const string Tag = "DeepCarvePlot";

        public static Color Black => ToolKit.Gray(100);

        public static Color Red
        {
            get { var c = new Color(); c.CMYKAssign(0, 100, 100, 0); return c; }
        }

        /// <summary>A new, empty shape range.</summary>
        public static ShapeRange Range() => ToolKit.App.CreateShapeRange();

        /// <summary>No fill and a thin outline of this colour and width (what a plotter or cutter follows).</summary>
        public static void Pen(Shape s, Color color, double width)
        {
            try { if (s.CanHaveFill) s.Fill.ApplyNoFill(); } catch { }
            if (!s.CanHaveOutline) return;
            try { if (s.Outline.Type == cdrOutlineType.cdrNoOutline) s.Outline.Type = cdrOutlineType.cdrOutline; } catch { }
            s.Outline.SetProperties(Width: width, Color: color);
        }

        public static Shape Line(Layer layer, double x1, double y1, double x2, double y2, Color color, double width)
        {
            var s = layer.CreateLineSegment(x1, y1, x2, y2);
            Pen(s, color, width);
            return s;
        }

        /// <summary>An open line through the points (x1, y1, x2, y2, ...).</summary>
        public static Shape Polyline(Document doc, Layer layer, Color color, double width, params double[] xy)
        {
            var c = doc.CreateCurve();
            var path = c.CreateSubPath(xy[0], xy[1]);
            for (int i = 2; i + 1 < xy.Length; i += 2) path.AppendLineSegment(xy[i], xy[i + 1]);
            var s = layer.CreateCurve(c);
            Pen(s, color, width);
            return s;
        }

        /// <summary>Four corner brackets <paramref name="gap"/> outside the box, arms <paramref name="arm"/> long.</summary>
        public static List<Shape> Corners(Document doc, Layer layer, PlotBox b, double gap, double arm, Color color, double width)
        {
            var o = b.Grow(gap);
            arm = Math.Max(0.01, Math.Min(arm, Math.Min(o.W, o.H) / 2));
            return new List<Shape>
            {
                Polyline(doc, layer, color, width, o.X, o.Top - arm, o.X, o.Top, o.X + arm, o.Top),
                Polyline(doc, layer, color, width, o.Right - arm, o.Top, o.Right, o.Top, o.Right, o.Top - arm),
                Polyline(doc, layer, color, width, o.Right, o.Y + arm, o.Right, o.Y, o.Right - arm, o.Y),
                Polyline(doc, layer, color, width, o.X + arm, o.Y, o.X, o.Y, o.X, o.Y + arm),
            };
        }

        /// <summary>Four ticks centred on the sides of the box, starting <paramref name="gap"/> outside it.</summary>
        public static List<Shape> Ticks(Layer layer, PlotBox b, double gap, double length, Color color, double width)
        {
            return new List<Shape>
            {
                Line(layer, b.CX, b.Top + gap, b.CX, b.Top + gap + length, color, width),
                Line(layer, b.CX, b.Y - gap, b.CX, b.Y - gap - length, color, width),
                Line(layer, b.X - gap, b.CY, b.X - gap - length, b.CY, color, width),
                Line(layer, b.Right + gap, b.CY, b.Right + gap + length, b.CY, color, width),
            };
        }

        /// <summary>Groups the shapes (one group is easier to move); leaves them as they are when CorelDRAW refuses.</summary>
        public static Shape Group(IEnumerable<Shape> shapes)
        {
            var r = Range();
            foreach (var s in shapes) r.Add(s);
            if (r.Count < 2) return r.Count == 1 ? r[1] : null;
            try { return r.Group(); }
            catch (Exception ex) { Log.Write("tools: plot group not made: " + ex.Message); return null; }
        }

        /// <summary>The shape and everything inside it (group members and PowerClip contents), deepest first.</summary>
        public static List<Shape> Deep(Shape s)
        {
            var list = new List<Shape>();
            Collect(s, list);
            return list;
        }

        /// <summary>Every shape of the range, with everything inside them, deepest first.</summary>
        public static List<Shape> Deep(ShapeRange r)
        {
            var list = new List<Shape>();
            foreach (Shape s in r) Collect(s, list);
            return list;
        }

        private static void Collect(Shape s, List<Shape> list)
        {
            if (s.Type == cdrShapeType.cdrGroupShape)
                foreach (Shape c in s.Shapes) Collect(c, list);
            var clip = PowerClipOf(s);
            if (clip != null)
                foreach (Shape c in clip.Shapes) Collect(c, list);
            list.Add(s);
        }

        /// <summary>The PowerClip of a container shape, or null.</summary>
        public static PowerClip PowerClipOf(Shape s)
        {
            try { var p = s.PowerClip; return p != null && p.Shapes.Count > 0 ? p : null; } catch { return null; }
        }

        /// <summary>Photos and other pictures (they cannot be plotted or cut).</summary>
        public static bool IsPicture(Shape s)
        {
            var t = s.Type;
            return t == cdrShapeType.cdrBitmapShape || t == cdrShapeType.cdrOLEObjectShape || t == cdrShapeType.cdrEPSShape;
        }

        /// <summary>A granite (bitmap pattern or texture) fill.</summary>
        public static bool HasGranite(Shape s)
        {
            try
            {
                var t = s.Fill.Type;
                return t == cdrFillType.cdrPatternFill || t == cdrFillType.cdrTextureFill || ToolKit.GetTag(s, "DeepCarveGranite") != null;
            }
            catch { return false; }
        }

        /// <summary>True when the shape is left off the plot page and cut files: always for joint lines, the proof
        /// info bar and DeepCarve's mark layers (<see cref="AlwaysOff"/>), otherwise when tagged (ours, or
        /// an older drawing's "PlotPage" property).</summary>
        public static bool Omitted(Shape s)
        {
            if (s == null) return false;
            if (AlwaysOff(s)) return true;
            var ours = ToolKit.GetTag(s, Tag);
            if (ours == "omit") return true;
            return ours != "keep" && OlderTag(s);
        }

        /// <summary>The layers DeepCarve draws its own non-artwork on (never plotted or cut).</summary>
        public static readonly string[] NonArtLayers = { Pieces.JointLayerName, Proofs.ProofInfoBar.LayerName, Blastable.ThinLayer, LinesGeometry.OpenLayer, LinesGeometry.OverlapLayer,
                                                             ShapesDraw.NotesLayerName, ShapesBand.SectionsLayerName };

        /// <summary>True for what is never plotted or cut, whatever its tag says: joint lines, the proof info bar and
        /// shapes on the joint-lines, proof-info, thin-lines, open-shapes or overlaps layers. These are not "left off" items the person chose,
        /// so the plot panel does not list them and the plot page does not count them. Also DeepCarve's own emblem and
        /// panel helpers (<see cref="MadeOff"/>).</summary>
        public static bool AlwaysOff(Shape s)
        {
            if (s == null) return false;
            try { if (Pieces.IsJoint(s) || Proofs.ProofInfoBar.IsInfoBar(s)) return true; } catch { }
            if (MadeOff(s)) return true;
            return OnNonArtLayer(s);
        }

        /// <summary>
        /// Shapes DeepCarve itself made to stay off every cut (emblems final review, 2026-12-09): the hidden originals
        /// inside a compounded emblem piece, an "Emblem granite" shape, a gold/silver/copper leaf overlay and a sunk
        /// panel's light shadow. They carry DeepCarvePlot = "omit", but they are not something the person left off: the
        /// Plot tab must not list them with Put back (putting them back would cut the emblem twice, or cut the granite's
        /// edge), the plot page must not count them, and cut files (AI, PLT) must drop them too.
        /// </summary>
        public static bool MadeOff(Shape s)
        {
            if (s == null) return false;
            try
            {
                if (Emblems.IsOriginal(s)) return true;
                var role = ToolKit.GetTag(s, Emblems.RoleTag);
                if (role == EmblemColours.RoleGranite || role == EmblemColours.RoleLeaf) return true;
                return PanelsBuilder.IsShadow(s);
            }
            catch { return false; }
        }

        /// <summary>True when the shape sits on one of <see cref="NonArtLayers"/>.</summary>
        public static bool OnNonArtLayer(Shape s)
        {
            try
            {
                var name = s.Layer?.Name;
                if (string.IsNullOrEmpty(name)) return false;
                foreach (var n in NonArtLayers) if (string.Equals(name, n, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
            return false;
        }

        /// <summary>The "PlotPage" property older drawings may carry, made before DeepCarve (read only; we never write it).</summary>
        public static bool OlderTag(Shape s)
        {
            try
            {
                var p = s.Properties;
                for (int id = 0; id <= 3; id++)
                {
                    if (!p.Exists("PlotPage", id)) continue;
                    var v = (Convert.ToString(p["PlotPage", id]) ?? "").Trim();
                    return !(v.Length == 0 || v == "0" || v.Equals("False", StringComparison.OrdinalIgnoreCase) || v.Equals("No", StringComparison.OrdinalIgnoreCase));
                }
            }
            catch { }
            return false;
        }

        /// <summary>Removes DeepCarve's granite tag from a COPY made for the plot page.</summary>
        public static void ClearGranite(Shape s)
        {
            try { ToolKit.SetTag(s, "DeepCarveGranite", null); } catch { }
        }
    }
}
