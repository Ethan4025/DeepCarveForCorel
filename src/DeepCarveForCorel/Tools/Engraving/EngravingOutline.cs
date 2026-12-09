using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Outline letters: a band of set width inside each letter's edge, cut apart from the letter's inside.
    ///   Dusted outline letter: the band is dusted (the Dusted finish, key 15; Frost K10 before 2026-12-06) and the
    ///                          inside stays polished (Polish, K30).
    ///   Polish outline letter: the band stays polished and the inside is dusted (optionally the panel is steeled too).
    /// The result is one group named and tagged with the engraving type, holding the band, the inside and the
    /// original lettering (hidden at the back, left off plot pages), so the outline can be rebuilt after the
    /// words are edited: run the tool again on the group. Methods expect to run inside <see cref="ToolKit.Run"/>.
    /// </summary>
    internal static class EngravingOutline
    {
        internal const string BandKey = "lettering.outline-band";
        /// <summary>On lettering taken out of an outline letter to edit its words: the outline type to rebuild.</summary>
        internal const string EditTag = "DeepCarveOutlineEdit";

        /// <summary>What an outline run did.</summary>
        internal sealed class Result
        {
            public int Built;          // outline letters made (or rebuilt)
            public int Thin;           // letters (or letter parts) too thin for the band: all of it is band, no inside
            public int Skipped;        // locked, or nothing to outline
            public int Panels;         // panels steeled (Polish outline, Shift)
            public List<Shape> Groups = new List<Shape>();
        }

        // ------------------------------------------------------------ shapes
        // IsLocked, IsGroup, IsText and Leaves are in ToolKit (one copy for every tool)

        /// <summary>True for a group this tool made.</summary>
        internal static bool IsResult(Shape s)
        {
            if (!ToolKit.IsGroup(s)) return false;
            if (!EngravingTypes.IsOutline(EngravingTypes.Of(s))) return false;
            try { foreach (Shape c in s.Shapes) if (EngravingTypes.PartOf(c) == "letters") return true; } catch { }
            return false;
        }

        /// <summary>The outline of a shape (a group: all its parts welded) as one curve; live text is read from a copy in curves.</summary>
        internal static Curve Silhouette(Shape s)
        {
            Curve all = null;
            foreach (var leaf in ToolKit.Leaves(s))
            {
                Curve c = null;
                if (ToolKit.IsText(leaf)) c = TextAsCurve(leaf);
                else { try { c = leaf.DisplayCurve; } catch { } }
                if (c == null) continue;
                try { if (c.SubPaths.Count == 0) continue; } catch { continue; }
                try { all = all == null ? c.GetCopy() : all.WeldWith(c); }
                catch (Exception ex) { Log.Write("tools: a part was left out of the outline letter: " + ex.Message); }
            }
            return all;
        }

        /// <summary>The letters of a text object as one curve (from a copy converted to curves, then removed).</summary>
        internal static Curve TextAsCurve(Shape text)
        {
            Shape copy = null;
            try
            {
                copy = text.Duplicate();
                try { if (!copy.Visible) copy.Visible = true; } catch { }
                copy.ConvertToCurves();
                return copy.Curve.GetCopy();
            }
            catch (Exception ex) { Log.Write("tools: text outline not read: " + ex.Message); return null; }
            finally { try { copy?.Delete(); } catch { } }
        }

        private static bool HasArea(Curve c)
        {
            try
            {
                if (c == null || c.SubPaths.Count == 0) return false;
                double x = 0, y = 0, w = 0, h = 0;
                return c.GetBoundingBox(out x, out y, out w, out h) && w > 1e-4 && h > 1e-4;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------ build

        /// <summary>
        /// Makes outline letters of the given type from each object (text, curves, or a group of them). An object
        /// that already is an outline letter is rebuilt from its original lettering (after an edit, or with another
        /// width or type). With <paramref name="dustPanel"/> (Polish outline only), the panel the lettering sits on
        /// is dusted too.
        /// </summary>
        internal static Result Build(IEnumerable<Shape> objects, string type, double width, bool dustPanel)
        {
            var r = new Result();
            bool dusted = EngravingTypes.DustedOutline.Equals(type, StringComparison.OrdinalIgnoreCase);
            int bandK = FillsFinish.K(dusted ? GraniteFinish.Dusted : GraniteFinish.Polish);
            int insideK = FillsFinish.K(dusted ? GraniteFinish.Polish : GraniteFinish.Dusted);
            foreach (var obj in objects.ToList())
            {
                if (ToolKit.IsLocked(obj) || Proofs.ProofInfoBar.IsInfoBar(obj)) { r.Skipped++; continue; }
                var source = IsResult(obj) ? Unwrap(obj) : obj;
                if (source == null) { r.Skipped++; continue; }
                var group = BuildOne(source, type, width, bandK, insideK, r);
                if (group == null) { r.Skipped++; continue; }
                r.Built++;
                r.Groups.Add(group);
                if (dustPanel && !dusted && DustPanel(group)) r.Panels++;
            }
            return r;
        }

        private static Shape BuildOne(Shape source, string type, double width, int bandK, int insideK, Result r)
        {
            try { if (!source.Visible) source.Visible = true; } catch { }
            var c = Silhouette(source);
            if (!HasArea(c)) return null;
            Layer layer;
            try { layer = source.Layer; } catch { return null; }

            Curve inner = null;
            try { inner = c.Contour(width, cdrContourDirection.cdrContourInside, cdrContourEndCapType.cdrContourRoundCap, cdrContourCornerType.cdrContourCornerRound); }
            catch (Exception ex) { Log.Write("tools: outline letter inside not made: " + ex.Message); }
            if (!HasArea(inner)) inner = null;
            r.Thin += LettersWithoutInside(c, inner);

            var outer = layer.CreateCurve(c);
            Shape band = outer, inside = null;
            if (inner != null)
            {
                inside = layer.CreateCurve(inner);
                try
                {
                    // the inside cuts the band out of the whole letter (the letter shape is used up)
                    var cut = inside.Trim(outer, true, false);
                    if (cut != null) band = cut;
                }
                catch (Exception ex)
                {
                    // the inside then simply lies on top of the whole letter: it looks the same
                    Log.Write("tools: outline band not cut, inside laid on top: " + ex.Message);
                }
                try { inside.OrderFrontOf(band); } catch { }
            }

            Paint(band, bandK);
            EngravingTypes.Set(band, null);
            ToolKit.SetTag(band, EngravingTypes.PartTag, "band");
            try { band.Name = "Outline band"; } catch { }
            if (inside != null)
            {
                Paint(inside, insideK);
                ToolKit.SetTag(inside, EngravingTypes.PartTag, "inside");
                try { inside.Name = "Letter inside"; } catch { }
            }

            // the original lettering stays in the group, hidden at the back and left off plot pages
            EngravingTypes.Set(source, null);
            ToolKit.SetTag(source, EditTag, null);
            ToolKit.SetTag(source, EngravingTypes.PartTag, "letters");
            ToolKit.SetTag(source, PlotDraw.Tag, "omit");
            try { source.OrderBackOf(band); } catch { }
            try { source.Visible = false; } catch { }

            Shape group = null;
            try
            {
                var range = ToolKit.App.CreateShapeRange();
                range.Add(source);
                range.Add(band);
                if (inside != null) range.Add(inside);
                group = range.Group();
            }
            catch (Exception ex) { Log.Write("tools: outline letter not grouped: " + ex.Message); }
            var tagged = group ?? band;
            EngravingTypes.Set(tagged, type);
            try { if (group != null) group.Name = type; } catch { }
            return tagged;
        }

        /// <summary>Paints a shape gray with no outline. Returns false (and logs why) when CorelDRAW refused the fill.</summary>
        private static bool Paint(Shape s, int k)
        {
            bool ok = true;
            try { s.Fill.ApplyUniformFill(ToolKit.Shade(k)); }
            catch (Exception ex) { ok = false; Log.Write("tools: outline part not painted: " + ex.Message); }
            try { s.Outline.SetNoOutline(); } catch { }
            return ok;
        }

        /// <summary>
        /// Takes an outline letter apart: the band and inside are deleted and the original lettering comes back
        /// (shown, its tags removed). Returns the lettering, or null when it is not there.
        /// </summary>
        internal static Shape Unwrap(Shape group)
        {
            Shape letters = null;
            var parts = new List<Shape>();
            try { foreach (Shape c in group.Shapes) parts.Add(c); } catch { }
            foreach (var p in parts)
            {
                var part = EngravingTypes.PartOf(p);
                if (part == "letters" && letters == null) letters = p;
                else if (part == "band" || part == "inside") { try { p.Delete(); } catch { } }
            }
            if (letters == null) return null;
            try { group.Ungroup(); } catch (Exception ex) { Log.Write("tools: outline letter not ungrouped: " + ex.Message); }
            try { letters.Visible = true; } catch { }
            ToolKit.SetTag(letters, EngravingTypes.PartTag, null);
            ToolKit.SetTag(letters, PlotDraw.Tag, null);
            return letters;
        }

        /// <summary>
        /// Counts the letters (outer edges of the silhouette) that got no inside from the inward contour: the whole
        /// word when there is no inside at all, else each letter none of whose inside lies within its edge.
        /// </summary>
        private static int LettersWithoutInside(Curve letters, Curve inside)
        {
            try
            {
                var subs = new List<SubPath>();
                foreach (SubPath sp in letters.SubPaths) subs.Add(sp);
                if (subs.Count == 0 || subs.Count > 1500) return inside == null ? 1 : 0;
                // outer edges: not inside another edge (the holes of o, a, e ... are)
                var outers = new List<SubPath>();
                foreach (var sp in subs)
                {
                    double px = 0, py = 0;
                    try { sp.GetPointPositionAt(out px, out py, 0); } catch { continue; }
                    bool hole = false;
                    foreach (var other in subs)
                    {
                        if (ReferenceEquals(other, sp) || other.Index == sp.Index) continue;
                        try { if (other.IsPointInside(px, py)) { hole = true; break; } } catch { }
                    }
                    if (!hole) outers.Add(sp);
                }
                if (inside == null) return Math.Max(1, outers.Count);
                var points = new List<double[]>();
                foreach (SubPath ip in inside.SubPaths)
                {
                    double px = 0, py = 0;
                    try { ip.GetPointPositionAt(out px, out py, 0); points.Add(new[] { px, py }); } catch { }
                }
                int thin = 0;
                foreach (var o in outers)
                {
                    bool has = false;
                    foreach (var p in points) { try { if (o.IsPointInside(p[0], p[1])) { has = true; break; } } catch { } }
                    if (!has) thin++;
                }
                return thin;
            }
            catch (Exception ex) { Log.Write("tools: thin letters not counted: " + ex.Message); return inside == null ? 1 : 0; }
        }

        /// <summary>
        /// Steels (Frost, the Steeled shade: panels are steeled, not dusted) the panel the lettering sits on, on any layer of its page: the smallest shape around the
        /// lettering that is clearly a panel. That is a shape the Panels tool made, or a closed shape that is not a
        /// granite piece itself (no granite fill or piece tag) and lies inside a larger shape. The tablet or die
        /// itself is never repainted. False when no panel qualifies.
        /// </summary>
        private static bool DustPanel(Shape lettering)
        {
            double lx = 0, ly = 0, lw = 0, lh = 0;
            try { lettering.GetBoundingBox(out lx, out ly, out lw, out lh); } catch { return false; }
            var own = new HashSet<int>();
            try { own.Add(lettering.StaticID); foreach (var l in ToolKit.Leaves(lettering)) own.Add(l.StaticID); } catch { }

            // every shape of the page (groups opened), with its box
            var all = new List<Tuple<Shape, double[]>>();
            try
            {
                foreach (Layer layer in lettering.Page.Layers)
                {
                    bool usable = true;
                    try { usable = layer.Visible && !layer.IsSpecialLayer; } catch { }
                    if (!usable) continue;
                    foreach (Shape top in layer.Shapes)
                    {
                        if (Proofs.ProofInfoBar.IsInfoBar(top)) continue;
                        foreach (var s in ToolKit.Leaves(top))
                        {
                            try
                            {
                                if (own.Contains(s.StaticID)) continue;
                                double x = 0, y = 0, w = 0, h = 0;
                                s.GetBoundingBox(out x, out y, out w, out h);
                                all.Add(Tuple.Create(s, new[] { x, y, w, h }));
                            }
                            catch { }
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("tools: panel for the outline letters not found: " + ex.Message); return false; }

            bool Holds(double[] a, double x, double y, double w, double h)
                => a[0] <= x + 1e-6 && a[1] <= y + 1e-6 && a[0] + a[2] >= x + w - 1e-6 && a[1] + a[3] >= y + h - 1e-6;

            Shape best = null;
            double bestArea = double.MaxValue;
            foreach (var c in all)
            {
                var s = c.Item1; var b = c.Item2;
                double area = b[2] * b[3];
                if (area >= bestArea || !Holds(b, lx, ly, lw, lh)) continue;
                if (ToolKit.IsLocked(s) || ToolKit.IsText(s) || !PanelLike(s) || IsPiece(s)) continue;
                var panelTag = ToolKit.GetTag(s, PanelsBuilder.Tag);
                // a sunk panel's shadow is never the panel (round 6, 2026-12-09)
                bool panel = panelTag != null && panelTag != "outline" && panelTag != PanelsBuilder.Shadow;
                if (!panel)
                {
                    // an untagged shape counts only when it sits inside a noticeably larger shape (its piece)
                    panel = all.Any(o => !ReferenceEquals(o.Item1, s) && o.Item2[2] * o.Item2[3] > area * 1.1 && Holds(o.Item2, b[0], b[1], b[2], b[3]));
                }
                if (panel) { best = s; bestArea = area; }
            }
            if (best == null) return false;
            try { best.Fill.ApplyUniformFill(ToolKit.Shade(FillsFinish.K(GraniteFinish.Frost))); return true; } catch { return false; }
        }

        /// <summary>A granite piece (tablet, die, base, vase ...): granite fill or tag, or marked as a piece.</summary>
        private static bool IsPiece(Shape s)
        {
            try
            {
                if (ToolKit.GetTag(s, Pieces.PieceTag) != null) return true;
                if (ToolKit.GetTag(s, "DeepCarveGranite") != null) return true;
                return PlotDraw.HasGranite(s);
            }
            catch { return true; }
        }

        /// <summary>
        /// "Edit Outlined Letters": an outline letter is taken apart and its words selected to edit (marked with
        /// the outline type); run again on such words, they are rebuilt as that outline letter. Returns the words
        /// taken out and the result of any rebuild.
        /// </summary>
        internal static Result EditWords(IEnumerable<Shape> objects, double width, out List<Shape> opened)
        {
            opened = new List<Shape>();
            var rebuild = new Dictionary<string, List<Shape>>(StringComparer.OrdinalIgnoreCase);
            foreach (var obj in objects.ToList())
            {
                if (ToolKit.IsLocked(obj)) continue;
                if (IsResult(obj))
                {
                    var type = EngravingTypes.Of(obj);
                    var words = Unwrap(obj);
                    if (words == null) continue;
                    ToolKit.SetTag(words, EditTag, type);
                    opened.Add(words);
                    continue;
                }
                var pending = ToolKit.GetTag(obj, EditTag);
                if (EngravingTypes.IsOutline(pending))
                {
                    if (!rebuild.TryGetValue(pending, out var list)) rebuild[pending] = list = new List<Shape>();
                    list.Add(obj);
                }
            }
            var r = new Result();
            foreach (var kv in rebuild)
            {
                var one = Build(kv.Value, kv.Key, width, false);
                r.Built += one.Built; r.Thin += one.Thin; r.Skipped += one.Skipped; r.Groups.AddRange(one.Groups);
            }
            return r;
        }

        private static bool PanelLike(Shape s)
        {
            try
            {
                var t = s.Type;
                if (t == cdrShapeType.cdrRectangleShape || t == cdrShapeType.cdrEllipseShape || t == cdrShapeType.cdrPolygonShape || t == cdrShapeType.cdrPerfectShape) return true;
                return t == cdrShapeType.cdrCurveShape && s.Curve.Closed;
            }
            catch { return false; }
        }
    }
}
