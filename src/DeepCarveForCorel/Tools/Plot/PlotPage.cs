using System;
using System.Collections.Generic;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>The choices for a plot page (the plot panel's check boxes; the toolbar uses the saved ones).</summary>
    internal sealed class PlotOptions
    {
        /// <summary>Corner brackets around the result.</summary>
        public bool Border;
        /// <summary>Red alignment ticks around the result.</summary>
        public bool Marks;
        /// <summary>Weld overlapping pieces of the same colour into one cut line.</summary>
        public bool Optimise;
        /// <summary>Turn outlines thicker than the plot.convert-min preset into shapes.</summary>
        public bool Convert;

        private const string Key = "plot.panel";
        public static PlotOptions Saved() => ToolSettings.Get<PlotOptions>(Key) ?? new PlotOptions();
        public void Save() => ToolSettings.Put(Key, this);
    }

    /// <summary>
    /// Makes a plot page: the selection copied to a new LAST page named "Plot" (Plot 2, ...), stripped down to
    /// thin black outlines for a plotter or cutter. The design page is never changed: everything after the copy
    /// is done to the copies, which are all on the new page's layer. Text stays text.
    /// </summary>
    internal static class PlotPageMaker
    {
        private const double PageMargin = 0.5;   // around the result when the page is fitted

        /// <summary>Makes the page from the selection as one undo step and shows it. Returns a line for the user;
        /// <paramref name="off"/> is how many tagged objects or pictures were left off.</summary>
        public static string Run(PlotOptions o, out int off)
        {
            var sel = ToolKit.Selection(1, "Select the artwork to plot first.");
            var keep = PlotDraw.Range();
            int tagged = 0;
            foreach (Shape s in sel) { if (!PlotDraw.Omitted(s)) keep.Add(s); else if (!PlotDraw.AlwaysOff(s)) tagged++; }
            if (keep.Count == 0) throw new ToolStop("Everything selected is tagged to leave off the plot page. Select it and click Put back on the Plot tab first.");

            var r = ToolKit.Run("Make a plot page", doc => Make(doc, keep, o));
            off = tagged + r.Left;
            Log.Write("tools: plot page made: " + r.Pieces + " pieces, " + off + " left off");
            var line = "\"" + r.Page + "\" has " + r.Pieces + (r.Pieces == 1 ? " piece." : " pieces.");
            if (off > 0) line += " " + off + (off == 1 ? " tagged object or picture was" : " tagged objects or pictures were") + " left off.";
            return line;
        }

        private sealed class Result { public string Page; public int Pieces; public int Left; }

        private static Result Make(Document doc, ShapeRange keep, PlotOptions o)
        {
            var from = doc.ActivePage;
            var page = doc.AddPagesEx(1, from.SizeWidth, from.SizeHeight);
            page.Name = FreeName(doc);
            var layer = LayerOn(page);
            keep.CopyToLayer(layer);
            try { page.UnlockAllShapes(); } catch { }   // copies of locked shapes must take the plot outline

            int left = StripEffects(layer);
            left += DropPictures(layer.Shapes.All());
            // emblem plan 9.7 (round 5, 2026-12-09): paint and the granite inside must not change today's cut output, so
            // each shape's weld key is read BEFORE the granite tag goes (EmblemRules.PlotKey), kept as a tag on the copy
            foreach (var s in PlotDraw.Deep(layer.Shapes.All())) EmblemColours.MarkPlotKey(s);
            foreach (var s in PlotDraw.Deep(layer.Shapes.All())) PlotDraw.ClearGranite(s);

            var colours = new Dictionary<int, string>();
            foreach (Shape s in layer.Shapes.All()) colours[s.StaticID] = ColourOf(s);
            foreach (var s in PlotDraw.Deep(layer.Shapes.All())) { try { ToolKit.SetTag(s, EmblemColours.PlotKeyTag, null); } catch { } }
            if (o.Convert) ConvertOutlines(layer, colours, ToolSettings.Number("plot.convert-min"));
            if (o.Optimise) WeldSameColour(layer, colours);

            double width = ToolSettings.Number("plot.outline");
            foreach (var s in PlotDraw.Deep(layer.Shapes.All()))
            {
                try { s.Transparency.ApplyNoTransparency(); } catch { }
                if (s.Type == cdrShapeType.cdrGroupShape) continue;
                try { PlotDraw.Pen(s, PlotDraw.Black, width); } catch (Exception ex) { Log.Write("tools: plot outline skipped: " + ex.Message); }
            }

            var all = layer.Shapes.All();
            int count = all.Count;
            if (count > 0)
            {
                var b = PlotBox.Of(all);
                double gap = ToolSettings.Number("plot.mark-gap"), len = ToolSettings.Number("plot.mark-length");
                if (o.Border) PlotDraw.Corners(doc, layer, b, gap, len, PlotDraw.Black, width);
                if (o.Marks) PlotDraw.Ticks(layer, o.Border ? b.Grow(gap) : b, gap, len, PlotDraw.Red, width);
                FitPage(page, layer);
            }
            page.Activate();
            return new Result { Page = page.Name, Pieces = count, Left = left };
        }

        /// <summary>
        /// The new page's own drawing layer. Everything after the copy strips and recolours the shapes of this layer,
        /// so it must never be a layer of the design page (Page.ActiveLayer of a page that is not active can be).
        /// </summary>
        private static Layer LayerOn(Page page)
        {
            page.Activate();
            try
            {
                var l = page.ActiveLayer;
                if (l != null && !l.IsSpecialLayer && !l.Master && l.Page.Index == page.Index) return l;
            }
            catch { }
            foreach (Layer l in page.Layers)
                if (!l.IsSpecialLayer && !l.Master) return l;
            return page.CreateLayer("Plot");
        }

        /// <summary>"Plot", or "Plot 2", "Plot 3", ... when taken.</summary>
        private static string FreeName(Document doc)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Page p in doc.Pages) { try { names.Add(p.Name); } catch { } }
            if (!names.Contains("Plot")) return "Plot";
            for (int i = 2; ; i++) if (!names.Contains("Plot " + i)) return "Plot " + i;
        }

        /// <summary>
        /// Takes off what a plotter cannot follow, on the plot page's layer only: shadows, bevels, lenses,
        /// extrusions and custom effects are removed; blends and contours become plain shapes; groups are taken
        /// apart. Shapes tagged to leave off (inside groups too) are deleted. Returns how many tagged shapes went.
        /// </summary>
        private static int StripEffects(Layer layer)
        {
            int dropped = 0;
            for (int pass = 0; pass < 4; pass++)
            {
                bool changed = false;
                // effects are cleared first (that takes their shadow/extrude parts away with them); only parts
                // that are still there afterwards are deleted, so the object that carried the effect stays
                foreach (var s in PlotDraw.Deep(layer.Shapes.All()))
                {
                    try
                    {
                        if (PlotDraw.Omitted(s)) { bool count = !PlotDraw.AlwaysOff(s); s.Delete(); if (count) dropped++; changed = true; }
                        else changed |= ClearEffects(s);
                    }
                    catch { }   // a shape that went with one deleted before it
                }
                foreach (var s in PlotDraw.Deep(layer.Shapes.All()))
                {
                    try
                    {
                        var t = s.Type;
                        if (t == cdrShapeType.cdrDropShadowGroupShape || t == cdrShapeType.cdrBevelGroupShape || t == cdrShapeType.cdrExtrudeGroupShape)
                        { s.Delete(); changed = true; }
                    }
                    catch { }
                }
                foreach (Shape g in layer.Shapes.All())
                {
                    if (g.Type != cdrShapeType.cdrGroupShape) continue;
                    try { g.UngroupAll(); changed = true; } catch { }
                }
                if (!changed) break;
            }
            return dropped;
        }

        private static bool ClearEffects(Shape s)
        {
            var effects = new List<Effect>();
            try { foreach (Effect e in s.Effects) effects.Add(e); } catch { return false; }
            bool changed = false;
            foreach (var e in effects)
            {
                try
                {
                    switch (e.Type)
                    {
                        case cdrEffectType.cdrDropShadow:
                        case cdrEffectType.cdrInnerShadow:
                        case cdrEffectType.cdrLens:
                        case cdrEffectType.cdrExtrude:
                        case cdrEffectType.cdrCustomEffect:
                            e.Clear(); changed = true; break;
                        case cdrEffectType.cdrBlend:
                        case cdrEffectType.cdrContour:
                            e.Separate(); changed = true; break;
                    }
                }
                catch (Exception ex) { Log.Write("tools: plot effect kept: " + ex.Message); }
            }
            return changed;
        }

        /// <summary>Deletes pictures from the plot page, also inside PowerClips. Returns how many.</summary>
        private static int DropPictures(ShapeRange pieces)
        {
            int n = 0;
            foreach (var s in PlotDraw.Deep(pieces))
                if (PlotDraw.IsPicture(s)) { try { s.Delete(); n++; } catch { } }
            return n;
        }

        // the colour a piece showed before its fill was taken off: fill, else outline
        private static string ColourOf(Shape s)
        {
            // emblem plan 9.7 (round 5, 2026-12-09): a key read before the paint and granite were taken off wins
            var kept = ToolKit.GetTag(s, EmblemColours.PlotKeyTag);
            if (!string.IsNullOrEmpty(kept)) return kept;
            try { if (s.Fill.Type == cdrFillType.cdrUniformFill) return ColourKey(s.Fill.UniformColor); } catch { }
            try { if (s.Outline.Type != cdrOutlineType.cdrNoOutline) return ColourKey(s.Outline.Color); } catch { }
            try { return "t" + s.Fill.Type; } catch { return "?"; }
        }

        // one weld key per colour; a finish shade (Steeled .. Starburst) welds as its finish whichever table drew it (the
        // old K grays and the blue shades since 2026-12-06 can sit side by side in one drawing). Black and white keep their hex.
        private static string ColourKey(Color c)
        {
            int k = ToolKit.GrayK(c);
            if (FillsFinish.FromK(k) is GraniteFinish f && !FillsFinish.IsPlain(f)) return "k" + k;
            return "c" + c.HexValue;
        }

        /// <summary>Outlines thicker than <paramref name="min"/> become filled shapes, so the cutter follows both edges of the stroke.</summary>
        private static void ConvertOutlines(Layer layer, Dictionary<int, string> colours, double min)
        {
            foreach (Shape s in layer.Shapes.All())
            {
                try
                {
                    if (!s.CanHaveOutline || s.Outline.Type == cdrOutlineType.cdrNoOutline || s.Outline.Width <= min + 1e-9) continue;
                    var key = ColourKey(s.Outline.Color);
                    var o = s.Outline.ConvertToObject();
                    if (o != null) colours[o.StaticID] = key;
                }
                catch (Exception ex) { Log.Write("tools: plot outline not converted: " + ex.Message); }
            }
        }

        /// <summary>Welds overlapping pieces of the same colour into one (text stays text and is left out).</summary>
        private static void WeldSameColour(Layer layer, Dictionary<int, string> colours)
        {
            var byColour = new Dictionary<string, List<Shape>>();
            foreach (Shape s in layer.Shapes.All())
            {
                if (s.Type == cdrShapeType.cdrTextShape || PlotDraw.PowerClipOf(s) != null) continue;
                if (!colours.TryGetValue(s.StaticID, out var key)) continue;
                if (!byColour.TryGetValue(key, out var list)) byColour[key] = list = new List<Shape>();
                list.Add(s);
            }
            foreach (var list in byColour.Values)
                for (int i = 0; i < list.Count; i++)
                    while (WeldOne(list, i)) { }
        }

        // welds the first piece after list[i] that overlaps it into it; false when there is none
        private static bool WeldOne(List<Shape> list, int i)
        {
            var bi = PlotBox.Of(list[i]);
            for (int j = i + 1; j < list.Count; j++)
            {
                if (!bi.Overlaps(PlotBox.Of(list[j]))) continue;
                try
                {
                    var w = list[i].Weld(list[j]);
                    if (w == null) continue;
                    list[i] = w;
                    list.RemoveAt(j);
                    return true;
                }
                catch (Exception ex) { Log.Write("tools: plot weld skipped: " + ex.Message); }
            }
            return false;
        }

        /// <summary>Sizes the plot page (only that page) to its shapes plus a margin, and centres them on it.</summary>
        private static void FitPage(Page page, Layer layer)
        {
            var all = layer.Shapes.All();
            var b = PlotBox.Of(all);
            page.SetSize(Math.Max(0.1, b.W + 2 * PageMargin), Math.Max(0.1, b.H + 2 * PageMargin));
            // SetSize keeps the shapes where they were on the page but shifts their coordinates: measure again
            b = PlotBox.Of(all);
            all.Move(page.CenterX - b.CX, page.CenterY - b.CY);
        }
    }
}
