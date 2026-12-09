using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Compound emblems and Uncompound emblems (docs\Emblem-Editor-Plan.md sections 2.3, 3, 4, 8, 10 and 11.3; round 2,
    /// 2026-12-09). Names are the owner's (Q7, 2026-12-08).
    ///
    /// Compound puts two or more touching emblems (marked shapes and panels built with the Panels tools, owner Q2) into
    /// ONE group that moves as one piece:
    ///   Group "Compounded emblems"          DeepCarveEmblem = set (+ set id, order, parts, version; "not a piece")
    ///     ├─ the made parts, back to front  DeepCarveEmblem = part. Round 3 (2026-12-09, EmblemClip): cut copies of the
    ///     │                                 emblems (role detail; the higher one wins, owner 2026-12-08), each emblem's
    ///     │                                 pieces in its own drawing order, lowest emblem first, then in front the ONE
    ///     │                                 joined outer line (role outer, the top emblem's line, owner Q5).
    ///     └─ Group "Emblem originals"       DeepCarveEmblem = original, hidden, DeepCarvePlot = omit. The user's own shapes,
    ///                                       untouched (their own tags too), so Uncompound gives them back exactly.
    /// Before the originals are grouped, the layer each came from and the shape just in front of it on that layer (its
    /// "anchor", tagged DeepCarveEmblemAnchor) are written down, so Uncompound puts each one back on its layer and in its
    /// place in the stacking order (the layer is found by name on the page the piece is on NOW).
    ///
    /// Each is ONE undo step (Pieces.RunQuiet; never a ToolKit.Run inside it). Everything is checked first and nothing is
    /// changed when a check refuses. If a step fails half way, the originals are put back as they were and the made parts
    /// deleted, and the message says "Nothing was changed."
    /// </summary>
    internal static class EmblemCompound
    {
        internal const string CompoundTitle = "Compound emblems";
        internal const string UncompoundTitle = "Uncompound emblems";
        internal const string SetName = "Compounded emblems";
        internal const string OriginalsName = "Emblem originals";

        /// <summary>Above this many leaf pairs the touch check uses the emblems' whole boxes only (big traced art).</summary>
        private const long LeafPairsMax = 250000;

        // ------------------------------------------------------------------ one emblem

        /// <summary>One emblem being compounded: its shapes (a built panel has several), bottom to top.</summary>
        private sealed class Member
        {
            public List<Shape> Shapes = new List<Shape>();
            public string Name = "";
            public int Layer, Z, Pick;
            public (double L, double B, double R, double T) Box;
            public List<(double L, double B, double R, double T)> LeafBoxes = new List<(double, double, double, double)>();
        }

        private static string NameOf(Shape s)
        {
            try { var n = s.Name; return string.IsNullOrWhiteSpace(n) ? "" : n.Trim(); } catch { return ""; }
        }

        private static string Who(Shape s)
        {
            var n = NameOf(s);
            return n.Length == 0 ? "A selected shape" : "\"" + n + "\"";
        }

        private static (double L, double B, double R, double T)? BoxOf(Shape s)
        {
            try
            {
                s.GetBoundingBox(out double x, out double y, out double w, out double h);
                return (x, y, x + w, y + h);
            }
            catch { return null; }
        }

        private static (double, double, double, double) Union((double L, double B, double R, double T) a, (double L, double B, double R, double T) b)
            => (Math.Min(a.L, b.L), Math.Min(a.B, b.B), Math.Max(a.R, b.R), Math.Max(a.T, b.T));

        private static string LayerName(Shape s)
        {
            try { return s.Layer?.Name; } catch { return null; }
        }

        private static int LayerRank(Shape s, List<Layer> layers)
        {
            var name = LayerName(s);
            if (name != null) for (int i = 0; i < layers.Count; i++) { try { if (layers[i].Name == name) return i; } catch { } }
            return layers.Count;
        }

        private static int ZOf(Shape s)
        {
            try { return s.ZOrder; } catch { return 0; }
        }

        // ------------------------------------------------------------------ Compound: checks (read only)

        /// <summary>What Compound will do, worked out before anything changes.</summary>
        private sealed class Plan
        {
            public Page Page;
            public List<Member> Members = new List<Member>();   // bottom to top, only the ones that touch
            public List<string> LeftOut = new List<string>();
            /// <summary>Plain sentences for what could not be cut or joined (round 3), said after Compound.</summary>
            public List<string> Warnings = new List<string>();
            /// <summary>Lines (leaf shapes) and points (nodes) of all the emblems, for the size question (round 4).</summary>
            public int Leaves;
            public long Nodes;
            /// <summary>Round 5 (2026-12-09): "One paint for the piece: Gold (from the rose)...", said after Compound.</summary>
            public string PaintWords;
        }

        /// <summary>The first reason this shape can't be part of a compounded piece, or null (section 3 step 3).</summary>
        private static string Refusal(Shape s, bool builtPanel)
        {
            var who = Who(s);
            if (Pieces.IsJoint(s) || LinesGeometry.IsMark(s)) return who + " " + Emblems.MarkLayerWords;
            if (ToolKit.IsLockedOrLayer(s)) return who + " " + Emblems.LockedWords;
            try
            {
                var l = s.Layer;
                if (l != null && (l.Master || l.IsSpecialLayer)) return who + " is on a master layer. Move it to a normal layer first.";
            }
            catch { }
            if (!builtPanel && Emblems.IsGranitePiece(s)) return Emblems.GraniteWords;
            foreach (var leaf in new[] { s }.Concat(ToolKit.Leaves(s)))
            {
                if (LinesGeometry.HasPowerClip(leaf)) return who + " has artwork placed inside it (PowerClip). Take it out of the PowerClip first, or leave it out of the selection.";
                if (LinesGeometry.IsBitmap(leaf)) return who + " holds a picture (bitmap). A picture can't be compounded: leave it out of the selection.";
                if (LinesGeometry.IsMedia(leaf)) return who + " holds an artistic media line. Break it apart first (Object > Break Artistic Media Apart), or leave it out of the selection.";
            }
            return null;
        }

        /// <summary>Gathers, checks and orders the selected emblems. Throws a ToolStop (nothing changed) when it refuses.</summary>
        private static Plan Gather(ShapeRange sel)
        {
            var top = FillsSpecial.TopLevel(sel);
            foreach (var s in top)
            {
                // only top-level shapes and groups (a shape picked inside a group with Ctrl+click is not an emblem by itself)
                if (!Emblems.IsTopLevel(s)) throw new ToolStop(Who(s) + " " + Emblems.InGroupWords);
                // one level only (plan 3 step 3): a compounded piece is taken apart first, so Uncompound always gives back real originals
                if (Emblems.IsSet(s) || Emblems.IsOriginal(s))
                    throw new ToolStop(Who(s) + " is already a compounded piece. Uncompound it first, then compound all of them together.");
            }
            var range = LinesGeometry.Range(top);
            var groups = Emblems.Members(range);
            int inMembers = groups.Sum(g => g.Count(x => top.Any(t => Same(t, x))));
            int notMarked = top.Count - inMembers;
            if (notMarked > 0)
                throw new ToolStop(EmblemRules.Count(notMarked, "of the selected shapes is", "of the selected shapes are") +
                                   " not marked as emblems. Mark them first (Emblems > Mark as emblem) or leave them out of the selection.");
            if (groups.Count < 2) throw new ToolStop("Select two or more emblems that touch (marked with Mark as emblem, or panels built with the Panels tools).");

            var plan = new Plan();
            Page page = null;
            List<Layer> layers = null;
            int pick = 0;
            foreach (var g in groups)
            {
                var m = new Member { Pick = pick++ };
                foreach (var s in g)
                {
                    bool panel = Emblems.IsBuiltPanel(s);
                    var why = Refusal(s, panel);
                    if (why != null) throw new ToolStop(why);
                    Page p = null;
                    try { p = s.Page; } catch { }
                    if (p == null) throw new ToolStop(Who(s) + " could not be read. Nothing was changed.");
                    if (page == null) { page = p; layers = ArrangeShapes.LayersBottomUp(page); }
                    else if (!SamePage(page, p)) throw new ToolStop("The emblems are on different pages. Put them on one page first.");
                }
                // owner Q8, 2026-12-08: an emblem made only of open lines is refused (no closed outer line to cut along)
                if (!g.Any(Emblems.HasClosedOutline)) throw new ToolStop(Emblems.OpenWords(NameOf(g[0])).Replace(", then mark it.", "."));
                // its shapes back to front (a built panel: frost panel, rings, cutting outline)
                m.Shapes = g.OrderBy(s => LayerRank(s, layers)).ThenByDescending(ZOf).ToList();
                var front = m.Shapes[m.Shapes.Count - 1];
                m.Layer = LayerRank(front, layers);
                m.Z = ZOf(front);
                m.Name = Emblems.IsBuiltPanel(front) ? (NameOf(front).Length > 0 ? NameOf(front) : "Panel") : NameOf(front);
                (double, double, double, double)? box = null;
                foreach (var s in m.Shapes)
                {
                    var b = BoxOf(s);
                    if (b != null) box = box == null ? b : Union(box.Value, b.Value);
                    foreach (var leaf in ToolKit.Leaves(s))
                    {
                        plan.Leaves++;
                        var lb = BoxOf(leaf);
                        if (lb != null) m.LeafBoxes.Add(lb.Value);
                    }
                    plan.Nodes += Nodes(s);
                }
                if (box == null) throw new ToolStop(Who(front) + " could not be measured. Nothing was changed.");
                m.Box = box.Value;
                plan.Members.Add(m);
            }
            plan.Page = page;

            // bottom to top, in the drawing's own stacking order (plan 3 step 4)
            var order = EmblemRules.Sort(plan.Members.Select(x => (x.Layer, x.Z, x.Pick)).ToList());
            plan.Members = order.Select(i => plan.Members[i]).ToList();

            // which touch (owner Q4, 2026-12-08: compound the ones that touch, leave the rest out and say so). Here the boxes
            // of the emblems' parts (read only, quick); Build then checks the true outlines (Cut, round 3) of these.
            var links = new List<(int, int)>();
            for (int i = 0; i < plan.Members.Count; i++)
                for (int j = i + 1; j < plan.Members.Count; j++)
                    if (Touch(plan.Members[i], plan.Members[j])) links.Add((i, j));
            var keep = EmblemRules.Clusters(plan.Members.Count, links);
            if (keep.Count < 2) throw new ToolStop("Select two or more emblems that touch.");
            for (int i = 0; i < plan.Members.Count; i++) if (!keep.Contains(i)) plan.LeftOut.Add(plan.Members[i].Name);
            plan.Members = keep.Select(i => plan.Members[i]).ToList();
            return plan;
        }

        private static bool Touch(Member a, Member b)
        {
            if (!EmblemRules.BoxesMeet(a.Box, b.Box)) return false;
            if ((long)a.LeafBoxes.Count * b.LeafBoxes.Count > LeafPairsMax || a.LeafBoxes.Count == 0 || b.LeafBoxes.Count == 0) return true;
            foreach (var x in a.LeafBoxes)
            {
                if (!EmblemRules.BoxesMeet(x, b.Box)) continue;
                foreach (var y in b.LeafBoxes) if (EmblemRules.BoxesMeet(x, y)) return true;
            }
            return false;
        }

        private static bool Same(Shape a, Shape b)
        {
            try { return a.StaticID == b.StaticID; } catch { return false; }
        }

        private static bool SamePage(Page a, Page b)
        {
            try { return a.Index == b.Index; } catch { return false; }
        }

        // ------------------------------------------------------------------ Compound

        /// <summary>
        /// Compound emblems on the selection (toolbar and DeepCarve window). Returns the message to show afterwards, or null.
        /// Throws a ToolStop with the reason when it refuses or fails (nothing changed either way).
        /// </summary>
        internal static string Compound() => Compound(out _);

        /// <summary>As <see cref="Compound()"/>; <paramref name="cancelled"/> is true when the user said no to the size
        /// question (nothing changed, nothing more to say).</summary>
        internal static string Compound(out bool cancelled)
        {
            cancelled = false;
            var sel = ToolKit.Selection(2, "Select two or more emblems that touch (marked with Mark as emblem, or panels built with the Panels tools).");
            var plan = ToolKit.Look(d => Gather(sel));
            // round 4 (plan 3 step 19 and 11.5, 2026-12-09): very detailed art (big traced emblems) is asked about first
            if (EmblemRules.TooBig(plan.Leaves, plan.Nodes))
            {
                Log.Write("tools: emblem compound: big art, " + plan.Leaves + " lines, " + plan.Nodes + " points: asked first");
                if (!ToolDialogs.Confirm(CompoundTitle, EmblemRules.BigWords(plan.Leaves, plan.Nodes), "Compound", "Cancel")) { cancelled = true; return null; }
            }
            Pieces.RunQuiet(CompoundTitle, d => Build(plan));
            // round 3 (2026-12-09): the emblems left out because they don't touch, then anything that could not be cut or joined
            var words = new List<string>();
            var left = EmblemRules.LeftOutWords(plan.LeftOut);
            if (left != null) words.Add(left);
            if (plan.PaintWords != null) words.Add(plan.PaintWords);
            var warn = EmblemRules.Warnings(plan.Warnings);
            if (warn != null) words.Add(warn);
            return words.Count == 0 ? null : string.Join("\n\n", words);
        }

        /// <summary>What Build did so far, so a failure can put it all back.</summary>
        private sealed class Work
        {
            public string SetId;
            public List<Shape> Originals = new List<Shape>();          // bottom to top
            public List<Layer> FromLayer = new List<Layer>();
            public List<Shape> Anchors = new List<Shape>();            // the neighbour in front of each original (or null)
            public List<Shape> Parts = new List<Shape>();
            public List<Shape> Temps = new List<Shape>();              // every shape the cutting made (round 3), deleted on failure
            public Shape Outer;                                        // the joined outer line, or null (round 3)
            public HashSet<int> Hidden = new HashSet<int>();           // positions of the originals that were hidden
            public Shape OriginalsGroup, Set;
        }

        private static void Build(Plan plan)
        {
            var w = new Work { SetId = Guid.NewGuid().ToString("N") };
            try
            {
                // 0. the cut copies first (round 3, 2026-12-09): the emblems' outlines, which really touch, and the made
                //    parts. Only copies are made here; the user's shapes are only read, so a failure just deletes the copies.
                Cut(plan, w);
                foreach (var m in plan.Members) w.Originals.AddRange(m.Shapes);

                // 1. where each original is: its layer and the shape just in front of it that is not an original (plan 3 step 15)
                var ids = new HashSet<int>();
                foreach (var s in w.Originals) { try { ids.Add(s.StaticID); } catch { } }
                // the made parts already sit in front of the originals (step 0): never a neighbour, as Uncompound deletes them
                var made = new HashSet<int>();
                foreach (var s in w.Parts) { try { made.Add(s.StaticID); } catch { } }
                var inFront = new Dictionary<int, Shape>();
                foreach (var l in w.Originals.Select(s => { try { return s.Layer; } catch { return null; } }).Where(l => l != null)
                                             .GroupBy(l => l.Name).Select(g => g.First()))
                {
                    Shape last = null;
                    foreach (Shape s in l.Shapes)                       // Shapes[1] is the front-most
                    {
                        int id;
                        try { id = s.StaticID; } catch { continue; }
                        if (made.Contains(id)) continue;
                        if (ids.Contains(id)) inFront[id] = last;
                        else last = s;
                    }
                }
                var entries = new List<EmblemRules.OrderEntry>();
                for (int n = 0; n < w.Originals.Count; n++)
                {
                    var s = w.Originals[n];
                    w.FromLayer.Add(s.Layer);
                    // an original hidden before Compound comes back hidden (review fix, 2026-12-09: restore exactly)
                    try { if (!s.Visible) w.Hidden.Add(n); } catch { }
                    Shape anchor = null;
                    try { inFront.TryGetValue(s.StaticID, out anchor); } catch { }
                    if (anchor != null)
                    {
                        try { ToolKit.SetTag(anchor, Emblems.AnchorTag, EmblemRules.AddAnchor(ToolKit.GetTag(anchor, Emblems.AnchorTag), w.SetId, n)); }
                        catch (Exception ex) { Log.Write("tools: emblem compound: anchor not tagged (that emblem goes back to the front of its layer): " + ex.Message); anchor = null; }
                    }
                    w.Anchors.Add(anchor);
                    entries.Add(new EmblemRules.OrderEntry(LayerName(s) ?? "", anchor != null));
                }

                // 2. the made parts (cut in step 0) are marked: "part", role "outer" for the joined outer line, "detail" for
                //    every other piece
                foreach (var c in w.Parts)
                {
                    bool outer = ReferenceEquals(c, w.Outer);
                    // round 5 (plan 9.6, 2026-12-09): a cut copy of an emblem's granite inside stays a granite part
                    bool granite = !outer && ToolKit.GetTag(c, Emblems.RoleTag) == EmblemColours.RoleGranite;
                    ToolKit.SetTag(c, Emblems.Tag, Emblems.PartValue);
                    ToolKit.SetTag(c, Emblems.RoleTag, outer ? "outer" : granite ? EmblemColours.RoleGranite : "detail");
                    // the piece id on each part too, so parts left loose by a hand Ungroup can be told apart (Uncompound)
                    ToolKit.SetTag(c, Emblems.SetIdTag, w.SetId);
                    try { c.Name = outer ? "Emblem outline" : granite ? EmblemColours.GraniteName : "Emblem detail"; } catch { }
                }
                if (w.Parts.Count == 0) throw new ToolStop("Could not compound these emblems: nothing was left to draw after cutting. Nothing was changed.");

                // 3. everything onto the top emblem's layer (plan 3 step 15), the originals stacked bottom to top just behind
                //    the top one, then grouped, hidden and left off plot pages
                var topShape = w.Originals[w.Originals.Count - 1];
                var target = topShape.Layer;
                foreach (var s in w.Originals.Concat(w.Parts)) if (LayerName(s) != target.Name) s.MoveToLayer(target);
                for (int i = w.Originals.Count - 2; i >= 0; i--) w.Originals[i].OrderBackOf(w.Originals[i + 1]);
                var og = LinesGeometry.Range(w.Originals).Group();
                w.OriginalsGroup = og;
                try { og.Name = OriginalsName; } catch { }
                ToolKit.SetTag(og, Emblems.Tag, Emblems.OriginalValue);
                ToolKit.SetTag(og, PlotDraw.Tag, "omit");
                // a copy of the piece's id and order on the originals too, so Uncompound still works after a hand Ungroup (owner Q6)
                ToolKit.SetTag(og, Emblems.SetIdTag, w.SetId);
                ToolKit.SetTag(og, Emblems.OrderTag, EmblemRules.WriteOrder(entries));
                var hiddenTag = EmblemRules.WriteHidden(w.Hidden);
                if (hiddenTag != null) ToolKit.SetTag(og, Emblems.HiddenTag, hiddenTag);
                og.Visible = false;

                // 4. the made parts in front of the originals, bottom to top
                Shape prev = og;
                foreach (var p in w.Parts) { p.OrderFrontOf(prev); prev = p; }

                // 5. one group: the piece
                var set = LinesGeometry.Range(new[] { og }.Concat(w.Parts)).Group();
                w.Set = set;
                try { set.Name = SetName; } catch { }
                ToolKit.SetTag(set, Emblems.Tag, Emblems.SetValue);
                ToolKit.SetTag(set, Emblems.SetIdTag, w.SetId);
                ToolKit.SetTag(set, Emblems.OrderTag, EmblemRules.WriteOrder(entries));
                ToolKit.SetTag(set, Emblems.VersionTag, EmblemRules.Version);

                // 5b. round 5 (plan 9.6 and 11.6, 2026-12-09): one paint for the piece (owner Q9-4 and revision 4): the made
                //     parts take the TOP emblem's paint; the hidden originals keep their own (owner Q10-1). The granite
                //     parts take the granite of the stone under the piece again, each keeping its own finish, and go
                //     behind every line part, just in front of the hidden originals.
                var top = plan.Members[plan.Members.Count - 1];
                var paint = EmblemColours.TopPaint(top.Shapes);
                if (paint != null)
                {
                    EmblemColours.PaintSet(set, paint);
                    plan.PaintWords = "One paint for the piece: " + paint.Name + (top.Name.Length > 0 ? " (from " + top.Name + ")" : " (from the top emblem)") +
                                      ". Change it in the DeepCarve window.";
                }
                else
                {
                    // review, 2026-12-09: the top emblem has no paint (or a mix), so the piece has none either: parts made
                    // from a lower painted emblem lose its paint (and a leaf tag whose overlay EmblemClip left out)
                    if (EmblemColours.PaintSet(set, null) > 0)
                        plan.PaintWords = "The top emblem has no paint, so the piece has none. Paint it in the DeepCarve window.";
                }
                var granites = w.Parts.Where(p => LinesGeometry.Alive(p) && ToolKit.GetTag(p, Emblems.RoleTag) == EmblemColours.RoleGranite).ToList();
                if (granites.Count > 0)
                {
                    var stone = EmblemColours.StoneGranite(EmblemStone.Under(Emblems.Silhouette(new[] { set }), EmblemStone.Stones(plan.Page)));
                    for (int i = granites.Count - 1; i >= 0; i--)
                    {
                        var gp = granites[i];
                        try { gp.Outline.SetNoOutline(); } catch { }
                        ToolKit.SetTag(gp, EmblemColours.LinePaintTag, null);
                        if (stone != null)
                        {
                            var f = FillsGranite.ReadTag(gp)?.FinishValue ?? GraniteFinish.Polish;
                            if (!EmblemColours.PutGranite(gp, stone, f)) plan.Warnings.Add("The granite inside could not be put on in " + FillsFinish.Words(f) + ": " + stone.Name + " has no picture for it.");
                        }
                        try { gp.OrderFrontOf(og); } catch { }
                    }
                }
                ToolKit.SetTag(set, Emblems.PartsTag, PartsCounts(set));
                // the piece is art on a stone, never a granite piece itself (a frost panel's granite inside it would
                // otherwise make PieceKinds count it as an inserted piece)
                ToolKit.SetTag(set, Pieces.PieceTag, "0");
                try { og.OrderToBack(); } catch { }
                Log.Write("tools: emblem compound: " + plan.Members.Count + " emblems (" + w.Originals.Count + " shapes) into set " + w.SetId);

                // 6. select the piece (plan 3 step 17)
                try { LinesGeometry.Range(new[] { set }).CreateSelection(); } catch { }
            }
            catch (ToolStop) { Rollback(w); throw; }
            catch (Exception ex)
            {
                Log.Write("tools: emblem compound: " + ex);
                Rollback(w);
                throw new ToolStop("Could not compound these emblems: " + Reason(ex) + ". Nothing was changed.");
            }
        }

        /// <summary>
        /// Round 3 (plan 3 steps 5-14 and 11.4, 2026-12-09): each emblem's outline (silhouette), the true touch test after
        /// the box test of Gather (owner Q4, 2026-12-08: the ones that touch are compounded, the rest left out and said),
        /// then the cut copies and the joined outer line (EmblemClip). Fills w.Parts (back to front), w.Outer and w.Temps;
        /// plan.Members and plan.LeftOut are narrowed to the emblems that really touch. Changes none of the user's shapes.
        /// </summary>
        private static void Cut(Plan plan, Work w)
        {
            var problems = new List<string>();
            var sils = new List<Curve>();
            foreach (var m in plan.Members)
            {
                var sil = Emblems.Silhouette(m.Shapes, problems);
                // owner Q8, 2026-12-08: no closed outer line, nothing to cut along
                if (sil == null)
                    throw new ToolStop((m.Name.Length == 0 ? "One emblem" : "\"" + m.Name + "\"") +
                                       " has no closed outer line, so DeepCarve can't tell where it covers the others. Close its outline first.");
                sils.Add(sil);
            }

            // which really touch: the boxes (Touch) first, then the outlines themselves (plan 3 step 5)
            var links = new List<(int, int)>();
            for (int i = 0; i < plan.Members.Count; i++)
                for (int j = i + 1; j < plan.Members.Count; j++)
                    if (Touch(plan.Members[i], plan.Members[j]) && EmblemClip.Meet(sils[i], sils[j])) links.Add((i, j));
            var keep = EmblemRules.Clusters(plan.Members.Count, links);
            if (keep.Count < 2) throw new ToolStop("Select two or more emblems that touch.");
            for (int i = 0; i < plan.Members.Count; i++) if (!keep.Contains(i)) plan.LeftOut.Add(plan.Members[i].Name);
            plan.Members = keep.Select(i => plan.Members[i]).ToList();
            sils = keep.Select(i => sils[i]).ToList();
            plan.Warnings.AddRange(problems);

            var made = EmblemClip.Make(plan.Members.Select(m => m.Shapes).ToList(), plan.Members.Select(m => m.Name).ToList(), sils, w.Temps);
            plan.Warnings.AddRange(made.Warnings);
            w.Parts = made.BackToFront().ToList();
            w.Outer = made.Outer;
            // anything the cutting made that is not a part (none is expected) goes now, so no stray copy is left behind
            var parts = new HashSet<Shape>(w.Parts);
            foreach (var t in w.Temps) { try { if (!parts.Contains(t) && LinesGeometry.Alive(t)) t.Delete(); } catch { } }
            Log.Write("tools: emblem compound: " + w.Parts.Count + " made parts" + (w.Outer == null ? ", no joined outer line" : ""));
        }

        private static string Reason(Exception ex)
        {
            var m = (ex.Message ?? "").Trim().TrimEnd('.');
            return m.Length == 0 ? "CorelDRAW refused a step" : "CorelDRAW said \"" + m + "\"";
        }

        /// <summary>Takes off a copy (and everything inside it) the tags that would make it a second emblem, a panel the
        /// Panels tools rebuild, a granite piece or an anchor. Paint, granite, finish and cut-type tags stay (round 5 and
        /// the plot read them from the made parts).</summary>
        internal static void Untag(Shape c)
        {
            var all = new List<Shape> { c };
            if (ToolKit.IsGroup(c)) Walk(c, all);
            foreach (var s in all)
            {
                foreach (var t in StrippedTags) { try { ToolKit.SetTag(s, t, null); } catch { } }
            }
        }

        private static void Walk(Shape g, List<Shape> into)
        {
            var kids = new List<Shape>();
            try { foreach (Shape k in g.Shapes) kids.Add(k); } catch { }
            foreach (var k in kids) { into.Add(k); if (ToolKit.IsGroup(k)) Walk(k, into); }
        }

        private static readonly string[] StrippedTags =
        {
            Emblems.Tag, Emblems.AnchorTag, Emblems.SetIdTag, Emblems.OrderTag, Emblems.PartsTag, Emblems.VersionTag, Emblems.HiddenTag,
            PanelsBuilder.Tag, PanelUnit.IdTag, PanelUnit.RingTag, PanelUnit.EdgesTag, PanelUnit.LineTag, PanelUnit.ShapeTag, PanelUnit.KindTag,
            EmblemColours.ForTag,
            Pieces.PieceTag, "DeepCarvePieceRole", "DeepCarveInscription",
        };

        /// <summary>The "DeepCarveEmblemParts" tag: the node count of each made part, in the piece's child order (front
        /// first), the hidden originals left out. Round 4 compares it to tell whether the piece was edited.</summary>
        internal static string PartsCounts(Shape set)
        {
            var counts = new List<string>();
            try
            {
                foreach (Shape c in set.Shapes)
                {
                    if (Emblems.IsOriginal(c) || EmblemColours.IsLeafOverlay(c)) continue;   // leaf overlays come and go with the paint (round 5)
                    counts.Add(PartNodes(c).ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            catch { }
            return string.Join(";", counts);
        }

        /// <summary>The nodes of a shape (a group: of all its parts). 0 where CorelDRAW can't say.</summary>
        internal static int Nodes(Shape s)
        {
            int n = 0;
            foreach (var leaf in ToolKit.Leaves(s))
            {
                try { n += (LinesGeometry.IsCurve(leaf) ? leaf.Curve : leaf.DisplayCurve).Nodes.Count; } catch { }
            }
            return n;
        }

        /// <summary>
        /// The count written to and checked against DeepCarveEmblemParts for one made part: its nodes, but a text counts its
        /// characters instead (review 2026-12-09: a text's drawn nodes change with the font, so a drawing reopened on a PC
        /// with a stand-in font must not look edited). Never throws.
        /// </summary>
        internal static int PartNodes(Shape s)
        {
            int n = 0;
            foreach (var leaf in ToolKit.Leaves(s))
            {
                try
                {
                    if (leaf.Type == cdrShapeType.cdrTextShape) n += (leaf.Text.Story.Text ?? "").Length;
                    else n += (LinesGeometry.IsCurve(leaf) ? leaf.Curve : leaf.DisplayCurve).Nodes.Count;
                }
                catch { }
            }
            return n;
        }

        /// <summary>Puts everything back after a failed Compound: made parts deleted, originals out of their group, shown,
        /// back on their layers and in their place, anchor tags off. Never throws.</summary>
        private static void Rollback(Work w)
        {
            foreach (var p in w.Parts.Concat(w.Temps)) { try { if (LinesGeometry.Alive(p)) p.Delete(); } catch { } }
            try { if (w.Set != null && LinesGeometry.Alive(w.Set) && ToolKit.IsGroup(w.Set)) w.Set.Ungroup(); } catch { }
            try { if (w.OriginalsGroup != null && LinesGeometry.Alive(w.OriginalsGroup) && ToolKit.IsGroup(w.OriginalsGroup)) w.OriginalsGroup.Ungroup(); } catch { }
            for (int n = 0; n < w.Originals.Count; n++)
            {
                var s = w.Originals[n];
                try { s.Visible = !w.Hidden.Contains(n); } catch { }
                if (n < w.FromLayer.Count && w.FromLayer[n] != null)
                {
                    try { if (LayerName(s) != w.FromLayer[n].Name) s.MoveToLayer(w.FromLayer[n]); } catch { }
                    var a = n < w.Anchors.Count ? w.Anchors[n] : null;
                    try { if (a != null && LinesGeometry.Alive(a)) s.OrderBackOf(a); else s.OrderToFront(); } catch { }
                }
                if (n < w.Anchors.Count && w.Anchors[n] != null)
                {
                    try { ToolKit.SetTag(w.Anchors[n], Emblems.AnchorTag, EmblemRules.RemoveAnchor(ToolKit.GetTag(w.Anchors[n], Emblems.AnchorTag), w.SetId, n)); } catch { }
                }
            }
        }

        // ------------------------------------------------------------------ Uncompound

        /// <summary>One piece to take apart, read before anything changes.</summary>
        private sealed class SetPiece
        {
            public Shape Set;                 // null for a lone originals group left by a hand Ungroup
            public Shape Originals;
            public string SetId;
            public List<EmblemRules.OrderEntry> Order;  // null: put back where they are (record damaged; the user said yes)
            public string Paint;              // the piece's one paint (round 5); empty or null: none
            public List<Shape> LooseParts = new List<Shape>();   // selected made parts left loose by a hand Ungroup
            /// <summary>What the piece showed before Uncompound (round 4: effects, edits), read in GatherPieces.</summary>
            public EmblemRules.PieceCheck Check = new EmblemRules.PieceCheck();
        }

        /// <summary>
        /// Uncompound emblems on the selected compounded pieces (owner, Q7 and Q10-1, 2026-12-08). <paramref name="keepPiecePaint"/>:
        /// "Keep the compounded paint" (true) or "Take back its old paint" (false, the default and what the toolbar does).
        /// Returns the message to show afterwards, or null. Throws a ToolStop (nothing changed) when it refuses.
        /// </summary>
        internal static string Uncompound(ShapeRange range, bool keepPiecePaint) => Uncompound(range, keepPiecePaint, out _);

        /// <summary>As <see cref="Uncompound(ShapeRange, bool)"/>; <paramref name="cancelled"/> is true when the user said no
        /// to the question before it (nothing changed, nothing more to say).</summary>
        internal static string Uncompound(ShapeRange range, bool keepPiecePaint, out bool cancelled)
        {
            cancelled = false;
            if (range == null || range.Count == 0) throw new ToolStop("Select a compounded emblem piece (made with Compound emblems).");
            var pieces = ToolKit.Look(d => GatherPieces(range));
            // round 4 (plan 4 step 3 and 11.5, 2026-12-09): ONE question for everything that would be lost or changed: an
            // effect on the piece, edits inside it, a damaged layer-and-place record (the emblems can still come back,
            // only not to their own layers and places). No changes nothing.
            foreach (var p in pieces) p.Check.Damaged = p.Order == null;
            var question = EmblemRules.UncompoundQuestion(pieces.Select(p => p.Check).ToList());
            if (question != null)
            {
                Log.Write("tools: emblem uncompound: asked first: " + question.Replace("\n\n", " "));
                if (!ToolDialogs.Confirm(UncompoundTitle, question, "Uncompound", "Cancel")) { cancelled = true; return null; }
            }

            var restored = new List<Shape>();
            var notes = new HashSet<string>();
            Pieces.RunQuiet(UncompoundTitle, d =>
            {
                // each piece is taken apart whole or not at all (TakeApart changes nothing when it refuses); when a later
                // piece fails, the message says how many were already done (review fix, 2026-12-09)
                int done = 0;
                foreach (var p in pieces)
                {
                    try { restored.AddRange(TakeApart(p, keepPiecePaint, notes)); done++; }
                    catch (ToolStop ex) when (done > 0)
                    {
                        try { if (restored.Count > 0) LinesGeometry.Range(restored).CreateSelection(); } catch { }
                        throw new ToolStop(EmblemRules.Count(done, "piece was", "pieces were") + " taken apart, but the next one was left as it is: " +
                                           ex.Message.Replace(" Nothing was changed.", "") + " One Ctrl+Z puts the taken-apart pieces back together.");
                    }
                }
                try { if (restored.Count > 0) LinesGeometry.Range(restored).CreateSelection(); } catch { }
            });
            var words = new List<string>();
            words.AddRange(notes);
            // owner Q10-1, 2026-12-08: the toolbar takes back each emblem's old paint (the window offers both); said only
            // when the piece has a paint of its own (round 5)
            if (!keepPiecePaint && pieces.Any(p => !string.IsNullOrEmpty(p.Paint)))
                words.Add("Each emblem took back its old paint. To keep the piece's paint, uncompound from the DeepCarve window.");
            return words.Count == 0 ? null : string.Join("\n\n", words);
        }

        private static List<SetPiece> GatherPieces(ShapeRange range)
        {
            var top = FillsSpecial.TopLevel(range);
            var pieces = new List<SetPiece>();
            var loose = new List<Shape>();
            foreach (var s in top)
            {
                if (!Emblems.IsTopLevel(s)) continue;
                if (Emblems.IsPart(s)) { loose.Add(s); continue; }
                if (!Emblems.IsSet(s) && !Emblems.IsOriginal(s)) continue;
                if (ToolKit.IsLockedOrLayer(s)) throw new ToolStop(Who(s) + " " + Emblems.LockedWords);
                var p = new SetPiece();
                if (Emblems.IsSet(s))
                {
                    p.Set = s;
                    try { foreach (Shape c in s.Shapes) if (Emblems.IsOriginal(c)) { p.Originals = c; break; } } catch { }
                    if (p.Originals == null) throw new ToolStop("This piece has lost its originals and can't be split back. Nothing was changed.");
                    var problem = EmblemRules.VersionProblem(ToolKit.GetTag(s, Emblems.VersionTag));
                    if (problem != null && !string.IsNullOrEmpty(ToolKit.GetTag(s, Emblems.VersionTag)))
                        throw new ToolStop("Could not uncompound this piece: " + problem + ". Nothing was changed.");
                    p.SetId = ToolKit.GetTag(s, Emblems.SetIdTag) ?? ToolKit.GetTag(p.Originals, Emblems.SetIdTag);
                    p.Paint = ToolKit.GetTag(s, Emblems.PaintTag);
                    p.Order = Order(ToolKit.GetTag(s, Emblems.OrderTag) ?? ToolKit.GetTag(p.Originals, Emblems.OrderTag), p.Originals);
                    Check(p);
                }
                else
                {
                    // a lone originals group left by CorelDRAW's own Ungroup (owner Q6): it carries its own copy of the record
                    p.Originals = s;
                    p.SetId = ToolKit.GetTag(s, Emblems.SetIdTag);
                    p.Order = Order(ToolKit.GetTag(s, Emblems.OrderTag), s);
                }
                pieces.Add(p);
            }
            // made parts left loose by a hand Ungroup are deleted only when they are selected too and belong to a selected
            // piece. The hidden originals group can't be clicked on the page, so a loose part also finds its own originals
            // (the top-level "original" group with the same piece id on its page) (review fix, 2026-12-09)
            foreach (var l in loose)
            {
                var id = ToolKit.GetTag(l, Emblems.SetIdTag);
                if (string.IsNullOrEmpty(id)) continue;
                var owner = pieces.FirstOrDefault(p => p.Set == null && p.SetId == id);
                if (owner == null && !pieces.Any(p => p.SetId == id))
                {
                    var og = FindOriginals(l, id);
                    if (og != null)
                    {
                        if (ToolKit.IsLockedOrLayer(og)) throw new ToolStop("The hidden originals of this piece are locked (or on a locked layer). Unlock that layer first.");
                        owner = new SetPiece { Originals = og, SetId = id, Order = Order(ToolKit.GetTag(og, Emblems.OrderTag), og) };
                        pieces.Add(owner);
                    }
                }
                if (owner != null) owner.LooseParts.Add(l);
            }
            if (pieces.Count == 0) throw new ToolStop("Select a compounded emblem piece (made with Compound emblems).");
            return pieces;
        }

        /// <summary>
        /// Round 4 (plan 4 step 3 and 11.5, 2026-12-09): what a compounded piece shows that Uncompound would lose or carry
        /// over, read only. Effects on the piece (an envelope or perspective also acts on the hidden emblems); edits inside
        /// it (node counts against DeepCarveEmblemParts, a part deleted or added); a line colour that is not the piece's one
        /// paint any more (DeepCarveEmblemPaint, written from round 5; paint put on from the DeepCarve window is not an
        /// edit). Never throws: what can't be read is not asked about.
        /// </summary>
        private static void Check(SetPiece p)
        {
            var c = p.Check;
            var set = p.Set;
            c.Name = NameOf(set);
            if (c.Name == SetName) c.Name = null;   // the default name says nothing to tell pieces apart
            try
            {
                foreach (Effect e in set.Effects)
                {
                    string word = null;
                    try { word = EmblemRules.EffectWord(e.Type.ToString()); } catch { }
                    if (word != null) c.Effects.Add(word);
                }
            }
            catch (Exception ex) { Log.Write("tools: emblem uncompound: effects not read: " + ex.Message); }
            try { var pc = set.PowerClip; if (pc != null && pc.Shapes.Count > 0) c.Effects.Add(EmblemRules.EffectWord("PowerClip")); } catch { }

            var counts = new List<int>();
            var parts = new List<Shape>();
            try
            {
                foreach (Shape k in set.Shapes)
                {
                    if (Emblems.IsOriginal(k) || EmblemColours.IsLeafOverlay(k)) continue;   // leaf overlays come and go with the paint (round 5)
                    counts.Add(PartNodes(k));
                    if (Emblems.IsPart(k)) parts.Add(k);
                }
            }
            catch { }
            c.Edited = EmblemRules.PartsEdited(ToolKit.GetTag(set, Emblems.PartsTag), counts);

            // the piece's one paint (owner Q10, 2026-12-08). Leaf paints are drawn with an overlay, so only flat paints are compared
            if (!c.Edited && !string.IsNullOrEmpty(p.Paint))
            {
                var paint = FillsPaints.Find(p.Paint);
                if (paint != null && !paint.IsLeaf && !string.IsNullOrEmpty(paint.Hex))
                {
                    var lines = new List<string>();
                    foreach (var part in parts)
                        foreach (var leaf in ToolKit.Leaves(part))
                        {
                            try { if (leaf.Outline.Type != cdrOutlineType.cdrNoOutline && leaf.Outline.Width > 0) lines.Add(WindowRead.Hex(leaf.Outline.Color)); } catch { }
                        }
                    c.Edited = EmblemRules.ColourEdited(paint.Hex, lines);
                }
            }
            if (c.Edited || c.Effects.Count > 0)
                Log.Write("tools: emblem uncompound: piece " + (p.SetId ?? "?") + (c.Edited ? " was edited" : "") + (c.Effects.Count > 0 ? " has " + string.Join(", ", c.Effects) : ""));
        }

        /// <summary>The top-level hidden originals group of piece <paramref name="setId"/> on the page <paramref name="near"/>
        /// is on (any layer), or null.</summary>
        private static Shape FindOriginals(Shape near, string setId)
        {
            Page page = null;
            try { page = near.Page; } catch { }
            if (page == null) return null;
            foreach (var layer in ArrangeShapes.LayersBottomUp(page))
            {
                try
                {
                    foreach (Shape s in layer.Shapes)
                        if (Emblems.IsOriginal(s) && ToolKit.GetTag(s, Emblems.SetIdTag) == setId) return s;
                }
                catch { }
            }
            return null;
        }

        private static List<EmblemRules.OrderEntry> Order(string tag, Shape originals)
        {
            int n = 0;
            try { n = originals.Shapes.Count; } catch { }
            var list = EmblemRules.ReadOrder(tag, n, out var problem);
            if (list == null) Log.Write("tools: emblem uncompound: " + problem);
            return list;
        }

        /// <summary>Takes one piece apart (inside the undo step) and returns its originals, bottom to top.</summary>
        private static List<Shape> TakeApart(SetPiece p, bool keepPiecePaint, HashSet<string> notes)
        {
            Page page = null;
            try { page = (p.Set ?? p.Originals).Page; } catch { }
            // review fix, 2026-12-09: the originals come out FIRST, and the made parts go only once they are out, so a
            // failure never leaves the piece gone with its originals still hidden.
            // 1. the originals, bottom to top (Shapes[1] is the front), out of their hidden group. Those hidden before
            //    Compound stay hidden (the DeepCarveEmblemHidden tag); the rest are shown again.
            var originals = new List<Shape>();
            try { foreach (Shape c in p.Originals.Shapes) originals.Add(c); } catch { }
            originals.Reverse();
            var hidden = EmblemRules.ReadHidden(ToolKit.GetTag(p.Originals, Emblems.HiddenTag));
            try { p.Originals.Ungroup(); }
            catch (Exception ex)
            {
                Log.Write("tools: emblem uncompound: originals not ungrouped: " + ex);
                throw new ToolStop("Could not uncompound this piece: " + Reason(ex) + ". Nothing was changed.");
            }
            for (int n = 0; n < originals.Count; n++) { try { originals[n].Visible = !hidden.Contains(n); } catch { } }

            // 2. the made parts go (plan 4 step 4); anything else the user put inside the piece stays. A part that can't
            //    be deleted is left in place and said (the originals are already back, so nothing is lost)
            int stuck = 0;
            if (p.Set != null)
            {
                var kids = new List<Shape>();
                try { foreach (Shape c in p.Set.Shapes) kids.Add(c); } catch { }
                foreach (var c in kids) if (Emblems.IsPart(c)) { try { c.Delete(); } catch (Exception ex) { stuck++; Log.Write("tools: emblem uncompound: a made part not deleted: " + ex.Message); } }
                try { if (LinesGeometry.Alive(p.Set) && ToolKit.IsGroup(p.Set)) p.Set.Ungroup(); } catch (Exception ex) { Log.Write("tools: emblem uncompound: piece not ungrouped: " + ex.Message); }
            }
            foreach (var l in p.LooseParts) { try { l.Delete(); } catch { stuck++; } }
            if (stuck > 0) notes.Add(EmblemRules.Count(stuck, "copy", "copies") + " made by Compound could not be deleted. Your emblems are back; delete " + (stuck == 1 ? "that copy" : "those copies") + " by hand.");

            // 3. each back on its layer (by name, on the page the piece is on now) and in its place, bottom to top
            bool sweep = p.Order == null;   // anchor tags of this piece may be left on neighbours: clean them up below
            if (p.Order != null && page != null)
            {
                var layers = ArrangeShapes.LayersBottomUp(page);
                for (int n = 0; n < originals.Count && n < p.Order.Count; n++)
                {
                    var s = originals[n];
                    var e = p.Order[n];
                    var layer = layers.FirstOrDefault(l => { try { return l.Name == e.Layer; } catch { return false; } });
                    bool usable = false;
                    try { usable = layer != null && layer.Editable && !LinesGeometry.IsMarkLayerName(layer.Name); } catch { }
                    if (!usable)
                    {
                        notes.Add("The layer \"" + e.Layer + "\" is not on this page (or is locked), so " +
                                  (originals.Count > 1 ? "some emblems stayed" : "the emblem stayed") + " on the piece's layer.");
                        layer = null;
                    }
                    try
                    {
                        if (layer != null && LayerName(s) != layer.Name) s.MoveToLayer(layer);
                        Shape anchor = e.Anchor ? FindAnchor(layer ?? s.Layer, p.SetId, n) : null;
                        if (anchor != null)
                        {
                            s.OrderBackOf(anchor);
                            ToolKit.SetTag(anchor, Emblems.AnchorTag, EmblemRules.RemoveAnchor(ToolKit.GetTag(anchor, Emblems.AnchorTag), p.SetId, n));
                        }
                        else
                        {
                            if (e.Anchor) sweep = true;   // its neighbour is on another layer now, or gone
                            if (layer != null) s.OrderToFront();
                        }
                    }
                    catch (Exception ex) { sweep = true; Log.Write("tools: emblem uncompound: an emblem not put back in its place: " + ex.Message); }
                }
            }
            // a damaged record or a neighbour not found: take every anchor token of this piece off the page's top-level
            // shapes, so they don't pile up and travel with copies (review fix, 2026-12-09)
            if (sweep && page != null && !string.IsNullOrEmpty(p.SetId)) RemoveAnchors(page, p.SetId);

            // 4. paint (owner Q10-1): "Keep the compounded paint" puts the piece's one paint on each emblem. Paint on lines
            //    comes in round 5 (EmblemColours.PaintLines); until then a piece has no paint, so there is nothing to keep.
            if (keepPiecePaint && !string.IsNullOrEmpty(p.Paint))
            {
                // round 5 (2026-12-09): the same undo step paints each emblem with the piece's paint
                var paint = FillsPaints.Find(p.Paint);
                if (paint == null) notes.Add("The piece's paint \"" + p.Paint + "\" is not in the paint list any more, so each emblem kept its own paint.");
                else
                {
                    int painted = 0;
                    for (int n = 0; n < originals.Count; n++)
                    {
                        try
                        {
                            if (!LinesGeometry.Alive(originals[n])) continue;
                            if (EmblemColours.Paint(originals[n], paint, out var newTop) > 0) painted++;
                            // review, 2026-12-09: leaf paint groups a single-shape emblem with its overlays, so the group
                            // is what goes back in the list (and the selection), not the shape now inside it
                            if (newTop != null) originals[n] = newTop;
                        }
                        catch (Exception ex) { Log.Write("tools: emblem uncompound: an emblem kept its own paint: " + ex.Message); }
                    }
                    Log.Write("tools: emblem uncompound: kept the piece's paint " + paint.Name + " on " + painted + " emblems");
                }
            }

            Log.Write("tools: emblem uncompound: " + originals.Count + " shapes back from set " + (p.SetId ?? "?"));
            return originals;
        }

        /// <summary>Takes every anchor token of this piece off the top-level shapes on the page's layers. Never throws.</summary>
        private static void RemoveAnchors(Page page, string setId)
        {
            int n = 0;
            foreach (var layer in ArrangeShapes.LayersBottomUp(page))
            {
                try
                {
                    foreach (Shape s in layer.Shapes)
                    {
                        var tag = ToolKit.GetTag(s, Emblems.AnchorTag);
                        if (string.IsNullOrEmpty(tag)) continue;
                        var left = EmblemRules.RemoveSet(tag, setId);
                        if (left == tag) continue;
                        try { ToolKit.SetTag(s, Emblems.AnchorTag, left); n++; } catch { }
                    }
                }
                catch { }
            }
            if (n > 0) Log.Write("tools: emblem uncompound: " + n + " leftover neighbour tags of set " + setId + " removed");
        }

        /// <summary>The top-level shape on this layer whose anchor tag names original <paramref name="n"/> of this piece.</summary>
        private static Shape FindAnchor(Layer layer, string setId, int n)
        {
            if (layer == null || string.IsNullOrEmpty(setId)) return null;
            try
            {
                foreach (Shape s in layer.Shapes)
                    if (EmblemRules.HasAnchor(ToolKit.GetTag(s, Emblems.AnchorTag), setId, n)) return s;
            }
            catch { }
            return null;
        }
    }
}
