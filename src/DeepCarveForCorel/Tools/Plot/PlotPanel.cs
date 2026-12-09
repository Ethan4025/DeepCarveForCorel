using System;
using System.Collections.Generic;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The plot panel of the DeepCarve Tools docker (ui\tools\plot.js): objects tagged to leave off the plot page
    /// (tag, untag, click to select), the plot page with its options (border, alignment marks, optimise for
    /// cutting, convert thick outlines), and the exports folder.
    /// </summary>
    internal sealed class PlotPanel : IToolPanel
    {
        public string Name => "plot";

        public object Handle(string action, JObject args)
        {
            switch (action)
            {
                case "state": return State();
                case "tag": Tag(); return State();
                case "untag": Untag(args); return State();
                case "select": Select((int?)args["id"] ?? 0); return State();
                case "options": Options(args).Save(); return null;
                case "create":
                    {
                        var o = Options(args);
                        o.Save();
                        var line = PlotPageMaker.Run(o, out _);
                        return new { note = line };
                    }
                case "open": PlotExport.Open(PlotExport.Folder("")); return null;
                default: throw new ToolStop("Unknown action " + action + ".");
            }
        }

        // the panel's options from the page (the convert value is the plot.convert-min preset)
        private static PlotOptions Options(JObject a)
        {
            var o = new PlotOptions
            {
                Border = (bool?)a["border"] ?? false,
                Marks = (bool?)a["marks"] ?? false,
                Optimise = (bool?)a["optimise"] ?? false,
                Convert = (bool?)a["convert"] ?? false,
            };
            var min = (double?)a["convertMin"];
            if (min.HasValue)
            {
                var def = ToolCatalog.Setting("plot.convert-min");
                if (min < def.Min || min > def.Max) throw new ToolStop("The outline width must be between " + ToolDialogs.Num(def.Min) + " and " + ToolDialogs.Num(def.Max) + " in.");
                ToolSettings.SetNumber("plot.convert-min", min.Value);
            }
            return o;
        }

        private static object State()
        {
            var o = PlotOptions.Saved();
            var options = new { o.Border, o.Marks, o.Optimise, o.Convert, convertMin = ToolSettings.Number("plot.convert-min") };
            var folder = PlotExport.Folder("");
            Document doc = null;
            try { doc = ToolKit.Doc; } catch (ToolStop stop) { return new { message = stop.Message, tagged = new object[0], selected = 0, options, folder }; }
            var tagged = new List<object>();
            int selected = 0;
            ToolKit.Look(d =>
            {
                foreach (var s in PlotDraw.Deep(d.ActivePage.Shapes.All()))
                    if (!PlotDraw.AlwaysOff(s) && PlotDraw.Omitted(s)) tagged.Add(new { id = s.StaticID, name = Describe(s), older = ToolKit.GetTag(s, PlotDraw.Tag) != "omit" });
                try { selected = d.SelectionRange.Count; } catch { }
                return 0;
            });
            return new { message = (string)null, tagged, selected, options, folder };
        }

        /// <summary>A short name for the list: the object's name, or what it is ("Photo", "Text: In loving…").</summary>
        private static string Describe(Shape s)
        {
            try { if (!string.IsNullOrWhiteSpace(s.Name)) return s.Name; } catch { }
            switch (s.Type)
            {
                case cdrShapeType.cdrBitmapShape: return "Photo";
                case cdrShapeType.cdrGroupShape: return "Group of " + s.Shapes.Count;
                case cdrShapeType.cdrTextShape:
                    string t = "";
                    try { t = (s.Text.Story.Text ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); } catch { }
                    return "Text: " + (t.Length > 24 ? t.Substring(0, 24) + "…" : t);
                case cdrShapeType.cdrRectangleShape: return "Rectangle";
                case cdrShapeType.cdrEllipseShape: return "Ellipse";
                default: return "Shape";
            }
        }

        private static void Tag()
        {
            var sel = ToolKit.Selection(1, "Select the objects to leave off the plot page first.");
            ToolKit.Run("Leave off the plot page", d => { foreach (Shape s in sel) ToolKit.SetTag(s, PlotDraw.Tag, "omit"); });
        }

        // one listed object (id), or the selection; an older drawing's "PlotPage" property is overridden with "keep", never removed
        private static void Untag(JObject args)
        {
            var id = (int?)args["id"] ?? 0;
            var shapes = new List<Shape>();
            if (id != 0) { var s = Find(id); if (s != null) shapes.Add(s); }
            else foreach (Shape s in ToolKit.Selection(1, "Select the objects to put back on the plot page, or click Put back in the list.")) shapes.Add(s);
            if (shapes.Count == 0) return;
            ToolKit.Run("Put back on the plot page", d =>
            {
                foreach (var s in shapes) ToolKit.SetTag(s, PlotDraw.Tag, PlotDraw.OlderTag(s) ? "keep" : null);
            });
        }

        private static void Select(int id)
        {
            var s = Find(id) ?? throw new ToolStop("That object is no longer on this page.");
            try { s.CreateSelection(); }
            catch (Exception ex) { Log.Write("tools: plot select failed: " + ex.Message); throw new ToolStop("That object cannot be selected (it may be locked or inside a PowerClip)."); }
        }

        private static Shape Find(int id)
        {
            try { return ToolKit.Doc.ActivePage.FindShape(StaticID: id); } catch { return null; }
        }
    }
}
