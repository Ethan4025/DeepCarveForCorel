using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using static DeepCarve.Corel.Tools.LinesGeometry;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// "Check for blastable lines": finds the parts of the artwork narrower than the thinnest line the shop
    /// can blast (setting "lines.blast-min", 0.08 in to start with), and marks them on a layer "Thin lines"
    /// that does not print. The artwork itself is never changed.
    ///
    /// How a filled shape is measured: it is shrunk by half the minimum and grown back by the same amount
    /// (an "opening"). Every part narrower than the minimum disappears when it is shrunk and does not come
    /// back, so what the opening lost is exactly the thin parts (and sharp points thinner than the minimum).
    /// Tiny slivers the opening shaves off ordinary corners are ignored. A shape that disappears completely
    /// is thin everywhere. In shop grayscale, the frost counters on top of a black piece are taken out of
    /// it first, so the ring of an "O" is measured, not the whole disc. Outlines (no fill) thinner than the
    /// minimum count as thin lines too; hairlines (cutting lines) do not.
    /// </summary>
    internal static class Blastable
    {
        /// <summary>The setting: the thinnest line that can be blasted, in inches.</summary>
        internal const string MinKey = "lines.blast-min";
        /// <summary>The layer the thin spots are marked on (never printed).</summary>
        internal const string ThinLayer = "Thin lines";
        /// <summary>Outlines this thin or thinner are cutting or guide lines, not blasted strokes.</summary>
        private const double Hairline = 0.005;

        /// <summary>
        /// The thinnest blastable line now: the one set for this check, else the stencil stroke width
        /// (lines.stencil, the same shop rule), else 0.08 in.
        /// </summary>
        internal static double Min() => ToolSettings.Number(MinKey, ToolSettings.Number("lines.stencil", 0.08));

        internal sealed class Spot
        {
            /// <summary>The thin part (a closed area), or for a thin outline the outline's path.</summary>
            public Curve Path;
            public bool Outline;
            public double Width;   // the outline's width (outlines only)
        }

        internal sealed class Scan
        {
            public readonly List<Spot> Spots = new List<Spot>();
            /// <summary>Shapes with at least one thin spot.</summary>
            public int Shapes;
            public int Checked;
            /// <summary>Filled shapes that could not be measured (open shapes, effects CorelDRAW refuses to contour).</summary>
            public int Skipped;
            public int Areas => Spots.Count(s => !s.Outline);
            public int Outlines => Spots.Count(s => s.Outline);
        }

        // ------------------------------------------------------------------ the tool

        internal static void Run(ToolArgs a)
        {
            const string title = "Check for blastable lines";
            if (a.Ctrl)
            {
                var def = ToolCatalog.Setting(MinKey);
                var v = ToolDialogs.AskNumber(title, "The thinnest line the shop can blast:", Min(), "in", def?.Min ?? 0.005, def?.Max ?? 1);
                if (v == null) return;
                ToolSettings.SetNumber(MinKey, v.Value);
            }
            double min = Min();
            bool every = a.Shift;
            bool page = false;
            Box area = null;   // the selection's box (selection checks only replace the marks inside it)
            var scan = ToolKit.Look(d =>
            {
                var sel = ToolKit.Selection(0);
                page = sel == null || sel.Count == 0;
                if (!page)
                {
                    try
                    {
                        double x, y, w, h;
                        sel.GetBoundingBox(out x, out y, out w, out h, true);
                        area = new Box { X = x - min, Y = y - min, W = w + 2 * min, H = h + 2 * min };
                    }
                    catch { area = null; }
                }
                var leaves = page ? PageLeaves(d.ActivePage) : Leaves(sel);
                return Find(leaves, min, every);
            });
            var where = page ? "on this page" : "in the selection";
            Log.Write("tools: lines.blast-check " + ToolDialogs.Num(min) + " in, checked " + scan.Checked + ", areas " + scan.Areas + ", outlines " + scan.Outlines + ", skipped " + scan.Skipped);

            if (scan.Spots.Count == 0)
            {
                if (ToolKit.Look(d => page ? HasMarks(d.ActivePage, ThinLayer) : CountMarksIn(d.ActivePage, area) > 0))
                    ToolKit.Run(title, d => { if (page) ClearMarks(d.ActivePage, ThinLayer); else ClearMarksIn(d.ActivePage, area); });
                var ok = scan.Checked == 0
                    ? "There is no " + (every ? "filled artwork" : "dark artwork or lettering") + " " + where + " to check." + (every ? "" : " Shift checks every color.")
                    : "Everything " + where + " is at least " + LinesTools.In(min) + " wide: it can be blasted.";
                if (scan.Skipped > 0) ok += "\n\n" + Skipped(scan.Skipped);
                ToolDialogs.Info(title, ok);
                return;
            }

            ToolKit.Run(title, d => MarkAll(d.ActivePage, scan.Spots, min, page ? null : area, page));
            var msg = new List<string>();
            if (scan.Areas > 0)
                msg.Add("Found " + scan.Areas + (scan.Areas == 1 ? " spot" : " spots") + " narrower than " + LinesTools.In(min) + " " + where
                    + " (in " + scan.Shapes + (scan.Shapes == 1 ? " shape" : " shapes") + "): filled in red and circled.");
            if (scan.Outlines > 0)
                msg.Add(scan.Outlines + (scan.Outlines == 1 ? " outline is" : " outlines are") + " thinner than " + LinesTools.In(min) + ": drawn in orange.");
            msg.Add("The marks are on the layer \"" + ThinLayer + "\", which does not print. Make those parts wider (Lines > Contour with a plain number, or Match stencil stroke width), check again, and delete the layer when you are done.");
            if (scan.Skipped > 0) msg.Add(Skipped(scan.Skipped));
            ToolDialogs.Info(title, string.Join("\n\n", msg));
        }

        private static string Skipped(int n) =>
            n + (n == 1 ? " shape" : " shapes") + " could not be measured (open lines, or effects). \"Mark open lines\" and \"Hide effects\" (Effects menu) help with those.";

        /// <summary>A box on the page, in inches (x, y is the lower left corner).</summary>
        private sealed class Box
        {
            public double X, Y, W, H;
            public bool HasCentreOf(Shape s)
            {
                try
                {
                    double x, y, w, h;
                    s.GetBoundingBox(out x, out y, out w, out h, false);
                    double cx = x + w / 2, cy = y + h / 2;
                    return cx >= X && cx <= X + W && cy >= Y && cy <= Y + H;
                }
                catch { return false; }
            }
        }

        // the "Thin lines" layer of the page, or null
        private static Layer FindThinLayer(Page page)
        {
            try
            {
                foreach (Layer l in page.Layers)
                {
                    try { if (!l.Master && l.Name == ThinLayer) return l; } catch { }
                }
            }
            catch { }
            return null;
        }

        // the marks centred inside the box (a null box: none, so nothing of the page is lost)
        private static List<Shape> MarksIn(Page page, Box box)
        {
            var list = new List<Shape>();
            var l = box == null ? null : FindThinLayer(page);
            if (l == null) return list;
            foreach (Shape s in l.Shapes) if (box.HasCentreOf(s)) list.Add(s);
            return list;
        }

        private static int CountMarksIn(Page page, Box box) => MarksIn(page, box).Count;

        /// <summary>Takes away only the marks inside the selection's box; the marks for the rest of the page stay.</summary>
        private static void ClearMarksIn(Page page, Box box)
        {
            foreach (var s in MarksIn(page, box))
            {
                try { s.Delete(); } catch { }
            }
        }

        /// <summary>
        /// Marks the spots. A page check starts the layer afresh; a selection check (<paramref name="wholePage"/>
        /// false) only replaces the marks inside the selection's box and keeps the others.
        /// </summary>
        private static void MarkAll(Page page, List<Spot> spots, double min, Box box, bool wholePage)
        {
            Layer layer;
            var existing = wholePage ? null : FindThinLayer(page);
            if (existing == null) layer = MarkLayer(page, ThinLayer);   // made, or emptied for a page check
            else
            {
                ClearMarksIn(page, box);
                layer = existing;
                try { layer.Visible = true; layer.Editable = true; layer.Printable = false; } catch { }
            }
            var red = Rgb(220, 0, 0);
            var orange = Rgb(255, 140, 0);
            foreach (var sp in spots)
            {
                try
                {
                    if (sp.Outline)
                    {
                        Mark(layer, sp.Path, orange, Math.Max(0.02, sp.Width), false);
                        continue;
                    }
                    var m = layer.CreateCurve(sp.Path.GetCopy());
                    m.Fill.ApplyUniformFill(red);
                    m.Outline.SetProperties(0.005, Color: red);
                    // a circle round it, so a small spot can be found on a big stone
                    double x, y, w, h;
                    sp.Path.GetBoundingBox(out x, out y, out w, out h);
                    double r = Math.Max(min * 2, Math.Sqrt(w * w + h * h) / 2 + min);
                    var ring = layer.CreateEllipse2(x + w / 2, y + h / 2, r, r);
                    ring.Fill.ApplyNoFill();
                    ring.Outline.SetProperties(0.015, Color: red);
                }
                catch (Exception ex) { Log.Write("tools: thin spot not marked: " + ex.Message); }
            }
        }

        // ------------------------------------------------------------------ measuring

        /// <summary>
        /// The thin spots of these shapes (inches; call inside ToolKit.Look or ToolKit.Run). Nothing in the
        /// drawing changes. <paramref name="every"/>: measure every filled shape, not only dark ones and text.
        /// </summary>
        internal static Scan Find(List<Shape> leaves, double min, bool every)
        {
            var scan = new Scan();
            leaves = leaves.Where(Counts).ToList();
            var boxes = leaves.ToDictionary(s => s, BoxOf);
            foreach (var s in leaves)
            {
                try
                {
                    var path = PathOf(s);
                    if (path == null) continue;
                    double w = OutlineWidth(s);
                    bool filled = HasFill(s);
                    // a filled shape that is not dark (granite, frost, white panels) is not blasted: neither its
                    // fill nor its outline is checked, unless Shift asks for every colour
                    if (filled && !(every || IsDark(s) || (ToolKit.IsText(s) && !Light(s)))) continue;
                    int before = scan.Spots.Count;
                    if (!filled)
                    {
                        // a line: its outline is the stroke
                        if (w <= Hairline) continue;
                        scan.Checked++;
                        if (w < min - 1e-6) scan.Spots.Add(new Spot { Path = path.GetCopy(), Outline = true, Width = w });
                    }
                    else
                    {
                        scan.Checked++;
                        if (!AllClosed(path)) { scan.Skipped++; continue; }
                        var area = path.GetCopy();
                        if (w > 0) area = Grow(area, w / 2) ?? area;   // the outline makes the piece wider
                        if (!every) area = WithoutCounters(s, area, leaves, boxes);
                        if (area == null) continue;
                        foreach (var c in ThinParts(area, min)) scan.Spots.Add(new Spot { Path = c });
                    }
                    if (scan.Spots.Count > before) scan.Shapes++;
                }
                catch (Exception ex)
                {
                    scan.Skipped++;
                    Log.Write("tools: blastable check skipped a shape: " + ex.Message);
                }
            }
            return scan;
        }

        // shapes that can be measured: not bitmaps, effect groups or our marks; on printing layers that are not notes
        private static bool Counts(Shape s)
        {
            try
            {
                var t = s.Type;
                if (t != cdrShapeType.cdrCurveShape && t != cdrShapeType.cdrRectangleShape && t != cdrShapeType.cdrEllipseShape
                    && t != cdrShapeType.cdrPolygonShape && t != cdrShapeType.cdrTextShape && t != cdrShapeType.cdrPerfectShape) return false;
                var l = s.Layer;
                if (l == null) return true;
                if (l.Name == ThinLayer || IsMark(s) || ShapesPreview.IsPreviewLayer(l)) return false;
                if (string.Equals(l.Name, "Notes", StringComparison.OrdinalIgnoreCase)) return false;
                return l.Printable;
            }
            catch { return false; }
        }

        // a text fill that is white or very light (lettering knocked out of a panel is measured with the panel, not on its own)
        private static bool Light(Shape s)
        {
            var k = ToolKit.GrayK(s);
            return k >= 0 && k < 50;
        }

        /// <summary>The piece with the lighter shapes lying on it (frost counters, white lettering) taken out.</summary>
        private static Curve WithoutCounters(Shape s, Curve area, List<Shape> leaves, Dictionary<Shape, LinesBox> boxes)
        {
            var box = boxes[s];
            foreach (var c in leaves)
            {
                if (c == s || !box.Meets(boxes[c])) continue;
                if (!HasFill(c) || IsDark(c)) continue;
                try
                {
                    if (!c.OrderIsInFrontOf(s)) continue;
                    var cp = PathOf(c);
                    if (cp == null || !AllClosed(cp)) continue;
                    var next = Subtract(area, cp);
                    if (next == null) return null;   // covered completely: nothing of this piece shows
                    area = next;
                }
                catch (Exception ex) { Log.Write("tools: blastable counter not taken out: " + ex.Message); }
            }
            return area;
        }

        /// <summary>a minus b (null when nothing is left). Done as a XOR with their overlap, which does not depend on argument order.</summary>
        internal static Curve Subtract(Curve a, Curve b)
        {
            var overlap = a.WeldEx(b, cdrWeldMethod.cdrWeldMethodIntersect);
            if (Empty(overlap)) return a;
            var rest = a.WeldEx(overlap, cdrWeldMethod.cdrWeldMethodXor);
            return Empty(rest) ? null : rest;
        }

        private static bool Empty(Curve c)
        {
            try { return c == null || c.Nodes.Count < 2 || Math.Abs(c.Area) < 1e-9; } catch { return true; }
        }

        private static Curve Grow(Curve c, double by)
        {
            try
            {
                var r = c.Contour(by, cdrContourDirection.cdrContourOutside, cdrContourEndCapType.cdrContourRoundCap, cdrContourCornerType.cdrContourCornerRound);
                return Empty(r) ? null : r;
            }
            catch { return null; }
        }

        /// <summary>
        /// The parts of a closed area narrower than <paramref name="min"/>: shrink by half of it, grow back a
        /// hair more, and keep what did not come back. Corner slivers (tiny, short) are left out.
        /// </summary>
        internal static List<Curve> ThinParts(Curve area, double min)
        {
            var list = new List<Curve>();
            double r = min / 2;
            Curve shrunk = null;
            try { shrunk = area.Contour(r, cdrContourDirection.cdrContourInside, cdrContourEndCapType.cdrContourRoundCap, cdrContourCornerType.cdrContourCornerRound); }
            catch { shrunk = null; }   // CorelDRAW refuses to shrink a shape that would vanish
            if (Empty(shrunk)) { list.Add(area.GetCopy()); return list; }   // thin everywhere
            var back = Grow(shrunk, r + Math.Max(0.0005, min * 0.01));
            if (back == null) { list.Add(area.GetCopy()); return list; }
            var kept = area.WeldEx(back, cdrWeldMethod.cdrWeldMethodIntersect);
            Curve lost = Empty(kept) ? area.GetCopy() : area.WeldEx(kept, cdrWeldMethod.cdrWeldMethodXor);
            if (Empty(lost)) return list;

            var pieces = new List<(Curve c, double x, double y, double w, double h)>();
            foreach (SubPath sp in lost.SubPaths)
            {
                try
                {
                    var c = sp.GetCopy();
                    double x, y, w, h;
                    c.GetBoundingBox(out x, out y, out w, out h);
                    pieces.Add((c, x, y, w, h));
                }
                catch { }
            }
            foreach (var p in pieces)
            {
                // a hole inside another lost part is part of that part, not a spot of its own
                bool hole = pieces.Any(o => !ReferenceEquals(o.c, p.c) && o.w * o.h > p.w * p.h
                                            && p.x >= o.x && p.y >= o.y && p.x + p.w <= o.x + o.w && p.y + p.h <= o.y + o.h
                                            && Inside(o.c, p.c));
                if (hole) continue;
                double a;
                try { a = Math.Abs(p.c.Area); } catch { continue; }
                // ordinary corners lose a sliver of about 0.2 r² that is shorter than the minimum: not a thin spot
                if (a < 0.5 * r * r || Math.Max(p.w, p.h) < min) continue;
                list.Add(p.c);
            }
            return list;
        }

        private static bool Inside(Curve outer, Curve inner)
        {
            try
            {
                foreach (Node n in inner.Nodes) return outer.IsPointInside(n.PositionX, n.PositionY);
            }
            catch { }
            return false;
        }
    }

    // ProofPreflight (the checks a proof or plot file runs first) is in ProofPreflight.cs.
}
