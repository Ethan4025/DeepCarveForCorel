using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The two "Swap polished and steeled" tools (first called "Swap polish and frost"). A steeled (Frost) shape becomes
    /// polished and a polished one steeled; dusted lettering (the Dusted finish, 2026-12-06) becomes polished and polished
    /// lettering dusted. Works on the
    /// shop grays (Frost K10, Polish K30) and on granite shapes (the granite's Frost or Polish finish is put on, and the
    /// granite tag follows). Lettering's engraving type follows too, so the proof's info bar says "Dusted letter in
    /// polish" or "Polish letter in panel" (other cut types, e.g. V sunk, keep their name). Shapes that are neither
    /// frosted nor polished (hard lines, black lettering, pictures) stay as they are.
    ///
    /// Owner's decision 2026-12-04: every shape with a granite fill (polish or frost) is swapped, lettering included,
    /// also lettering with the same finish as the panel it sits on (V-cut letters in polish). Shapes with a PAINT fill
    /// (Lithichrome and metallic paints, gold, silver and copper leaf: tag DeepCarvePaint, a paint engraving type, or
    /// the paint's exact color) are never touched; the closing note says how many were left as they are. A shape with
    /// a granite tag whose fill is neither a shop gray nor a granite picture was colored by hand and counts as painted
    /// too. In a text, letters with their own color (a gold cross in a gray name) keep it; the other letters swap.
    /// Granite from an older drawing (no DeepCarve tag) gets the other finish of the same granite from the library,
    /// found by the library picture it shows. Black lettering (K100) and white (K0) have no polish or frost opposite and stay as they are.
    /// Outline, inlaid, edge and double-outline letters are built in layers and keep their look (a note says to rebuild them).
    ///
    ///   "this piece"           only the selected shapes (a selected group: the shapes in it). Nothing else is touched.
    ///                          Tool id panels.swap-finish-piece.
    ///   "piece and all inside" the selected shapes and every shape on the page inside their outline: panels, frost
    ///                          lines and lettering, and a built panel's own lines around it. Locked shapes, granite
    ///                          pictures and shapes on hidden layers are skipped. Tool id panels.swap-finish.
    ///
    /// Each is one undo step.
    /// </summary>
    internal static class PanelsSwap
    {
        private sealed class Part
        {
            public Shape S;
            public GraniteFinish Now;
            public bool Letter;
            public PanelBox Box;
        }

        private static GraniteFinish? Finish(Shape s)
        {
            try
            {
                var tag = FillsGranite.ReadTag(s);
                bool ownColor = ToolKit.GrayK(s) < 0 && !FillsGranite.IsPattern(s);   // neither a shop gray nor a granite picture
                GraniteFinish? f;
                if (tag != null && ownColor) f = ToolKit.IsText(s) ? TextFinish(s) : null;   // a granite shape colored by hand: paint
                else
                {
                    f = FillsGranite.FinishOf(s, tag);
                    if (f == null && ownColor && ToolKit.IsText(s)) f = TextFinish(s);         // a text whose first letter has its own color
                }
                return SwapFinish(f);
            }
            catch { return null; }
        }

        // steeled, dusted (dusted letters: the Dusted finish since 2026-12-06, they were steeled before) or polished
        private static GraniteFinish? SwapFinish(GraniteFinish? f) => f == GraniteFinish.Frost || f == GraniteFinish.Dusted || f == GraniteFinish.Polish ? f : null;

        // a fill's finish key (gray K or blue shade), or -1 (ToolKit.GrayK, for one run of a text)
        private static int GrayKOf(Fill fill)
        {
            try { return ToolKit.GrayK(fill); }
            catch { return -1; }
        }

        // a text's runs of one fill each, or null when the text can't be read that way
        private static List<TextRange> FillRuns(Shape s)
        {
            try
            {
                var list = new List<TextRange>();
                foreach (TextRange r in s.Text.Story.EnumRanges(cdrTextPropertySet.cdrTextPropertyFill)) list.Add(r);
                return list.Count > 0 ? list : null;
            }
            catch { return null; }
        }

        private static bool HasLetters(TextRange r)
        {
            try { return (r.Text ?? "").Any(ch => !char.IsWhiteSpace(ch)); } catch { return false; }
        }

        // frost or polish of one run of a text (its shop gray), else null
        private static GraniteFinish? RunFinish(TextRange r)
        {
            try { return HasLetters(r) ? SwapFinish(FillsFinish.FromK(GrayKOf(r.Fill))) : null; } catch { return null; }
        }

        /// <summary>A text's frost or polish: the finish of its first letters in a frost or polish gray (letters with
        /// their own color, e.g. a gold cross, are not counted).</summary>
        private static GraniteFinish? TextFinish(Shape s)
        {
            var runs = FillRuns(s);
            if (runs == null) return null;
            foreach (var r in runs)
            {
                var f = RunFinish(r);
                if (f != null) return f;
            }
            return null;
        }

        /// <summary>The finish a part swaps to: steeled or dusted become polished; polished becomes dusted for lettering (the
        /// swap retags it Dusted letter in polish) and steeled for anything else (panels, bands).</summary>
        private static GraniteFinish Other(GraniteFinish f, bool letter) =>
            f != GraniteFinish.Polish ? GraniteFinish.Polish : letter ? GraniteFinish.Dusted : GraniteFinish.Frost;

        // ------------------------------------------------------------------ this piece

        /// <summary>"Swap polish and frost: this piece": the selected shapes only.</summary>
        internal static void RunPiece(ToolArgs a)
        {
            const string title = "Swap polished and steeled";
            var sel = ToolKit.Selection(1, "Select the steeled or polished piece to swap.");
            var shapes = sel.Cast<Shape>().ToList();
            var skipped = new List<string>();
            var painted = new HashSet<int>();
            var parts = ToolKit.Look(d =>
            {
                var found = new Dictionary<int, Part>();
                foreach (var s in shapes)
                    foreach (var leaf in Leaves(s))
                    {
                        if (IsPicture(leaf)) continue;
                        if (PanelsModel.Locked(leaf))
                            throw new ToolStop("A selected piece is locked, or on a locked layer. Unlock it first (right-click > Unlock).");
                        Add(leaf, found, skipped, painted);
                    }
                return found.Values.ToList();
            });
            if (parts.Count == 0)
            {
                if (painted.Count > 0 && skipped.Count == 0)
                    throw new ToolStop("The selection is painted (paint or leaf), so it stays as it is. Swap polished and steeled only changes polished and steeled granite fills.");
                throw new ToolStop(skipped.FirstOrDefault() ?? "The selected piece is neither steeled nor polished. Select a steeled or polished piece.");
            }
            Swap(title, parts, Painted(painted, skipped));
        }

        // ------------------------------------------------------------------ piece and all inside

        /// <summary>"Swap polish and frost: piece and all inside" (tool id panels.swap-finish, owner 2026-12-04): the selected
        /// shapes and every shape inside their outline.</summary>
        internal static void Run(ToolArgs a)
        {
            const string title = "Swap polished and steeled";
            var sel = ToolKit.Selection(1, "Select the piece (a panel, or the stone) to swap with everything inside it.");
            var shapes = sel.Cast<Shape>().ToList();
            var skipped = new List<string>();
            var painted = new HashSet<int>();
            int locked = 0;
            var parts = ToolKit.Look(d =>
            {
                var found = new Dictionary<int, Part>();
                void Take(Shape leaf)
                {
                    if (IsPicture(leaf)) return;
                    if (found.ContainsKey(Id(leaf))) return;
                    if (PanelsModel.Locked(leaf)) { if (!IsPainted(leaf) && Finish(leaf) != null) locked++; return; }
                    Add(leaf, found, skipped, painted);
                }

                var holders = new List<(Shape S, PanelBox Box, Func<double, double, bool> In)>();
                foreach (var s in shapes)
                {
                    foreach (var leaf in Leaves(s)) Take(leaf);
                    try { holders.Add((s, PanelBox.Of(s), Outline(s))); } catch { }
                }

                Page page = null;
                try { page = shapes[0].Page; } catch { }
                foreach (var s in PanelsModel.PageShapes(page))
                {
                    if (shapes.Any(x => Id(x) == Id(s))) continue;
                    if (Hidden(s)) continue;                       // a hidden layer is never repainted unseen
                    PanelBox b;
                    try { b = PanelBox.Of(s); } catch { continue; }
                    if (!holders.Any(h => Within(b, h.Box) && h.In(b.CX, b.CY))) continue;
                    // a plain group: its shapes are on the list themselves; a tagged group (lettering) or panel group is one item
                    if (ToolKit.IsGroup(s) && EngravingTypes.Of(s) == null && !PanelsModel.IsPiece(s)) continue;
                    foreach (var leaf in Leaves(s)) Take(leaf);
                }
                // a built panel's own lines (its rings: the same panel id, drawn outside the panel's edge) go with it
                try
                {
                    var units = PanelsModel.UnitsNear(shapes[0]);
                    if (units != null)
                        foreach (var u in units)
                        {
                            if (u.Rings.Count == 0 || !(found.ContainsKey(Id(u.Panel)) || shapes.Any(x => Id(x) == Id(u.Panel)))) continue;
                            foreach (var r in u.Rings)
                                if (!Hidden(r)) foreach (var leaf in Leaves(r)) Take(leaf);
                        }
                }
                catch (Exception ex) { Log.Write("tools: panels: swap: panel lines not read: " + ex.Message); }
                return found.Values.ToList();
            });
            if (locked > 0)
                skipped.Add((locked == 1 ? "One locked shape was" : locked + " locked shapes were") + " left as " + (locked == 1 ? "it was." : "they were."));
            Painted(painted, skipped);
            if (parts.Count == 0)
                throw new ToolStop(skipped.Count > 0
                    ? "Nothing was swapped.\n" + string.Join("\n", skipped.Distinct())
                    : "Nothing steeled or polished was found in the selected piece.");
            Swap(title, parts, skipped);
        }

        // ------------------------------------------------------------------ shared

        private static int Id(Shape s)
        {
            try { return s.StaticID; } catch { return 0; }
        }

        // granite pictures (and any other picture) are never repainted
        private static bool IsPicture(Shape s)
        {
            try { return s.Type == cdrShapeType.cdrBitmapShape; } catch { return true; }
        }

        /// <summary>One shape to swap, when it is frosted or polished (lettering of a built style stays, with a note).
        /// A painted shape (paint or leaf) stays as it is and is counted in <paramref name="painted"/> (by the painted
        /// shape or group, so a painted name counts once).</summary>
        private static void Add(Shape leaf, Dictionary<int, Part> found, List<string> skipped, HashSet<int> painted)
        {
            int id = Id(leaf);
            if (found.ContainsKey(id)) return;
            var owner = PaintOwner(leaf);
            if (owner != null) { painted.Add(Id(owner)); return; }
            var f = Finish(leaf);
            if (f == null) return;
            bool letter = IsLetter(leaf);
            if (letter)
            {
                var lt = EngravingTypes.Of(leaf) ?? TypeOf(TaggedParent(leaf));
                if (!Swappable(lt)) { skipped.Add(NotSwapped(lt)); return; }
            }
            PanelBox box;
            try { box = PanelBox.Of(leaf); } catch { box = new PanelBox(); }
            found[id] = new Part { S = leaf, Now = f.Value, Letter = letter, Box = box };
        }

        private static bool IsLetter(Shape s)
        {
            try
            {
                if (PanelsModel.IsLettering(s)) return true;
                var p = TaggedParent(s);
                return p != null && PanelsModel.IsLetteringType(EngravingTypes.Of(p));
            }
            catch { return false; }
        }

        /// <summary>Paints the other finish on every part in one undo step, retags the lettering and says what was left.</summary>
        private static void Swap(string title, List<Part> parts, List<string> skipped)
        {
            var missing = new List<string>();
            var done = ToolKit.Run(title, doc =>
            {
                var painted = new HashSet<int>();
                foreach (var p in parts)
                {
                    var to = Other(p.Now, p.Letter);
                    if (!Paint(p.S, to, missing)) continue;
                    painted.Add(Id(p.S));
                    if (p.Letter) Retag(p.S, to);
                }
                // lettering tagged as a whole (a group of letters) follows its letters, when all of them were swapped
                var tops = parts.Where(p => p.Letter && painted.Contains(Id(p.S))).Select(p => TaggedParent(p.S))
                                .Where(t => t != null).GroupBy(Id).Select(g => g.First()).ToList();
                foreach (var top in tops)
                {
                    var inside = Leaves(top).Where(x => !IsPainted(x) && Finish(x) != null).ToList();
                    var mine = parts.Where(p => p.Letter && painted.Contains(Id(p.S)) && IsInside(p.S, top)).ToList();
                    if (mine.Count == 0) continue;
                    // every frosted or polished letter in the group now has the new finish
                    var now = Other(mine[0].Now, true);
                    if (inside.Any(x => Finish(x) != now)) continue;
                    Retag(top, now);
                }
                return painted.Count;
            });
            Log.Write("tools: panels: swapped polish and frost on " + done + " shapes");
            var notes = skipped.Concat(missing).Distinct().ToList();
            if (notes.Count > 0) ToolDialogs.Info(title, "Swapped. " + string.Join("\n", notes));
        }

        // the outline test of a holder shape: a curve's outer edge, an ellipse, else its box
        private static Func<double, double, bool> Outline(Shape c)
        {
            var box = PanelBox.Of(c);
            try
            {
                if (c.Type == cdrShapeType.cdrCurveShape)
                {
                    SubPath outer = null;
                    double area = -1;
                    foreach (SubPath sp in c.Curve.SubPaths)
                    {
                        var r = sp.BoundingBox;
                        double a = Math.Abs((r.Right - r.Left) * (r.Top - r.Bottom));
                        if (a > area) { area = a; outer = sp; }
                    }
                    if (outer != null)
                    {
                        var o = outer;
                        return (x, y) =>
                        {
                            try { return o.IsPointInside(x, y); } catch { return box.Contains(x, y); }
                        };
                    }
                }
                double rot = 0;
                try { rot = c.RotationAngle; } catch { }
                if (c.Type == cdrShapeType.cdrEllipseShape && Math.Abs(rot % 180) < 0.01 && box.W > 0 && box.H > 0)
                {
                    return (x, y) =>
                    {
                        double dx = (x - box.CX) / (box.W / 2), dy = (y - box.CY) / (box.H / 2);
                        return dx * dx + dy * dy <= 1.0001;
                    };
                }
            }
            catch { }
            return box.Contains;
        }

        // the filled-area test of a shape: a curve counts a point inside when an odd number of its subpaths hold it
        // (a ring's hole, the space between two lines, is outside); other shapes as Outline
        private static Func<double, double, bool> Filled(Shape c)
        {
            try
            {
                if (c.Type == cdrShapeType.cdrCurveShape)
                {
                    var subs = new List<SubPath>();
                    foreach (SubPath sp in c.Curve.SubPaths) subs.Add(sp);
                    if (subs.Count > 1)
                    {
                        var box = PanelBox.Of(c);
                        return (x, y) =>
                        {
                            try
                            {
                                int n = 0;
                                foreach (var sp in subs) if (sp.IsPointInside(x, y)) n++;
                                return n % 2 == 1;
                            }
                            catch { return box.Contains(x, y); }
                        };
                    }
                }
            }
            catch { }
            try { return Outline(c); } catch { return (x, y) => true; }
        }

        // a shape on a layer that is turned off
        private static bool Hidden(Shape s)
        {
            try { var l = s.Layer; return l != null && !l.Visible; } catch { return false; }
        }

        private static bool Within(PanelBox inner, PanelBox outer)
        {
            const double tol = 0.005;
            return inner.L >= outer.L - tol && inner.R <= outer.R + tol && inner.T <= outer.T + tol && inner.B >= outer.B - tol;
        }

        private static IEnumerable<Shape> Leaves(Shape s, int depth = 0)
        {
            bool group = false;
            try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
            if (!group || depth > 6) { yield return s; yield break; }
            var kids = new List<Shape>();
            try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
            foreach (var c in kids)
                foreach (var x in Leaves(c, depth + 1)) yield return x;
        }

        /// <summary>Lettering whose fill is swapped: every cut type (plain, V sunk, skin cut, the shop's own types...)
        /// except outline, inlaid, edge and double-outline letters, which are built in layers and keep their look.</summary>
        private static bool Swappable(string type)
        {
            if (string.IsNullOrWhiteSpace(type)) return true;
            switch (EngravingTypes.Canonical(type))
            {
                case EngravingTypes.DustedOutline:
                case EngravingTypes.PolishOutline:
                case EngravingTypes.DoubleOutline:
                case EngravingTypes.OutlineDusted:
                case EngravingTypes.DustedInlaid:
                case EngravingTypes.DustedEdge:
                case EngravingTypes.PolishedInlaid:
                case EngravingTypes.PolishedEdge:
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>Lettering whose engraving type names its finish (none, Dusted letter in polish, Polish letter in
        /// panel): the type follows the swap. Other cut types (V sunk...) keep their name.</summary>
        private static bool Retaggable(string type) =>
            string.IsNullOrWhiteSpace(type)
            || EngravingTypes.DustedInPolish.Equals(type.Trim(), StringComparison.OrdinalIgnoreCase)
            || EngravingTypes.PolishInPanel.Equals(type.Trim(), StringComparison.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ paint (left alone)

        /// <summary>Adds the closing note for the painted shapes left as they are; returns the notes.</summary>
        private static List<string> Painted(HashSet<int> painted, List<string> skipped)
        {
            int n = painted.Count;
            if (n > 0)
                skipped.Add((n == 1 ? "One painted shape (paint or leaf) was" : n + " painted shapes (paint or leaf) were")
                            + " left as " + (n == 1 ? "it was." : "they were."));
            return skipped;
        }

        private static bool IsPainted(Shape leaf) => PaintOwner(leaf) != null;

        /// <summary>
        /// The painted shape or group a shape belongs to, or null when it is not painted: the shared detector
        /// (<see cref="FillsPaints.PaintOwner"/>: a paint mark that still shows paint, or an exact paint color), and for the
        /// swap also a frost or polish granite shape colored by hand (<see cref="HandColored"/>).
        /// </summary>
        private static Shape PaintOwner(Shape leaf)
        {
            try
            {
                var owner = FillsPaints.PaintOwner(leaf);
                if (owner != null) return owner;
                if (HandColored(leaf) && !(ToolKit.IsText(leaf) && TextFinish(leaf) != null)) return leaf;
            }
            catch { }
            return null;
        }

        /// <summary>A frost or polish granite shape (granite tag) whose fill is neither a shop gray nor a granite picture:
        /// it was colored by hand (a leaf swatch from the palette, a CMYK gold, a preset gradient...), so it is paint.</summary>
        private static bool HandColored(Shape s)
        {
            try
            {
                var tag = FillsGranite.ReadTag(s);
                if (tag == null || SwapFinish(tag.FinishValue) == null) return false;
                var ft = s.Fill.Type;
                if (ft == cdrFillType.cdrNoFill || ft == cdrFillType.cdrPatternFill) return false;
                return ToolKit.GrayK(s) < 0;
            }
            catch { return false; }
        }

        private static string NotSwapped(string type) =>
            (string.IsNullOrWhiteSpace(type) ? "Some" : type) + " letters are not swapped: rebuild them with the other style (Lettering > Engraving).";

        private static string TypeOf(Shape s)
        {
            if (s == null) return null;
            try { return EngravingTypes.Of(s); } catch { return null; }
        }

        private static Shape TaggedParent(Shape s)
        {
            try
            {
                for (var p = s.ParentGroup; p != null; p = p.ParentGroup)
                    if (EngravingTypes.Of(p) != null) return p;
            }
            catch { }
            return null;
        }

        private static bool IsInside(Shape s, Shape group)
        {
            try
            {
                for (var p = s.ParentGroup; p != null; p = p.ParentGroup)
                    if (p.StaticID == group.StaticID) return true;
            }
            catch { }
            return false;
        }

        /// <summary>The letter's engraving type for its new finish (shown on the proof's info bar).</summary>
        private static void Retag(Shape s, GraniteFinish letterNow)
        {
            if (EngravingTypes.Of(s) == null && TaggedParent(s) != null) return;   // the group carries the type
            if (!Retaggable(EngravingTypes.Of(s))) return;                             // never rename another cut type (V sunk...)
            EngravingTypes.Set(s, letterNow == GraniteFinish.Polish ? EngravingTypes.PolishInPanel : EngravingTypes.DustedInPolish);
        }

        private static string Simple(string name) => new string((name ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

        private static bool HasFinish(Granite g, Shape s, GraniteFinish f)
        {
            try
            {
                s.GetBoundingBox(out double x, out double y, out double w, out double h);
                return g.Has(f, w > h, FillsFinish.Picture(f) == GraniteFinish.Pitched && FillsGranite.IsBasePiece(s));
            }
            catch { return false; }
        }

        /// <summary>Puts the other finish on: the shop gray, or the granite's finish when the shape shows granite.</summary>
        private static bool Paint(Shape s, GraniteFinish to, List<string> missing)
        {
            var tag = FillsGranite.ReadTag(s);
            bool picture = FillsGranite.IsPattern(s);
            if (tag == null && picture)
            {
                // granite without a DeepCarve tag (an older drawing): the library picture the shape shows says which
                // granite it is; the same granite, other finish
                string name = null;
                Granite found = null;
                if (FillsGranite.Shows(s, out var shown, out _)) { found = shown; name = shown.Name; }
                if (found != null && !HasFinish(found, s, to))
                {
                    // the first granite of that name has no picture for the finish: another one of the same name may
                    var want = Simple(name);
                    found = FillsLibrary.All().Where(x => Simple(x.Name) == want || Simple(System.IO.Path.GetFileName(x.Folder ?? "")) == want)
                                     .FirstOrDefault(x => HasFinish(x, s, to)) ?? found;
                }
                if (found == null)
                {
                    missing.Add("A granite from an older drawing is not in the granite library: some shapes were left as they were.");
                    return false;
                }
                var mt = new GraniteTag { Key = found.Key, Name = found.Name, Finish = to.ToString(), K = FillsFinish.K(to) };
                if (!FillsGranite.Put(s, found, to, mt, null))
                {
                    missing.Add("No " + FillsFinish.Words(to) + " finish for " + found.Name + ": some shapes were left as they were.");
                    return false;
                }
                FillsGranite.WriteTag(s, mt);
                return true;
            }
            bool showsGranite = FillsGranite.IsGranite(tag) && ToolKit.GrayK(s) < 0 && picture;
            if (showsGranite)
            {
                var g = FillsLibrary.Find(tag.Key) ?? FillsLibrary.FindByName(tag.Name);
                var nt = new GraniteTag { Key = tag.Key, Name = tag.Name, Finish = to.ToString(), K = FillsFinish.K(to) };
                if (g == null || !FillsGranite.Put(s, g, to, nt, null))
                {
                    missing.Add("No " + FillsFinish.Words(to) + " finish for " + (tag.Name ?? "this granite") + ": some shapes were left as they were.");
                    return false;
                }
                FillsGranite.WriteTag(s, nt);
                return true;
            }
            var runs = ToolKit.IsText(s) ? FillRuns(s) : null;
            if (runs != null && runs.Count > 1)
            {
                // a text with letters of more than one color: only its frosted or polished letters swap
                // the letters in the finish it swaps from (polished going to steeled or dusted, steeled or dusted going to polished)
                bool kept = false;
                foreach (var r in runs)
                {
                    var rf = RunFinish(r);
                    if (rf != null && (to == GraniteFinish.Polish) != (rf == GraniteFinish.Polish)) r.Fill.ApplyUniformFill(ToolKit.Shade(FillsFinish.K(to)));
                    else if (HasLetters(r)) kept = true;
                }
                if (kept) missing.Add("Letters with their own color inside a text (paint or leaf) kept it.");
            }
            else s.Fill.ApplyUniformFill(ToolKit.Shade(FillsFinish.K(to)));
            if (tag != null)
            {
                // a grayed granite shape: the granite comes back with the new finish
                tag.Finish = to.ToString();
                tag.K = FillsFinish.K(to);
                tag.Tile = null;
                FillsGranite.WriteTag(s, tag);
            }
            return true;
        }
    }
}
