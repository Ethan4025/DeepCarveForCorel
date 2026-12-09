using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Finds stones of the old stone shape builder already in the drawing (by the "DeepCarveShape" tag on each
    /// part). Stones are built in the Shape Builder now (ShapeBuilder folder), which reads these tags too.
    /// </summary>
    internal static class ShapesBuilder
    {
        public const string Tag = "DeepCarveShape";

        /// <summary>A part's tag: which stone it belongs to, which part it is, and all the stone's settings.</summary>
        internal sealed class PartTag
        {
            public string Stone;
            public string Part;
            public bool Preview;
            public JObject Settings;
        }

        public static PartTag Read(Shape s)
        {
            var text = ToolKit.GetTag(s, Tag);
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                var o = JObject.Parse(text);
                return new PartTag { Stone = (string)o["stone"], Part = (string)o["part"], Preview = (bool?)o["preview"] ?? false, Settings = o["settings"] as JObject };
            }
            catch { return null; }
        }

        /// <summary>Every part of every built stone on this page (not the preview), with its tag.</summary>
        public static List<(Shape Shape, PartTag Tag)> Stones(Page page)
        {
            var list = new List<(Shape, PartTag)>();
            foreach (Shape s in page.Shapes.FindShapes())
            {
                var t = Read(s);
                if (t != null && !t.Preview && !string.IsNullOrEmpty(t.Stone)) list.Add((s, t));
            }
            return list;
        }

        /// <summary>
        /// The parts of the stone being edited on this page. A copied stone (Ctrl+C / Ctrl+D) carries the same id
        /// as its original, so when a part is there more than once only the selected copy counts: for each part,
        /// the one nearest to where the selected part says it belongs. Another copy is never picked up (it would
        /// be deleted by Update). Inches; call inside <see cref="ToolKit.Run"/>.
        /// </summary>
        public static List<Shape> Old(Document d, Page page, string stone)
        {
            if (string.IsNullOrEmpty(stone)) return new List<Shape>();
            var all = Stones(page).Where(p => p.Tag.Stone == stone).ToList();
            var byPart = all.GroupBy(p => p.Tag.Part ?? "").ToList();
            if (byPart.All(g => g.Count() == 1)) return all.Select(p => p.Shape).ToList();

            (Shape Shape, PartTag Tag)? anchor = null;
            ShapeRange sel = null;
            try { sel = d.SelectionRange; } catch { }
            if (sel != null && sel.Count > 0)
                foreach (Shape s in sel.Shapes.FindShapes())
                {
                    var t = Read(s);
                    if (t == null || t.Preview || t.Stone != stone || t.Settings == null) continue;
                    anchor = (s, t);
                    if (t.Part == ShapesPart.Die) break;
                }
            if (anchor == null) throw new ToolStop("This stone has a copy on the page. Select the one to change, then try again.");

            var settings = ShapesStone.FromJs(anchor.Value.Tag.Settings, new ShapesStone(), new Dictionary<string, string>());
            var home = settings.Check().Count == 0 ? settings.Parts().ToDictionary(p => p.Name, p => p.Path.Middle()) : new Dictionary<string, (double X, double Y)>();
            var a = anchor.Value;
            home.TryGetValue(a.Tag.Part ?? "", out var aHome);
            double dx = a.Shape.CenterX - aHome.X, dy = a.Shape.CenterY - aHome.Y;
            double reach = Math.Max(settings.Length, settings.Height) / 2;
            var old = new List<Shape>();
            foreach (var g in byPart)
            {
                var want = home.TryGetValue(g.Key, out var m) ? (X: m.X + dx, Y: m.Y + dy) : (X: a.Shape.CenterX, Y: a.Shape.CenterY);
                var best = g.Select(p => p.Shape).OrderBy(s => ShapesPath.Dist(s.CenterX, s.CenterY, want.X, want.Y)).First();
                if (ShapesPath.Dist(best.CenterX, best.CenterY, want.X, want.Y) <= reach) old.Add(best);
            }
            return old;
        }

        /// <summary>The built stone in the selection (a part of it, or a group holding one): its id and settings, or null.</summary>
        public static (string Stone, ShapesStone Settings)? Selected(Document doc)
        {
            ShapeRange sel = null;
            try { sel = doc.SelectionRange; } catch { }
            if (sel == null || sel.Count == 0) return null;
            foreach (Shape s in sel.Shapes.FindShapes())
            {
                var t = Read(s);
                if (t == null || t.Preview || string.IsNullOrEmpty(t.Stone) || t.Settings == null) continue;
                return (t.Stone, ShapesStone.FromJs(t.Settings, new ShapesStone(), new Dictionary<string, string>()));
            }
            return null;
        }
    }
}
