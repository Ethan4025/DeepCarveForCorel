using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using Mc = MonuCad;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Drawing a Monu-Cad drawing (read by the converter's Core, <see cref="Mc.MonuCadConverter"/>) into CorelDRAW, for
    /// Import Monu-Cad (Library). Every outline is built node by node with <see cref="ShapesPath"/> and
    /// <see cref="ShapesPath.ToCurve"/>, the same route the Shape Builder and the plot use (no temporary SVG or DXF file,
    /// no CorelDRAW import dialog, no curve arrays that the embedded interop types cannot pass). Inches; everything
    /// here except the pure path helpers runs inside the import's one undo step (<see cref="Pieces.RunQuiet"/>), with
    /// CorelDRAW's events off. Looks (owner, 2026-12-08): granite pieces in the shop's polished shade with the cutting
    /// outline and no piece type; lettering filled like cut lettering (the Lettering shade, letter holes kept); art and
    /// emblems as cutting outlines; the words on the hidden LETTERING_TEXT layer (Monu-Cad's own layer name).
    /// </summary>
    internal static class MonuCadDraw
    {
        /// <summary>The hidden layer with the inscription as plain words (the name Monu-Cad and the converter use).</summary>
        internal const string TextLayerName = Mc.McdLayers.Text;

        /// <summary>On each lettering block (and on its hidden words): the words of the block, lines split by "\n", so
        /// Letter count and the proof info bar can count lettering that is outlines, not text.</summary>
        internal const string WordsTag = "DeepCarveMonuCadWords";

        /// <summary>On each top-level shape the import makes: the Monu-Cad file's name.</summary>
        internal const string SourceTag = "DeepCarveMonuCad";

        /// <summary>Space left round the drawing on each side when the import opens a new drawing (inches).</summary>
        internal const double PageMargin = 2;

        // ------------------------------------------------------------------ outlines (pure, no CorelDRAW)

        /// <summary>One Monu-Cad outline as a path, moved by (dx, dy).</summary>
        internal static ShapesPath ToPath(Mc.PathPrim p, double dx, double dy)
        {
            var path = new ShapesPath();
            Append(path, p, dx, dy);
            return path;
        }

        /// <summary>
        /// Adds one Monu-Cad outline to <paramref name="path"/> as a sub-path: straight sides as lines, arcs (bulges) as
        /// Beziers of at most 90 degrees. A closed outline ends with Close and no line back to its start (CorelDRAW draws
        /// that side); when its closing side is an arc but another side is straight, it starts after a straight side, so the
        /// closing side is straight and no node is doubled. False when there is nothing to draw.
        /// </summary>
        internal static bool Append(ShapesPath path, Mc.PathPrim p, double dx, double dy)
        {
            var v = p?.V;
            if (v == null || v.Count < 2) return false;
            int n = v.Count, s = 0;
            if (p.Closed && !Straight(v[n - 1]))
            {
                for (int i = 0; i < n; i++)
                    if (Straight(v[i])) { s = (i + 1) % n; break; }
            }
            Mc.Vtx At(int i) => v[(s + i) % n];
            var first = At(0);
            path.MoveTo(first.X + dx, first.Y + dy);
            int segs = p.Closed ? n : n - 1;
            for (int i = 0; i < segs; i++)
            {
                var a = At(i);
                var b = At(i + 1);
                bool closing = p.Closed && i == n - 1;
                var bez = Straight(a) ? null : Mc.ArcSegments.ToBeziers(a, b);
                if (bez == null || bez.Count == 0)
                {
                    if (!closing) path.LineTo(b.X + dx, b.Y + dy);
                    continue;
                }
                foreach (var z in bez) path.CurveTo(z.P1.X + dx, z.P1.Y + dy, z.P2.X + dx, z.P2.Y + dy, z.P3.X + dx, z.P3.Y + dy);
            }
            if (p.Closed) path.Close();
            return true;
        }

        private static bool Straight(Mc.Vtx v) => Math.Abs(v.Bulge) < 1e-9;

        /// <summary>xmin, ymin, xmax, ymax of an outline (arcs sampled).</summary>
        internal static double[] Box(Mc.PathPrim p) => Mc.Geom.Bounds(new Mc.Prim[] { p });

        /// <summary>
        /// A lettering block's frames (Monu-Cad's box round a block of lettering, <see cref="MonuCadPlan.Frame"/>; also
        /// when the block's font is missing and the frame is its only outline). A frame is drawn as a cutting outline,
        /// never filled (filled, it would turn every letter inside it into a hole, or alone be a solid cut panel).
        /// </summary>
        internal static List<Mc.PathPrim> Frames(IList<Mc.PathPrim> block, double linesHeight) => MonuCadPlan.Frames(block, linesHeight);

        // ------------------------------------------------------------------ the drawing, page and layers

        /// <summary>
        /// Opens a new drawing when none is open (before the undo step: a new drawing has nothing to undo). True when one
        /// was opened; then <see cref="FitPage"/> sizes its page inside the step.
        /// </summary>
        internal static bool NewDocumentIfNone()
        {
            var app = ToolKit.App;
            if (app == null) throw new ToolStop("CorelDRAW is not available to DeepCarve yet.");
            Document d = null;
            try { d = app.ActiveDocument; } catch { }
            if (d != null) return false;
            app.CreateDocument();
            return true;
        }

        /// <summary>A new drawing's page: the drawing plus <see cref="PageMargin"/> on each side (landscape when wider).
        /// Never used on a page that was already open.</summary>
        internal static void FitPage(Page page, double width, double height)
        {
            page.SetSize(Math.Max(1, width) + 2 * PageMargin, Math.Max(1, height) + 2 * PageMargin);
        }

        /// <summary>The move that puts the point (cx, cy) of the Monu-Cad drawing on the middle of the page.</summary>
        internal static (double Dx, double Dy) CenterOnPage(Page page, double cx, double cy) => (page.CenterX - cx, page.CenterY - cy);

        /// <summary>The move that puts the point (cx, cy) on the middle of a shape (an emblem on the selected piece).</summary>
        internal static (double Dx, double Dy) CenterOnShape(Shape s, double cx, double cy)
        {
            s.GetBoundingBox(out var x, out var y, out var w, out var h);
            return (x + w / 2 - cx, y + h / 2 - cy);
        }

        /// <summary>
        /// The layer the import draws on: the active layer when it can take drawing, else the page's first such layer.
        /// Never a locked, hidden, master or special layer, one of DeepCarve's mark layers (joint lines, info bar), the
        /// shape preview or the hidden LETTERING_TEXT layer.
        /// </summary>
        internal static Layer DrawingLayer(Document d)
        {
            Layer active = null;
            try { active = d.ActiveLayer; } catch { }
            if (Fits(active)) return active;
            foreach (var l in LinesGeometry.UsableLayers(d.ActivePage))
                if (Fits(l)) return l;
            throw new ToolStop("There is no layer DeepCarve can draw on. Pick an unlocked, visible layer in Object Manager and try again.");
        }

        private static bool Fits(Layer l)
        {
            if (l == null) return false;
            try
            {
                if (l.IsSpecialLayer || l.Master || !l.Visible || !l.Editable) return false;
                var n = l.Name;
                return !LinesGeometry.IsMarkLayerName(n) && !ShapesPreview.IsPreviewLayer(l) && n != TextLayerName;
            }
            catch { return false; }
        }

        /// <summary>
        /// The page's LETTERING_TEXT layer, made when missing, opened for drawing (shown, unlocked); the layer the import
        /// draws on stays the active one. Close it again with <see cref="HideTextLayer"/> inside the same step.
        /// </summary>
        internal static Layer OpenTextLayer(Page page, Layer keepActive)
        {
            Layer l = null;
            try { l = page.Layers.Find(TextLayerName); } catch { }
            try { if (l != null && l.Master) l = null; } catch { l = null; }
            if (l == null) l = page.CreateLayer(TextLayerName);
            try { l.Visible = true; } catch { }
            try { l.Editable = true; } catch { }
            try { l.Printable = true; } catch { }
            if (keepActive != null) { try { keepActive.Activate(); } catch { } }
            return l;
        }

        /// <summary>Hides, locks and keeps off print the LETTERING_TEXT layer (locked too, so the color table and the
        /// Lines tools, which read hidden layers, leave it alone).</summary>
        internal static void HideTextLayer(Layer l)
        {
            if (l == null) return;
            try { l.Visible = false; } catch { }
            try { l.Printable = false; } catch { }
            try { l.Editable = false; } catch { }
        }

        // ------------------------------------------------------------------ drawing (inside the undo step)

        /// <summary>One outline as a curve on the layer, or null when there is nothing to draw.</summary>
        internal static Shape Draw(Layer layer, Document d, Mc.PathPrim p, double dx, double dy)
        {
            var path = new ShapesPath();
            return Append(path, p, dx, dy) ? layer.CreateCurve(path.ToCurve(d)) : null;
        }

        /// <summary>Many outlines as ONE curve (one sub-path each), or null when there is nothing to draw. One curve is
        /// far quicker to make than many, and filled it keeps the holes (CorelDRAW fills a curve odd-even).</summary>
        internal static Shape DrawCombined(Layer layer, Document d, IEnumerable<Mc.PathPrim> paths, double dx, double dy)
        {
            var path = new ShapesPath();
            bool any = false;
            foreach (var p in paths) any |= Append(path, p, dx, dy);
            return any ? layer.CreateCurve(path.ToCurve(d)) : null;
        }

        /// <summary>A granite piece: the shop's polished shade with the cutting outline, marked as a granite piece with
        /// no piece type. Left unnamed: Letter count takes a piece's name as its label, so with no name it says
        /// "Piece 1 (24 × 8 in)", as for any unnamed piece.</summary>
        internal static void PieceLook(Shape s)
        {
            LinesGeometry.CuttingOutline(s);
            s.Fill.ApplyUniformFill(ToolKit.Shade(FillsFinish.K(GraniteFinish.Polish)));
            ToolKit.SetTag(s, Pieces.PieceTag, "1");
        }

        /// <summary>A piece named by its size for the message, e.g. "the 24 × 8 in piece" (inches: the import runs
        /// with the document in inches).</summary>
        internal static string SizeLabel(Shape s)
        {
            try
            {
                s.GetBoundingBox(out _, out _, out var w, out var h);
                return "the " + ToolDialogs.Num(Math.Round(w, 2)) + " × " + ToolDialogs.Num(Math.Round(h, 2)) + " in piece";
            }
            catch { return "a piece"; }
        }

        /// <summary>
        /// One Monu-Cad lettering block: its closed letter outlines as one curve filled with the shop's Lettering shade
        /// (letter holes kept), its frame and any open bits as cutting outlines; grouped when there is more than one
        /// shape, named "Lettering: " and the words (just "Lettering" when it has none), and tagged with the words
        /// (<see cref="WordsTag"/>) only when letters were filled (<paramref name="filled"/>): a frame alone (the font is
        /// missing) is not counted. Null when the block has nothing to draw. <paramref name="made"/> collects every shape
        /// made, for undoing a failed import.
        /// </summary>
        internal static Shape DrawLettering(Layer layer, Document d, IList<Mc.PathPrim> block, string words, double linesHeight, double dx, double dy, List<Shape> made, out bool filled)
        {
            filled = false;
            var frames = Frames(block, linesHeight);
            var letters = block.Where(p => p.Closed && !frames.Contains(p)).ToList();
            var loose = block.Where(p => !p.Closed).ToList();
            var parts = new List<Shape>();
            var fill = DrawCombined(layer, d, letters, dx, dy);
            if (fill != null)
            {
                made.Add(fill);
                LinesGeometry.Solid(fill, FillsFinish.K(GraniteFinish.Lettering));
                parts.Add(fill);
            }
            var lines = DrawCombined(layer, d, frames.Concat(loose), dx, dy);
            if (lines != null)
            {
                made.Add(lines);
                LinesGeometry.CuttingOutline(lines);
                parts.Add(lines);
            }
            if (parts.Count == 0) return null;
            var top = parts.Count == 1 ? parts[0] : LinesGeometry.Range(parts).Group();
            if (top != parts[0]) made.Add(top);
            words = (words ?? "").Trim();
            try { top.Name = words.Length > 0 ? "Lettering: " + Cut(words.Replace("\n", " / "), 40) : "Lettering"; } catch { }
            filled = fill != null;
            if (filled && words.Length > 0) ToolKit.SetTag(top, WordsTag, words);
            return top;
        }

        /// <summary>Outlines drawn as one curve with the cutting outline and no fill (art), named; null when
        /// there is nothing to draw.</summary>
        internal static Shape DrawLines(Layer layer, Document d, IEnumerable<Mc.PathPrim> paths, string name, double dx, double dy, List<Shape> made)
        {
            var s = DrawCombined(layer, d, paths, dx, dy);
            if (s == null) return null;
            made.Add(s);
            LinesGeometry.CuttingOutline(s);
            try { s.Name = name; } catch { }
            return s;
        }

        /// <summary>An emblem: each outline its own curve with the cutting outline and no fill, grouped (owner: one group,
        /// so it moves as one and can be ungrouped to work on), the group named; a single outline is left ungrouped.
        /// Null when there is nothing to draw.</summary>
        internal static Shape DrawGroup(Layer layer, Document d, IEnumerable<Mc.PathPrim> paths, string name, double dx, double dy, List<Shape> made)
        {
            var parts = new List<Shape>();
            foreach (var p in paths)
            {
                var s = Draw(layer, d, p, dx, dy);
                if (s == null) continue;
                made.Add(s);
                LinesGeometry.CuttingOutline(s);
                parts.Add(s);
            }
            if (parts.Count == 0) return null;
            var top = parts.Count == 1 ? parts[0] : LinesGeometry.Range(parts).Group();
            if (top != parts[0]) made.Add(top);
            try { top.Name = name; } catch { }
            return top;
        }

        /// <summary>
        /// The words of one lettering line on the (open) LETTERING_TEXT layer: Arial, about the line's letter height,
        /// in capitals as cut, centered on <paramref name="x"/> (the middle of the line's letters, <see cref="MonuCadPlan.WordsX"/>),
        /// left off plots. Not counted from here (the layer is hidden and these carry no words
        /// tag, so nothing is counted twice): the lettering block's own <see cref="WordsTag"/> is.
        /// </summary>
        internal static Shape DrawWords(Layer textLayer, Mc.TextPrim t, double x, double dx, double dy, List<Shape> made)
        {
            var words = (t?.Text ?? "").Trim().ToUpperInvariant();
            if (words.Length == 0) return null;
            var s = textLayer.CreateArtisticText(x + dx, t.Y + dy, words, Font: "Arial",
                Size: (float)Math.Max(1, t.H / 0.7 * 72.0), Alignment: cdrAlignment.cdrCenterAlignment);
            made.Add(s);
            ToolKit.SetTag(s, PlotDraw.Tag, "omit");
            try { s.Name = "Monu-Cad words"; } catch { }
            return s;
        }

        /// <summary>Deletes what a failed import made so far (newest first), inside the same undo step.</summary>
        internal static void DeleteAll(List<Shape> made)
        {
            for (int i = made.Count - 1; i >= 0; i--) { try { made[i].Delete(); } catch { } }
            made.Clear();
        }

        internal static string Cut(string s, int max) => s == null ? "" : s.Length <= max ? s : s.Substring(0, max).TrimEnd();
    }
}
