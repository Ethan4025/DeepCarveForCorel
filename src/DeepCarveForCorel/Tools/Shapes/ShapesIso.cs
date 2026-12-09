using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// "3-D view": from the selected flat pieces (front outlines) and their thickness (the piece's thickness tag, or the
    /// value typed), draws a 3-D look of them beside the selection for the proof: the front face, and the top and side
    /// faces in a lighter and a darker shade of the piece's own granite (or gray). Isometric, or with the front kept true
    /// (oblique). Pieces drawn together keep their places (a tablet on its base stays on it, centered front to back).
    /// The view is one group, never plotted and never a piece ("DeepCarveIso" tag); drawing it again for the same pieces
    /// replaces it where it stands.
    /// </summary>
    internal static class ShapesIso
    {
        public const string Tag = "DeepCarveIso";
        internal const string ThicknessKey = "shapes.iso-thickness";
        internal const string StyleKey = "shapes.iso-style";
        private static readonly double Cos30 = Math.Cos(Math.PI / 6);

        internal sealed class Face
        {
            public List<(double X, double Y)> Points;
            /// <summary>0 front, 1 top (lighter), 2 side (darker).</summary>
            public int Shade;
            public double Key;
        }

        /// <summary>Screen position of a point of the front face (x across, z up) at depth y (back).</summary>
        internal static (double X, double Y) Project(double x, double z, double y, bool iso) =>
            iso ? ((x + y) * Cos30, z + (y - x) * 0.5) : (x + y * 0.3536, z + y * 0.3536);

        /// <summary>
        /// The faces of one extruded outline (front counterclockwise in x, z), from back to front: the swept side and top
        /// faces that can be seen, then the front.
        /// </summary>
        internal static List<Face> Faces(ShapesLine front, double y0, double thick, bool iso)
        {
            var c = front.Ccw();
            var pts = c.P;
            int n = pts.Count;
            var f = pts.Select(p => Project(p.X, p.Y, y0, iso)).ToList();
            var b0 = Project(0, 0, y0, iso); var b1 = Project(0, 0, y0 + thick, iso);
            double dx = b1.X - b0.X, dy = b1.Y - b0.Y;
            // each edge: seen or not, and whether it faces mostly up (top) or sideways
            var cls = new int[n];
            for (int i = 0; i < n; i++)
            {
                var a = f[i]; var b = f[(i + 1) % n];
                double ex = b.X - a.X, ey = b.Y - a.Y, l = Math.Sqrt(ex * ex + ey * ey);
                if (l < 1e-12) { cls[i] = -1; continue; }
                double nx = ey / l, ny = -ex / l;              // outward (right of travel on a counterclockwise outline)
                if (nx * dx + ny * dy <= 1e-9) { cls[i] = 0; continue; }
                cls[i] = ny > 0.5 ? 1 : 2;
            }
            // carry tiny edges along with their neighbour
            for (int i = 0; i < n; i++) if (cls[i] == -1) cls[i] = cls[(i - 1 + n) % n] == -1 ? 0 : cls[(i - 1 + n) % n];
            var faces = new List<Face>();
            int start = Array.FindIndex(cls, k => k == 0);
            if (start < 0) start = 0;
            int run = -1; var cur = new List<int>();
            void Flush()
            {
                if (cur.Count == 0) return;
                var front2 = new List<(double, double)>();
                foreach (var i in cur) front2.Add(f[i]);
                front2.Add(f[(cur[cur.Count - 1] + 1) % n]);
                var poly = new List<(double X, double Y)>(front2);
                for (int k = front2.Count - 1; k >= 0; k--) poly.Add((front2[k].Item1 + dx, front2[k].Item2 + dy));
                double key = cur.Average(i => pts[i].X + pts[i].Y);
                faces.Add(new Face { Points = poly, Shade = run, Key = key });
                cur.Clear();
            }
            for (int k = 0; k < n; k++)
            {
                int i = (start + k) % n;
                if (cls[i] != run) { Flush(); run = cls[i]; }
                if (cls[i] > 0) cur.Add(i);
            }
            Flush();
            faces.RemoveAll(x => x.Shade <= 0);
            faces.Sort((p, q) => p.Key.CompareTo(q.Key));
            faces.Add(new Face { Points = f, Shade = 0, Key = double.MaxValue });
            return faces;
        }

        private sealed class Src
        {
            public Shape Shape;
            public ShapesLine Line;
            public double Thick;
            public (double X, double Y, double W, double H) Box;
        }

        /// <summary>The outline of a piece: its own path, or the largest closed part of a group, or its box.</summary>
        private static ShapesLine Outline(Shape s)
        {
            var line = ShapesLine.FromShape(s);
            if (line != null && line.Closed) return line;
            try
            {
                if (s.Type == cdrShapeType.cdrGroupShape)
                {
                    ShapesLine best = null; double area = 0;
                    foreach (Shape c in s.Shapes)
                    {
                        var l = ShapesLine.FromShape(c);
                        if (l == null || !l.Closed) continue;
                        var a = Math.Abs(l.SignedArea);
                        if (a > area) { area = a; best = l; }
                    }
                    var b = ShapesDraw.Box(s);
                    // a group whose largest part covers most of it (a vase, a column's shaft is not): use that part
                    if (best != null && area >= b.W * b.H * 0.6) return best;
                    return new ShapesLine(new[] { (b.X, b.Y), (b.X + b.W, b.Y), (b.X + b.W, b.Y + b.H), (b.X, b.Y + b.H) }, true);
                }
            }
            catch { }
            return null;
        }

        /// <summary>"3-D view…": draws the 3-D look of the selected pieces beside them.</summary>
        internal static void Tool(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the piece (or the pieces of a stone) to draw in 3-D.");
            var srcs = ToolKit.Look(d =>
            {
                var list = new List<Src>();
                foreach (Shape s in sel)
                {
                    try
                    {
                        if (s.Type == cdrShapeType.cdrTextShape || s.Type == cdrShapeType.cdrGuidelineShape || Pieces.IsJoint(s)) continue;
                        if (ToolKit.GetTag(s, Tag) != null) continue;
                        var line = Outline(s);
                        if (line == null || line.P.Count < 3) continue;
                        list.Add(new Src { Shape = s, Line = line, Thick = PieceRoles.ThicknessOf(s) ?? 0, Box = ShapesDraw.Box(s) });
                    }
                    catch { }
                }
                return list;
            });
            if (srcs.Count == 0) throw new ToolStop("Select a granite piece (a shape, not text). For a whole stone, select its pieces.");
            if (srcs.Count > 40) throw new ToolStop("Select fewer pieces (40 at most).");

            bool missing = srcs.Any(s => s.Thick <= 0);
            var fields = new List<FormField>
            {
                new FormField { Key = "style", Label = "View", Kind = "choice", Options = new[] { "Isometric", "Front kept true (oblique)" },
                                Value = (int)Math.Max(0, Math.Min(1, ToolSettings.Number(StyleKey, 0))) },
                new FormField { Key = "t", Label = missing ? "Thickness (front to back)" : "Thickness for pieces without one", Kind = "length",
                                Value = ToolSettings.Number(ThicknessKey, 6), Min = 0.25, Max = 240,
                                Help = srcs.Count == 1 && !missing ? "This piece has its own thickness (" + ShapesDraw.In(srcs[0].Thick) + "); it is used." : "Set a piece's own thickness with Set piece type." }
            };
            var f = ToolDialogs.Form("Isometric proof view", "Draws an isometric view of the selection beside it, for the proof.", fields.ToArray());
            if (f == null) return;
            bool iso = Convert.ToInt32(f["style"]) == 0;
            double t = Convert.ToDouble(f["t"], CultureInfo.InvariantCulture);
            ToolSettings.RememberNumber(StyleKey, iso ? 0 : 1);
            ToolSettings.RememberNumber(ThicknessKey, t);
            foreach (var s in srcs) if (s.Thick <= 0) s.Thick = t;

            ToolKit.Run("Isometric proof view", d =>
            {
                var layer = ShapesDraw.Layer(d);
                var page = d.ActivePage;
                double L = srcs.Min(s => s.Box.X), B = srcs.Min(s => s.Box.Y), R = srcs.Max(s => s.Box.X + s.Box.W);
                double maxT = srcs.Max(s => s.Thick);
                var ids = string.Join(",", srcs.Select(s => s.Shape.StaticID).OrderBy(i => i));

                // lowest pieces first, then left to right: what is higher or further right is drawn over
                var order = srcs.OrderBy(s => Math.Round(s.Box.Y, 3)).ThenBy(s => s.Box.X).ToList();
                var all = new List<(Face F, Src S)>();
                foreach (var s in order)
                {
                    var moved = new ShapesLine(s.Line.P.Select(p => (p.X - L, p.Y - B)), true);
                    foreach (var face in Faces(moved, (maxT - s.Thick) / 2, s.Thick, iso)) all.Add((face, s));
                }
                if (all.Count == 0) throw new ToolStop("Nothing to draw.");

                // beside the selection (or where the last 3-D view of these pieces stood)
                double minX = all.Min(x => x.F.Points.Min(p => p.X)), minY = all.Min(x => x.F.Points.Min(p => p.Y));
                var old = Old(page, ids);
                double toX = R + 6, toY = B;
                if (old.Count > 0) { var ob = ShapesDraw.Box(old[0]); toX = ob.X; toY = ob.Y; }
                double ox = toX - minX, oy = toY - minY;

                var made = new List<Shape>();
                try
                {
                    foreach (var (face, s) in all)
                    {
                        var path = new ShapesPath();
                        path.MoveTo(face.Points[0].X + ox, face.Points[0].Y + oy);
                        for (int i = 1; i < face.Points.Count; i++) path.LineTo(face.Points[i].X + ox, face.Points[i].Y + oy);
                        path.Close();
                        made.AddRange(Paint(d, layer, path, s.Shape, face.Shade));
                    }
                }
                catch
                {
                    foreach (var m in made) { try { m.Delete(); } catch { } }
                    throw;
                }
                var g = ShapesDraw.Group(made, "Isometric view");
                ToolKit.SetTag(g, Tag, ids);
                ToolKit.SetTag(g, Pieces.PieceTag, "0");
                ToolKit.SetTag(g, ShapesDraw.PlotTag, "omit");
                foreach (var o in old) { try { o.Delete(); } catch (Exception ex) { Log.Write("shapes: old 3-D view not deleted: " + ex.Message); } }
                ShapesDraw.Select(d, new[] { g });
            });
        }

        private static List<Shape> Old(Page page, string ids)
        {
            var list = new List<Shape>();
            try
            {
                foreach (Layer l in page.Layers)
                {
                    if (l.IsSpecialLayer) continue;
                    foreach (Shape s in l.Shapes) if (ToolKit.GetTag(s, Tag) == ids) list.Add(s);
                }
            }
            catch { }
            return list;
        }

        /// <summary>One face: the piece's own fill (granite) when it has one, with a light or dark veil for top and side
        /// faces; plain grays otherwise.</summary>
        private static List<Shape> Paint(Document d, Layer layer, ShapesPath path, Shape src, int shade)
        {
            var list = new List<Shape>();
            var face = layer.CreateCurve(path.ToCurve(d));
            list.Add(face);
            bool copied = false;
            try
            {
                if (src.Type != cdrShapeType.cdrGroupShape && src.CanHaveFill && src.Fill.Type != cdrFillType.cdrNoFill)
                {
                    face.Fill.CopyAssign(src.Fill);
                    copied = true;
                }
            }
            catch { }
            if (!copied) face.Fill.ApplyUniformFill(ToolKit.Gray(shade == 0 ? 35 : shade == 1 ? 15 : 55));
            face.Outline.SetProperties(0.006, Color: ToolKit.Gray(80));
            ToolKit.SetTag(face, ShapesDraw.PlotTag, "omit");
            if (copied && shade > 0)
            {
                var veil = layer.CreateCurve(path.ToCurve(d));
                list.Add(veil);
                var c = new Color();
                if (shade == 1) c.RGBAssign(255, 255, 255); else c.RGBAssign(0, 0, 0);
                veil.Fill.ApplyUniformFill(c);
                try { veil.Outline.SetNoOutline(); } catch { }
                try { veil.Transparency.ApplyUniformTransparency(shade == 1 ? 60 : 55); } catch { }
                ToolKit.SetTag(veil, ShapesDraw.PlotTag, "omit");
            }
            return list;
        }

        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var box = new ShapesLine(new[] { (0.0, 0.0), (10.0, 0.0), (10.0, 4.0), (0.0, 4.0) }, true);
            var iso = Faces(box, 0, 3, true);
            Check(iso.Count == 3, "a box shows front, top and right side (got " + iso.Count + ")");
            Check(iso[iso.Count - 1].Shade == 0, "the front is drawn last");
            Check(iso.Count(x => x.Shade == 1) == 1 && iso.Count(x => x.Shade == 2) == 1, "one top face and one side face");
            var obl = Faces(box, 0, 3, false);
            Check(obl.Count == 3, "oblique: front, top and side");
            var p = Project(1, 0, 0, false);
            Check(Math.Abs(p.X - 1) < 1e-9 && Math.Abs(p.Y) < 1e-9, "oblique keeps the front true");
            return fails;
        }
    }
}
