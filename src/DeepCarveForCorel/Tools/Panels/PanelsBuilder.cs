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
        /// <summary>Kept on every piece this builds: "panel" (the frost panel), "ring" (a line or band),
        /// "outline" (the one combined cutting outline) or "shadow" (the light shadow inside a sunk panel; owner Q10-2,
        /// 2026-12-08: never a panel, a ring or an outline to any Panels tool), so a rebuild knows its own pieces.</summary>
        public const string Tag = "DeepCarvePanel";

        /// <summary>The <see cref="Tag"/> value of a sunk panel's shadow (emblem plan 11.7, round 6, 2026-12-09).</summary>
        public const string Shadow = "shadow";

        /// <summary>True for a sunk panel's shadow shape.</summary>
        public static bool IsShadow(Shape s) => ToolKit.GetTag(s, Tag) == Shadow;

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
            /// <summary>The panel ids of the old pieces a rebuild removes: their sunk-panel shadows go too (round 6).</summary>
            public readonly HashSet<string> OldIds = new HashSet<string>();
        }

        /// <summary>Builds with <paramref name="o"/> around the selection. Returns a note for the user, null when
        /// it was built with nothing to add, or "" when the user cancelled (nothing changed).</summary>
        public static string Build(PanelsOptions o, string undoName = "Build panel") => Build(o, undoName, null, null);

        /// <summary>
        /// As <see cref="Build(PanelsOptions, string)"/>, on <paramref name="only"/> instead of the selection when given (the
        /// DeepCarve window's Rebuild panel passes the selected panel's own pieces), and with <paramref name="after"/> run on
        /// the new pieces inside the same undo step (Rebuild panel puts the old paint and granite back on them; emblem plan
        /// 9.5 step 5, round 6, 2026-12-09).
        /// </summary>
        public static string Build(PanelsOptions o, string undoName, ShapeRange only, Action<List<Shape>> after)
        {
            o.Check();
            var sel = only ?? ToolKit.Selection(1, "Select the lettering, or a panel shape, first.");
            var plan = ToolKit.Look(doc => MakePlan(sel, o));
            // shapes we did not build are only removed after the user says so (an old panel from elsewhere,
            // or a stone outline that happens to be centred on the panel)
            int foreign = plan.Clusters.Sum(c => c.Remove.Count(s => ToolKit.GetTag(s, Tag) == null && !(s.StaticID == c.Base.Owner.StaticID && c.Shapes.Count == 1)));
            if (foreign > 0 && !ToolDialogs.Confirm(undoName,
                    foreign + (foreign == 1 ? " selected shape is" : " selected shapes are") + " centered on the panel and look like old panel lines. "
                    + "They will be replaced by the new panel (Ctrl+Z undoes it).\n\nGo on?", "Replace them", "Cancel"))
                return "";
            List<string> notes;
            try
            {
                notes = ToolKit.Run(undoName, doc =>
                {
                    var made = new List<Shape>();
                    var n = Execute(doc, plan, o, made);
                    after?.Invoke(made);
                    return n;
                });
            }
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
                // a sunk panel's shadow is never built on (round 6, 2026-12-09): it goes with its panel's old pieces below
                if (IsShadow(s)) continue;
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
                foreach (var s in c.Remove)
                {
                    var id = ToolKit.GetTag(s, PanelUnit.IdTag);
                    if (!string.IsNullOrEmpty(id)) plan.OldIds.Add(id);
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

        private static List<string> Execute(Document doc, Plan plan, PanelsOptions o, List<Shape> made)
        {
            var notes = new List<string>();

            // the old sunk-panel shadows of the panels being rebuilt (selected or not) go first, while their page is known
            // (round 6, 2026-12-09: a rebuild deletes and remakes the shadow; a lined style has none)
            if (plan.OldIds.Count > 0)
            {
                Page page = null;
                try { page = plan.Clusters.Select(c => c.Base.Owner.Page).FirstOrDefault(); } catch { }
                foreach (var s in ShadowsOf(page, plan.OldIds))
                {
                    try { s.Delete(); } catch (Exception ex) { Log.Write("tools: panels: old shadow not removed: " + ex.Message); }
                }
            }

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
            ShadowsToFront(pieces);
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
            ShadowsToFront(pieces);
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
            bool sunk = o.Type == "sunk";
            // a sunk panel (owner Q10-2, 2026-12-08): no lines, and a very light shadow inside, made before the panel piece
            // may become the cutting outline (it is cut from the panel area)
            Shape shadow = sunk ? MakeShadow(panel, id) : null;
            // the frost piece (or the cutting outline) keeps how it was built, so the window can rebuild it (round 6)
            var build = o.Clone();
            build.Inside = inside;
            if (o.Filled)
            {
                Paint(panel, FillsFinish.K(GraniteFinish.Frost), "panel");
                ToolKit.SetTag(panel, PanelUnit.IdTag, id);
                if (shapeSpec != null) ToolKit.SetTag(panel, PanelUnit.ShapeTag, shapeSpec);
                ToolKit.SetTag(panel, PanelsOptions.BuildTag, build.ToJson());
                SunkTag(panel, sunk);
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
                ToolKit.SetTag(outline, PanelsOptions.BuildTag, build.ToJson());
                SunkTag(outline, sunk);
                PanelsModel.KeepWidth(outline, CutLine);
                pieces.Add(outline);
            }
            if (shadow != null) pieces.Add(shadow);
            return pieces;
        }

        // "Sunk panel" on a sunk panel's frost piece or outline, so the proof's info bar names it (EngravingTypes.SunkPanel);
        // a lined style takes it off again (emblem plan 9.5 step 4, round 6, 2026-12-09). Another type set by hand stays.
        private static void SunkTag(Shape s, bool sunk)
        {
            if (sunk) EngravingTypes.Set(s, EngravingTypes.SunkPanel);
            else if (ToolKit.GetTag(s, EngravingTypes.Tag) == EngravingTypes.SunkPanel) EngravingTypes.Set(s, null);
        }

        /// <summary>
        /// The very light shadow inside a sunk panel (owner Q10-2, 2026-12-08; emblem plan 11.7, round 6, 2026-12-09): the
        /// panel area minus the same area moved right and down by <see cref="PanelsOptions.ShadowOffset"/>, which leaves a
        /// thin band along the top and left inside edges. One fill-only shape, CMYK K 12, no outline, tagged "shadow" with the
        /// panel's id, left off the plot page, not a granite piece. Null (and logged) when CorelDRAW can't cut it: the panel
        /// is still built. <paramref name="panel"/> is not changed.
        /// </summary>
        internal static Shape MakeShadow(Shape panel, string id)
        {
            // band is declared out here so a half-made shadow never stays on the page (review, round 6, 2026-12-09)
            Shape area = null, moved = null, band = null;
            try
            {
                double d = PanelsOptions.ShadowOffset(panel.SizeWidth, panel.SizeHeight);
                area = Copy(panel);
                moved = Copy(panel);
                ToolKit.SetTag(area, EngravingTypes.Tag, null);
                moved.Move(d, -d);
                band = moved.Trim(area, false, false);
                area = null; moved = null;   // used up by the trim
                if (band == null) return null;
                var k12 = new Color();
                k12.CMYKAssign(0, 0, 0, 12);
                band.Fill.ApplyUniformFill(k12);
                band.Outline.SetNoOutline();
                // only the shadow's own marks: never an emblem mark, a paint or a cut type copied from the panel shape
                foreach (var t in new[] { EngravingTypes.Tag, EngravingTypes.PaintTag, Emblems.Tag, EmblemColours.LinePaintTag })
                    ToolKit.SetTag(band, t, null);
                ToolKit.SetTag(band, Tag, Shadow);
                ToolKit.SetTag(band, PanelUnit.IdTag, id);
                ToolKit.SetTag(band, PlotDraw.Tag, "omit");
                ToolKit.SetTag(band, global::DeepCarve.Corel.Tools.Pieces.PieceTag, "0");
                ToolKit.SetTag(band, ShadowForTag, BoxText(PanelBox.Of(panel)));
                try { band.Name = "Sunk panel shadow"; } catch { }
                return band;
            }
            catch (Exception ex)
            {
                Log.Write("tools: panels: sunk panel shadow not made: " + ex.Message);
                try { area?.Delete(); } catch { }
                try { moved?.Delete(); } catch { }
                try { band?.Delete(); } catch { }
                return null;
            }
        }

        /// <summary>On a sunk panel's shadow only: the panel box (inches) it was cut for (review, round 6, 2026-12-09).</summary>
        public const string ShadowForTag = "DeepCarveShadowFor";

        /// <summary>A panel box as the <see cref="ShadowForTag"/> text: "left top right bottom", 4 places, invariant.</summary>
        internal static string BoxText(PanelBox b)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return b.L.ToString("0.0000", c) + " " + b.T.ToString("0.0000", c) + " " + b.R.ToString("0.0000", c) + " " + b.B.ToString("0.0000", c);
        }

        /// <summary>True when a <see cref="ShadowForTag"/> text matches the box within 0.002 in. A missing or damaged
        /// text never matches (the shadow is made again). Pure; self-tested (EmblemSelfTest).</summary>
        internal static bool BoxMatches(string text, PanelBox b)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            var parts = text.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4) return false;
            var want = new[] { b.L, b.T, b.R, b.B };
            for (int i = 0; i < 4; i++)
            {
                if (!double.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) return false;
                if (double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v - want[i]) > 0.002) return false;
            }
            return true;
        }

        /// <summary>
        /// True when a sunk panel needs its shadow made again: it has none, more than one, or the one it has was cut for
        /// another panel size or place (the panel was stretched or moved by hand). False for a panel that is not sunk.
        /// Reads only; inches (review, round 6, 2026-12-09).
        /// </summary>
        internal static bool ShadowStale(Shape panel)
        {
            try
            {
                if (ToolKit.GetTag(panel, EngravingTypes.Tag) != EngravingTypes.SunkPanel) return false;
                var id = ToolKit.GetTag(panel, PanelUnit.IdTag);
                if (string.IsNullOrEmpty(id)) return false;
                var old = ShadowsOf(panel.Page, new[] { id });
                if (old.Count != 1) return true;
                return !BoxMatches(ToolKit.GetTag(old[0], ShadowForTag), PanelBox.Of(panel));
            }
            catch { return false; }
        }

        // a sunk panel's shadow just in front of its panel piece (the rings, when any, never overlap it)
        private static void ShadowsToFront(List<Shape> pieces)
        {
            var panel = pieces.FirstOrDefault(p => { var t = ToolKit.GetTag(p, Tag); return t == "panel" || t == "outline"; });
            if (panel == null) return;
            foreach (var s in pieces.Where(IsShadow))
            {
                try { s.OrderFrontOf(panel); } catch (Exception ex) { Log.Write("tools: panels: shadow not ordered: " + ex.Message); }
            }
        }

        /// <summary>The sunk-panel shadows on <paramref name="page"/> (inside groups too) whose panel id is in
        /// <paramref name="ids"/>. Reads only.</summary>
        internal static List<Shape> ShadowsOf(Page page, ICollection<string> ids)
        {
            var list = new List<Shape>();
            if (page == null || ids == null || ids.Count == 0) return list;
            foreach (var s in PanelsModel.PageShapes(page))
            {
                try { if (IsShadow(s) && ids.Contains(ToolKit.GetTag(s, PanelUnit.IdTag) ?? "")) list.Add(s); } catch { }
            }
            return list;
        }

        /// <summary>
        /// Makes the shadow of a resized sunk panel again (Fit panel to names, a stretched panel keeping its line width):
        /// the old shadows with the panel's id go and a new one is cut from the panel's new area. Nothing happens for other
        /// panels. Call inside ToolKit.Run (round 6, 2026-12-09).
        /// </summary>
        internal static void RemakeShadow(Shape panel)
        {
            try
            {
                var id = ToolKit.GetTag(panel, PanelUnit.IdTag);
                if (string.IsNullOrEmpty(id)) return;
                var old = ShadowsOf(panel.Page, new[] { id });
                if (old.Count == 0 && ToolKit.GetTag(panel, EngravingTypes.Tag) != EngravingTypes.SunkPanel) return;
                foreach (var s in old) s.Delete();
                if (ToolKit.GetTag(panel, EngravingTypes.Tag) != EngravingTypes.SunkPanel) return;
                // a sunk panel's cutting outline is its panel edge alone (no lines), so the shadow is cut from it the same way
                var shadow = MakeShadow(panel, id);
                if (shadow != null) shadow.OrderFrontOf(panel);
            }
            catch (Exception ex) { Log.Write("tools: panels: shadow not remade: " + ex.Message); }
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
            // the build tag too (round 6, 2026-12-09): a new piece gets its own
            foreach (var t in new[] { PanelUnit.IdTag, PanelUnit.RingTag, PanelUnit.EdgesTag, PanelUnit.LineTag, PanelUnit.ShapeTag, PanelUnit.KindTag, PanelsOptions.BuildTag })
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
