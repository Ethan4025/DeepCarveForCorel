using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>A paint on an emblem's line (tag "DeepCarveLinePaint"): which paint, its engraving type, and the line's
    /// colour before it ("#RRGGBB"), so No paint can put it back (emblem plan 9.3).</summary>
    internal sealed class LinePaint
    {
        public string Paint;
        public string Type;
        public string Was;
    }

    /// <summary>
    /// Paint and the finish inside on emblems and built panels (docs\Emblem-Editor-Plan.md 9.3, 9.4, 10 and 11.6; round 5,
    /// 2026-12-09). Owner, 2026-12-08: the paint is the emblem's "pen" (its line colour), and the WHOLE emblem is painted
    /// (Q9-6 answer, section 10: no break-apart, no "which lines"). The finish inside is always the granite of the stone the
    /// emblem is on (revision 4); only its finish (Polished, Steeled, Dusted, Sawn...) is picked. The word is always paint.
    ///
    /// Every function that changes the drawing here is called inside the caller's one undo step (never a ToolKit.Run here).
    /// </summary>
    internal static class EmblemColours
    {
        /// <summary>Tag on a painted line leaf: JSON {"paint","type","was"} (plan 9.3).</summary>
        public const string LinePaintTag = "DeepCarveLinePaint";
        /// <summary>On the "Emblem granite" shape of an outline-only built panel (a loose shape just behind it): the panel's
        /// id, so the panel and its inside stay one emblem (Emblems.Members) without touching the panel's own tags.</summary>
        public const string ForTag = "DeepCarveEmblemFor";
        /// <summary>The shop's emblem paints, names split by "|" (plan 9.2; Settings docker, Emblems).</summary>
        public const string ShopKey = "emblems.paints";
        public const string DefaultShop = "Black|White|Gold|Silver|Bronze|Gold leaf";
        public const string LastKey = "emblems.paint-last";
        public const string GraniteName = "Emblem granite";
        public const string LeafName = "Emblem leaf";
        public const string RoleGranite = "granite", RoleLeaf = "leaf";

        // ------------------------------------------------------------------ pure: tags and the shop list

        /// <summary>The line paint tag read back, or null when it is empty, not JSON, or names no paint. Never throws.</summary>
        internal static LinePaint ParseLinePaint(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                var o = JObject.Parse(json);
                var p = new LinePaint { Paint = ((string)o["paint"] ?? "").Trim(), Type = ((string)o["type"] ?? "").Trim(), Was = ((string)o["was"] ?? "").Trim() };
                if (p.Paint.Length == 0) return null;
                if (p.Type.Length == 0) p.Type = EngravingTypes.LithichromePaint;
                if (!IsHex(p.Was)) p.Was = null;
                return p;
            }
            catch { return null; }
        }

        /// <summary>The line paint tag's text (null for null).</summary>
        internal static string WriteLinePaint(LinePaint p)
        {
            if (p == null || string.IsNullOrWhiteSpace(p.Paint)) return null;
            var o = new JObject { ["paint"] = p.Paint.Trim(), ["type"] = string.IsNullOrWhiteSpace(p.Type) ? EngravingTypes.LithichromePaint : p.Type.Trim() };
            if (IsHex(p.Was)) o["was"] = p.Was.ToUpperInvariant();
            return o.ToString(Formatting.None);
        }

        internal static bool IsHex(string s) =>
            s != null && s.Length == 7 && s[0] == '#' && s.Skip(1).All(c => Uri.IsHexDigit(c));

        /// <summary>
        /// The shop's emblem paints in its own order (setting "emblems.paints", plan 9.2): names split by "|", each found by
        /// FillsPaints.Find; unknown names are skipped (and listed in <paramref name="unknown"/> when given), a name twice
        /// counts once. Empty or blank setting: the default list (Black, White, Gold, Silver, Bronze, Gold leaf).
        /// </summary>
        internal static List<PaintColor> ShopPaints(string setting, List<string> unknown = null)
        {
            var text = string.IsNullOrWhiteSpace(setting) ? DefaultShop : setting;
            var list = new List<PaintColor>();
            foreach (var raw in text.Split('|'))
            {
                var name = raw.Trim();
                if (name.Length == 0) continue;
                var p = FillsPaints.Find(name);
                if (p == null) { unknown?.Add(name); continue; }
                if (!list.Contains(p)) list.Add(p);
            }
            return list;
        }

        /// <summary>The shop's emblem paints from the setting (unknown names logged once per read).</summary>
        internal static List<PaintColor> ShopPaints()
        {
            var unknown = new List<string>();
            var list = ShopPaints(ToolSettings.Text(ShopKey, DefaultShop), unknown);
            if (unknown.Count > 0) Log.Write("tools: emblem paints: not a paint, skipped: " + string.Join(", ", unknown));
            return list;
        }

        // ------------------------------------------------------------------ what is what

        private static string Role(Shape s) => ToolKit.GetTag(s, Emblems.RoleTag);

        /// <summary>A leaf overlay (role "leaf"): never painted, counted or cut itself.</summary>
        internal static bool IsLeafOverlay(Shape s) => Role(s) == RoleLeaf;

        /// <summary>
        /// A shape whose granite follows its stone and that only DeepCarve's emblem code refills (plan 9.4): an "Emblem
        /// granite" shape (role "granite"), or a built panel's frost piece that shows granite (not a grayed finish shade).
        /// The granite swap and whole-page loops leave these out (FillsActions.Apply). Never throws.
        /// </summary>
        internal static bool OwnGranite(Shape s)
        {
            if (s == null) return false;
            try
            {
                if (Role(s) == RoleGranite) return true;
                if (PanelsModel.PieceOf(s) != "panel") return false;
                var tag = FillsGranite.ReadTag(s);
                if (tag == null || tag.Key == null) return false;
                return tag.FinishValue is GraniteFinish f && !FillsFinish.IsPlain(f) && FillsGranite.IsPattern(s);
            }
            catch { return false; }
        }

        /// <summary>A part of an emblem that takes line paint: it has a line (or is text), and it is not a leaf overlay
        /// or the granite inside.</summary>
        private static bool TakesLinePaint(Shape leaf)
        {
            var role = Role(leaf);
            if (role == RoleLeaf || role == RoleGranite) return false;
            if (ToolKit.IsLocked(leaf)) return false;
            if (ToolKit.IsText(leaf)) return true;
            return LinesGeometry.OutlineWidth(leaf) > 0;
        }

        /// <summary>
        /// The paint a line leaf shows: its tag's paint, trusted only while the line colour still is that paint's colour
        /// (tags are not covered by Ctrl+Z; the same rule as FillsPaints.StillPainted, plan 9.3). Text: its fill paint mark
        /// while it still shows. Null otherwise.
        /// </summary>
        internal static PaintColor LinePaintOf(Shape leaf)
        {
            try
            {
                if (ToolKit.IsText(leaf))
                {
                    var m = EngravingTypes.PaintOf(leaf);
                    return m != null && FillsPaints.StillPainted(leaf) ? FillsPaints.Find(m.Paint) : null;
                }
                var t = ParseLinePaint(ToolKit.GetTag(leaf, LinePaintTag));
                if (t == null) return null;
                var p = FillsPaints.Find(t.Paint);
                if (p == null) return null;
                if (leaf.Outline.Type == cdrOutlineType.cdrNoOutline) return null;
                var shown = WindowRead.Hex(leaf.Outline.Color);
                return shown != null && shown.Equals(p.Hex, StringComparison.OrdinalIgnoreCase) ? p : null;
            }
            catch { return null; }
        }

        /// <summary>
        /// The one paint of an emblem or compounded piece for the window: its name, "" when no part is painted, or null when
        /// the parts show different paints (Mixed). A compounded piece's is its DeepCarveEmblemPaint while its made parts
        /// still show it. A filled panel's is its rings' fill paint. Reads only.
        /// </summary>
        internal static string PaintName(Shape top)
        {
            string found = "";
            bool unpainted = false;
            foreach (var leaf in ToolKit.Leaves(top))
            {
                PaintColor p = null;
                bool counts;
                if (PanelsModel.PieceOf(leaf) == "ring")
                {
                    counts = true;
                    var m = EngravingTypes.PaintOf(leaf);
                    if (m != null && FillsPaints.StillPainted(leaf)) p = FillsPaints.Find(m.Paint);
                }
                else
                {
                    counts = TakesLinePaint(leaf);
                    if (counts) p = LinePaintOf(leaf);
                }
                if (!counts) continue;
                if (p == null) { unpainted = true; if (found.Length > 0) return null; continue; }
                if (found.Length == 0) { if (unpainted) return null; found = p.Name; }
                else if (!found.Equals(p.Name, StringComparison.OrdinalIgnoreCase)) return null;
            }
            return found;
        }

        // ------------------------------------------------------------------ paint on

        /// <summary>
        /// Paints the whole emblem (every line, owner Q9-6 / section 10, 2026-12-08: no break-apart): each line leaf's
        /// Outline.Color becomes the paint, and DeepCarveLinePaint keeps the colour it had (for No paint). Text is filled
        /// with the paint like lettering (its DeepCarvePaint mark goes on the text only, never the group: plan 9.3). A built
        /// panel's rings are areas and take the fill paint. Gold, Silver and Copper leaf also get a leaf overlay on each line
        /// (owner Q9-5: filled with the gradient). Line thickness, fills and cut types are not changed. Returns the number
        /// of parts painted. Call inside one undo step.
        /// </summary>
        internal static int PaintLines(Shape emblem, PaintColor p) => PaintLines(emblem, p, out _);

        /// <summary>As <see cref="PaintLines(Shape, PaintColor)"/>; <paramref name="newTop"/> is the emblem's top shape after
        /// it (review, 2026-12-09: a single shape grouped with its leaf overlays has the group as its new top; else the
        /// emblem itself), so callers can put it in the selection or their list instead of the inner shape.</summary>
        internal static int PaintLines(Shape emblem, PaintColor p, out Shape newTop)
        {
            newTop = emblem;
            if (emblem == null || p == null) return 0;
            RemoveLeaf(emblem);
            var overlays = new List<Shape>();
            int n = 0;
            foreach (var leaf in ToolKit.Leaves(emblem).ToList())
            {
                try
                {
                    if (!LinesGeometry.Alive(leaf)) continue;
                    if (PanelsModel.PieceOf(leaf) == "ring")
                    {
                        // owner, 2026-12-08: a filled panel's rings are areas, so they take the fill paint (plan 9.5)
                        if (ToolKit.IsLocked(leaf)) continue;
                        FillsPaints.PutMarked(leaf, p, ToolKit.GrayK(leaf));
                        n++;
                        continue;
                    }
                    if (!TakesLinePaint(leaf)) continue;
                    if (ToolKit.IsText(leaf))
                    {
                        FillsPaints.PutMarked(leaf, p, ToolKit.GrayK(leaf));
                        n++;
                        continue;
                    }
                    var old = ParseLinePaint(ToolKit.GetTag(leaf, LinePaintTag));
                    // the colour to go back to: the tag's while the line still shows its paint, else the colour shown now
                    string was = old != null && LinePaintOf(leaf) != null && old.Was != null ? old.Was : WindowRead.Hex(leaf.Outline.Color);
                    leaf.Outline.Color = FillsPaints.Rgb(p.Hex);
                    ToolKit.SetTag(leaf, LinePaintTag, WriteLinePaint(new LinePaint { Paint = p.Name, Type = p.Type, Was = (was ?? "#000000").ToUpperInvariant() }));
                    if (p.IsLeaf) { var o = MakeLeaf(leaf, p); if (o != null) overlays.Add(o); }
                    n++;
                }
                catch (Exception ex) { Log.Write("tools: emblem paint: a part kept its colour: " + ex.Message); }
            }
            newTop = KeepOverlays(emblem, overlays) ?? emblem;
            return n;
        }

        /// <summary>No paint: every painted line gets its old colour back (black when it is not known), text and rings their
        /// gray, the tags and leaf overlays go. Returns the number of parts changed. Call inside one undo step.</summary>
        internal static int NoPaint(Shape emblem)
        {
            if (emblem == null) return 0;
            int n = RemoveLeaf(emblem);
            foreach (var leaf in ToolKit.Leaves(emblem).ToList())
            {
                try
                {
                    if (!LinesGeometry.Alive(leaf) || ToolKit.IsLocked(leaf)) continue;
                    var m = EngravingTypes.PaintOf(leaf);
                    if (m != null && (ToolKit.IsText(leaf) || PanelsModel.PieceOf(leaf) == "ring"))
                    {
                        int k = m.Was >= 0 ? m.Was : FillsFinish.K(GraniteFinish.Lettering);
                        try { leaf.Fill.ApplyUniformFill(ToolKit.Shade(k)); } catch { }
                        EngravingTypes.SetPaint(leaf, null);
                        n++;
                        continue;
                    }
                    var t = ParseLinePaint(ToolKit.GetTag(leaf, LinePaintTag));
                    if (t == null) continue;
                    if (LinePaintOf(leaf) != null) leaf.Outline.Color = FillsPaints.Rgb(t.Was ?? "#000000");
                    ToolKit.SetTag(leaf, LinePaintTag, null);
                    n++;
                }
                catch (Exception ex) { Log.Write("tools: emblem no paint: a part kept its colour: " + ex.Message); }
            }
            return n;
        }

        /// <summary>
        /// A leaf overlay for one line (plan 9.3, owner Q9-5): a copy of the line turned into a filled shape (as Stroke to
        /// Shape), filled with the leaf gradient, no outline, just in front of its line, tagged role "leaf" and left off
        /// plot pages. The line itself stays the cut line.
        /// </summary>
        private static Shape MakeLeaf(Shape line, PaintColor p)
        {
            Shape dup = null;
            try
            {
                dup = line.Duplicate();
                // a copy of the line only: none of the line's emblem, panel, piece or paint tags
                EmblemCompound.Untag(dup);
                foreach (var t in new[] { LinePaintTag, Emblems.RoleTag, EngravingTypes.PaintTag, FillsGranite.TagName, ForTag }) ToolKit.SetTag(dup, t, null);
                try { dup.Fill.ApplyNoFill(); } catch { }
                var obj = dup.Outline.ConvertToObject();
                if (obj == null) return null;
                try { if (LinesGeometry.Alive(dup) && dup.StaticID != obj.StaticID) dup.Delete(); } catch { }
                dup = null;
                FillsPaints.Put(obj, p);
                try { obj.Outline.SetNoOutline(); } catch { }
                ToolKit.SetTag(obj, Emblems.RoleTag, RoleLeaf);
                ToolKit.SetTag(obj, PlotDraw.Tag, "omit");
                ToolKit.SetTag(obj, Pieces.PieceTag, "0");
                try { obj.Name = LeafName; } catch { }
                try { obj.OrderFrontOf(line); } catch { }
                return obj;
            }
            catch (Exception ex)
            {
                Log.Write("tools: emblem leaf overlay not made (the line keeps the leaf's flat colour): " + ex.Message);
                try { if (dup != null && LinesGeometry.Alive(dup)) dup.Delete(); } catch { }
                return null;
            }
        }

        /// <summary>Deletes the leaf overlays inside an emblem (hidden originals left alone). Returns how many.</summary>
        internal static int RemoveLeaf(Shape emblem)
        {
            int n = 0;
            foreach (var leaf in ToolKit.Leaves(emblem).ToList())
                if (IsLeafOverlay(leaf)) { try { leaf.Delete(); n++; } catch { } }
            // an outline-only built panel's overlays sit loose in front of it (ForTag)
            var id = ToolKit.IsGroup(emblem) ? null : Emblems.BuiltPanelId(emblem);
            if (id != null)
            {
                var loose = new List<Shape>();
                try { foreach (Shape s in emblem.Layer.Shapes) if (IsLeafOverlay(s) && ToolKit.GetTag(s, ForTag) == id) loose.Add(s); } catch { }
                foreach (var s in loose) { try { s.Delete(); n++; } catch { } }
            }
            return n;
        }

        /// <summary>
        /// Keeps leaf overlays made on a single-shape emblem with it: a marked shape is grouped with them and the emblem mark
        /// moves to the group (as for its granite inside); a built panel's outline keeps them loose, tagged with its panel id
        /// (ForTag), so the panel stays as the Panels tools built it. Inside a group they already are in the emblem. Returns the
        /// new group, or null when the emblem's top shape did not change.
        /// </summary>
        private static Shape KeepOverlays(Shape emblem, List<Shape> overlays)
        {
            if (overlays.Count == 0 || ToolKit.IsGroup(emblem)) return null;
            try
            {
                Shape parent = null;
                try { parent = emblem.ParentGroup; } catch { }
                if (parent != null) return null;   // a part inside a group (a made part of a compounded piece): already in it
                var id = Emblems.BuiltPanelId(emblem);
                if (id != null) { foreach (var o in overlays) ToolKit.SetTag(o, ForTag, id); return null; }
                var mark = ToolKit.GetTag(emblem, Emblems.Tag);
                if (!Emblems.IsEmblemValue(mark)) return null;
                var grp = LinesGeometry.Range(new[] { emblem }.Concat(overlays)).Group();
                ToolKit.SetTag(grp, Emblems.Tag, mark);
                ToolKit.SetTag(emblem, Emblems.Tag, null);
                ToolKit.SetTag(grp, Pieces.PieceTag, "0");
                try { var nm = emblem.Name; if (!string.IsNullOrWhiteSpace(nm)) grp.Name = nm; } catch { }
                return grp;
            }
            catch (Exception ex) { Log.Write("tools: emblem leaf overlays not kept with the emblem: " + ex.Message); return null; }
        }

        // ------------------------------------------------------------------ one paint for a compounded piece

        /// <summary>
        /// The paint of a compounded piece's top emblem at Compound (plan 9.6, owner Q9-4 and revision 4: one paint for the
        /// piece): the paint its lines show (a filled panel: its rings'), or null when it has none or a mix.
        /// </summary>
        internal static PaintColor TopPaint(IEnumerable<Shape> topMember)
        {
            string name = null;
            foreach (var s in topMember ?? Enumerable.Empty<Shape>())
            {
                var n = PaintName(s);
                if (n == null) return null;
                if (n.Length == 0) continue;
                if (name == null) name = n;
                else if (!name.Equals(n, StringComparison.OrdinalIgnoreCase)) return null;
            }
            return name == null ? null : FillsPaints.Find(name);
        }

        /// <summary>
        /// Paints a compounded piece: its made parts take the paint (or No paint for null) and DeepCarveEmblemPaint is
        /// written; the hidden originals keep their own paint (owner Q10-1, 2026-12-08: Uncompound offers both). Call
        /// inside one undo step. Returns the parts changed.
        /// </summary>
        internal static int PaintSet(Shape set, PaintColor p)
        {
            int n = p == null ? NoPaint(set) : PaintLines(set, p);
            ToolKit.SetTag(set, Emblems.PaintTag, p?.Name);
            return n;
        }

        /// <summary>Paints one emblem, built panel piece or compounded piece, or takes the paint off (null).</summary>
        internal static int Paint(Shape top, PaintColor p) => Paint(top, p, out _);

        /// <summary>As <see cref="Paint(Shape, PaintColor)"/>; <paramref name="newTop"/> is the emblem's top shape after it
        /// (a single shape grouped with its leaf overlays: the new group; review, 2026-12-09).</summary>
        internal static int Paint(Shape top, PaintColor p, out Shape newTop)
        {
            newTop = top;
            if (Emblems.IsSet(top)) return PaintSet(top, p);
            return p == null ? NoPaint(top) : PaintLines(top, p, out newTop);
        }

        // ------------------------------------------------------------------ proof info bar (plan 9.7)

        /// <summary>"Emblem finish: Jet Black, polished" for each granite and finish inside emblems (and granite frost panel
        /// pieces) in these shapes, each once. Hidden originals are not read. Never throws.</summary>
        internal static List<string> FinishLines(IEnumerable<Shape> shapes)
        {
            var list = new List<string>();
            foreach (var s in shapes ?? Enumerable.Empty<Shape>())
            {
                IEnumerable<Shape> leaves;
                try { leaves = ToolKit.Leaves(s).ToList(); } catch { continue; }
                foreach (var leaf in leaves)
                {
                    try
                    {
                        if (!OwnGranite(leaf)) continue;
                        var tag = FillsGranite.ReadTag(leaf);
                        if (tag?.Name == null || !(tag.FinishValue is GraniteFinish f)) continue;
                        var line = "Emblem finish: " + tag.Name + ", " + FillsFinish.Words(f).ToLowerInvariant();
                        if (!list.Contains(line, StringComparer.OrdinalIgnoreCase)) list.Add(line);
                    }
                    catch { }
                }
            }
            return list;
        }

        // ------------------------------------------------------------------ plot page (plan 9.7)

        /// <summary>Temporary tag on a plot page copy: its weld key read before the granite tags were cleared.</summary>
        public const string PlotKeyTag = "DeepCarvePlotKey";

        /// <summary>
        /// On a plot page copy, before PlotDraw.ClearGranite: a line-painted shape (paint still shown) or a granite frost
        /// panel piece gets its weld key as a temporary tag (EmblemRules.PlotKey), so Optimise welds it as it did before it
        /// was painted or given granite. Other shapes get no tag (today's key). Never throws.
        /// </summary>
        internal static void MarkPlotKey(Shape s)
        {
            try
            {
                string line = LinePaintOf(s) != null && !ToolKit.IsText(s) ? ToolKit.GetTag(s, LinePaintTag) : null;
                string granite = line == null && PanelsModel.PieceOf(s) == "panel" && OwnGranite(s) ? ToolKit.GetTag(s, FillsGranite.TagName) : null;
                if (line == null && granite == null) return;
                var key = EmblemRules.PlotKey(line, granite, null);
                if (key != null) ToolKit.SetTag(s, PlotKeyTag, key);
            }
            catch { }
        }

        // ------------------------------------------------------------------ the finish inside

        /// <summary>The "Emblem granite" shape (or a filled panel's frost piece) of an emblem, or null.</summary>
        internal static Shape GraniteOf(Shape top)
        {
            if (top == null) return null;
            if (PanelsModel.PieceOf(top) == "panel") return top;
            if (Role(top) == RoleGranite) return top;
            foreach (var leaf in ToolKit.Leaves(top))
                if (Role(leaf) == RoleGranite) return leaf;
            return null;
        }

        /// <summary>Every granite shape of a compounded piece's made parts (the cut granite parts), or of one emblem.</summary>
        internal static List<Shape> GranitesOf(Shape top)
        {
            var list = new List<Shape>();
            if (top == null) return list;
            if (PanelsModel.PieceOf(top) == "panel" || Role(top) == RoleGranite) { list.Add(top); return list; }
            foreach (var leaf in ToolKit.Leaves(top)) if (Role(leaf) == RoleGranite) list.Add(leaf);
            return list;
        }

        /// <summary>The "Emblem granite" shape kept loose behind an outline-only built panel (ForTag), or null.</summary>
        internal static Shape LooseGraniteFor(Shape panelOutline)
        {
            var id = Emblems.BuiltPanelId(panelOutline);
            if (id == null) return null;
            try
            {
                foreach (Shape s in panelOutline.Layer.Shapes)
                    if (ToolKit.GetTag(s, ForTag) == id && Role(s) == RoleGranite) return s;
            }
            catch { }
            return null;
        }

        /// <summary>The finishes a granite has a picture for, in the finish picker's order (Lettering and White never).</summary>
        internal static List<GraniteFinish> FinishesFor(Granite g)
        {
            var list = new List<GraniteFinish>();
            if (g == null) return list;
            foreach (var f in FillsFinish.Picker)
            {
                try { if (FillsGranite.PictureFor(g, f, 1, 2) != null || FillsGranite.PictureFor(g, f, 2, 1) != null) list.Add(f); } catch { }
            }
            return list;
        }

        /// <summary>The granite of the stone under an emblem (50% rule, EmblemStone), or null.</summary>
        internal static Granite StoneGranite(Shape stone) => stone == null ? null : FillsLibrary.Find(FillsGranite.ReadTag(stone)?.Key);

        /// <summary>What <see cref="SetFinish"/> did, for the message.</summary>
        internal sealed class FinishResult
        {
            public int Done, NoStone, NoPicture, Removed, Locked, SetNone;
            public string Missing;
        }

        /// <summary>
        /// Puts the finish inside on each emblem (plan 9.4; owner, revision 4: the granite is always the stone's, only the
        /// finish is picked), or takes it off (<paramref name="finish"/> null: "No granite inside"). An emblem that has
        /// none gets an "Emblem granite" shape at its back (its silhouette, fill only); a single shape is grouped with it
        /// and the emblem mark moves to the group. A filled panel's frost piece takes it straight on. A compounded piece:
        /// its granite parts are refilled. <paramref name="refit"/> rebuilds the shape from the emblem's outline first.
        /// Call inside one undo step. Returns the emblems' new top shapes in <paramref name="tops"/> (a grouped emblem).
        /// </summary>
        internal static FinishResult SetFinish(IList<List<Shape>> members, GraniteFinish? finish, bool refit, List<Shape> tops)
        {
            var r = new FinishResult();
            Page page = null;
            try { page = members.SelectMany(m => m).First().Page; } catch { }
            var stones = EmblemStone.Stones(page);
            foreach (var m in members)
            {
                if (m.Any(ToolKit.IsLockedOrLayer)) { r.Locked++; continue; }
                var top = MainShape(m);
                if (finish == null)
                {
                    r.Removed += RemoveGranite(m, tops);
                    continue;
                }
                var sil = Emblems.Silhouette(m);
                if (sil == null) { r.NoStone++; continue; }
                var stone = EmblemStone.Under(sil, stones);
                var g = StoneGranite(stone);
                if (g == null) { r.NoStone++; continue; }
                // review, 2026-12-09: asked before anything is made or regrouped, so a finish the stone's granite has no
                // picture for leaves the drawing exactly as it was (no empty "Emblem granite" shape, no new group)
                if (!FinishesFor(g).Contains(finish.Value)) { r.NoPicture++; r.Missing = FillsFinish.Words(finish.Value); continue; }

                var targets = new List<Shape>();
                foreach (var s in m) targets.AddRange(GranitesOf(s));
                var loose = LooseGraniteFor(top);
                if (loose != null) targets.Add(loose);
                if (targets.Count == 0 || refit)
                {
                    // a compounded piece gets no new granite shape: it would be put round the piece, not inside it
                    if (targets.Count == 0 && m.Count == 1 && Emblems.IsSet(m[0])) { r.SetNone++; continue; }
                    if (targets.Count == 0)
                    {
                        var made = MakeGraniteShape(m, sil, tops);
                        if (made == null) { r.NoPicture++; continue; }
                        targets.Add(made);
                    }
                    else foreach (var t in targets) if (Role(t) == RoleGranite && !InSet(t)) Refit(t, sil);
                }
                bool any = false;
                foreach (var t in targets)
                {
                    var f = finish.Value;
                    if (PutGranite(t, g, f)) any = true;
                    else r.Missing = FillsFinish.Words(f);
                }
                if (any) r.Done++; else r.NoPicture++;
            }
            if (r.Done > 0 && page != null) { try { FillsGranite.MarkDoc(page.Parent.Parent); } catch { } }
            return r;
        }

        /// <summary>Matches each emblem's granite to the stone under it, keeping its finish ("Match the stone", plan 9.4).
        /// Returns how many changed. Call inside one undo step.</summary>
        internal static int MatchStone(IList<List<Shape>> members)
        {
            int n = 0;
            Page page = null;
            try { page = members.SelectMany(m => m).First().Page; } catch { }
            var stones = EmblemStone.Stones(page);
            foreach (var m in members)
            {
                var sil = Emblems.Silhouette(m);
                var g = sil == null ? null : StoneGranite(EmblemStone.Under(sil, stones));
                if (g == null) continue;
                var targets = new List<Shape>();
                foreach (var s in m) targets.AddRange(GranitesOf(s));
                var loose = LooseGraniteFor(MainShape(m));
                if (loose != null) targets.Add(loose);
                foreach (var t in targets)
                {
                    var tag = FillsGranite.ReadTag(t);
                    var f = tag?.FinishValue ?? GraniteFinish.Polish;
                    if (tag?.Key == g.Key) continue;
                    if (PutGranite(t, g, f)) n++;
                }
            }
            return n;
        }

        /// <summary>
        /// After a granite click changed stone pieces (FillsActions.Apply, plan 9.4 "the stone's granite is changed"): every
        /// granite shape that follows its stone (<see cref="OwnGranite"/>) on this page whose stone now shows another granite
        /// takes it, keeping its own finish (fresh tiles). The hidden originals of compounded pieces are left alone (they are
        /// never changed; the window offers Match the stone after Uncompound). Returns how many changed. Never throws.
        /// </summary>
        internal static int FollowStones(Page page)
        {
            int n = 0;
            try
            {
                var stones = EmblemStone.Stones(page);
                if (stones.Count == 0) return 0;
                foreach (var s in FillsGranite.Parts(FillsGranite.PageShapes(page)))
                {
                    if (!OwnGranite(s) || InOriginals(s)) continue;
                    var tag = FillsGranite.ReadTag(s);
                    Curve c = LinesGeometry.PathOf(s);
                    if (c == null) continue;
                    var g = StoneGranite(EmblemStone.Under(c, stones));
                    if (g == null || tag?.Key == g.Key) continue;
                    if (PutGranite(s, g, tag?.FinishValue ?? GraniteFinish.Polish)) n++;
                }
            }
            catch (Exception ex) { Log.Write("tools: emblem granite not matched to its stone: " + ex.Message); }
            if (n > 0) Log.Write("tools: emblem granite: " + n + " followed their stone");
            return n;
        }

        /// <summary>True when the granite tag's granite differs from the stone's (the window's "Match the stone").</summary>
        internal static bool Mismatch(Shape graniteShape, Granite stoneGranite)
        {
            if (graniteShape == null || stoneGranite == null) return false;
            var key = FillsGranite.ReadTag(graniteShape)?.Key;
            return key != null && key != stoneGranite.Key;
        }

        /// <summary>True when the granite shape's box differs from the emblem outline's by more than 1% (the "Refit" link).</summary>
        internal static bool NeedsRefit(Shape graniteShape, Curve sil)
        {
            if (graniteShape == null || sil == null || Role(graniteShape) != RoleGranite) return false;
            try
            {
                var b = EmblemClip.BoxOf(sil);
                if (b == null) return false;
                graniteShape.GetBoundingBox(out double x, out double y, out double w, out double h);
                double bw = b.Value.R - b.Value.L, bh = b.Value.T - b.Value.B;
                double tol = Math.Max(0.01, 0.01 * Math.Max(bw, bh));
                return Math.Abs(x - b.Value.L) > tol || Math.Abs(y - b.Value.B) > tol || Math.Abs(w - bw) > tol || Math.Abs(h - bh) > tol;
            }
            catch { return false; }
        }

        private static bool InSet(Shape s)
        {
            try
            {
                for (var p = s.ParentGroup; p != null; p = p.ParentGroup) if (Emblems.IsSet(p)) return true;
            }
            catch { }
            return false;
        }

        private static bool InOriginals(Shape s)
        {
            try
            {
                for (var p = s.ParentGroup; p != null; p = p.ParentGroup) if (Emblems.IsOriginal(p)) return true;
            }
            catch { }
            return false;
        }

        // the member's main shape: the built panel's frost piece or outline, else the first shape
        private static Shape MainShape(List<Shape> m)
        {
            var p = m.FirstOrDefault(s => { var t = PanelsModel.PieceOf(s); return t == "panel" || t == "outline"; });
            return p ?? m.FirstOrDefault();
        }

        /// <summary>Puts the granite on one shape in one finish and writes its tag (FillsGranite.Put + WriteTag). The old
        /// tile placement is kept when the granite and finish stay. False when the granite has no picture for it.</summary>
        internal static bool PutGranite(Shape s, Granite g, GraniteFinish f)
        {
            var old = FillsGranite.ReadTag(s);
            var keep = old != null && old.Key == g.Key && old.FinishValue == f ? old.Tile : null;
            var tag = new GraniteTag { Key = g.Key, Name = g.Name, Finish = f.ToString(), K = FillsFinish.K(f) };
            if (!FillsGranite.Put(s, g, f, tag, keep)) return false;
            FillsGranite.WriteTag(s, tag);
            return true;
        }

        /// <summary>The emblem's outline into an existing "Emblem granite" shape (Refit, plan 9.4 step 6).</summary>
        private static void Refit(Shape graniteShape, Curve sil)
        {
            try { graniteShape.Curve.CopyAssign(sil); }
            catch (Exception ex) { Log.Write("tools: emblem granite not refitted: " + ex.Message); }
        }

        /// <summary>
        /// A new "Emblem granite" shape for one emblem (plan 9.4 steps 1-3): the outline as a fill-only curve on the emblem's
        /// layer, tagged role "granite", left off plot pages, never a granite piece, at the back of the emblem. A group
        /// emblem: the shape and the group are grouped again and the mark moves to the new group. A single shape: grouped
        /// with it the same way. A built panel's outline: kept loose just behind it (ForTag), so the panel's own tags and
        /// structure stay as the Panels tools need them (owner Q2). Null when it can't be made.
        /// </summary>
        private static Shape MakeGraniteShape(List<Shape> m, Curve sil, List<Shape> tops)
        {
            var main = MainShape(m);
            Shape g = null;
            try
            {
                g = main.Layer.CreateCurve(sil);
                try { g.Outline.SetNoOutline(); } catch { }
                try { g.Name = GraniteName; } catch { }
                ToolKit.SetTag(g, Emblems.RoleTag, RoleGranite);
                ToolKit.SetTag(g, PlotDraw.Tag, "omit");
                ToolKit.SetTag(g, Pieces.PieceTag, "0");
                var panelId = Emblems.BuiltPanelId(main);
                if (panelId != null)
                {
                    // an outline-only built panel stays as the Panels tools built it (owner Q2, 2026-12-08)
                    ToolKit.SetTag(g, ForTag, panelId);
                    var back = m.OrderBy(Z).Last();
                    g.OrderBackOf(back);
                    return g;
                }
                // one emblem = one top shape (a marked shape or group): grouped with its granite, the mark on the group
                var top = m[0];
                var mark = ToolKit.GetTag(top, Emblems.Tag);
                g.OrderBackOf(top);
                var grp = LinesGeometry.Range(new[] { g, top }).Group();
                ToolKit.SetTag(grp, Emblems.Tag, mark ?? Emblems.MarkedValue);
                ToolKit.SetTag(top, Emblems.Tag, null);
                ToolKit.SetTag(grp, Pieces.PieceTag, "0");   // a granite inside never makes the emblem a granite piece
                try { var nm = top.Name; if (!string.IsNullOrWhiteSpace(nm)) grp.Name = nm; } catch { }
                tops?.Add(grp);
                return g;
            }
            catch (Exception ex)
            {
                Log.Write("tools: emblem granite not made: " + ex.Message);
                try { if (g != null && LinesGeometry.Alive(g)) g.Delete(); } catch { }
                return null;
            }
        }

        /// <summary>"No granite inside": deletes the emblem's granite shapes (a filled panel's frost piece goes back to its
        /// Steeled shade instead). A group left holding only the emblem is taken apart again and the mark goes back on it.</summary>
        private static int RemoveGranite(List<Shape> m, List<Shape> tops)
        {
            int n = 0;
            var loose = LooseGraniteFor(MainShape(m));
            if (loose != null) { try { loose.Delete(); n++; } catch { } }
            foreach (var s in m)
            {
                // review, 2026-12-09: a compounded piece's made parts are counted in its DeepCarveEmblemParts tag, so it is
                // written again after its granite parts go (else Uncompound would ask "was it edited?" every time)
                if (Emblems.IsSet(s))
                {
                    int before = n;
                    n += RemoveGraniteParts(s);
                    if (n > before) { try { ToolKit.SetTag(s, Emblems.PartsTag, EmblemCompound.PartsCounts(s)); } catch { } }
                    continue;
                }
                foreach (var t in GranitesOf(s))
                {
                    try
                    {
                        if (PanelsModel.PieceOf(t) == "panel")
                        {
                            FillsGranite.GrayTo(t, FillsFinish.K(GraniteFinish.Frost));
                            FillsGranite.WriteTag(t, null);
                            n++;
                            continue;
                        }
                        Shape parent = null;
                        try { parent = t.ParentGroup; } catch { }
                        t.Delete();
                        n++;
                        // the group made for the granite: only the emblem is left in it
                        if (parent != null && SameShape(parent, s))
                        {
                            int left = 0;
                            try { left = parent.Shapes.Count; } catch { }
                            if (left == 1)
                            {
                                var mark = ToolKit.GetTag(parent, Emblems.Tag);
                                var only = parent.Shapes[1];
                                parent.Ungroup();
                                if (mark != null) ToolKit.SetTag(only, Emblems.Tag, mark);
                                tops?.Add(only);
                            }
                        }
                    }
                    catch (Exception ex) { Log.Write("tools: emblem granite not taken off: " + ex.Message); }
                }
            }
            return n;
        }

        // a compounded piece's granite parts (never its hidden originals: ToolKit.Leaves skips them)
        private static int RemoveGraniteParts(Shape set)
        {
            int n = 0;
            foreach (var t in GranitesOf(set))
            {
                try { t.Delete(); n++; }
                catch (Exception ex) { Log.Write("tools: emblem granite not taken off: " + ex.Message); }
            }
            return n;
        }

        /// <summary>A stone piece's words for the window: its type ("Die", "First base"), else its name.</summary>
        internal static string StoneName(Shape stone)
        {
            if (stone == null) return null;
            try { var r = PieceRoles.Get(stone); if (r != null) return r.Name; } catch { }
            try { var n = stone.Name; if (!string.IsNullOrWhiteSpace(n)) return n.Trim(); } catch { }
            return null;
        }

        private static bool SameShape(Shape a, Shape b)
        {
            try { return a.StaticID == b.StaticID; } catch { return false; }
        }

        private static int Z(Shape s)
        {
            try { return s.ZOrder; } catch { return 0; }
        }

        // ------------------------------------------------------------------ the window's read

        /// <summary>What the DeepCarve window's Emblem tab shows about paint and the finish inside (plan 9.9 / 11.6).</summary>
        internal sealed class Look
        {
            public string paint;          // the one paint, "" none, null Mixed
            public string granite;        // the stone's granite name, null when no stone under it
            public string stone;          // the stone's piece name ("Die"), may be null
            public string finish;         // the finish inside (enum name), "" none, null Mixed
            public string[] finishes;     // the finishes the stone's granite has a picture for (enum names)
            public bool refit, mismatch, isSet, noStone;
            public string shows;          // the granite the emblem shows when it is not the stone's
            public string paintFrom;      // a compounded piece: "Gold (from the rose)" is said at Compound; here the paint only
        }

        /// <summary>Reads paint and finish inside for the selected emblems (a few shapes; reads only, never throws).</summary>
        internal static Look Read(IList<List<Shape>> members, IList<Shape> sets)
        {
            var look = new Look { isSet = sets != null && sets.Count > 0 };
            try
            {
                var tops = members.SelectMany(m => m).Concat(sets ?? new List<Shape>()).ToList();
                string paint = null; bool first = true;
                foreach (var s in sets ?? new List<Shape>())
                {
                    var tagged = ToolKit.GetTag(s, Emblems.PaintTag) ?? "";
                    var shown = PaintName(s);
                    var p = shown != null && shown.Equals(tagged, StringComparison.OrdinalIgnoreCase) ? tagged : shown;
                    if (first) { paint = p; first = false; } else if (!string.Equals(paint, p, StringComparison.OrdinalIgnoreCase)) paint = null;
                }
                foreach (var m in members)
                {
                    string p = "";
                    foreach (var s in m)
                    {
                        var n = PaintName(s);
                        if (n == null) { p = null; break; }
                        if (n.Length > 0) { if (p.Length == 0) p = n; else if (!p.Equals(n, StringComparison.OrdinalIgnoreCase)) { p = null; break; } }
                    }
                    if (first) { paint = p; first = false; } else if (!string.Equals(paint, p, StringComparison.OrdinalIgnoreCase)) paint = null;
                }
                look.paint = first ? "" : paint;

                Page page = null;
                try { page = tops.First().Page; } catch { }
                var stones = EmblemStone.Stones(page);
                var all = members.ToList();
                foreach (var s in sets ?? new List<Shape>()) all.Add(new List<Shape> { s });
                string finish = null; bool firstF = true;
                Granite stoneG = null; bool sameStone = true;
                foreach (var m in all)
                {
                    var sil = Emblems.Silhouette(m, null, false);
                    // review, 2026-12-09: an emblem that is only lettering has no outline here (lettering left out), so
                    // its stone is read from its middle instead of saying "no stone"
                    var stone = sil == null ? EmblemStone.UnderMiddle(m, stones) : EmblemStone.Under(sil, stones);
                    var g = StoneGranite(stone);
                    if (g == null) { look.noStone = true; sameStone = false; }
                    else if (stoneG == null) { stoneG = g; look.stone = StoneName(stone); }
                    else if (stoneG.Key != g.Key) sameStone = false;
                    var targets = new List<Shape>();
                    foreach (var s in m) targets.AddRange(GranitesOf(s));
                    var loose = LooseGraniteFor(MainShape(m));
                    if (loose != null) targets.Add(loose);
                    string f = "";
                    foreach (var t in targets)
                    {
                        var tag = FillsGranite.ReadTag(t);
                        var tf = FillsGranite.IsGranite(tag) && tag.Key != null ? tag.FinishValue?.ToString() ?? "" : "";
                        if (f.Length == 0) f = tf;
                        if (g != null && Mismatch(t, g)) { look.mismatch = true; look.shows = tag?.Name; }
                        if (sil != null && !InSet(t) && NeedsRefit(t, sil)) look.refit = true;
                    }
                    if (firstF) { finish = f; firstF = false; } else if (finish != f) finish = null;
                }
                look.finish = firstF ? "" : finish;
                if (stoneG != null && sameStone && !look.noStone)
                {
                    look.granite = stoneG.Name;
                    look.finishes = FinishesFor(stoneG).Select(f => f.ToString()).ToArray();
                }
                else if (stoneG != null && !look.noStone) look.granite = null;
            }
            catch (Exception ex) { Log.Write("window: emblem paint and finish not read: " + ex.Message); }
            return look;
        }
    }
}
