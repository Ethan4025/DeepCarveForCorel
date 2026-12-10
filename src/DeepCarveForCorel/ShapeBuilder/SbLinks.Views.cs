using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Threading;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    // The labeled face views under the stone. Part of SbLinks (SbLinks.cs holds the links, the designs and the fingerprints).
    internal static partial class SbLinks
    {
        // ------------------------------------------------------------------ the face views (faces with no view on the main page)

        /// <summary>
        /// Lays out the labeled face views of a stone again: one for every linked face whose front view or end view is not on
        /// the main page, laid out as an unfolded box round each part's front view (since 2026-12-08, owner: <see cref="NetLayout"/>;
        /// before, one row under the stone), the Shape Builder's gap between them, the face's outline at true size in its
        /// face page's granite fill and its name above it. Views already on the page (also from the older row) move to their
        /// place in the box. Views of faces that no longer need one are removed; the main page's linked copies move with
        /// their view. Inches; call inside <see cref="ToolKit.Run"/>.
        /// </summary>
        internal static void LayViews(Document d, string stone, List<string> notes)
        {
            if (string.IsNullOrEmpty(stone)) return;
            var main = MainPage(d, stone);
            if (main == null) return;
            // CorelDRAW reports and takes every box from the ACTIVE page, and Layer.CreateArtisticText brings its layer's
            // page to the front (seen 2026-12-05): with a face page in front the first label moved the frame under the
            // rest of the row (labels and later views off by the page offset, wrong "at" tags). Every box below is read
            // and set with the stone's page in front; the callers put their own page back afterwards.
            try { main.Activate(); }
            catch (Exception ex) { Log.Write("shape builder: the stone's page was not brought to the front for the face views: " + ex.Message); }
            var links = Links(d, stone);
            var parts = StoneParts(main, stone);
            var old = ViewShapes(main, stone);
            // where each old view's face frame was, so the copies on it can follow
            var was = new Dictionary<string, (double X, double Y)>();
            foreach (var (s, t) in old)
            {
                if ((bool?)t["label"] ?? false) continue;
                try
                {
                    Box(s, out var l0, out var b0, out _, out _);
                    if (Pair(t["at"], out var ax, out var ay)) was[(string)t["key"] ?? ""] = (l0 + ax, b0 + ay);
                }
                catch { }
            }
            // the old views' boxes: what was drawn in them (not linked yet) is never taken for something in the way
            var oldBoxes = new List<(double L, double B, double R, double T)>();
            var boxOf = new Dictionary<string, (double L, double B, double R, double T)>();
            foreach (var (s, t) in old)
            {
                if ((bool?)t["label"] ?? false) continue;
                try
                {
                    Box(s, out var a, out var b, out var r, out var tp);
                    oldBoxes.Add((a, b, r, tp));
                    var k = (string)t["key"] ?? "";
                    if (!boxOf.ContainsKey(k)) boxOf[k] = (a, b, r, tp);
                }
                catch { }
            }
            // what was drawn on an old view and is not linked yet (no linked-copy tag: drawn since the last page switch)
            // moves with its view too, so it stays on its own face when the views are laid out again (2026-12-08: an old
            // drawing's views move from the single row to the unfolded box, and the link that follows would else see it
            // gone from its face, or inside another face's new view)
            var drawn = Unlinked(main, stone, boxOf);
            // the old labels go now; each old view stays until its new view has taken its place in the stacking order (just
            // in front of it), so the linked copies drawn over it stay over the new, granite-filled one
            var oldViews = new Dictionary<string, Shape>();
            foreach (var (s, t) in old)
            {
                var k = (string)t["key"] ?? "";
                if (!((bool?)t["label"] ?? false) && !oldViews.ContainsKey(k)) { oldViews[k] = s; continue; }
                try { if (s.Locked) s.Locked = false; s.Delete(); } catch { }
            }
            try { MakeViews(main, stone, links, parts, oldViews, oldBoxes, was, drawn, notes); }
            finally
            {
                foreach (var s in oldViews.Values) { try { if (s.Locked) s.Locked = false; s.Delete(); } catch { } }
            }
        }

        private static void MakeViews(Page main, string stone, List<Link> links, List<(Shape S, JObject T)> parts, Dictionary<string, Shape> oldViews,
            List<(double L, double B, double R, double T)> oldBoxes, Dictionary<string, (double X, double Y)> was,
            Dictionary<string, List<Shape>> drawn, List<string> notes)
        {
            var need = links.Where(l => !HasOwnView(l, parts)).OrderBy(l => Index(l.FacePage)).ToList();
            if (need.Count == 0) return;
            if (parts.Count == 0) return;
            double sl = double.MaxValue, sb = double.MaxValue, sr = double.MinValue, st = double.MinValue;
            var taken = new List<NetBox>();
            var partBoxes = new List<(string Part, NetBox Box)>();
            foreach (var (s, pt) in parts)
            {
                try
                {
                    Box(s, out var l0, out var b0, out var r0, out var t0);
                    sl = Math.Min(sl, l0); sb = Math.Min(sb, b0); sr = Math.Max(sr, r0); st = Math.Max(st, t0);
                    taken.Add(new NetBox(l0, b0, r0, t0));
                    partBoxes.Add(((string)pt["partId"] ?? "", new NetBox(l0, b0, r0, t0)));
                }
                catch { }
            }
            if (sl == double.MaxValue) return;
            var layer = LayerOf(parts[0].S);
            if (layer == null || !Usable(layer)) layer = TopUsable(main);
            if (layer == null) { notes?.Add("The faces with no view on the stone's page got none: its layers are locked."); return; }
            double gap = Math.Max(1, ShapeBuilderTools.Gap), labelRoom = 0.6;

            // each view's outline and size first, so the whole unfolded box can be laid out before anything is made
            var items = new List<(Link L, Shape Outline, NetFace F)>();
            foreach (var l in need)
            {
                try
                {
                    var outline = Outline(l.FacePage);
                    if (outline == null) { notes?.Add("The face \"" + Words(l) + "\" has no outline on its page, so it has no view beside the stone."); continue; }
                    outline.GetBoundingBox(out _, out _, out var w, out var h);
                    var words = Words(l);
                    items.Add((l, outline, new NetFace { Key = l.Key ?? "", Face = FaceIdOf(l.Key), W = w, H = h, LabelW = words.Length * 0.14 + 0.1 }));
                }
                catch (Exception ex)
                {
                    Log.Write("shape builder: face view not measured: " + ex.Message);
                    notes?.Add("The face \"" + Words(l) + "\" has no view beside the stone.");
                }
            }
            if (items.Count == 0) return;

            // what else is on the page around the stone (notes, dimensions, the proof info bar, another stone): the views
            // never land on it, else it would be taken for a design on those faces
            try { taken.AddRange(InTheWay(main, stone, sl, sb, sr, st, oldBoxes)); }
            catch (Exception ex) { Log.Write("shape builder: the face views were not checked for room: " + ex.Message); }

            // the unfolded box (owner, 2026-12-08): one net per part, round that part's front view (NetLayout)
            var at = new Dictionary<string, (double X, double Y)>();
            // the parts in a fixed order, the highest front first (a die before its base), those with no front view last, so
            // the result never depends on the order of the face pages; a part's top or bottom whose place lies on another
            // part goes in the row (NetLayout's otherParts)
            var nets = items.GroupBy(x => (string)x.L.Spec["part"] ?? "")
                .Select(g => (Group: g, Front: PartBox(parts, g.Key, false), End: PartBox(parts, g.Key, true)))
                .OrderBy(n => n.Front == null ? 1 : 0).ThenByDescending(n => n.Front?.T ?? 0).ThenBy(n => n.Front?.L ?? 0).ThenBy(n => n.Group.Key, StringComparer.Ordinal)
                .Select(n => new NetPart
                {
                    Front = n.Front, End = n.End, Faces = n.Group.Select(x => x.F).ToList(),
                    Others = string.IsNullOrEmpty(n.Group.Key) ? null : partBoxes.Where(p => p.Part.Length > 0 && p.Part != n.Group.Key).Select(p => p.Box).ToList()
                })
                .ToList();
            // owner, 2026-12-09 ("always show the front view of the assembly on the main page and then any other faces
            // selected"): an assembly (more than one piece with a front view) keeps its stacked front view whole, and every
            // other face goes beside it, one row per piece (BesideLayout), not in an unfolded box round each piece that
            // would wrap the stack; a single stone keeps its unfolded box
            int fronts = parts.Select(p => (string)p.T["partId"] ?? "").Where(k => k.Length > 0).Distinct()
                .Count(k => PartBox(parts, k, false) != null);
            if (fronts > 1)
            {
                var rows = nets.Select(n => (IList<NetFace>)n.Faces).ToList();
                foreach (var kv in BesideLayout(new NetBox(sl, sb, sr, st), rows, gap, labelRoom, taken)) at[kv.Key] = kv.Value;
            }
            else foreach (var kv in NetLayoutAll(nets, gap, labelRoom, taken, sl)) at[kv.Key] = kv.Value;

            var frames = new List<(string Key, double X, double Y)>();
            foreach (var (l, outline, nf) in items)
            {
                if (!at.TryGetValue(nf.Key, out var spot)) continue;
                try
                {
                    Box(outline, out var ol, out var ob, out _, out _);
                    var c = outline.CopyToLayer(layer);
                    // the view keeps the face page's granite fill in the face's finish (since 2026-12-06; it had no fill
                    // before), for looks only: no granite tag, piece "0", never plotted
                    foreach (var tag in new[] { SbFaces.Tag, FillsGranite.TagName, OutlineTag, TwinTag, SbDraw.Tag }) ToolKit.SetTag(c, tag, null);
                    try { if (c.Locked) c.Locked = false; } catch { }
                    try { ToolKit.SetTag(c, DressTag, DressOf(l, outline)); } catch { }
                    if (oldViews.TryGetValue(l.Key ?? "", out var oldView))
                    {
                        try { c.OrderFrontOf(oldView); }
                        catch (Exception ex) { Log.Write("shape builder: a face view did not take the old one's place in the stacking order: " + ex.Message); }
                    }
                    try { c.Name = "Face view: " + Cut(Words(l), 40); } catch { }
                    ToolKit.SetTag(c, Pieces.PieceTag, "0");
                    ToolKit.SetTag(c, PlotDraw.Tag, "omit");
                    c.SetPositionEx(cdrReferencePoint.cdrBottomLeft, spot.X, spot.Y);
                    Box(c, out var cl, out var cb, out _, out var ct);
                    double atX = l.FX - ol, atY = l.FY - ob;
                    ToolKit.SetTag(c, ViewTag, new JObject { ["stone"] = stone, ["key"] = l.Key, ["at"] = new JArray(Math.Round(atX, 4), Math.Round(atY, 4)) }.ToString(Formatting.None));
                    try
                    {
                        var label = layer.CreateArtisticText(cl, ct + 0.15, Words(l), Font: "Arial", Size: LabelPt);
                        // placed again from the outline as it is now (its baseline is not its box bottom; and should the
                        // active page have changed after all, the outline is read in the same frame as the label is set)
                        try
                        {
                            Box(c, out var cl2, out _, out _, out var ct2);
                            label.SetPositionEx(cdrReferencePoint.cdrBottomLeft, cl2, ct2 + 0.15);
                        }
                        catch (Exception ex) { Log.Write("shape builder: face view label not placed: " + ex.Message); }
                        ToolKit.SetTag(label, ViewTag, new JObject { ["stone"] = stone, ["key"] = l.Key, ["label"] = true }.ToString(Formatting.None));
                        ToolKit.SetTag(label, Pieces.PieceTag, "0");
                        ToolKit.SetTag(label, PlotDraw.Tag, "omit");
                        try { label.Name = "Face view label"; } catch { }
                    }
                    catch (Exception ex) { Log.Write("shape builder: face view label not made: " + ex.Message); }
                    frames.Add((l.Key, cl + atX, cb + atY));
                }
                catch (Exception ex)
                {
                    Log.Write("shape builder: face view not made: " + ex.Message);
                    notes?.Add("The face \"" + Words(l) + "\" has no view beside the stone.");
                }
            }

            // the main page's linked copies of each face move with its view (also a view moved from the older single row
            // to its place in the unfolded box), and so does what was drawn on the old view and is not linked yet
            foreach (var (key, fx, fy) in frames)
            {
                if (!was.TryGetValue(key, out var w0)) continue;
                double dx = fx - w0.X, dy = fy - w0.Y;
                MoveMainCopies(main, stone, key, dx, dy);
                if (Math.Abs(dx) < 1e-6 && Math.Abs(dy) < 1e-6) continue;
                if (drawn != null && drawn.TryGetValue(key ?? "", out var mine))
                    foreach (var s in mine) { try { s.Move(dx, dy); } catch { } }
            }
        }

        // by view key: the shapes on the stone's page that lie wholly inside that old view's box and are not linked yet:
        // only what the links take for design there (MainDesigns: an unlocked plain shape on a layer that is shown and
        // unlocked, not the stone, a piece, a face view or label), and never a linked copy of any stone (each moves with
        // its own view, MoveMainCopies). A shape inside two boxes (views that touch) goes with the first one only.
        private static Dictionary<string, List<Shape>> Unlinked(Page main, string stone, Dictionary<string, (double L, double B, double R, double T)> boxOf)
        {
            var found = new Dictionary<string, List<Shape>>();
            if (boxOf.Count == 0) return found;
            foreach (var s in TopShapes(main))
            {
                try
                {
                    if (!Plain(s) || Json(s, TwinTag) != null || NotDesign(s)) continue;
                    Box(s, out var a, out var b, out var r, out var t);
                    foreach (var kv in boxOf)
                    {
                        var o = kv.Value;
                        if (a >= o.L - Tol && r <= o.R + Tol && b >= o.B - Tol && t <= o.T + Tol)
                        {
                            if (!found.TryGetValue(kv.Key, out var list)) found[kv.Key] = list = new List<Shape>();
                            list.Add(s);
                            break;
                        }
                    }
                }
                catch { }
            }
            return found;
        }

        // the box of a part's front view (end: its end view), or null when that view is not on the page
        private static NetBox? PartBox(List<(Shape S, JObject T)> parts, string part, bool end)
        {
            if (string.IsNullOrEmpty(part)) return null;
            foreach (var (s, t) in parts)
            {
                if ((string)t["partId"] != part) continue;
                if ((((string)t["view"] == "end") == end) && (((string)t["part"] == SbDraw.EndViewRole) == end))
                {
                    try { Box(s, out var l0, out var b0, out var r0, out var t0); return new NetBox(l0, b0, r0, t0); } catch { }
                }
            }
            return null;
        }

        // what is on the stone's page that the face views must keep clear of: every shape that does not touch the stone
        // (a frame round the stone, the design drawn on it and the dimensions on it touch it and are left out), never the
        // stone's own parts, its face views (old ones, being replaced), its linked copies, or what was drawn in an old view
        private static List<NetBox> InTheWay(Page main, string stone, double sl, double sb, double sr, double st, List<(double L, double B, double R, double T)> oldBoxes)
        {
            var inWay = new List<NetBox>();
            foreach (var s in TopShapesAll(main))
            {
                try
                {
                    var ty = s.Type;
                    if (ty == cdrShapeType.cdrGuidelineShape || ty == cdrShapeType.cdrNoShape) continue;
                    var own = Json(s, SbDraw.Tag);
                    if (own != null && (string)own["stone"] == stone) continue;
                    var view = Json(s, ViewTag);
                    if (view != null && (string)view["stone"] == stone) continue;
                    var tw = Json(s, TwinTag);
                    if (tw != null && (string)tw["stone"] == stone) continue;
                    Box(s, out var a, out var b, out var r, out var t);
                    if (oldBoxes.Any(o => a >= o.L - Tol && r <= o.R + Tol && b >= o.B - Tol && t <= o.T + Tol)) continue;
                    if (a <= sr + Tol && r >= sl - Tol && b <= st + Tol && t >= sb - Tol) continue;   // touches the stone
                    inWay.Add(new NetBox(a, b, r, t));
                }
                catch { }
            }
            return inWay;
        }

        /// <summary>The face id of a face key: "die.e_front~top" -> "e_front~top" (the part's id is before the first dot).</summary>
        internal static string FaceIdOf(string key)
        {
            var k = key ?? "";
            int dot = k.IndexOf('.');
            return dot >= 0 ? k.Substring(dot + 1) : k;
        }

        // ------------------------------------------------------------------ the unfolded box (pure; FaceLinksSelfTest)

        /// <summary>A box on the stone's page (inches).</summary>
        internal struct NetBox
        {
            public double L, B, R, T;
            public NetBox(double l, double b, double r, double t) { L = l; B = b; R = r; T = t; }
        }

        /// <summary>One face view to place: its key, its face id (front, top, e_front~top, c_tl ...), its outline size and
        /// how wide its label is (the label sits above the outline, from its left edge).</summary>
        internal sealed class NetFace
        {
            public string Key, Face;
            public double W, H, LabelW;
        }

        /// <summary>
        /// Where each face view of one part goes (the bottom left corner of its outline, by key), as an unfolded box round
        /// the part's front view (owner, 2026-12-08): the TOP centered above the front (for a slant, whose main face is its
        /// slant face, that face takes the top's place), the BOTTOM centered below it, the LEFT END to its left and the
        /// RIGHT END to its right (bottoms level with the front), the BACK to the right of the right end (or of the end
        /// view, <paramref name="end"/>, which is the right end's own view). An edge strip goes in the gap between the two
        /// faces it joins (front and top, front and bottom, front and left end, front and right end, right end and back:
        /// it is placed first and the face beyond it moves out). Everything else (corners, other edges, a face with an id
        /// not known here, every face of a part with no front view) goes in a row below everything. Each view needs
        /// <paramref name="labelRoom"/> above it for its label. Nothing ever overlaps anything in <paramref name="taken"/>
        /// (the stone's parts, what else is on the page, the views already placed) nor another view: a view that would is
        /// moved further out, away from the front (up, down, left or right). The boxes placed are added to taken, so the
        /// next part's net keeps clear of this one. A top or bottom (or its edge strip) whose place lies on one of
        /// <paramref name="otherParts"/> (the stone's other parts) goes in the row. Pure (no CorelDRAW).
        /// </summary>
        /// <param name="later">When given, the faces that would go in the row are added to it instead of being placed (for
        /// <see cref="NetRow"/> once every part's net is placed: <see cref="NetLayoutAll"/>).</param>
        internal static Dictionary<string, (double X, double Y)> NetLayout(NetBox? front, NetBox? end, IList<NetFace> faces, double gap, double labelRoom, List<NetBox> taken, double? rowLeft = null, IList<NetBox> otherParts = null, List<NetFace> later = null)
        {
            var at = new Dictionary<string, (double X, double Y)>();
            if (faces == null || faces.Count == 0) return at;
            if (taken == null) taken = new List<NetBox>();
            double g = Math.Max(0.1, gap), lr = Math.Max(0, labelRoom), m = Math.Min(g * 0.5, 0.5);
            var used = new HashSet<NetFace>();
            var rest = new List<NetFace>();

            double OccW(NetFace f) => Math.Max(f.W, f.LabelW);
            NetBox Occ(NetFace f, double x, double y) => new NetBox(x, y, x + OccW(f), y + f.H + lr);
            bool Hits(NetBox a, NetBox b) => a.L < b.R + m && a.R > b.L - m && a.B < b.T + m && a.T > b.B - m;
            // 0 up, 1 down, 2 left, 3 right
            void Put(NetFace f, double x, double y, int dir)
            {
                for (int i = 0; i < 1000; i++)
                {
                    var box = Occ(f, x, y);
                    int hit = taken.FindIndex(t => Hits(box, t));
                    if (hit < 0) break;
                    var t0 = taken[hit];
                    if (dir == 0) y = t0.T + g;
                    else if (dir == 1) y = t0.B - g - (f.H + lr);
                    else if (dir == 2) x = t0.L - g - OccW(f);
                    else x = t0.R + g;
                }
                at[f.Key ?? ""] = (x, y);
                taken.Add(Occ(f, x, y));
                used.Add(f);
            }
            // the place above or below the front lies on another part of the stone (the base's top under a die, the die's
            // bottom on its base): that face goes in the row instead of being pushed up or down past the other part, far
            // from its own part and before or after the other part's net depending on page order (2026-12-08)
            bool Blocked(NetFace f, double x, double y)
            {
                if (otherParts == null) return false;
                var box = Occ(f, x, y);
                return otherParts.Any(p => Hits(box, p));
            }
            NetFace One(string id) => faces.FirstOrDefault(f => f != null && !used.Contains(f) && f.Face == id);
            NetFace Edge(string a, string b) => faces.FirstOrDefault(f => f != null && !used.Contains(f) && IsEdge(f.Face, a, b));

            if (front != null)
            {
                var F = front.Value;
                double cx = (F.L + F.R) / 2;
                // the face above the front: the top, else (a slant) its slant face
                string up = faces.Any(f => f != null && f.Face == "top") ? "top" : "face";
                NetFace e;
                if ((e = Edge("front", up)) != null && !Blocked(e, cx - e.W / 2, F.T + g)) Put(e, cx - e.W / 2, F.T + g, 0);
                if ((e = Edge("front", "bottom")) != null && !Blocked(e, cx - e.W / 2, F.B - g - (e.H + lr))) Put(e, cx - e.W / 2, F.B - g - (e.H + lr), 1);
                if ((e = Edge("front", "left")) != null) Put(e, F.L - g - OccW(e), F.B, 2);
                if (end == null && (e = Edge("front", "right")) != null) Put(e, F.R + g, F.B, 3);
                if ((e = One(up)) != null && !Blocked(e, cx - e.W / 2, F.T + g)) Put(e, cx - e.W / 2, F.T + g, 0);
                if ((e = One("bottom")) != null && !Blocked(e, cx - e.W / 2, F.B - g - (e.H + lr))) Put(e, cx - e.W / 2, F.B - g - (e.H + lr), 1);
                if ((e = One("left")) != null) Put(e, F.L - g - OccW(e), F.B, 2);
                // the right side, in this order from the front out: (right end edge,) right end or end view, its edge
                // with the back, the back; each starts beside the front and moves right past what is there already
                if ((e = One("right")) != null) Put(e, F.R + g, F.B, 3);
                if (end != null && (e = Edge("front", "right")) != null) Put(e, F.R + g, F.B, 3);
                if ((e = Edge("right", "back")) != null) Put(e, F.R + g, F.B, 3);
                if ((e = One("back")) != null) Put(e, F.R + g, F.B, 3);
            }
            foreach (var f in faces) if (f != null && !used.Contains(f)) rest.Add(f);
            if (rest.Count == 0) return at;
            if (later != null) { later.AddRange(rest); return at; }
            foreach (var kv in NetRow(front, rest, gap, labelRoom, taken, rowLeft)) at[kv.Key] = kv.Value;
            return at;
        }

        /// <summary>
        /// An assembly's face views (owner, 2026-12-09): the stacked front view of the whole stone (<paramref name="stone"/>,
        /// its end views included) stays as it is, and the views go to its right, one row per piece in the order given
        /// (each row's faces in their order, left to right), the first row's top level with the stone's top (its labels
        /// above it), each next row below the one before. Nothing ever overlaps anything in <paramref name="taken"/> (what
        /// else is on the page) nor another view: a view that would moves right past it. The boxes placed are added to
        /// taken. Pure (no CorelDRAW).
        /// </summary>
        internal static Dictionary<string, (double X, double Y)> BesideLayout(NetBox stone, IList<IList<NetFace>> rows, double gap, double labelRoom, List<NetBox> taken)
        {
            var at = new Dictionary<string, (double X, double Y)>();
            if (rows == null) return at;
            if (taken == null) taken = new List<NetBox>();
            double g = Math.Max(0.1, gap), lr = Math.Max(0, labelRoom), m = Math.Min(g * 0.5, 0.5);
            double OccW(NetFace f) => Math.Max(f.W, f.LabelW);
            NetBox Occ(NetFace f, double px, double py) => new NetBox(px, py, px + OccW(f), py + f.H + lr);
            bool Hits(NetBox a, NetBox b) => a.L < b.R + m && a.R > b.L - m && a.B < b.T + m && a.T > b.B - m;
            double x0 = stone.R + g, top = stone.T;
            foreach (var row in rows)
            {
                var faces = (row ?? new List<NetFace>()).Where(f => f != null && !at.ContainsKey(f.Key ?? "")).ToList();
                if (faces.Count == 0) continue;
                double h = faces.Max(f => f.H + lr), x = x0, low = double.MaxValue;
                foreach (var f in faces)
                {
                    // tops level in the row: each view hangs from the row's top
                    double y = top - (f.H + lr);
                    for (int i = 0; i < 1000; i++)
                    {
                        int hit = taken.FindIndex(t => Hits(Occ(f, x, y), t));
                        if (hit < 0) break;
                        x = taken[hit].R + g;
                    }
                    at[f.Key ?? ""] = (x, y);
                    taken.Add(Occ(f, x, y));
                    low = Math.Min(low, y);
                    x += OccW(f) + g;
                }
                top = low - g;
            }
            return at;
        }

        /// <summary>One part's faces with no place in its net (<see cref="NetLayout"/>), for <see cref="NetLayoutAll"/>.</summary>
        internal sealed class NetPart
        {
            public NetBox? Front, End;
            public IList<NetFace> Faces;
            public IList<NetBox> Others;
        }

        /// <summary>
        /// Every part's unfolded box (<see cref="NetLayout"/>, in the order given), and only then each part's row of the
        /// faces with no place in its net (<see cref="NetRow"/>, same order), so one part's row never pushes another part's
        /// top, bottom, ends, back or edge strips away from that part. Pure (no CorelDRAW).
        /// </summary>
        internal static Dictionary<string, (double X, double Y)> NetLayoutAll(IList<NetPart> nets, double gap, double labelRoom, List<NetBox> taken, double? rowLeft = null)
        {
            var at = new Dictionary<string, (double X, double Y)>();
            if (nets == null) return at;
            if (taken == null) taken = new List<NetBox>();
            var rows = new List<(NetBox? Front, List<NetFace> Faces)>();
            foreach (var n in nets)
            {
                var rest = new List<NetFace>();
                foreach (var kv in NetLayout(n.Front, n.End, n.Faces, gap, labelRoom, taken, rowLeft, n.Others, rest)) at[kv.Key] = kv.Value;
                rows.Add((n.Front, rest));
            }
            foreach (var (front, rest) in rows)
                foreach (var kv in NetRow(front, rest, gap, labelRoom, taken, rowLeft)) at[kv.Key] = kv.Value;
            return at;
        }

        /// <summary>
        /// The faces of one part with no place in its net, in a row below everything in its way (<paramref name="taken"/>),
        /// from the front's left (else <paramref name="rowLeft"/>, else the leftmost thing placed); tops level. The boxes
        /// placed are added to taken. Pure (no CorelDRAW).
        /// </summary>
        internal static Dictionary<string, (double X, double Y)> NetRow(NetBox? front, IList<NetFace> rest, double gap, double labelRoom, List<NetBox> taken, double? rowLeft = null)
        {
            var at = new Dictionary<string, (double X, double Y)>();
            if (rest == null || rest.Count == 0) return at;
            if (taken == null) taken = new List<NetBox>();
            double g = Math.Max(0.1, gap), lr = Math.Max(0, labelRoom), m = Math.Min(g * 0.5, 0.5);
            double OccW(NetFace f) => Math.Max(f.W, f.LabelW);
            NetBox Occ(NetFace f, double px, double py) => new NetBox(px, py, px + OccW(f), py + f.H + lr);
            bool Hits(NetBox a, NetBox b) => a.L < b.R + m && a.R > b.L - m && a.B < b.T + m && a.T > b.B - m;
            // as NetLayout's Put, always moving down past what is in the way
            void Put(NetFace f, double px, double py)
            {
                for (int i = 0; i < 1000; i++)
                {
                    int hit = taken.FindIndex(t => Hits(Occ(f, px, py), t));
                    if (hit < 0) break;
                    py = taken[hit].B - g - (f.H + lr);
                }
                at[f.Key ?? ""] = (px, py);
                taken.Add(Occ(f, px, py));
            }

            // something lower down the page but not under the row does not push it down
            double x0 = front?.L ?? rowLeft ?? double.MaxValue;
            if (x0 == double.MaxValue) foreach (var t in taken) x0 = Math.Min(x0, t.L);
            if (x0 == double.MaxValue) x0 = 0;
            double span = rest.Sum(f => OccW(f)) + g * (rest.Count - 1);
            double rowTop = double.MaxValue;
            foreach (var t in taken) if (t.L < x0 + span + m && t.R > x0 - m) rowTop = Math.Min(rowTop, t.B);
            if (rowTop == double.MaxValue) rowTop = front?.B ?? 0;
            rowTop -= g;
            double x = x0;
            foreach (var f in rest)
            {
                Put(f, x, rowTop - (f.H + lr));
                x = at[f.Key ?? ""].X + OccW(f) + g;
            }
            return at;
        }

        // an edge strip's face id joins these two faces: "e_front~top" (either way round)
        private static bool IsEdge(string face, string a, string b)
        {
            if (face == null || !face.StartsWith("e_", StringComparison.Ordinal)) return false;
            var ids = face.Substring(2).Split('~');
            return ids.Length == 2 && ((ids[0] == a && ids[1] == b) || (ids[0] == b && ids[1] == a));
        }

        /// <summary>The face outline of a face page: the shape marked as the outline, else the biggest filled builder shape.</summary>
        internal static Shape Outline(Page p)
        {
            Shape best = null; double area = 0;
            foreach (var s in TopShapesAll(p))
            {
                if (ToolKit.GetTag(s, OutlineTag) != null) return s;
                try
                {
                    if (ToolKit.GetTag(s, SbFaces.Tag) == null || s.Type == cdrShapeType.cdrGroupShape || !s.CanHaveFill || s.Fill.Type == cdrFillType.cdrNoFill) continue;
                    s.GetBoundingBox(out _, out _, out var w, out var h);
                    if (w * h > area) { area = w * h; best = s; }
                }
                catch { }
            }
            return best;
        }

        // the face's own name for a label: "Tablet, Top, Rock Pitch · 8" × 24"" -> "Top"; with a part: "Base Top"
        internal static string Words(Link l)
        {
            var label = ((string)l.Mark["label"] ?? (string)l.Mark["name"] ?? l.Key ?? "Face").Trim();
            var parts = label.Split(',').Select(s => s.Trim()).ToArray();
            string words = parts.Length >= 4 ? parts[1] + " " + parts[2] : parts.Length == 3 ? parts[1] : parts[0];
            return words.Length == 0 ? "Face" : words;
        }

        private static string Cut(string s, int max) => s.Length <= max ? s : s.Substring(0, max);
    }
}
