using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>One granite piece found in the artwork, with what sits on it.</summary>
    public sealed class SurveyPiece
    {
        public Shape Shape;
        public int Id;
        public PieceBox Box;
        /// <summary>"Tablet", "Base", "Vase left"... (a role tag, the stone shape builder's part, the shape's name, or where it sits).</summary>
        public string Name;
        /// <summary>Front-to-back thickness in inches when the drawing knows it (piece tag or stone shape builder data), else null.</summary>
        public double? Thickness;
        /// <summary>The granite's name from the granite tag, or null.</summary>
        public string Granite;
        /// <summary>Everything that rides on the piece and is not a piece itself (lettering, art, panels, polished faces).</summary>
        public readonly List<Shape> Riders = new List<Shape>();
        /// <summary>The stack it belongs to (pieces resting on each other share a number).</summary>
        public int Stack;
        /// <summary>Another piece rests on this one.</summary>
        public bool Carries;
        /// <summary>This piece rests on another one.</summary>
        public bool RestsOnOther;
    }

    /// <summary>A stack of pieces resting on each other (a die on its base on a sub-base...).</summary>
    public sealed class SurveyStack
    {
        public int Number;
        public List<SurveyPiece> Pieces = new List<SurveyPiece>();
        /// <summary>From the bottom of the lowest piece to the top of the highest, in inches.</summary>
        public double Rise;
    }

    /// <summary>What <see cref="PieceSurvey.Read"/> found.</summary>
    public sealed class Survey
    {
        public readonly List<SurveyPiece> Pieces = new List<SurveyPiece>();
        public readonly List<SurveyStack> Stacks = new List<SurveyStack>();

        /// <summary>The overall rise of the tallest stack of two or more pieces, or null when nothing is stacked.</summary>
        public double? Rise => Stacks.Where(s => s.Pieces.Count > 1).Select(s => (double?)s.Rise).Max();
    }

    /// <summary>
    /// Reads the granite pieces of a piece of artwork (the shapes given, top level) the same way the piece snapping
    /// does (<see cref="PiecesGeometry"/>): stone shape builder parts, shapes marked as pieces and granite shapes that
    /// are not mostly on a larger piece. Only reads; the caller sets the drawing's units to inches.
    ///
    /// Thickness is read when the drawing carries it: the "DeepCarvePiece" tag as JSON ({"thickness": 6, "role": "Tablet"}),
    /// a "DeepCarveThickness" tag (inches), or the stone shape builder's settings ("thickness", "dieThickness",
    /// "baseThickness"...). Role names likewise from the piece tag, a "DeepCarvePieceRole" tag or the builder's part.
    /// </summary>
    public static class PieceSurvey
    {
        public const string ThicknessTag = "DeepCarveThickness";
        public const string RoleTag = "DeepCarvePieceRole";

        private sealed class Item
        {
            public Shape S;
            public PieceItem P;
        }

        /// <summary>The pieces among these top-level shapes. Never throws (a shape that cannot be read is left out).
        /// <paramref name="doc"/> is not needed any more (kept so callers need no change).</summary>
        public static Survey Read(IEnumerable<Shape> top, Document doc = null)
        {
            var survey = new Survey();
            var shapes = (top ?? Enumerable.Empty<Shape>()).Where(s => s != null).ToList();

            // a monument grouped as a whole: look inside the groups (a few levels) until pieces show up
            for (int depth = 0; depth < 3; depth++)
            {
                var items = Items(shapes);
                var ids = PiecesGeometry.Classify(items.Select(i => i.P).ToList());
                if (ids.Count > 0 || depth == 2) { Build(survey, items, ids); break; }
                var inner = new List<Shape>();
                bool opened = false;
                foreach (var s in shapes)
                {
                    try
                    {
                        if (s.Type == cdrShapeType.cdrGroupShape) { foreach (Shape c in s.Shapes) inner.Add(c); opened = true; }
                        else inner.Add(s);
                    }
                    catch { }
                }
                if (!opened) { Build(survey, items, ids); break; }
                shapes = inner;
            }
            return survey;
        }

        private static List<Item> Items(List<Shape> shapes)
        {
            var list = new List<Item>();
            var seen = new HashSet<int>();
            int z = 0;
            foreach (var s in shapes)
            {
                z--;
                try
                {
                    if (Skip(s)) continue;
                    var kind = KindOf(s);
                    if (kind == null) continue;
                    int id = s.StaticID;
                    if (!seen.Add(id)) continue;
                    double x, y, w, h;
                    s.GetBoundingBox(out x, out y, out w, out h);
                    list.Add(new Item { S = s, P = new PieceItem(id, PieceBox.FromXYWH(x, y, w, h), kind.Value, z) });
                }
                catch (Exception ex) { Log.Write("survey: shape not read: " + ex.Message); }
            }
            return list;
        }

        private static void Build(Survey survey, List<Item> items, HashSet<int> ids)
        {
            var pItems = items.Select(i => i.P).ToList();
            var owner = PiecesGeometry.Owners(pItems, ids);
            foreach (var it in items.Where(i => ids.Contains(i.P.Id)))
                survey.Pieces.Add(new SurveyPiece { Shape = it.S, Id = it.P.Id, Box = it.P.Box });
            var byId = survey.Pieces.ToDictionary(p => p.Id);
            foreach (var it in items)
            {
                if (ids.Contains(it.P.Id)) continue;
                if (Omitted(it.S)) continue;   // left off the plot (notes, labels, marks): not art on the stone
                if (owner.TryGetValue(it.P.Id, out var o) && byId.TryGetValue(o, out var piece)) piece.Riders.Add(it.S);
            }

            // stacks: pieces resting on each other
            var parent = survey.Pieces.ToDictionary(p => p.Id, p => p.Id);
            int Find(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
            foreach (var a in survey.Pieces)
                foreach (var b in survey.Pieces)
                {
                    if (a == b || !PiecesGeometry.RestsOn(a.Box, b.Box)) continue;
                    a.RestsOnOther = true; b.Carries = true;
                    parent[Find(a.Id)] = Find(b.Id);
                }
            int n = 0;
            foreach (var g in survey.Pieces.GroupBy(p => Find(p.Id)).OrderBy(g => g.Min(p => p.Box.L)))
            {
                var st = new SurveyStack { Number = ++n };
                // top to bottom, then left to right
                st.Pieces = g.OrderByDescending(p => Math.Round(p.Box.CY, 3)).ThenBy(p => p.Box.L).ToList();
                st.Rise = g.Max(p => p.Box.T) - g.Min(p => p.Box.B);
                foreach (var p in st.Pieces) p.Stack = n;
                survey.Stacks.Add(st);
            }
            survey.Pieces.Sort((a, b) => a.Stack != b.Stack ? a.Stack.CompareTo(b.Stack)
                                       : b.Box.CY.CompareTo(a.Box.CY) != 0 ? b.Box.CY.CompareTo(a.Box.CY) : a.Box.L.CompareTo(b.Box.L));
            foreach (var p in survey.Pieces) Describe(p);
        }

        // ------------------------------------------------------------------ what a shape is

        private static bool Skip(Shape s)
        {
            try
            {
                if (s.Type == cdrShapeType.cdrGuidelineShape) return true;
                if (Proofs.ProofInfoBar.IsInfoBar(s) || Pieces.IsJoint(s)) return true;
                if (PlotDraw.AlwaysOff(s)) return true;   // joint lines, info bar, mark layers
                var l = s.Layer;
                if (l != null)
                {
                    if (ShapesPreview.IsPreviewLayer(l) || LinesGeometry.IsMarkLayerName(l.Name)) return true;
                    if (string.Equals(l.Name, ShapesDraw.NotesLayerName, StringComparison.OrdinalIgnoreCase)) return true;   // setting notes, lettering-area boxes
                    if (!l.Visible) return true;
                }
            }
            catch { return true; }
            return false;
        }

        /// <summary>Left off the plot page and cut files (tagged, or on a non-artwork layer): not lettering or art.</summary>
        internal static bool Omitted(Shape s)
        {
            try { return PlotDraw.Omitted(s); } catch { return false; }
        }

        /// <summary>Same rules as the piece snapping: the one rule, <see cref="PieceKinds.KindOf"/>.</summary>
        private static PieceKind? KindOf(Shape s) => PieceKinds.KindOf(s);

        // ------------------------------------------------------------------ name, thickness, granite

        private static void Describe(SurveyPiece p)
        {
            JObject pieceJson = null;
            var mark = ToolKit.GetTag(p.Shape, Pieces.PieceTag);
            if (mark != null && mark.TrimStart().StartsWith("{")) { try { pieceJson = JObject.Parse(mark); } catch { } }
            var built = ShapesBuilder.Read(p.Shape);

            // name
            string name = Str(pieceJson, "role", "name", "type") ?? Clean(ToolKit.GetTag(p.Shape, RoleTag));
            if (name == null && built != null && !string.IsNullOrEmpty(built.Part))
                name = built.Part == ShapesPart.Die ? "Tablet" : built.Part;
            if (name == null) { try { name = Clean(p.Shape.Name); } catch { } }
            if (name == null) name = p.Carries ? "Base" : p.RestsOnOther ? "Tablet" : "Piece";
            p.Name = name;

            // thickness
            double? t = Num(pieceJson, "thickness", "thick", "depth");
            if (t == null) t = Parse(ToolKit.GetTag(p.Shape, ThicknessTag));
            if (t == null && built?.Settings != null)
            {
                var part = (built.Part ?? "").ToLowerInvariant();
                if (part.StartsWith("base")) t = Num(built.Settings, "baseThickness", "baseDepth");
                else if (part.StartsWith("vase")) t = Num(built.Settings, "vaseThickness", "vaseDepth");
                else t = Num(built.Settings, "dieThickness", "dieDepth");
                if (t == null) t = Num(built.Settings, "thickness", "depth");
            }
            p.Thickness = t != null && t > 0 && t < 1000 ? t : null;

            // granite
            try
            {
                var g = FillsGranite.ReadTag(p.Shape);
                p.Granite = Clean(g?.Name);
            }
            catch { }
        }

        private static string Clean(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
            return s.Length > 40 ? s.Substring(0, 40) : s;
        }

        private static string Str(JObject o, params string[] keys)
        {
            if (o == null) return null;
            foreach (var k in keys)
            {
                var t = o.GetValue(k, StringComparison.OrdinalIgnoreCase);
                if (t != null && t.Type == JTokenType.String) { var v = Clean((string)t); if (v != null) return v; }
            }
            return null;
        }

        private static double? Num(JObject o, params string[] keys)
        {
            if (o == null) return null;
            foreach (var k in keys)
            {
                var t = o.GetValue(k, StringComparison.OrdinalIgnoreCase);
                if (t == null || t.Type == JTokenType.Null) continue;
                if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) { var d = (double)t; if (d > 0) return d; continue; }
                var p = Parse((string)t);
                if (p != null) return p;
            }
            return null;
        }

        private static double? Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d > 0 ? d : (double?)null;
            try { var v = ToolDialogs.ParseLength(text); return v > 0 ? v : null; } catch { return null; }
        }

        // ------------------------------------------------------------------ words

        /// <summary>2'0" style: feet and inches to the nearest 1/8 in ("0'6"" under a foot).</summary>
        public static string FeetInches(double inches)
        {
            double eighths = Math.Round(inches * 8);
            int ft = (int)(eighths / 96);
            double rest = (eighths - ft * 96) / 8.0;
            return ft + "'" + rest.ToString("0.###", CultureInfo.InvariantCulture) + "\"";
        }

        /// <summary>"2'0" × 0'6" × 1'8"": width × thickness × height (thickness left out when not known).</summary>
        public static string Size(SurveyPiece p)
        {
            var parts = new List<string> { FeetInches(p.Box.W) };
            if (p.Thickness != null) parts.Add(FeetInches(p.Thickness.Value));
            parts.Add(FeetInches(p.Box.H));
            return string.Join(" × ", parts);
        }
    }
}
