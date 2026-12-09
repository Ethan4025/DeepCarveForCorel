using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>Small helpers the Arrange and Macros tools share: boxes, ranges, layers in stacking order, dates.</summary>
    internal static class ArrangeShapes
    {
        /// <summary>A shape's bounding box (left, bottom, width, height) in the drawing's current units.</summary>
        internal static void Box(Shape s, out double x, out double y, out double w, out double h)
            => s.GetBoundingBox(out x, out y, out w, out h, false);

        /// <summary>The middle of a shape's bounding box, left to right.</summary>
        internal static double CenterX(Shape s)
        {
            Box(s, out var x, out _, out var w, out _);
            return x + w / 2;
        }

        /// <summary>A range of these shapes (there must be at least one).</summary>
        internal static ShapeRange Range(Document d, IList<Shape> shapes)
        {
            var arr = shapes.Cast<object>().ToArray();
            return d.CreateShapeRangeFromArray(ref arr);
        }

        /// <summary>A shape range as a list (so the shapes can be changed while going through them).</summary>
        internal static List<Shape> List(ShapeRange r)
        {
            var list = new List<Shape>();
            if (r == null) return list;
            foreach (Shape s in r) list.Add(s);
            return list;
        }

        /// <summary>A layer that holds artwork: not the desktop, guides or grid layer, and not a master layer.</summary>
        internal static bool IsNormal(Layer l)
        {
            try { return !l.IsSpecialLayer && !l.Master; } catch { return false; }
        }

        /// <summary>
        /// The page's artwork layers from the bottom one up. Walks Bottom → Above (CorelDRAW's stacking);
        /// if that walk does not find every layer, the collection's own order is used instead.
        /// </summary>
        internal static List<Layer> LayersBottomUp(Page p)
        {
            var listed = new List<Layer>();
            foreach (Layer l in p.Layers) if (IsNormal(l)) listed.Add(l);
            var walked = new List<Layer>();
            try
            {
                var l = p.Layers.Bottom;
                for (int guard = 0; l != null && guard < 10000; guard++)
                {
                    if (IsNormal(l)) walked.Add(l);
                    l = l.Above;
                }
            }
            catch { walked.Clear(); }
            if (walked.Count == listed.Count) return walked;
            Log.Write("tools: layer order walk found " + walked.Count + " of " + listed.Count + " layers; using the list order");
            listed.Reverse();                                   // the collection lists the top layer first
            return listed;
        }

        /// <summary>A layer's top-level shapes from the back one to the front one.</summary>
        internal static List<Shape> BackToFront(Layer l)
        {
            var list = new List<Shape>();
            foreach (Shape s in l.Shapes) list.Add(s);       // Shapes[1] is the front-most
            list.Reverse();
            return list;
        }

        /// <summary>Today as pages are named: 2026-12-03.</summary>
        internal static string Today => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary><paramref name="name"/>, or "name (2)"... when a layer of the page already has it.</summary>
        internal static string FreeLayerName(Page p, string name)
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Layer l in p.AllLayers) { try { taken.Add(l.Name ?? ""); } catch { } }
            var n = name;
            for (int i = 2; taken.Contains(n); i++) n = name + " (" + i + ")";
            return n;
        }
    }
}
