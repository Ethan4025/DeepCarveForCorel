using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Builds V-cut panels: a K10 frost panel with K100 hard lines and K10 frost bands around it, around the
    /// selected panel shapes and around selected lettering that is not inside a panel. Re-running it on a
    /// panel it built (or any set of concentric panel lines) rebuilds that panel.
    /// </summary>
    internal static class PanelsBuilder
    {
        /// <summary>Kept on every piece this builds: "panel" (the frost panel), "ring" (a line or band) or
        /// "outline" (the one combined cutting outline), so a rebuild knows its own pieces.</summary>
        public const string Tag = "DeepCarvePanel";

        private const double CutLine = 0.003;

        // one outline a panel could be built on: a whole shape, or one closed path of a combined panel curve
        private sealed class Candidate
        {
            public Shape Owner;
            public int Sub;   // 0 = the whole shape, else the n-th path of it
            public double L, T, R, B;
            public double Area => (R - L) * (T - B);
        }

        // concentric shapes that make one panel, and the outline the new panel is built on
        private sealed class Cluster
        {
            public readonly List<Shape> Shapes = new List<Shape>();
            public double L, T, R, B;
            public Candidate Base;
            /// <summary>The shape the panel is built on stays (offset panels, and granite, colour or picture shapes).</summary>
            public bool KeepOwner;
            /// <summary>The old panel pieces the rebuild removes.</summary>
            public readonly List<Shape> Remove = new List<Shape>();
            public bool Contains(double x, double y) => x >= L && x <= R && y >= B && y <= T;
        }

        private sealed class Plan
        {
            public readonly List<Shape> Texts = new List<Shape>();
            public readonly List<Cluster> Clusters = new List<Cluster>();
        }

        /// <summary>Builds with <paramref name="o"/> around the selection. Returns a note for the user, null when
        /// it was built with nothing to add, or "" when the user cancelled (nothing changed).</summary>
        public static string Build(PanelsOptions o, string undoName = "Build panel")
        {
            o.Check();
            var sel = ToolKit.Selection(1, "Select the lettering, or a panel shape, first.");
            var plan = ToolKit.Look(doc => MakePlan(sel, o));
            // shapes we did not build are only removed after the user says so (an old panel from elsewhere,
            // or a stone outline that happens to be centred on the panel)
            int foreign = plan.Clusters.Sum(c => c.Remove.Count(s => ToolKit.GetTag(s, Tag) == null && !(s.StaticID == c.Base.Owner.StaticID && c.Shapes.Count == 1)));
            if (foreign > 0 && !ToolDialogs.Confirm(undoName,
                    foreign + (foreign == 1 ? " selected shape is" : " selected shapes are") + " centered on the panel and look like old panel lines. "
                    + "They will be replaced by the new panel (Ctrl+Z undoes it).\n\nGo on?", "Replace them", "Cancel"))
                return "";
            List<string> notes;
            try { notes = ToolKit.Run(undoName, doc => Execute(doc, plan, o)); }
            catch (InvalidOperationException ex)
            {
                // a contour CorelDRAW would not make, part way through: the half-built panel is one undo step
                Log.Write("tools: panels: build stopped: " + ex.Message);
                throw new ToolStop("CorelDRAW could not make the panel lines on this shape, so the panel is not finished. Press Ctrl+Z to take it back.");
            }
            Log.Write("tools: panels: built " + o.Type + " (" + plan.Clusters.Count + " shape panels, " + plan.Texts.Count + " text objects)");
            return notes.Count == 0 ? null : string.Join("\n", notes);
        }

        // ------------------------------------------------------------------ looking first (no changes)

        private static Plan MakePlan(ShapeRange sel, PanelsOptions o)
        {
            var plan = new Plan();
            var shapes = new List<Shape>();
            PanelsTools.CheckUnlocked(sel);
            foreach (Shape s in sel)
            {
                if (PanelsText.IsText(s)) { plan.Texts.Add(s); continue; }
                if (HasPowerClip(s)) throw new ToolStop("A selected shape has artwork placed inside it (PowerClip). Select the panel shape and the lettering only.");
                switch (s.Type)
                {
                    case cdrShapeType.cdrTextShape:
                        throw new ToolStop("Text on a path cannot go in a panel. Select straight lettering.");
                    case cdrShapeType.cdrRectangleShape:
                    case cdrShapeType.cdrEllipseShape:
                    case cdrShapeType.cdrPolygonShape:
                    case cdrShapeType.cdrPerfectShape:
                        shapes.Add(s);
                        break;
                    case cdrShapeType.cdrCurveShape:
                        if (!Closed(s)) throw new ToolStop("A selected line is not closed. A panel needs a closed shape.");
                        shapes.Add(s);
                        break;
                    case cdrShapeType.cdrGroupShape:
                        throw new ToolStop("Ungroup the lettering and panel first (Ctrl+U), then build the panel.");
                    default:
                        throw new ToolStop("Select only lettering and panel shapes (no pictures or effects).");
                }
            }

            foreach (var s in shapes.OrderByDescending(s => (s.RightX - s.LeftX) * (s.TopY - s.BottomY)))
            {
                var c = plan.Clusters.FirstOrDefault(k => Concentric(k, s));
                if (c == null) { c = new Cluster { L = s.LeftX, T = s.TopY, R = s.RightX, B = s.BottomY }; plan.Clusters.Add(c); }
                c.Shapes.Add(s);
            }

            double inward = (o.Inside ? o.Thickness() : 0) + Math.Max(0, -o.Offset);
            foreach (var c in plan.Clusters)
            {
                var all = c.Shapes.SelectMany(Candidates).ToList();
                // offset or "to inside": the outermost edge is the reference; otherwise the frost panel (innermost)
                c.Base = o.Offset != 0 || o.Inside ? all.OrderByDescending(k => k.Area).First() : all.OrderBy(k => k.Area).First();
                double half = Math.Min(c.Base.R - c.Base.L, c.Base.T - c.Base.B) / 2;
                if (inward >= half - 0.01)
                    throw new ToolStop("The panel lines do not fit inside the selected shape. Make the offset or the lines smaller, or untick To inside.");

                // the old panel's pieces go; the shape built on stays when the panel is offset from it, and a
                // granite, colour or picture shape is never removed (the panel is built on a copy of it)
                var owner = c.Base.Owner;
                c.KeepOwner = (o.Offset != 0 && c.Base.Sub == 0) || !PanelPiece(owner);
                foreach (var s in c.Shapes)
                {
                    bool isOwner = s.StaticID == owner.StaticID;
                    if (isOwner ? !c.KeepOwner : PanelPiece(s)) c.Remove.Add(s);
                }
            }
            if (plan.Texts.Count == 0 && plan.Clusters.Count == 0) throw new ToolStop("Select the lettering, or a panel shape, first.");
            return plan;
        }

        private static bool HasPowerClip(Shape s)
        {
            try { var pc = s.PowerClip; return pc != null && pc.Shapes.Count > 0; } catch { return false; }
        }

        private static bool Closed(Shape s)
        {
            try { foreach (SubPath p in s.Curve.SubPaths) if (!p.Closed) return false; return true; }
            catch { return false; }
        }

        // same middle (within a little) and inside the cluster's outermost shape: lines of one panel
        private static bool Concentric(Cluster c, Shape s)
        {
            double tol = Math.Max(0.03, 0.02 * Math.Min(c.R - c.L, c.T - c.B));
            return Math.Abs((s.LeftX + s.RightX) / 2 - (c.L + c.R) / 2) <= tol
                && Math.Abs((s.TopY + s.BottomY) / 2 - (c.T + c.B) / 2) <= tol
                && s.LeftX >= c.L - tol && s.RightX <= c.R + tol && s.BottomY >= c.B - tol && s.TopY <= c.T + tol;
        }

        // panel pieces made of several paths (rings, cutting outlines) offer each path as its own outline
        private static IEnumerable<Candidate> Candidates(Shape s)
        {
            int paths = 1;
            try { if (s.Type == cdrShapeType.cdrCurveShape) paths = s.Curve.SubPaths.Count; } catch { }
            if (paths > 1 && PanelPiece(s))
            {
                for (int i = 1; i <= paths; i++)
                {
                    var box = s.Curve.SubPaths[i].BoundingBox;
                    yield return new Candidate { Owner = s, Sub = i, L = box.Left, T = box.Top, R = box.Right, B = box.Bottom };
                }
                yield break;
            }
            yield return new Candidate { Owner = s, L = s.LeftX, T = s.TopY, R = s.RightX, B = s.BottomY };
        }

        /// <summary>A piece of an old panel, which a rebuild may replace: one we built, or a plain gray,
        /// black or unfilled shape. Granite, colour and pictures never are.</summary>
        private static bool PanelPiece(Shape s)
        {
            if (ToolKit.GetTag(s, Tag) != null) return true;
            if (ToolKit.GrayK(s) >= 0) return true;
            try { return s.Fill.Type == cdrFillType.cdrNoFill; } catch { return false; }
        }

        // ------------------------------------------------------------------ building (inside ToolKit.Run)

        private static List<string> Execute(Document doc, Plan plan, PanelsOptions o)
        {
            var notes = new List<string>();
            var made = new List<Shape>();

            var lines = new List<Shape>();
            foreach (var t in plan.Texts) lines.AddRange(PanelsText.SplitLines(t));

            var outside = new List<Shape>();
            foreach (var line in lines)
            {
                double cx = (line.LeftX + line.RightX) / 2, cy = (line.TopY + line.BottomY) / 2;
                if (!plan.Clusters.Any(c => c.Contains(cx, cy))) outside.Add(line);
            }

            foreach (var c in plan.Clusters) made.AddRange(FromShape(c, o, notes));
            if (outside.Count > 0) made.AddRange(AroundText(outside, o, notes));

            doc.ClearSelection();
            foreach (var p in made) p.AddToSelection();
            return notes;
        }

        // a panel on a selected shape (rebuilding an old panel when its lines were selected too)
        private static List<Shape> FromShape(Cluster c, PanelsOptions o, List<string> notes)
        {
            var b = c.Base;
            Shape source = b.Owner;
            var temps = new List<Shape>();
            if (b.Sub > 0)
            {
                // one path of a combined piece: break a copy apart and take the matching path
                foreach (Shape part in b.Owner.Duplicate().BreakApartEx()) temps.Add(part);
                source = temps.OrderBy(p => Math.Abs(p.LeftX - b.L) + Math.Abs(p.RightX - b.R) + Math.Abs(p.TopY - b.T) + Math.Abs(p.BottomY - b.B)).First();
            }

            var w = o.Offset != 0 ? Offset(source, o.Offset) : Copy(source);
            foreach (var t in temps) t.Delete();
            if (o.Recreate)
            {
                var r = w.Layer.CreateRectangle(w.LeftX, w.TopY, w.RightX, w.BottomY);
                w.Delete();
                w = r;
            }

            var pieces = Pieces(w, o, o.Inside, notes);
            foreach (var p in pieces) p.OrderFrontOf(b.Owner);
            foreach (var s in c.Remove) s.Delete();
            return pieces;
        }

        // a new rectangular panel around lettering that is not in a panel; the lines are spaced first, top line kept
        private static List<Shape> AroundText(List<Shape> lines, PanelsOptions o, List<string> notes)
        {
            var items = lines.Select(PanelsText.Measure).OrderByDescending(i => i.CapTop).ToList();
            for (int n = 1; n < items.Count; n++)
                items[n].Move(0, items[n - 1].LastBase - o.TextSpacing - items[n].CapTop);

            double top = items[0].CapTop, bottom = items[items.Count - 1].LastBase;
            double left = items.Min(i => i.Left), right = items.Max(i => i.Right);
            double cap = items.Max(i => i.CapHeight);
            double panelSpace = o.PanelSpacing ?? o.TextSpacing;
            double width = right - left + 2 * (o.FixedWidth ? cap : o.EndSpacing ?? cap);
            if (o.FixedWidth && o.EndSpacing.HasValue)
            {
                if (o.EndSpacing.Value > right - left) width = o.EndSpacing.Value;
                else notes.Add("The panel width (" + ToolDialogs.Num(o.EndSpacing.Value) + " in) is narrower than the lettering, so the panel was made " + ToolDialogs.Num(width) + " in wide.");
            }
            double mid = (left + right) / 2;

            var back = items[0].Shape;
            foreach (var it in items) if (back.OrderIsInFrontOf(it.Shape)) back = it.Shape;
            var rect = back.Layer.CreateRectangle(mid - width / 2, top + panelSpace, mid + width / 2, bottom - panelSpace);
            // "To inside" is about a selected shape's edge: around lettering the lines always go outward,
            // so they never cut into the margins
            var pieces = Pieces(rect, o, false, notes);
            foreach (var p in pieces) p.OrderBackOf(back);
            return pieces;
        }

        /// <summary>The panel's pieces built on <paramref name="w"/> (which they replace): the frost panel and its
        /// rings as separate filled pieces, or one combined cutting outline.</summary>
        private static List<Shape> Pieces(Shape w, PanelsOptions o, bool inside, List<string> notes)
        {
            // the pieces of one panel share an id; each line keeps its width in a tag, so stretching the panel or
            // Fit panel to names can rebuild the lines at the same width (PanelsModel, PanelsLineWidth)
            string id = PanelsModel.NewId();
            string shapeSpec = null;
            var rings = o.Rings();
            double thick = o.Thickness();
            if (o.Scallop)
            {
                bool rect = false;
                try { rect = w.Type == cdrShapeType.cdrRectangleShape; } catch { }
                if (rect) shapeSpec = "scallop;" + PanelRingSpec.Num(o.Radius) + ";" + PanelRingSpec.Num(inside ? thick : 0);
                try { w.ConvertToCurves(); w.Scallop(o.Radius); }
                catch (Exception ex) { shapeSpec = null; Log.Write("tools: panels: scallop failed: " + ex.Message); notes.Add("The corners could not be scalloped on this shape."); }
            }
            var panel = w;
            if (inside && thick > 0) { panel = Offset(w, -thick); w.Delete(); }

            var pieces = new List<Shape>();
            if (o.Filled)
            {
                Paint(panel, FillsFinish.K(GraniteFinish.Frost), "panel");
                ToolKit.SetTag(panel, PanelUnit.IdTag, id);
                if (shapeSpec != null) ToolKit.SetTag(panel, PanelUnit.ShapeTag, shapeSpec);
                pieces.Add(panel);
                foreach (var (from, to, k) in rings)
                {
                    var outer = Offset(panel, to);
                    var inner = from <= 0 ? Copy(panel) : Offset(panel, from);
                    var ring = Combine(outer, inner);
                    Paint(ring, k, "ring");
                    ToolKit.SetTag(ring, PanelUnit.IdTag, id);
                    ToolKit.SetTag(ring, PanelUnit.RingTag, new PanelRingSpec { From = from, To = to, K = k }.Write());
                    pieces.Add(ring);
                }
            }
            else
            {
                var edges = new List<Shape> { panel };
                var offsets = rings.Select(r => r.To).Distinct().ToList();
                foreach (var to in offsets) edges.Add(Offset(panel, to));
                var outline = edges.Count == 1 ? panel : Combine(edges.ToArray());
                outline.Fill.ApplyNoFill();
                outline.Outline.SetProperties(CutLine, Color: ToolKit.Gray(100));
                ToolKit.SetTag(outline, Tag, "outline");
                ToolKit.SetTag(outline, PanelUnit.IdTag, id);
                ToolKit.SetTag(outline, PanelUnit.EdgesTag, PanelsModel.WriteEdges(offsets));
                PanelsModel.KeepWidth(outline, CutLine);
                pieces.Add(outline);
            }
            return pieces;
        }

        private static void Paint(Shape s, int k, string tag)
        {
            s.Fill.ApplyUniformFill(ToolKit.Shade(k));
            s.Outline.SetNoOutline();
            ToolKit.SetTag(s, Tag, tag);
        }

        // a plain copy of the outline, without the original's panel or granite tags (it becomes a panel piece)
        internal static Shape Copy(Shape s)
        {
            var c = s.Duplicate();
            ToolKit.SetTag(c, Tag, null);
            ToolKit.SetTag(c, "DeepCarveGranite", null);
            foreach (var t in new[] { PanelUnit.IdTag, PanelUnit.RingTag, PanelUnit.EdgesTag, PanelUnit.LineTag, PanelUnit.ShapeTag, PanelUnit.KindTag })
                ToolKit.SetTag(c, t, null);
            return c;
        }

        /// <summary>A new closed curve <paramref name="d"/> inches outside (+) or inside (−) <paramref name="s"/>
        /// (a contour of a copy, separated and cleaned up; <paramref name="s"/> is left as it was).</summary>
        internal static Shape Offset(Shape s, double d)
        {
            var tmp = Copy(s);
            tmp.Outline.SetNoOutline();
            var eff = tmp.CreateContour(d > 0 ? cdrContourDirection.cdrContourOutside : cdrContourDirection.cdrContourInside, Math.Abs(d), 1,
                CornerType: cdrContourCornerType.cdrContourCornerMiteredOffsetBevel, MiterLimit: 15);
            Shape group = null;
            try { group = eff.Contour.ContourGroup; } catch { }
            var found = new List<Shape>();
            void Take(Shape p)
            {
                if (p.Type == cdrShapeType.cdrGroupShape) { foreach (Shape q in p.UngroupAllEx()) found.Add(q); }
                else found.Add(p);
            }
            int id = tmp.StaticID;
            foreach (Shape p in eff.Separate()) if (p.StaticID != id) Take(p);
            if (found.Count == 0 && group != null) Take(group);
            tmp.Delete();
            if (found.Count == 0) throw new InvalidOperationException("CorelDRAW made no contour " + ToolDialogs.Num(d) + " in from the shape.");
            var result = found.Count == 1 ? found[0] : Combine(found.ToArray());
            ToolKit.SetTag(result, Tag, null);
            return result;
        }

        internal static Shape Combine(params Shape[] shapes)
        {
            var r = ToolKit.App.CreateShapeRange();
            foreach (var s in shapes) r.Add(s);
            return r.Combine();
        }
    }
}
