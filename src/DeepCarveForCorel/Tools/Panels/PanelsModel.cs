using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>A box in inches (left, top, right, bottom).</summary>
    internal struct PanelBox
    {
        public double L, T, R, B;
        public PanelBox(double l, double t, double r, double b) { L = l; T = t; R = r; B = b; }
        public double W => R - L;
        public double H => T - B;
        public double CX => (L + R) / 2;
        public double CY => (T + B) / 2;
        public double Area => Math.Max(0, W) * Math.Max(0, H);
        public bool Contains(double x, double y) => x >= L && x <= R && y >= B && y <= T;
        public static PanelBox Of(Shape s) => new PanelBox(s.LeftX, s.TopY, s.RightX, s.BottomY);
        public PanelBox Union(PanelBox o) => new PanelBox(Math.Min(L, o.L), Math.Max(T, o.T), Math.Max(R, o.R), Math.Min(B, o.B));
        /// <summary>How far this box reaches past <paramref name="inner"/> on each side, on average.</summary>
        public double Around(PanelBox inner) => ((inner.L - L) + (R - inner.R) + (T - inner.T) + (inner.B - B)) / 4;
        /// <summary>The largest difference of one side from <paramref name="d"/> past <paramref name="inner"/>.</summary>
        public double Off(PanelBox inner, double d) =>
            new[] { Math.Abs(inner.L - L - d), Math.Abs(R - inner.R - d), Math.Abs(T - inner.T - d), Math.Abs(inner.B - B - d) }.Max();
    }

    /// <summary>A line (ring) around a panel: from and to are inches out from the panel's edge; K is its gray (-1: keep its own fill).</summary>
    internal sealed class PanelRingSpec
    {
        public double From, To;
        public int K = -1;

        public string Write() => Num(From) + ";" + Num(To) + ";" + K.ToString(CultureInfo.InvariantCulture);

        public static PanelRingSpec Read(string t)
        {
            if (string.IsNullOrWhiteSpace(t)) return null;
            var p = t.Split(';');
            if (p.Length < 2) return null;
            if (!double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double f)) return null;
            if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double to)) return null;
            int k = -1;
            if (p.Length > 2) int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out k);
            if (f < 0 || to <= f || to > 100) return null;
            return new PanelRingSpec { From = f, To = to, K = k };
        }

        internal static string Num(double v) => Math.Round(v, 5).ToString("0.#####", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// One panel as the panel tools see it: the panel shape (a frost panel the Panels group built, a cutting
    /// outline it built, or a shape the person marked as a panel), the lines (rings) built around it, and the
    /// lettering that sits in it.
    ///
    /// Tags written by the Panels group (keep in step with ToolKit's list):
    ///   "DeepCarvePanel"      "panel" / "ring" / "outline" (PanelsBuilder); "shadow" = a sunk panel's light shadow
    ///                         (round 6, 2026-12-09), never a panel, a ring or an outline.
    ///   "DeepCarvePanelBuild" on a built frost panel or cutting outline: JSON of its PanelsOptions (round 6).
    ///   "DeepCarvePanelId"    the same short id on every piece of one built panel.
    ///   "DeepCarvePanelRing"  on a ring: "from;to;K" in inches out from the panel's edge (the line's width = to − from).
    ///   "DeepCarvePanelEdges" on a cutting outline: the offsets of its outer edges, "0.09;0.34" (inches).
    ///   "DeepCarvePanelLine"  the outline width the panel keeps (inches), on cutting outlines and marked panels.
    ///   "DeepCarvePanelShape" on a built frost panel: how its outline was made, "scallop;radius;inset" (Fit rebuilds it).
    ///   "DeepCarvePanelKind"  "family" (family-name panel), "names" (names and dates) or "epitaph" (epitaph panel);
    ///                         unset: decided by the lettering
    ///                         (its "DeepCarveLetterRole" tag from the lettering text tools, else how many lines it has).
    /// </summary>
    internal sealed class PanelUnit
    {
        public const string IdTag = "DeepCarvePanelId";
        public const string RingTag = "DeepCarvePanelRing";
        public const string EdgesTag = "DeepCarvePanelEdges";
        public const string LineTag = "DeepCarvePanelLine";
        public const string ShapeTag = "DeepCarvePanelShape";
        public const string KindTag = "DeepCarvePanelKind";

        public const string Family = "family";
        public const string Names = "names";
        /// <summary>A panel whose lettering is only an epitaph (owner, 2026-12-04): its own ranges and Fit margins.</summary>
        public const string Epitaph = "epitaph";

        /// <summary>True for one of the panel kinds (the tag's values).</summary>
        public static bool IsKind(string k) => k == Family || k == Names || k == Epitaph;

        /// <summary>The panel shape (its inner edge is the box the lettering is measured against).</summary>
        public Shape Panel;
        /// <summary>"panel" (built frost panel), "outline" (built cutting outline) or "marked" (the person's own panel shape).</summary>
        public string Type;
        public PanelBox Box;
        public readonly List<Shape> Rings = new List<Shape>();
        public readonly List<Shape> Contents = new List<Shape>();
        /// <summary>Lines of lettering in it (a text object's lines, 1 for other lettering).</summary>
        public int Lines;

        /// <summary>"family", "names" or "epitaph": the kind tag (Set panel kind) first, then the role the lettering tools
        /// put on the lettering (family name: family-name panel; names or dates: names-and-dates panel; only an epitaph:
        /// epitaph panel), else the old guess (one line of lettering = family name).</summary>
        public string Kind
        {
            get
            {
                var k = ToolKit.GetTag(Panel, KindTag);
                if (IsKind(k)) return k;
                var r = PanelsKind.FromRoles(Contents);
                if (r != null) return r;
                return Lines <= 1 ? Family : Names;
            }
        }

        public string KindWords => Words(Kind);

        /// <summary>"family name panel", "names and dates panel" or "epitaph panel".</summary>
        public static string Words(string kind) =>
            kind == Family ? "family name panel" : kind == Epitaph ? "epitaph panel" : "names and dates panel";

        public PanelBox ContentBox
        {
            get
            {
                var b = PanelBox.Of(Contents[0]);
                foreach (var c in Contents.Skip(1)) b = b.Union(PanelBox.Of(c));
                return b;
            }
        }
    }

    /// <summary>Finding panels, their lines and their lettering; measuring and rebuilding the lines (inches).</summary>
    internal static class PanelsModel
    {
        public const string Tag = PanelsBuilder.Tag;

        /// <summary>A new id for the pieces of one panel.</summary>
        public static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 10);

        public static string PieceOf(Shape s) => ToolKit.GetTag(s, Tag);

        /// <summary>True for a panel shape: a built frost panel or cutting outline, or a shape marked as a panel.</summary>
        public static bool IsPanel(Shape s)
        {
            var t = PieceOf(s);
            if (t == "panel" || t == "outline") return true;
            // a sunk panel's shadow is never a panel, even with a kind tag on it (review, round 6, 2026-12-09)
            if (t == PanelsBuilder.Shadow) return false;
            return PanelUnit.IsKind(ToolKit.GetTag(s, PanelUnit.KindTag));
        }

        /// <summary>The panel shape a sunk panel's shadow belongs to (through its panel id), or null. Reads only.
        /// Review, round 6, 2026-12-09: a click on the shadow means its panel, never the shadow itself.</summary>
        public static Shape PanelOfShadow(Shape s)
        {
            if (s == null || !PanelsBuilder.IsShadow(s)) return null;
            var sid = ToolKit.GetTag(s, PanelUnit.IdTag);
            if (string.IsNullOrEmpty(sid)) return null;
            var units = UnitsNear(s);
            return units?.FirstOrDefault(u => ToolKit.GetTag(u.Panel, PanelUnit.IdTag) == sid)?.Panel;
        }

        /// <summary>The shapes with every shadow swapped for its own panel (dropped when it has none), each once.</summary>
        public static List<Shape> WithoutShadows(IEnumerable<Shape> shapes)
        {
            var list = new List<Shape>();
            var seen = new HashSet<int>();
            foreach (var s in shapes)
            {
                Shape one = s;
                try { if (PanelsBuilder.IsShadow(s)) one = PanelOfShadow(s); } catch { one = null; }
                if (one == null) continue;
                try { if (seen.Add(one.StaticID)) list.Add(one); } catch { }
            }
            return list;
        }

        /// <summary>Any piece the Panels group keeps track of (panel, ring, cutting outline or marked panel).</summary>
        public static bool IsPiece(Shape s) => PieceOf(s) != null || IsPanel(s);

        // ------------------------------------------------------------------ the page's shapes

        private static bool Usable(Layer l)
        {
            try { return !l.IsSpecialLayer && !l.Master; } catch { return false; }
        }

        private static bool Skip(Shape s)
        {
            try
            {
                if (Pieces.IsJoint(s)) return true;
                if (Proofs.ProofInfoBar.IsInfoBar(s)) return true;
            }
            catch { }
            return false;
        }

        /// <summary>Every shape on the page that can be a panel piece or lettering: top-level shapes and the shapes
        /// inside groups (a group tagged with an engraving type is one item: its parts are not looked into).</summary>
        public static List<Shape> PageShapes(Page page)
        {
            var list = new List<Shape>();
            if (page == null) return list;
            try
            {
                foreach (Layer l in page.Layers)
                {
                    if (!Usable(l)) continue;
                    foreach (Shape s in l.Shapes) Walk(s, list, 0);
                }
            }
            catch (Exception ex) { Log.Write("tools: panels: page not read: " + ex.Message); }
            return list;
        }

        private static void Walk(Shape s, List<Shape> list, int depth)
        {
            if (s == null || Skip(s)) return;
            // a compounded emblem's hidden originals are not walked into (owner, 2026-12-08: Uncompound gives them back
            // exactly, so no Panels tool may change or rebuild a panel kept in there; emblem plan 11.8, round 2 2026-12-09)
            if (Emblems.IsOriginal(s)) return;
            list.Add(s);
            bool group = false;
            try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
            if (!group || depth > 6 || EngravingTypes.Of(s) != null || IsPiece(s)) return;
            try { foreach (Shape c in s.Shapes) Walk(c, list, depth + 1); } catch { }
        }

        /// <summary>Lettering: plain text, or a shape tagged with a lettering engraving type (outline letters, letters
        /// turned to curves). Panel, relief, etching, leaf and paint types (an etched portrait, a gold-leaf emblem, a sunk
        /// panel) are artwork, not lettering.</summary>
        public static bool IsLettering(Shape s)
        {
            if (IsPiece(s)) return false;
            if (PanelsText.IsText(s)) return true;
            try { return IsLetteringType(EngravingTypes.Of(s)); } catch { return false; }
        }

        private static readonly string[] LetteringTypes =
        {
            EngravingTypes.SkinCut, EngravingTypes.USunk, EngravingTypes.VSunk, EngravingTypes.VTooled,
            EngravingTypes.DustedInPolish, EngravingTypes.PolishInPanel, EngravingTypes.DustedOutline, EngravingTypes.PolishOutline,
            EngravingTypes.DoubleOutline, EngravingTypes.DustedInlaid, EngravingTypes.DustedEdge, EngravingTypes.PolishedInlaid,
            EngravingTypes.PolishedEdge, EngravingTypes.OutlineDusted, EngravingTypes.RoundRaised, EngravingTypes.SquareRaised
        };

        /// <summary>True for an engraving type used on letters. The shop's own extra types count as lettering (they are
        /// usually letter styles); built-in panel, relief, etching, leaf and paint types do not.</summary>
        public static bool IsLetteringType(string type)
        {
            if (string.IsNullOrWhiteSpace(type)) return false;
            if (LetteringTypes.Any(t => t.Equals(type.Trim(), StringComparison.OrdinalIgnoreCase))) return true;
            return !EngravingTypes.IsBuiltIn(type);
        }

        private static int LinesOf(Shape s)
        {
            if (!PanelsText.IsText(s)) return 1;
            try
            {
                int n = 0;
                foreach (TextRange line in s.Text.Story.Lines)
                    if (!string.IsNullOrWhiteSpace(line.Text)) n++;
                return Math.Max(1, n);
            }
            catch { return 1; }
        }

        /// <summary>The inner edge of a panel: its box, or for a cutting outline the box of its smallest path.</summary>
        public static PanelBox InnerBox(Shape panel)
        {
            var box = PanelBox.Of(panel);
            if (PieceOf(panel) != "outline") return box;
            var paths = PathBoxes(panel);
            return paths.Count == 0 ? box : paths.OrderBy(p => p.Area).First();
        }

        /// <summary>The boxes of each closed path of a curve (one box for other shapes).</summary>
        public static List<PanelBox> PathBoxes(Shape s)
        {
            var list = new List<PanelBox>();
            try
            {
                if (s.Type == cdrShapeType.cdrCurveShape)
                {
                    foreach (SubPath p in s.Curve.SubPaths)
                    {
                        var r = p.BoundingBox;
                        list.Add(new PanelBox(r.Left, r.Top, r.Right, r.Bottom));
                    }
                    return list;
                }
            }
            catch { list.Clear(); }
            list.Add(PanelBox.Of(s));
            return list;
        }

        // same middle and around the panel: a line of that panel
        private static bool Around(PanelBox panel, PanelBox ring)
        {
            double tol = Math.Max(0.05, 0.02 * Math.Min(panel.W, panel.H));
            return Math.Abs(panel.CX - ring.CX) <= tol && Math.Abs(panel.CY - ring.CY) <= tol
                && ring.L <= panel.L + 0.005 && ring.R >= panel.R - 0.005 && ring.T >= panel.T - 0.005 && ring.B <= panel.B + 0.005
                && ring.Around(panel) < 6;
        }

        /// <summary>
        /// The panels among <paramref name="all"/> (shapes of one page) with their lines and lettering. Lettering goes
        /// to the smallest panel its middle is in.
        /// </summary>
        public static List<PanelUnit> Units(List<Shape> all)
        {
            var units = new List<PanelUnit>();
            foreach (var s in all)
            {
                try
                {
                    if (!IsPanel(s)) continue;
                    var t = PieceOf(s);
                    units.Add(new PanelUnit { Panel = s, Type = t == "panel" || t == "outline" ? t : "marked", Box = InnerBox(s) });
                }
                catch { }
            }
            if (units.Count == 0) return units;

            foreach (var s in all)
            {
                try
                {
                    if (PieceOf(s) == "ring")
                    {
                        var u = RingOwner(s, units);
                        if (u != null) u.Rings.Add(s);
                        continue;
                    }
                    if (!IsLettering(s)) continue;
                    var b = PanelBox.Of(s);
                    var home = units.Where(u => u.Box.Contains(b.CX, b.CY) && u.Box.Area > b.Area * 0.5)
                                    .OrderBy(u => u.Box.Area).FirstOrDefault();
                    if (home == null) continue;
                    home.Contents.Add(s);
                    home.Lines += LinesOf(s);
                }
                catch { }
            }
            return units;
        }

        private static PanelUnit RingOwner(Shape ring, List<PanelUnit> units)
        {
            var id = ToolKit.GetTag(ring, PanelUnit.IdTag);
            if (id != null)
            {
                var same = units.FirstOrDefault(u => ToolKit.GetTag(u.Panel, PanelUnit.IdTag) == id);
                if (same != null) return same;
            }
            var rb = PanelBox.Of(ring);
            return units.Where(u => u.Type == "panel" && Around(u.Box, rb)).OrderByDescending(u => u.Box.Area).FirstOrDefault();
        }

        /// <summary>The panels on the page of <paramref name="s"/> (null when the page cannot be read).</summary>
        public static List<PanelUnit> UnitsNear(Shape s)
        {
            Page page = null;
            try { page = s.Page; } catch { }
            return page == null ? null : Units(PageShapes(page));
        }

        /// <summary>The panel a shape belongs to: the panel itself, the panel of a ring, or the panel lettering sits in.</summary>
        public static PanelUnit UnitOf(Shape s, List<PanelUnit> units)
        {
            if (units == null) return null;
            int id = s.StaticID;
            return units.FirstOrDefault(u => u.Panel.StaticID == id)
                ?? units.FirstOrDefault(u => u.Rings.Any(r => r.StaticID == id))
                ?? units.FirstOrDefault(u => u.Contents.Any(c => c.StaticID == id))
                ?? units.Where(u => Contains(s, u)).OrderBy(u => u.Box.Area).FirstOrDefault();
        }

        // a group with lettering of this panel in it
        private static bool Contains(Shape s, PanelUnit u)
        {
            try
            {
                if (s.Type != cdrShapeType.cdrGroupShape) return false;
                foreach (Shape c in s.Shapes) if (u.Contents.Any(x => x.StaticID == c.StaticID)) return true;
            }
            catch { }
            return false;
        }

        // ------------------------------------------------------------------ lines: measuring

        /// <summary>The ring's spec from its tag, else measured from where it is now around <paramref name="panel"/>.</summary>
        public static PanelRingSpec RingSpec(Shape ring, PanelBox panel, bool measure = true)
        {
            var spec = PanelRingSpec.Read(ToolKit.GetTag(ring, PanelUnit.RingTag));
            if (spec != null) return spec;
            return measure ? MeasureRing(ring, panel) : null;
        }

        public static PanelRingSpec MeasureRing(Shape ring, PanelBox panel)
        {
            var paths = PathBoxes(ring).OrderByDescending(p => p.Area).ToList();
            if (paths.Count == 0) return null;
            double to = paths[0].Around(panel);
            double from = paths.Count > 1 ? Math.Max(0, paths[1].Around(panel)) : 0;
            if (from < 0.002) from = 0;
            if (!(to > from + 0.001)) return null;
            return new PanelRingSpec { From = from, To = to, K = ToolKit.GrayK(ring) };
        }

        /// <summary>True when the ring is (within a few thousandths) where its spec puts it around the panel.</summary>
        public static bool RingFits(Shape ring, PanelBox panel, PanelRingSpec spec)
        {
            var paths = PathBoxes(ring).OrderByDescending(p => p.Area).ToList();
            if (paths.Count == 0) return true;
            const double tol = 0.006;
            if (paths[0].Off(panel, spec.To) > tol) return false;
            if (spec.From > 0 && (paths.Count < 2 || paths[1].Off(panel, spec.From) > tol)) return false;
            return true;
        }

        /// <summary>The outer edge offsets of a cutting outline: from its tag, else measured.</summary>
        public static List<double> Edges(Shape outline, bool measure = true)
        {
            var t = ToolKit.GetTag(outline, PanelUnit.EdgesTag);
            if (t != null)
            {
                var list = new List<double>();
                foreach (var p in t.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    if (double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 && v < 100) list.Add(v);
                return list;
            }
            if (!measure) return null;
            var paths = PathBoxes(outline).OrderBy(p => p.Area).ToList();
            if (paths.Count < 2) return new List<double>();
            return paths.Skip(1).Select(p => p.Around(paths[0])).Where(d => d > 0.001).ToList();
        }

        public static string WriteEdges(IEnumerable<double> edges) => string.Join(";", edges.Select(PanelRingSpec.Num));

        public static bool EdgesFit(Shape outline, List<double> edges)
        {
            var paths = PathBoxes(outline).OrderBy(p => p.Area).ToList();
            if (paths.Count != edges.Count + 1) return false;
            var sorted = edges.OrderBy(e => e).ToList();
            for (int i = 0; i < sorted.Count; i++) if (paths[i + 1].Off(paths[0], sorted[i]) > 0.006) return false;
            return true;
        }

        // ------------------------------------------------------------------ lines: rebuilding (inside ToolKit.Run)

        /// <summary>A new ring around <paramref name="panel"/> made from <paramref name="spec"/>, in place of <paramref name="old"/>
        /// (same layer, order, fill and tags). Returns the new ring.</summary>
        public static Shape RebuildRing(Shape panel, Shape old, PanelRingSpec spec)
        {
            var outer = PanelsBuilder.Offset(panel, spec.To);
            var inner = spec.From <= 0 ? PanelsBuilder.Copy(panel) : PanelsBuilder.Offset(panel, spec.From);
            var ring = PanelsBuilder.Combine(outer, inner);
            CopyLook(old, ring, spec.K);
            Place(old, ring);
            CopyTags(old, ring);
            ToolKit.SetTag(ring, PanelUnit.RingTag, spec.Write());
            old.Delete();
            return ring;
        }

        /// <summary>A new cutting outline: the panel edge <paramref name="edge"/> (used up) plus its outer edges.</summary>
        public static Shape RebuildOutline(Shape edge, Shape old, List<double> edges)
        {
            var parts = new List<Shape> { edge };
            foreach (var d in edges.Distinct().OrderBy(d => d)) parts.Add(PanelsBuilder.Offset(edge, d));
            var outline = parts.Count == 1 ? edge : PanelsBuilder.Combine(parts.ToArray());
            outline.Fill.ApplyNoFill();
            try { outline.Outline.CopyAssign(old.Outline); } catch { outline.Outline.SetProperties(0.003, Color: ToolKit.Gray(100)); }
            Place(old, outline);
            CopyTags(old, outline);
            ToolKit.SetTag(outline, PanelUnit.EdgesTag, WriteEdges(edges));
            KeepWidth(outline, LineWidth(old) ?? 0.003);
            old.Delete();
            return outline;
        }

        private static void CopyLook(Shape from, Shape to, int k)
        {
            if (k >= 0 && ToolKit.GrayK(from) == k) to.Fill.ApplyUniformFill(from.Fill.UniformColor);   // the same shade (gray or blue) as the old one
            else
            {
                try { to.Fill.CopyAssign(from.Fill); }
                catch { to.Fill.ApplyUniformFill(ToolKit.Shade(k >= 0 ? k : 100)); }
            }
            try
            {
                if (from.Outline.Type == cdrOutlineType.cdrNoOutline) to.Outline.SetNoOutline();
                else to.Outline.CopyAssign(from.Outline);
            }
            catch { to.Outline.SetNoOutline(); }
        }

        private static readonly string[] CopiedTags =
        {
            PanelsBuilder.Tag, PanelUnit.IdTag, PanelUnit.RingTag, PanelUnit.EdgesTag, PanelUnit.LineTag, PanelUnit.KindTag,
            PanelUnit.ShapeTag, "DeepCarveGranite", "DeepCarveEngrave", "DeepCarveEngraveBy", "DeepCarvePlot",
            // round 6, 2026-12-09 (emblem plan 9.5 step 5): how the panel was built, and the paint on its cutting outline
            PanelsOptions.BuildTag, EmblemColours.LinePaintTag,
        };

        public static void CopyTags(Shape from, Shape to)
        {
            foreach (var t in CopiedTags)
            {
                var v = ToolKit.GetTag(from, t);
                if (v != null) ToolKit.SetTag(to, t, v);
            }
        }

        // ------------------------------------------------------------------ outline width

        /// <summary>The shape's outline width in document units (inches inside Run/Look), or null when it has no outline.</summary>
        public static double? LineWidth(Shape s)
        {
            try
            {
                if (!s.CanHaveOutline || s.Outline.Type == cdrOutlineType.cdrNoOutline) return null;
                return s.Outline.Width;
            }
            catch { return null; }
        }

        /// <summary>The width the panel keeps: its tag, else null.</summary>
        public static double? KeptWidth(Shape s)
        {
            var t = ToolKit.GetTag(s, PanelUnit.LineTag);
            if (t != null && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double w) && w > 0 && w < 10) return w;
            return null;
        }

        /// <summary>Sets the outline width (when it has an outline), turns off "scale with object" and keeps the width in the tag.</summary>
        public static void KeepWidth(Shape s, double width)
        {
            try
            {
                if (!s.CanHaveOutline || s.Outline.Type == cdrOutlineType.cdrNoOutline) return;
                if (Math.Abs(s.Outline.Width - width) > 1e-6) s.Outline.Width = width;
                try { if (s.Outline.ScaleWithShape) s.Outline.ScaleWithShape = false; } catch { }
                ToolKit.SetTag(s, PanelUnit.LineTag, PanelRingSpec.Num(width));
            }
            catch (Exception ex) { Log.Write("tools: panels: line width not kept: " + ex.Message); }
        }

        // ------------------------------------------------------------------ resizing a panel shape (inside ToolKit.Run)

        /// <summary>
        /// Gives the panel shape the box <paramref name="to"/> (its inner edge for a cutting outline), keeping what can be
        /// kept: a rectangle keeps its corner radius, a built scalloped panel is scalloped again with the same radius,
        /// lines around it are rebuilt at the same widths, the outline keeps its width. Returns the new panel shape.
        /// </summary>
        public static Shape Resize(PanelUnit u, PanelBox to)
        {
            var p = u.Panel;
            double? width = KeptWidth(p) ?? LineWidth(p);

            // lines measured before anything moves
            var specs = u.Rings.Select(r => (Ring: r, Spec: RingSpec(r, u.Box))).ToList();

            Shape panel;
            if (u.Type == "outline")
            {
                var edges = Edges(p);
                var inner = InnerPath(p);
                SetBox(inner, to);
                panel = RebuildOutline(inner, p, edges);
                if (width.HasValue) KeepWidth(panel, width.Value);
                PanelsBuilder.RemakeShadow(panel);   // a sunk panel: its shadow fits the new size (round 6, 2026-12-09)
                return panel;
            }

            panel = Remake(p, to) ?? p;
            if (panel == p) SetBox(p, to);
            if (width.HasValue) KeepWidth(panel, width.Value);

            foreach (var (ring, spec) in specs)
            {
                if (spec == null) { Log.Write("tools: panels: a line around the panel could not be measured; left as it was"); continue; }
                try { RebuildRing(panel, ring, spec); }
                catch (Exception ex) { Log.Write("tools: panels: line not rebuilt: " + ex.Message); }
            }
            PanelsBuilder.RemakeShadow(panel);   // a sunk panel: its shadow fits the new size (round 6, 2026-12-09)
            return panel;
        }

        // a built scalloped panel: made again from a rectangle with the same scallop (null: not one of those)
        private static Shape Remake(Shape p, PanelBox to)
        {
            var spec = ToolKit.GetTag(p, PanelUnit.ShapeTag);
            if (spec == null || !spec.StartsWith("scallop;")) return null;
            var parts = spec.Split(';');
            if (parts.Length < 2 || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double radius) || radius <= 0) return null;
            double inset = 0;
            if (parts.Length > 2) double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out inset);
            if (Math.Min(to.W, to.H) / 2 <= radius + inset) return null;
            Shape w = p.Layer.CreateRectangle(to.L - inset, to.T + inset, to.R + inset, to.B - inset);
            try { w.ConvertToCurves(); w.Scallop(radius); }
            catch (Exception ex) { Log.Write("tools: panels: scallop not remade: " + ex.Message); w.Delete(); return null; }
            if (inset > 0)
            {
                var inside = PanelsBuilder.Offset(w, -inset);
                w.Delete();
                w = inside;
            }
            CopyLook(p, w, ToolKit.GrayK(p));
            Place(p, w);
            CopyTags(p, w);
            p.Delete();
            return w;
        }

        /// <summary>Makes a cutting outline's outer edges again around its panel edge (its smallest path) at <paramref name="edges"/>.</summary>
        public static Shape RefitOutline(Shape outline, List<double> edges) => RebuildOutline(InnerPath(outline), outline, edges);

        /// <summary>
        /// Puts a newly made piece where <paramref name="old"/> is: just in front of it, and in the same group when
        /// <paramref name="old"/> is inside one (a finished panel is often grouped with its lines and names). When
        /// ordering does not carry it into the group, the group is made again with the new piece in it, keeping the
        /// group's name and tags. Call before <paramref name="old"/> is deleted, inside ToolKit.Run.
        /// </summary>
        public static void Place(Shape old, Shape made)
        {
            Shape parent = null;
            try { parent = old.ParentGroup; } catch { }
            made.OrderFrontOf(old);
            if (parent == null) return;
            try
            {
                Shape now = null;
                try { now = made.ParentGroup; } catch { }
                if (now != null && now.StaticID == parent.StaticID) return;

                string name = null;
                try { name = parent.Name; } catch { }
                var tags = new List<(string Name, int Id, object Value)>();
                try
                {
                    var props = parent.Properties;
                    for (int i = 1; i <= props.Count; i++)
                    {
                        string n; int id;
                        props.Description(i, out n, out id);
                        if (!string.IsNullOrEmpty(n)) tags.Add((n, id, props[n, id]));
                    }
                }
                catch (Exception ex) { Log.Write("tools: panels: group tags not read: " + ex.Message); }

                var members = parent.UngroupEx();
                members.Add(made);
                var g = members.Group();
                try { if (!string.IsNullOrEmpty(name)) g.Name = name; } catch { }
                foreach (var t in tags)
                {
                    try { g.Properties[t.Name, t.Id] = t.Value; } catch { }
                }
            }
            catch (Exception ex) { Log.Write("tools: panels: new line not put back in its group: " + ex.Message); }
        }

        /// <summary>True when the shape is inside a group.</summary>
        public static bool InGroup(Shape s)
        {
            try { return s.ParentGroup != null; } catch { return false; }
        }

        public static bool Locked(Shape s)
        {
            try { if (s.Locked) return true; } catch { }
            try { return !s.Layer.Editable; } catch { return false; }
        }

        // a copy of the smallest path of a cutting outline (the panel edge), as a shape of its own
        private static Shape InnerPath(Shape outline)
        {
            var parts = new List<Shape>();
            foreach (Shape part in outline.Duplicate().BreakApartEx()) parts.Add(part);
            var inner = parts.OrderBy(x => PanelBox.Of(x).Area).First();
            foreach (var x in parts) if (x.StaticID != inner.StaticID) x.Delete();
            foreach (var t in CopiedTags) ToolKit.SetTag(inner, t, null);
            return inner;
        }

        /// <summary>Stretches a shape to the box; a rectangle keeps its corner radii.</summary>
        public static void SetBox(Shape s, PanelBox to)
        {
            double[] radii = null;
            try
            {
                if (s.Type == cdrShapeType.cdrRectangleShape)
                {
                    var r = s.Rectangle;
                    radii = new[] { r.RadiusUpperLeft, r.RadiusUpperRight, r.RadiusLowerLeft, r.RadiusLowerRight };
                }
            }
            catch { radii = null; }
            s.SetSizeEx(to.CX, to.CY, Math.Max(0.01, to.W), Math.Max(0.01, to.H));
            // land exactly (a shape's outline can make its box differ a little)
            var now = PanelBox.Of(s);
            if (Math.Abs(now.CX - to.CX) > 1e-4 || Math.Abs(now.CY - to.CY) > 1e-4) s.Move(to.CX - now.CX, to.CY - now.CY);
            if (radii != null && radii.Any(v => v > 0))
            {
                try
                {
                    var r = s.Rectangle;
                    double max = Math.Min(to.W, to.H) / 2;
                    r.RadiusUpperLeft = Math.Min(max, radii[0]);
                    r.RadiusUpperRight = Math.Min(max, radii[1]);
                    r.RadiusLowerLeft = Math.Min(max, radii[2]);
                    r.RadiusLowerRight = Math.Min(max, radii[3]);
                }
                catch (Exception ex) { Log.Write("tools: panels: corner radius not kept: " + ex.Message); }
            }
        }

        /// <summary>Stops the tool when one of these shapes is locked (or on a locked layer).</summary>
        public static void CheckUnlocked(IEnumerable<Shape> shapes)
        {
            foreach (var s in shapes)
            {
                bool locked = false;
                try { locked = s.Locked; } catch { }
                try { if (!locked && !s.Layer.Editable) locked = true; } catch { }
                if (locked) throw new ToolStop("Part of the panel is locked, or on a locked layer. Unlock it first (right-click > Unlock).");
            }
        }
    }
}
