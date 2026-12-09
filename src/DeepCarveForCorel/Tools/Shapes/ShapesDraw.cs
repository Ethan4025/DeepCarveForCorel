using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>Small helpers the new shape tools share (inches; call inside <see cref="ToolKit.Run"/>).</summary>
    internal static class ShapesDraw
    {
        /// <summary>The plot tag ("omit" keeps a shape off plot pages and cut files; see PlotDraw).</summary>
        public const string PlotTag = "DeepCarvePlot";
        /// <summary>The layer for drain-hole notes, dowel marks and lettering areas: printed on proofs, never plotted.</summary>
        public const string NotesLayerName = "Setting notes";

        /// <summary>The active layer when it can be drawn on; otherwise stops the tool with a plain message.</summary>
        public static Layer Layer(Document d)
        {
            Layer l = null;
            try { l = d.ActiveLayer; } catch { }
            bool ok = false;
            try { ok = l != null && l.Editable && l.Visible && !l.IsSpecialLayer && !l.Master && !ShapesPreview.IsPreviewLayer(l); } catch { }
            if (!ok) throw new ToolStop("The active layer is locked or hidden. Pick another layer in Object Manager and try again.");
            return l;
        }

        /// <summary>True when the shape can be changed (not locked, on a layer that can be edited).</summary>
        public static bool Editable(Shape s)
        {
            try
            {
                if (s.Locked) return false;
                var l = s.Layer;
                return l == null || (l.Editable && !l.Master);
            }
            catch { return false; }
        }

        public static (double X, double Y, double W, double H) Box(Shape s)
        {
            s.GetBoundingBox(out double x, out double y, out double w, out double h);
            return (x, y, w, h);
        }

        /// <summary>
        /// Where a new item of this size goes (its bottom-left corner): to the right of the selection with its bottom on the
        /// selection's bottom, or in the middle of the page when nothing is selected.
        /// </summary>
        public static (double X, double Y) Spot(Document d, double w, double h, double gap = 6)
        {
            try
            {
                var sel = d.SelectionRange;
                if (sel != null && sel.Count > 0)
                {
                    sel.GetBoundingBox(out double x, out double y, out double sw, out double sh);
                    return (x + sw + gap, y);
                }
            }
            catch { }
            double cx = 0, cy = 0;
            try
            {
                var p = d.ActivePage;
                p.GetBoundingBox(out double px, out double py, out double pw, out double ph);
                cx = px + pw / 2; cy = py + ph / 2;
            }
            catch { }
            return (cx - w / 2, cy - h / 2);
        }

        /// <summary>The page's notes layer (made when missing, kept printable). Its shapes are also tagged "omit".</summary>
        public static Layer NotesLayer(Page page)
        {
            Layer l = null;
            try { l = page.Layers.Find(NotesLayerName); } catch { }
            if (l == null) l = page.CreateLayer(NotesLayerName);
            try { if (!l.Visible) l.Visible = true; } catch { }
            try { if (!l.Editable) l.Editable = true; } catch { }
            return l;
        }

        /// <summary>Navy, the DeepCarve color, for notes.</summary>
        public static Color Navy
        {
            get { var c = new Color(); c.RGBAssign(0x17, 0x3C, 0x79); return c; }
        }

        /// <summary>A note (plain words) on the notes layer, its left end at (x, y). Never plotted.</summary>
        public static Shape Note(Layer notes, double x, double y, string text, double heightIn = 0.3)
        {
            try
            {
                var t = notes.CreateArtisticText(x, y, text, Size: (float)Math.Max(4, heightIn * 72.0));
                t.Fill.ApplyUniformFill(Navy);
                try { t.Outline.SetNoOutline(); } catch { }
                ToolKit.SetTag(t, PlotTag, "omit");
                ToolKit.SetTag(t, Pieces.PieceTag, "0");
                return t;
            }
            catch (Exception ex) { Log.Write("shapes: a note was not written: " + ex.Message); return null; }
        }

        /// <summary>A thin navy mark (a line) on the notes layer. Never plotted.</summary>
        public static Shape Mark(Layer notes, double x1, double y1, double x2, double y2)
        {
            var s = notes.CreateLineSegment(x1, y1, x2, y2);
            s.Outline.SetProperties(0.01, Color: Navy);
            ToolKit.SetTag(s, PlotTag, "omit");
            ToolKit.SetTag(s, Pieces.PieceTag, "0");
            return s;
        }

        /// <summary>A dowel or mounting mark: a small cross in a circle at (x, y) on the notes layer.</summary>
        public static List<Shape> Dowel(Layer notes, double x, double y, double r = 0.25)
        {
            var list = new List<Shape> { Mark(notes, x - r * 1.4, y, x + r * 1.4, y), Mark(notes, x, y - r * 1.4, x, y + r * 1.4) };
            var c = notes.CreateEllipse2(x, y, r, r);
            c.Fill.ApplyNoFill();
            c.Outline.SetProperties(0.01, Color: Navy);
            ToolKit.SetTag(c, PlotTag, "omit");
            ToolKit.SetTag(c, Pieces.PieceTag, "0");
            list.Add(c);
            return list;
        }

        /// <summary>A lettering area: a navy box with its name, on the notes layer. Never plotted.</summary>
        public static List<Shape> LetteringArea(Layer notes, double x, double y, double w, double h, string name)
        {
            var list = new List<Shape>();
            if (w <= 0.05 || h <= 0.05) return list;
            var r = notes.CreateRectangle2(x, y, w, h);
            r.Fill.ApplyNoFill();
            r.Outline.SetProperties(0.015, Color: Navy);
            try { r.Name = name; } catch { }
            ToolKit.SetTag(r, PlotTag, "omit");
            ToolKit.SetTag(r, Pieces.PieceTag, "0");
            list.Add(r);
            var t = Note(notes, x + 0.15, y + h - Math.Min(0.45, h * 0.4), name, Math.Min(0.3, h * 0.25));
            if (t != null) list.Add(t);
            return list;
        }

        /// <summary>Groups the shapes (one shape is returned as it is). Null for none.</summary>
        public static Shape Group(IList<Shape> shapes, string name)
        {
            if (shapes == null || shapes.Count == 0) return null;
            Shape g;
            if (shapes.Count == 1) g = shapes[0];
            else
            {
                var r = ToolKit.App.CreateShapeRange();
                foreach (var s in shapes) r.Add(s);
                g = r.Group();
            }
            try { g.Name = name; } catch { }
            return g;
        }

        /// <summary>Makes <paramref name="s"/> a granite piece of this type (and thickness).</summary>
        public static void Piece(Shape s, string role, double thickness)
        {
            var r = PieceRoles.Find(role);
            if (r == null) { ToolKit.SetTag(s, Pieces.PieceTag, "1"); return; }
            PieceRoles.Set(s, r, thickness > 0 ? thickness : r.Thickness);
        }

        /// <summary>Selects exactly these shapes.</summary>
        public static void Select(Document d, IEnumerable<Shape> shapes)
        {
            try
            {
                d.ClearSelection();
                foreach (var s in shapes) if (s != null) s.AddToSelection();
            }
            catch { }
        }

        /// <summary>A number with up to two decimals and inch marks, e.g. 1/2" is written 0.5".</summary>
        public static string In(double v) => ToolDialogs.Num(Math.Round(v, 2)) + "\"";
    }
}
