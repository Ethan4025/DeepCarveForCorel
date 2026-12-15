using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Corel.Interop.VGCore;
using Color = Corel.Interop.VGCore.Color;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Shape carving on the Emblems drop-down (owner, 2026-12-15; the pure part and the owner's answers: ShapeCarvePure).
    ///   Shape carve: the selected black-and-white emblem is read as a picture; each white area closed in by its black lines
    ///     becomes a carve area (a vector shape on the "Shape carve areas" layer, Radial to start with), then the heatmap and
    ///     the blast stages are made (<see cref="Build"/>).
    ///   Radial, Reverse radial, Wave: slope, Wave: ripples, Wave: along its length, Flip deep side: the selected areas' form;
    ///     the heatmap and the stages are made again.
    ///   Remake heatmap: after the areas were edited by hand (nodes moved, an area deleted).
    ///   Use touched-up heatmap: the heatmap picture as it is now in the drawing (touched up in CorelDRAW or PHOTO-PAINT)
    ///     becomes the carve's heatmap: the 3D views read it and the stages are made from it.
    /// What is made, on the emblem's page:
    ///   the heatmap: a gray picture (dark = deep, white = the face) on the "Shape carve heatmap" layer (never printed, left off
    ///     plot pages), see-through so the emblem shows under it, and its PNG in the DeepCarve folder's "Shape carve" folder,
    ///     which the 3D Proof, the Shape Builder's 3D view and the .glb read (Proof3DArt, FaceVector);
    ///   the blast stages: outlines on the layers "Shape carve stage 1" .. n (printed: the stencil cuts), stage 1 every area,
    ///     stage k the parts deeper than (k - 1) / n of the deepest.
    /// Every change is one Ctrl+Z.
    /// </summary>
    internal static class ShapeCarve
    {
        internal const string Title = "Shape carve";

        // the areas' fill by form (see through), so the forms can be told apart on the drawing
        private static readonly Dictionary<string, int[]> FormColor = new Dictionary<string, int[]>
        {
            [ShapeCarvePure.Radial] = new[] { 70, 130, 230 },
            [ShapeCarvePure.Reverse] = new[] { 240, 150, 40 },
            [ShapeCarvePure.Slope] = new[] { 60, 170, 90 },
            [ShapeCarvePure.Ripples] = new[] { 40, 170, 170 },
            [ShapeCarvePure.Length] = new[] { 150, 90, 200 },
        };
        private static readonly int[][] StageColor = { new[] { 230, 40, 40 }, new[] { 240, 140, 0 }, new[] { 30, 150, 60 }, new[] { 30, 90, 220 }, new[] { 150, 50, 200 }, new[] { 0, 150, 160 } };
        private const int AreaSeeThrough = 55, MapSeeThrough = 35;
        private const double StageLine = 0.003;

        internal static double Depth => ShapeCarvePure.ClampDepth(Setting(ShapeCarvePure.DepthKey, ShapeCarvePure.DefaultDepth));
        internal static int Stages => ShapeCarvePure.ClampStages(Setting(ShapeCarvePure.StagesKey, ShapeCarvePure.DefaultStages));
        private static double Setting(string key, double fallback) { try { return ToolSettings.Number(key, fallback); } catch { return fallback; } }

        /// <summary>Where the heatmap PNGs are kept (Documents\DeepCarve\Shape carve; made when needed).</summary>
        internal static string Folder => ToolPaths.Own("Shape carve");
        internal static string FolderPath { get { try { return ToolPaths.OwnPath("Shape carve"); } catch { return null; } } }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = ShapeCarvePure.DepthKey, Group = EmblemTools.G, Section = "engraving", Label = "Shape carving: deepest cut", Unit = "in",
                Default = ShapeCarvePure.DefaultDepth, Min = 0.03, Max = 2,
                Help = "How deep the darkest part of a shape carving heatmap sinks (3D Proof and .glb). Default 3/8 in. Used for heatmaps made from now on."
            };
            yield return new SettingDef
            {
                Key = ShapeCarvePure.StagesKey, Group = EmblemTools.G, Section = "engraving", Label = "Shape carving: blast stages", Unit = "",
                Default = ShapeCarvePure.DefaultStages, Min = 1, Max = ShapeCarvePure.MaxStages,
                Help = "How many stencil layers (blast stages) a shape carving heatmap is split into. Default 4."
            };
        }

        // ------------------------------------------------------------------ the buttons

        /// <summary>Shape carve: the selected emblem's white areas become carve areas, then the heatmap and stages.</summary>
        internal static void Make()
        {
            var sel = ToolKit.Selection(1, "Select the black-and-white emblem to shape carve first.");
            var tops = new List<Shape>();
            foreach (Shape s in sel) tops.Add(s);
            foreach (var s in tops)
            {
                if (IsPart(s)) throw new ToolStop("Select the emblem itself, not its carve areas, heatmap or blast stages.");
                if (ToolKit.IsLockedOrLayer(s)) throw new ToolStop("The emblem is locked (or on a locked layer). Unlock it first.");
            }
            Page page;
            try { page = tops[0].Page; } catch { throw new ToolStop("The emblem's page could not be read."); }
            // carved before: its old areas, heatmap and stages are replaced (the forms picked are lost: asked first)
            var old = tops.Select(s => ToolKit.GetTag(s, ShapeCarvePure.EmblemTag)).Where(ShapeCarvePure.IsId).Distinct().ToList();
            old = old.Where(id => Parts(page, id).Count > 0).ToList();
            if (old.Count > 0 && !ToolDialogs.Confirm(Title, "This emblem is shape carved already. Make its carve areas again from its black lines?\n\n" +
                "The forms picked for its areas go back to Radial, and its heatmap and blast stages are made again.", "Make again", "Cancel")) return;
            Built res = null;
            int areas = 0;
            ToolKit.Run(Title, d =>
            {
                foreach (var id in old) foreach (var p in Parts(page, id)) Delete(p);
                var id2 = ShapeCarvePure.NewId();
                areas = MakeAreas(d, page, tops, id2);
                foreach (var s in tops) ToolKit.SetTag(s, ShapeCarvePure.EmblemTag, id2);
                res = Build(d, page, id2);
            });
            Log.Write("tools: shape carve made " + areas + " area(s), " + res.Stages + " stage(s), heatmap " + res.File);
            ToolDialogs.Info(Title, ToolKit.Count(areas, "carve area") + " made, all Radial (deepest in the middle).\n\n" +
                "Select areas and pick their form on the Emblems drop-down: Radial, Reverse radial or one of the Waves. The heatmap (dark is deep, " +
                Inch(res.Depth) + " at the darkest) and " + ToolKit.Count(res.Stages, "blast stage") + " are made again each time.");
        }

        /// <summary>The selected carve areas take a form (Flip deep side when <paramref name="kind"/> is null).</summary>
        internal static void Pick(string kind)
        {
            var title = kind == null ? "Flip deep side" : ShapeCarvePure.Words(kind);
            var sel = ToolKit.Selection(1, "Select the shape carve areas first (Shape carve makes them from an emblem).");
            var areas = new List<(Shape S, ShapeCarvePure.Form F, string Id)>();
            foreach (Shape top in sel)
                foreach (var s in ToolKit.Leaves(top))
                {
                    var f = ShapeCarvePure.Form.Parse(ToolKit.GetTag(s, ShapeCarvePure.AreaTag), out var id);
                    if (f != null) areas.Add((s, f, id));
                }
            if (areas.Count == 0) throw new ToolStop("Select the shape carve areas first (the see-through shapes Shape carve put over the emblem).");
            double angle = areas[0].F.Angle;
            int count = areas[0].F.Count;
            if (kind == ShapeCarvePure.Slope || kind == ShapeCarvePure.Ripples)
            {
                var a = ToolDialogs.AskNumber(title, kind == ShapeCarvePure.Slope
                    ? "Which way does the deep side face? In degrees: 0 = right, 90 = up, 180 = left, 270 = down. The other side rises to the face."
                    : "Which way do the ripples run? In degrees: 0 = left to right, 90 = bottom to top.", angle, "°", -360, 360);
                if (a == null) return;
                angle = ShapeCarvePure.NormAngle(a.Value);
                if (kind == ShapeCarvePure.Ripples)
                {
                    var c = ToolDialogs.AskNumber(title, "How many ripples across each area (1 to 12)?", Math.Max(1, count), "", 1, 12);
                    if (c == null) return;
                    count = Math.Max(1, Math.Min(12, (int)Math.Round(c.Value)));
                }
            }
            Page page;
            try { page = areas[0].S.Page; } catch { throw new ToolStop("The areas' page could not be read."); }
            var ids = areas.Select(x => x.Id).Distinct().ToList();
            var built = new List<Built>();
            ToolKit.Run("Shape carve: " + title, d =>
            {
                foreach (var (s, f, id) in areas)
                {
                    if (kind == null) f.Flipped();
                    else
                    {
                        f.Kind = kind;
                        if (kind == ShapeCarvePure.Slope || kind == ShapeCarvePure.Ripples) f.Angle = angle;
                        if (kind == ShapeCarvePure.Ripples) f.Count = count;
                    }
                    ToolKit.SetTag(s, ShapeCarvePure.AreaTag, f.ToJson(id));
                    Paint(s, f.Kind);
                }
                foreach (var id in ids) built.Add(Build(d, page, id));
            });
            try { sel.CreateSelection(); } catch { }
            Log.Write("tools: shape carve " + title + " on " + areas.Count + " area(s)");
        }

        /// <summary>Remake heatmap: the heatmap and stages of the selected carve (or every carve on the page) made again from
        /// its areas.</summary>
        internal static void Remake()
        {
            var d = ToolKit.Doc ?? throw new ToolStop("Open a drawing first.");
            ShapeRange sel = null;
            try { sel = d.SelectionRange; } catch { }
            Page page = null;
            var ids = new List<string>();
            if (sel != null && sel.Count > 0)
            {
                foreach (Shape top in sel)
                    foreach (var s in ToolKit.Leaves(top).Concat(new[] { top }))
                    {
                        var id = IdOf(s);
                        if (id != null && !ids.Contains(id)) { ids.Add(id); if (page == null) try { page = s.Page; } catch { } }
                    }
                if (ids.Count == 0) throw new ToolStop("Select a shape carved emblem, its carve areas or its heatmap (or nothing, for every carve on the page).");
            }
            else
            {
                page = d.ActivePage;
                foreach (var s in AllOn(page)) { var id = ShapeCarvePure.Form.Parse(ToolKit.GetTag(s, ShapeCarvePure.AreaTag), out var aid) != null ? aid : null; if (id != null && !ids.Contains(id)) ids.Add(id); }
                if (ids.Count == 0) throw new ToolStop("There is no shape carving on this page. Select an emblem and click Shape carve first.");
            }
            ToolKit.Run("Remake heatmap", doc => { foreach (var id in ids) Build(doc, page, id); });
            Log.Write("tools: shape carve heatmap remade for " + ids.Count + " carve(s)");
        }

        /// <summary>Use touched-up heatmap: the selected heatmap picture as it is now becomes the carve's heatmap.</summary>
        internal static void UseTouchedUp()
        {
            var sel = ToolKit.Selection(1, "Select the shape carving's heatmap picture first.");
            Shape map = null;
            foreach (Shape top in sel)
                foreach (var s in ToolKit.Leaves(top))
                    if (map == null && ShapeCarvePure.MapInfo.Parse(ToolKit.GetTag(s, ShapeCarvePure.MapTag)) != null) map = s;
            if (map == null) throw new ToolStop("Select the shape carving's heatmap picture first (on the \"" + ShapeCarvePure.MapLayer + "\" layer).");
            double turn = 0;
            try { turn = map.RotationAngle; } catch { }
            if (Math.Abs(ShapeCarvePure.NormAngle(turn + 180) - 180) > 0.01) throw new ToolStop("The heatmap is turned. Turn it back straight first (the 3D views read it straight).");
            var info = ShapeCarvePure.MapInfo.Parse(ToolKit.GetTag(map, ShapeCarvePure.MapTag));
            Page page = map.Page;
            int stages = 0;
            ToolKit.Run("Use touched-up heatmap", d =>
            {
                var tmp = Path.Combine(Path.GetTempPath(), "deepcarve-heat-" + Guid.NewGuid().ToString("N") + ".png");
                try
                {
                    var f = map.Bitmap.SaveAs(tmp, cdrFilter.cdrPNG, cdrCompressionType.cdrCompressionNone);
                    try { f.Finish(); } catch { }
                    if (!File.Exists(tmp)) throw new ToolStop("CorelDRAW did not save the heatmap picture.");
                    var (w, h, gray) = ReadGray(tmp, true);
                    var frac = new float[w * h];
                    for (int i = 0; i < frac.Length; i++) frac[i] = (float)ShapeCarvePure.FractionOf(gray[i]);
                    var png = GrayPng(w, h, frac, null);
                    var name = ShapeCarvePure.FileName(info.Id, png) + ".png";
                    File.WriteAllBytes(Path.Combine(Folder, name), png);
                    info.File = name;
                    map.GetBoundingBox(out double bx, out double by, out double bw, out double bh, false);
                    info.Box = new[] { bx, by, bw, bh };
                    ToolKit.SetTag(map, ShapeCarvePure.MapTag, info.ToJson());
                    foreach (var s in AllOn(page).Where(s => ShapeCarvePure.StageId(ToolKit.GetTag(s, ShapeCarvePure.StageTag)) == info.Id).ToList()) Delete(s);
                    stages = MakeStages(d, page, info.Id, frac, null, w, h, bx, by, bw / w, bh / h);
                }
                finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            });
            Log.Write("tools: shape carve touched-up heatmap taken (" + info.File + ", " + stages + " stages)");
            ToolDialogs.Info("Use touched-up heatmap", "The heatmap as it is now is the carving's heatmap: the 3D Proof shows it and its " +
                ToolKit.Count(stages, "blast stage") + " were made again from it.\n\nClicking a form or Remake heatmap later makes the heatmap again from the areas, over your touch-ups.");
        }

        // ------------------------------------------------------------------ the parts

        /// <summary>True for a carve area, heatmap or blast stage.</summary>
        internal static bool IsPart(Shape s)
        {
            foreach (var l in new[] { s }.Concat(SafeLeaves(s)))
                if (ToolKit.GetTag(l, ShapeCarvePure.AreaTag) != null || ToolKit.GetTag(l, ShapeCarvePure.MapTag) != null || ToolKit.GetTag(l, ShapeCarvePure.StageTag) != null) return true;
            return false;
        }

        private static IEnumerable<Shape> SafeLeaves(Shape s) { try { return ToolKit.Leaves(s).ToList(); } catch { return new List<Shape>(); } }

        /// <summary>The carve id a shape belongs to (an emblem, an area, the heatmap or a stage), or null.</summary>
        internal static string IdOf(Shape s)
        {
            var e = ToolKit.GetTag(s, ShapeCarvePure.EmblemTag);
            if (ShapeCarvePure.IsId(e)) return e;
            if (ShapeCarvePure.Form.Parse(ToolKit.GetTag(s, ShapeCarvePure.AreaTag), out var id) != null) return id;
            var m = ShapeCarvePure.MapInfo.Parse(ToolKit.GetTag(s, ShapeCarvePure.MapTag));
            if (m != null) return m.Id;
            return ShapeCarvePure.StageId(ToolKit.GetTag(s, ShapeCarvePure.StageTag));
        }

        // every shape (leaves of groups) on the page's own layers
        private static List<Shape> AllOn(Page page)
        {
            var list = new List<Shape>();
            if (page == null) return list;
            foreach (Layer l in page.Layers)
            {
                try { if (l.Master || l.IsSpecialLayer) continue; } catch { continue; }
                try { foreach (Shape s in l.Shapes) list.AddRange(SafeLeaves(s)); } catch { }
            }
            return list;
        }

        // the areas, heatmap and stages of one carve on the page
        private static List<Shape> Parts(Page page, string id)
            => AllOn(page).Where(s => ToolKit.GetTag(s, ShapeCarvePure.EmblemTag) == null && IdOf(s) == id).ToList();

        private static void Delete(Shape s) { try { s.Delete(); } catch (Exception ex) { Log.Write("tools: shape carve: an old part was not deleted (" + ex.GetType().Name + ")"); } }

        // our layer on the page (made when missing): visible and editable; printed or not
        private static Layer LayerOn(Page page, string name, bool printable)
        {
            Layer active = null;
            try { active = page.ActiveLayer; } catch { }
            Layer found = null;
            foreach (Layer l in page.Layers) { try { if (!l.Master && l.Name == name) { found = l; break; } } catch { } }
            if (found == null) found = page.CreateLayer(name);
            try { found.Visible = true; found.Editable = true; found.Printable = printable; } catch { }
            try { if (active != null && active.Name != name) active.Activate(); } catch { }
            return found;
        }

        private static Color Rgb(int[] c) { var col = new Color(); col.RGBAssign(c[0], c[1], c[2]); return col; }

        private static void Paint(Shape s, string kind)
        {
            var c = Rgb(FormColor.TryGetValue(kind ?? "", out var rgb) ? rgb : FormColor[ShapeCarvePure.Radial]);
            try { s.Fill.ApplyUniformFill(c); } catch { }
            try { s.Outline.SetProperties(0.003, Color: c); } catch { }
            try { s.Transparency.ApplyUniformTransparency(AreaSeeThrough); } catch { }
            try { s.Name = "Carve area: " + ShapeCarvePure.Words(kind); } catch { }
        }

        private static string Inch(double v) => v.ToString("0.###", CultureInfo.InvariantCulture) + " in";

        // ------------------------------------------------------------------ making

        /// <summary>The emblem read as a picture; each white area inside its black lines made a carve area. -> how many.</summary>
        private static int MakeAreas(Document d, Page page, List<Shape> emblem, string id)
        {
            var range = ToolKit.App.CreateShapeRange();
            foreach (var s in emblem) range.Add(s);
            range.GetBoundingBox(out double x, out double y, out double w, out double h, true);
            if (w <= 0.01 || h <= 0.01) throw new ToolStop("The emblem has no size.");
            int ppi = ShapeCarvePure.PpiFor(w, h);
            double pad = 3.0 / ppi;
            double bx = x - pad, by = y - pad, bw = w + 2 * pad, bh = h + 2 * pad;
            int pw = Math.Max(1, (int)Math.Round(bw * ppi)), ph = Math.Max(1, (int)Math.Round(bh * ppi));
            var tmp = Path.Combine(Path.GetTempPath(), "deepcarve-carve-" + Guid.NewGuid().ToString("N") + ".png");
            int[] labels; int count;
            try
            {
                Export(d, range, page, bx, by, bw, bh, tmp, pw, ph, ppi, true);
                var (gw, gh, gray) = ReadGray(tmp, true);
                if (gw != pw || gh != ph) { pw = gw; ph = gh; }
                var black = new bool[pw * ph];
                for (int i = 0; i < black.Length; i++) black[i] = gray[i] < 128;
                labels = ShapeCarvePure.Areas(black, pw, ph, ShapeCarvePure.MinPx(ppi), out count);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            if (count == 0)
                throw new ToolStop("No white areas closed in by black lines were found in the selection. Shape carve carves the white areas inside an emblem's " +
                    "black lines: select a black-and-white emblem whose lines are closed (Lines > Find open shapes shows the gaps).");
            if (count > ShapeCarvePure.MaxCodes) throw new ToolStop("The emblem has " + count + " white areas; Shape carve takes up to " + ShapeCarvePure.MaxCodes + ".");
            var layer = LayerOn(page, ShapeCarvePure.AreaLayer, false);
            double sx = bw / pw, sy = bh / ph;
            int made = 0;
            var members = new List<int>[count + 1];
            for (int i = 0; i < labels.Length; i++) if (labels[i] > 0) (members[labels[i]] ?? (members[labels[i]] = new List<int>())).Add(i);
            var mask = new bool[pw * ph];
            for (int l = 1; l <= count; l++)
            {
                if (members[l] == null) continue;
                foreach (var i in members[l]) mask[i] = true;
                var loops = ShapeCarvePure.Outlines(mask, pw, ph);
                foreach (var i in members[l]) mask[i] = false;
                var s = Curve(d, layer, loops, bx, by + bh, sx, sy);
                if (s == null) continue;
                var f = new ShapeCarvePure.Form();
                ToolKit.SetTag(s, ShapeCarvePure.AreaTag, f.ToJson(id));
                ToolKit.SetTag(s, PlotDraw.Tag, "omit");
                Paint(s, f.Kind);
                made++;
            }
            if (made == 0) throw new ToolStop("The emblem's white areas could not be drawn.");
            return made;
        }

        /// <summary>A closed curve of pixel loops (corner points, y down) on the page: x = left + px * sx, y = top - py * sy.</summary>
        private static Shape Curve(Document d, Layer layer, List<List<double[]>> loops, double left, double top, double sx, double sy)
        {
            if (loops == null || loops.Count == 0) return null;
            var curve = d.CreateCurve();
            foreach (var loop in loops)
            {
                if (loop.Count < 3) continue;
                var sub = curve.CreateSubPath(left + loop[0][0] * sx, top - loop[0][1] * sy);
                for (int i = 1; i < loop.Count; i++) sub.AppendLineSegment(left + loop[i][0] * sx, top - loop[i][1] * sy);
                sub.Closed = true;
            }
            return layer.CreateCurve(curve);
        }

        internal sealed class Built { public string File; public int Stages; public double Depth; }

        /// <summary>
        /// One carve's heatmap and blast stages made (again) from its areas: the areas drawn into a picture each in its own code
        /// colour (copies, deleted after), each area's depth by its form, the heatmap PNG written, the old heatmap and stages
        /// replaced. Inside ToolKit.Run.
        /// </summary>
        internal static Built Build(Document d, Page page, string id)
        {
            var areas = AllOn(page).Select(s => (S: s, F: ShapeCarvePure.Form.Parse(ToolKit.GetTag(s, ShapeCarvePure.AreaTag), out var aid), Id: aid))
                                   .Where(a => a.F != null && a.Id == id).ToList();
            if (areas.Count == 0) throw new ToolStop("The carve's areas are gone. Select the emblem and click Shape carve again.");
            if (areas.Count > ShapeCarvePure.MaxCodes) throw new ToolStop("The carve has more than " + ShapeCarvePure.MaxCodes + " areas.");
            double l = double.MaxValue, b = double.MaxValue, r = double.MinValue, t = double.MinValue;
            foreach (var a in areas)
            {
                a.S.GetBoundingBox(out double x, out double y, out double w, out double h, false);
                l = Math.Min(l, x); b = Math.Min(b, y); r = Math.Max(r, x + w); t = Math.Max(t, y + h);
            }
            if (!(r - l > 0.01 && t - b > 0.01)) throw new ToolStop("The carve's areas have no size.");
            int ppi = ShapeCarvePure.PpiFor(r - l, t - b);
            double pad = 2.0 / ppi;
            double bx = l - pad, by = b - pad, bw = r - l + 2 * pad, bh = t - b + 2 * pad;
            int pw = Math.Max(1, (int)Math.Round(bw * ppi)), ph = Math.Max(1, (int)Math.Round(bh * ppi));
            // the areas' copies, each in its code colour (no see-through, no outline), read back as a picture
            var copies = ToolKit.App.CreateShapeRange();
            var forms = new ShapeCarvePure.Form[areas.Count + 1];
            var tmp = Path.Combine(Path.GetTempPath(), "deepcarve-carve-" + Guid.NewGuid().ToString("N") + ".png");
            int[] labels;
            // the copies go on a layer of their own that is printed: CorelDRAW leaves a layer that is not printed (as the areas'
            // own layer) out of an export too. It is deleted with them.
            Layer reading = null, activeBefore = null;
            try { activeBefore = page.ActiveLayer; } catch { }
            try
            {
                reading = page.CreateLayer("DeepCarve shape carve reading");
                try { reading.Visible = true; reading.Editable = true; reading.Printable = true; } catch { }
                for (int i = 0; i < areas.Count; i++)
                {
                    var c = areas[i].S.Duplicate();
                    c.MoveToLayer(reading);
                    try { c.Transparency.ApplyNoTransparency(); } catch { }
                    c.Fill.ApplyUniformFill(Rgb(ShapeCarvePure.CodeColor(i + 1)));
                    try { c.Outline.SetNoOutline(); } catch { }
                    copies.Add(c);
                    forms[i + 1] = areas[i].F;
                }
                Export(d, copies, page, bx, by, bw, bh, tmp, pw, ph, ppi, false);
                var (gw, gh, rgb) = ReadRgb(tmp);
                pw = gw; ph = gh;
                labels = new int[pw * ph];
                for (int i = 0; i < labels.Length; i++)
                {
                    if (rgb[i * 4 + 3] < 128) continue;
                    int code = ShapeCarvePure.CodeOf(rgb[i * 4 + 2], rgb[i * 4 + 1], rgb[i * 4]);   // Bgra32
                    labels[i] = code >= 1 && code <= areas.Count ? code : 0;
                }
            }
            finally
            {
                try { if (copies.Count > 0) copies.Delete(); } catch (Exception ex) { Log.Write("tools: shape carve: the areas' copies were not deleted (" + ex.GetType().Name + ")"); }
                try { reading?.Delete(); } catch (Exception ex) { Log.Write("tools: shape carve: the reading layer was not deleted (" + ex.GetType().Name + ")"); }
                try { activeBefore?.Activate(); } catch { }
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
            var frac = ShapeCarvePure.Depths(labels, pw, ph, areas.Count, i => forms[i]);
            var depth = Depth;
            var png = GrayPng(pw, ph, frac, labels);
            var name = ShapeCarvePure.FileName(id, png) + ".png";
            File.WriteAllBytes(Path.Combine(Folder, name), png);
            // the old heatmap and stages go
            foreach (var s in AllOn(page).ToList())
            {
                var m = ShapeCarvePure.MapInfo.Parse(ToolKit.GetTag(s, ShapeCarvePure.MapTag));
                if ((m != null && m.Id == id) || ShapeCarvePure.StageId(ToolKit.GetTag(s, ShapeCarvePure.StageTag)) == id) Delete(s);
            }
            // the heatmap picture over the emblem
            var mapLayer = LayerOn(page, ShapeCarvePure.MapLayer, false);
            // under the areas, so a click on the emblem picks an area, not the heatmap
            var areaLayer = areas[0].S.Layer;
            try { if (areaLayer != null && areaLayer.Name == ShapeCarvePure.AreaLayer) mapLayer.MoveBelow(areaLayer); } catch { }
            var pic = Import(d, mapLayer, Path.Combine(Folder, name));
            pic.SetBoundingBox(bx, by, bw, bh, false, cdrReferencePoint.cdrBottomLeft);
            try { pic.Transparency.ApplyUniformTransparency(MapSeeThrough); } catch { }
            ToolKit.SetTag(pic, ShapeCarvePure.MapTag, new ShapeCarvePure.MapInfo { Id = id, Depth = depth, File = name, Box = new[] { bx, by, bw, bh } }.ToJson());
            ToolKit.SetTag(pic, PlotDraw.Tag, "omit");
            try { pic.Name = "Shape carve heatmap"; } catch { }
            int n = MakeStages(d, page, id, frac, labels, pw, ph, bx, by, bw / pw, bh / ph);
            Log.Write("tools: shape carve " + id + ": " + areas.Count + " area(s) at " + ppi + " ppi, heatmap " + name + ", " + n + " stage(s), deepest " + Inch(depth));
            return new Built { File = name, Stages = n, Depth = depth };
        }

        /// <summary>The blast stages of the depths given, as outlines on the stage layers (printed). left, bottom: the
        /// picture's lower left corner; sx, sy: inches per pixel. -> how many stages have something in them.</summary>
        private static int MakeStages(Document d, Page page, string id, float[] frac, int[] labels, int w, int h, double left, double bottom, double sx, double sy)
        {
            int n = Stages, made = 0;
            for (int k = 1; k <= n; k++)
            {
                var loops = ShapeCarvePure.Outlines(ShapeCarvePure.Stage(frac, labels, k, n), w, h);
                if (loops.Count == 0) continue;
                var layer = LayerOn(page, ShapeCarvePure.StageLayer(k), true);
                var s = Curve(d, layer, loops, left, bottom + h * sy, sx, sy);
                if (s == null) continue;
                try { s.Fill.ApplyNoFill(); } catch { }
                try { s.Outline.SetProperties(StageLine, Color: Rgb(StageColor[(k - 1) % StageColor.Length])); } catch { }
                ToolKit.SetTag(s, ShapeCarvePure.StageTag, ShapeCarvePure.StageJson(id, k, n));
                try { s.Name = "Blast stage " + k + " of " + n; } catch { }
                made++;
            }
            return made;
        }

        // the shapes given (and an empty frame on the box, so the picture is exactly the box) exported as a PNG
        private static void Export(Document d, ShapeRange shapes, Page page, double x, double y, double w, double h, string file, int pw, int ph, int ppi, bool smooth)
        {
            var layer = shapes.Count > 0 ? shapes[1].Layer : page.ActiveLayer;
            var frame = layer.CreateRectangle2(x, y, w, h);
            frame.Fill.ApplyNoFill(); frame.Outline.SetNoOutline();
            ShapeRange before = null;
            try { before = d.SelectionRange; } catch { }
            try
            {
                var all = ToolKit.App.CreateShapeRange();
                all.AddRange(shapes);
                all.Add(frame);
                d.ClearSelection();
                all.CreateSelection();
                var f = d.ExportBitmap(file, cdrFilter.cdrPNG, cdrExportRange.cdrSelection, cdrImageType.cdrRGBColorImage, pw, ph, ppi, ppi,
                    smooth ? cdrAntiAliasingType.cdrNormalAntiAliasing : cdrAntiAliasingType.cdrNoAntiAliasing, false, true, false, false,
                    cdrCompressionType.cdrCompressionNone, null, null);
                f.Finish();
            }
            finally
            {
                try { frame.Delete(); } catch { }
                try { d.ClearSelection(); before?.CreateSelection(); } catch { }
            }
            if (!File.Exists(file)) throw new ToolStop("CorelDRAW did not save the emblem as a picture.");
        }

        private static Shape Import(Document d, Layer layer, string file)
        {
            int before = layer.Shapes.Count;
            d.ClearSelection();
            layer.Import(file);
            if (layer.Shapes.Count - before >= 1) return layer.Shapes[1];
            var got = d.SelectionRange;
            if (got == null || got.Count == 0) throw new ToolStop("The heatmap picture did not come in. It is saved at " + file + ".");
            return got[1];
        }

        // ------------------------------------------------------------------ for the 3D views

        /// <summary>
        /// The shape carving parts among a face design's shapes (leaves), for the 3D views (Proof3DArt, FaceVector): every carve
        /// area, heatmap and blast stage goes into <paramref name="parts"/> (never drawn on the stone: the 3D view carves the
        /// heatmap instead), and each heatmap whose PNG is there gives { url, depth, at: [x, y, w, h] }, at in inches from
        /// (<paramref name="ox"/>, <paramref name="oy"/>) (y up), <paramref name="k"/> inches per drawing unit. A heatmap whose file
        /// is missing (a drawing from another PC) is said in the log once and left out: Use touched-up heatmap writes it again.
        /// Reads only.
        /// </summary>
        internal static List<object> HeatFor(IEnumerable<Shape> leaves, double ox, double oy, double k, List<Shape> parts, string prefix)
        {
            var list = new List<object>();
            var root = FolderPath;
            foreach (var s in leaves ?? Enumerable.Empty<Shape>())
            {
                string area = null, map = null, stage = null;
                try { area = ToolKit.GetTag(s, ShapeCarvePure.AreaTag); map = ToolKit.GetTag(s, ShapeCarvePure.MapTag); stage = ToolKit.GetTag(s, ShapeCarvePure.StageTag); } catch { }
                if (area == null && map == null && stage == null) continue;
                parts?.Add(s);
                var m = ShapeCarvePure.MapInfo.Parse(map);
                if (m == null) continue;
                bool visible = true;
                try { visible = s.Visible; } catch { }
                if (!visible) continue;
                var file = root == null ? null : Path.Combine(root, m.File);
                if (file == null || !File.Exists(file)) { TellMissing(m.File); continue; }
                double x = 0, y = 0, w = 0, h = 0;
                try { s.GetBoundingBox(out x, out y, out w, out h, false); } catch { w = h = 0; }
                double[] at;
                if (w > 1e-6 && h > 1e-6) at = new[] { (x - ox) * k, (y - oy) * k, w * k, h * k };
                else if (m.Box != null) at = new[] { m.Box[0] - ox * k, m.Box[1] - oy * k, m.Box[2], m.Box[3] };   // measured 0 x 0: where it was put
                else continue;
                list.Add(new { url = prefix + ShapeCarvePure.UrlPart + m.File, depth = Math.Round(m.Depth, 5), at = at.Select(v => Math.Round(v, 5)).ToArray() });
            }
            return list;
        }

        private static readonly HashSet<string> _missing = new HashSet<string>(StringComparer.Ordinal);
        private static void TellMissing(string name)
        {
            lock (_missing) { if (!_missing.Add(name)) return; }
            Log.Write("3d carve: a shape carving heatmap's file is not on this PC (" + name + "): that carving is shown flat. Select the heatmap and click Emblems > Use touched-up heatmap to write it again.");
        }

        // ------------------------------------------------------------------ pictures

        /// <summary>A PNG read as gray (0..255); a see-through pixel reads as white when <paramref name="clearIsWhite"/>.</summary>
        internal static (int W, int H, byte[] Gray) ReadGray(string file, bool clearIsWhite)
        {
            var (w, h, px) = ReadRgb(file);
            var g = new byte[w * h];
            for (int i = 0; i < g.Length; i++)
            {
                int b = px[i * 4], gg = px[i * 4 + 1], r = px[i * 4 + 2], a = px[i * 4 + 3];
                int v = (int)Math.Round(0.299 * r + 0.587 * gg + 0.114 * b);
                g[i] = (byte)(clearIsWhite && a < 128 ? 255 : v);
            }
            return (w, h, g);
        }

        /// <summary>A PNG read as Bgra32 bytes.</summary>
        internal static (int W, int H, byte[] Bgra) ReadRgb(string file)
        {
            BitmapSource src;
            using (var fs = File.OpenRead(file)) src = BitmapFrame.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight;
            var px = new byte[w * h * 4];
            bgra.CopyPixels(px, w * 4, 0);
            return (w, h, px);
        }

        /// <summary>The heatmap as an 8-bit gray PNG: dark = deep, white = the face (also off the areas).</summary>
        internal static byte[] GrayPng(int w, int h, float[] frac, int[] labels)
        {
            var px = new byte[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = labels != null && labels[i] == 0 ? (byte)255 : ShapeCarvePure.Gray(frac[i]);
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Gray8, null, px, w);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }
    }
}
