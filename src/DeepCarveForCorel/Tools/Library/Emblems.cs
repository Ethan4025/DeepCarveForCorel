using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The emblem mark (docs\Emblem-Editor-Plan.md, sections 2.1, 8 and 11; round 1, 2026-12-09): which shapes count as
    /// emblems, so a later round can compound them. The mark is a tag saved in the .cdr (<see cref="ToolKit.SetTag"/>);
    /// marking never changes how the drawing looks.
    ///
    /// Tags (keep in step with the list in ToolKit.cs):
    ///   "DeepCarveEmblem"        "1" = a marked emblem (a top-level shape or group); "set" = a compounded piece;
    ///                            "original" = the hidden originals inside a compounded piece; "part" = a line Compound made.
    ///   "DeepCarveEmblemRole"    on a made or helper shape: "detail", "outer", "granite" or "leaf".
    ///   "DeepCarveEmblemSet"     on a set group: its id (Guid "N").
    ///   "DeepCarveEmblemOrder"   on a set group: where each original came from (layer and anchor, bottom to top).
    ///   "DeepCarveEmblemParts"   on a set group: the node counts of the made parts, ";"-separated.
    ///   "DeepCarveEmblemPaint"   on a set group: the piece's one paint name (empty = no paint).
    ///   "DeepCarveEmblemAnchor"  on a neighbour shape: "&lt;set id&gt;:&lt;n&gt;".
    ///   "DeepCarveEmblemVersion" on a set group: "1".
    /// Only "DeepCarveEmblem" = "1" is written in round 1 (Mark as emblem, Import Monu-Cad); the others are for the later
    /// rounds and are listed here so the names are fixed once.
    ///
    /// What counts as one emblem (<see cref="Members"/>):
    ///   - each top-level shape or group marked "1" is one emblem;
    ///   - a panel built by the Panels tools counts as an emblem WITHOUT a mark and stays a panel (owner Q2, 2026-12-08):
    ///     all the top-level shapes that share its DeepCarvePanelId (frost panel, rings, cutting outline) are one emblem.
    /// </summary>
    internal static class Emblems
    {
        public const string Tag = "DeepCarveEmblem";
        public const string RoleTag = "DeepCarveEmblemRole";
        public const string SetIdTag = "DeepCarveEmblemSet";
        public const string OrderTag = "DeepCarveEmblemOrder";
        public const string PartsTag = "DeepCarveEmblemParts";
        public const string PaintTag = "DeepCarveEmblemPaint";
        public const string AnchorTag = "DeepCarveEmblemAnchor";
        public const string VersionTag = "DeepCarveEmblemVersion";
        /// <summary>On the hidden originals group: which originals were hidden before Compound (EmblemRules.WriteHidden).</summary>
        public const string HiddenTag = "DeepCarveEmblemHidden";

        /// <summary>The values of <see cref="Tag"/>.</summary>
        public const string MarkedValue = "1", SetValue = "set", OriginalValue = "original", PartValue = "part";

        // ------------------------------------------------------------------ the tag's values (pure)

        /// <summary>"1": a marked emblem. Null or anything else: not.</summary>
        public static bool IsEmblemValue(string v) => v == MarkedValue;
        /// <summary>"set": a compounded piece.</summary>
        public static bool IsSetValue(string v) => v == SetValue;
        /// <summary>"original": the hidden originals inside a compounded piece.</summary>
        public static bool IsOriginalValue(string v) => v == OriginalValue;
        /// <summary>"part": a line Compound made.</summary>
        public static bool IsPartValue(string v) => v == PartValue;

        // ------------------------------------------------------------------ the tag on shapes

        private static string Value(Shape s) => s == null ? null : ToolKit.GetTag(s, Tag);

        /// <summary>The panel id of a piece the Panels tools built (frost panel, ring or cutting outline), or null.
        /// A shape only marked as a panel by hand (panel kind, no DeepCarvePanel tag) is not a built panel.</summary>
        public static string BuiltPanelId(Shape s)
        {
            if (s == null) return null;
            if (string.IsNullOrEmpty(PanelsModel.PieceOf(s))) return null;
            var id = ToolKit.GetTag(s, PanelUnit.IdTag);
            return string.IsNullOrEmpty(id) ? null : id;
        }

        /// <summary>The built panel a shape belongs to for emblems: a piece's own panel id, or the panel an "Emblem granite"
        /// shape sits behind (EmblemColours.ForTag, round 5, 2026-12-09), so a panel and its finish inside stay one emblem.</summary>
        internal static string PanelOf(Shape s)
        {
            var id = BuiltPanelId(s);
            if (id != null || s == null) return id;
            var f = ToolKit.GetTag(s, EmblemColours.ForTag);
            return string.IsNullOrEmpty(f) ? null : f;
        }

        /// <summary>True for a piece of a panel the Panels tools built: it counts as an emblem without a mark (owner Q2).</summary>
        public static bool IsBuiltPanel(Shape s) => BuiltPanelId(s) != null;

        /// <summary>A marked emblem, or a piece of a built panel (owner Q2, 2026-12-08).</summary>
        public static bool IsEmblem(Shape s) => IsEmblemValue(Value(s)) || IsBuiltPanel(s);
        /// <summary>A compounded piece (the group Compound makes).</summary>
        public static bool IsSet(Shape s) => IsSetValue(Value(s));
        /// <summary>The hidden originals inside a compounded piece. ToolKit.Leaves does not walk into it.</summary>
        public static bool IsOriginal(Shape s) => IsOriginalValue(Value(s));
        /// <summary>A line Compound made.</summary>
        public static bool IsPart(Shape s) => IsPartValue(Value(s));

        // ------------------------------------------------------------------ what counts as one emblem

        /// <summary>One row of <see cref="Group"/>: a top-level shape's position, its emblem tag and its built-panel id.</summary>
        internal struct Row
        {
            public int Id;
            public string Mark;
            public string PanelId;
            public Row(int id, string mark, string panelId) { Id = id; Mark = mark; PanelId = panelId; }
        }

        /// <summary>
        /// The grouping rule of <see cref="Members"/>, without CorelDRAW: every row with a built-panel id joins the member of
        /// that id (the first row of the id decides where the member goes in the list); every other row marked "1" is a
        /// member on its own; anything else (no mark, "set", "original", "part", an unknown value) is not a member. A built
        /// panel's piece that also carries "1" is still part of its panel, never a second member.
        /// </summary>
        internal static List<List<int>> Group(IEnumerable<Row> rows)
        {
            var list = new List<List<int>>();
            var byPanel = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            foreach (var r in rows ?? Enumerable.Empty<Row>())
            {
                if (!string.IsNullOrEmpty(r.PanelId))
                {
                    if (!byPanel.TryGetValue(r.PanelId, out var m)) { m = new List<int>(); byPanel[r.PanelId] = m; list.Add(m); }
                    if (!m.Contains(r.Id)) m.Add(r.Id);
                    continue;
                }
                if (IsEmblemValue(r.Mark)) list.Add(new List<int> { r.Id });
            }
            return list;
        }

        /// <summary>
        /// The emblems among the selected top-level shapes, each as the list of its shapes. A built panel brings all its
        /// top-level pieces on the page (the ones that share its DeepCarvePanelId), also those that were not selected, so
        /// a panel is always taken whole. Compounded pieces are not members here (only Uncompound takes them). Reads only.
        /// </summary>
        public static List<List<Shape>> Members(ShapeRange range)
        {
            var shapes = new List<Shape>();
            if (range != null) foreach (Shape s in range) shapes.Add(s);
            // the rest of each selected built panel, from the same page (top level, usable layers)
            var ids = new HashSet<string>(shapes.Select(PanelOf).Where(x => x != null), StringComparer.Ordinal);
            if (ids.Count > 0)
            {
                var have = new HashSet<int>();
                foreach (var s in shapes) { try { have.Add(s.StaticID); } catch { } }
                Page page = null;
                try { page = shapes.First(x => PanelOf(x) != null).Page; } catch { }
                if (page != null)
                {
                    foreach (var s in PanelsModel.PageShapes(page))
                    {
                        // top-level pieces only (review, 2026-12-09): PageShapes also walks into groups, and a panel's
                        // pieces inside a group (later, inside a compounded piece's hidden originals) are not members
                        if (!IsTopLevel(s)) continue;
                        var id = PanelOf(s);
                        if (id == null || !ids.Contains(id)) continue;
                        int sid = -1;
                        try { sid = s.StaticID; } catch { }
                        if (sid < 0 || !have.Add(sid)) continue;
                        shapes.Add(s);
                    }
                }
            }
            var rows = shapes.Select((s, i) => new Row(i, Value(s), PanelOf(s)));
            return Group(rows).Select(m => m.Select(i => shapes[i]).ToList()).ToList();
        }

        // ------------------------------------------------------------------ marking

        /// <summary>Why a shape can't be marked (or unmarked), in plain words; null when it can.</summary>
        internal const string GraniteWords = "A granite piece can't be an emblem. Leave it out of the selection.";
        internal const string LockedWords = "is locked (or on a locked layer). Unlock it, or leave it out of the selection.";
        internal const string InGroupWords = "is inside a group, and a shape inside a group can't be marked by itself. Select the whole group.";
        internal const string MarkLayerWords ="is on one of DeepCarve's own mark layers (joint lines, check marks or the proof info bar). Leave it out of the selection.";

        /// <summary>A shape that sits straight on a layer (not inside any group). False when it can't be read.</summary>
        internal static bool IsTopLevel(Shape s)
        {
            if (s == null) return false;
            try { return s.ParentGroup == null; } catch { return false; }
        }

        /// <summary>
        /// A granite piece that can't be an emblem: a Shape Builder part or stone preview, a shape marked "granite piece" by
        /// hand, or a shape that itself carries DeepCarve's granite tag. A group is NOT refused only because a granite-filled
        /// part covers half of it (PieceKinds' inserted-vase rule; review, 2026-12-09): an emblem may have a granite
        /// background or centre. A shape marked "not a piece" is never refused here.
        /// </summary>
        internal static bool IsGranitePiece(Shape s)
        {
            var kind = PieceKinds.KindOf(s);
            if (kind == PieceKind.NotPiece || kind == PieceKind.Other) return false;
            if (kind == PieceKind.Builder || kind == PieceKind.Marked || kind == null) return true;
            return PieceKinds.HasGranite(s);
        }

        /// <summary>
        /// Plain words for an emblem with no closed outer line (owner Q8, 2026-12-08: open-line emblems are refused with a
        /// message, as there is no outline to cut the lines under it along). <paramref name="name"/> may be empty.
        /// </summary>
        internal static string OpenWords(string name)
        {
            var who = string.IsNullOrWhiteSpace(name) ? "This shape" : "\"" + name.Trim() + "\"";
            return who + " has no closed outer line, so DeepCarve can't tell where it covers other emblems. Close its outline first, then mark it.";
        }

        /// <summary>What one leaf adds to the closed-outline test.</summary>
        internal enum LeafLine { Closed, Open, None }

        /// <summary>
        /// The open-line rule, without CorelDRAW (owner Q8): a shape or group can be an emblem when at least one of its parts
        /// has a closed outline (a closed curve, a rectangle, an ellipse, a polygon or lettering). Only open lines, or
        /// nothing with a line at all, is refused.
        /// </summary>
        internal static bool HasClosedOutline(IEnumerable<LeafLine> leaves) => leaves != null && leaves.Any(l => l == LeafLine.Closed);

        /// <summary>Whether one leaf (not a group) has a closed outline. Never throws.</summary>
        internal static LeafLine LineOf(Shape leaf)
        {
            try
            {
                switch (leaf.Type)
                {
                    case cdrShapeType.cdrTextShape:
                    case cdrShapeType.cdrRectangleShape:
                    case cdrShapeType.cdrEllipseShape:
                    case cdrShapeType.cdrPolygonShape:
                        return LeafLine.Closed;
                    case cdrShapeType.cdrBitmapShape:
                        return LeafLine.None;
                }
            }
            catch { return LeafLine.None; }
            Curve c = null;
            try { c = LinesGeometry.IsCurve(leaf) ? leaf.Curve : leaf.DisplayCurve; } catch { }
            if (c == null) return LeafLine.None;
            try
            {
                int n = c.SubPaths.Count;
                if (n == 0) return LeafLine.None;
                for (int i = 1; i <= n; i++) if (c.SubPaths[i].Closed) return LeafLine.Closed;
                return LeafLine.Open;
            }
            catch { return LeafLine.None; }
        }

        /// <summary>True when the shape (or a part of the group) has a closed outline (owner Q8). Stops at the first one.</summary>
        internal static bool HasClosedOutline(Shape s) => HasClosedOutline(ToolKit.Leaves(s).Select(LineOf));

        // ------------------------------------------------------------------ the area an emblem covers (round 3)

        /// <summary>
        /// The area one emblem covers, as one curve with no holes (plan 3 step 6 and 11.4; round 3, 2026-12-09): from every
        /// part, its closed outlines only (open lines can't hold an area), then only their outsides
        /// (<see cref="LinesGeometry.OuterOutline"/>, so an emblem's holes do not let lower lines show through), joined with
        /// a WeldEx union, and the outside of that again. Lettering is read through a copy in curves, which is deleted
        /// (EngravingOutline.TextAsCurve). A part CorelDRAW can't join is left out and named in <paramref name="problems"/>
        /// when given. Null when nothing closed is left: the caller refuses (owner Q8, 2026-12-08). Reads only.
        /// </summary>
        internal static Curve Silhouette(IEnumerable<Shape> member, List<string> problems = null, bool textToo = true)
        {
            Curve all = null;
            foreach (var s in member ?? Enumerable.Empty<Shape>())
                foreach (var leaf in ToolKit.Leaves(s))
                {
                    Curve c = null;
                    // textToo false (the window reads it on every click, round 5): lettering is left out, as reading it
                    // takes a copy in curves, and reading must never change the drawing
                    if (!textToo && ToolKit.IsText(leaf)) continue;
                    // review, 2026-12-09: the emblem's own granite inside and its gold leaf overlays are made from this
                    // outline, so they are never read into it (else Refit could only grow the granite, never fit it)
                    var role = ToolKit.GetTag(leaf, RoleTag);
                    if (role == EmblemColours.RoleGranite || role == EmblemColours.RoleLeaf) continue;
                    try { c = ToolKit.IsText(leaf) ? EngravingOutline.TextAsCurve(leaf) : LinesGeometry.PathOf(leaf); }
                    catch { }
                    if (c == null) continue;
                    Curve outside;
                    try { outside = LinesGeometry.OuterOutline(c); }
                    catch (Exception ex) { Log.Write("tools: emblem outline: a part not read: " + ex.Message); continue; }
                    if (EmblemClip.Empty(outside)) continue;
                    if (all == null) { all = outside; continue; }
                    var joined = EmblemClip.Weld(all, outside, cdrWeldMethod.cdrWeldMethodUnion);
                    if (joined == null)
                    {
                        problems?.Add(NameOrThis(s) + ": a part could not be joined into its outline, so the lines under that part may not be cut. Check the piece there.");
                        continue;
                    }
                    all = joined;
                }
            if (EmblemClip.Empty(all)) return null;
            try { return LinesGeometry.OuterOutline(all); } catch { return all; }
        }

        private static string NameOrThis(Shape s)
        {
            string n = "";
            try { n = s.Name; } catch { }
            return string.IsNullOrWhiteSpace(n) ? "One emblem" : "\"" + n.Trim() + "\"";
        }

        /// <summary>What <see cref="Mark"/> did, for the message.</summary>
        internal sealed class MarkResult
        {
            public int Changed;
            public int Already;
            public int Panels;
            public int Sets;
        }

        /// <summary>
        /// The first reason none of the selection may be marked (<paramref name="on"/>) or unmarked, or null. Refused:
        /// locked shapes, shapes on DeepCarve's mark layers, granite pieces, and (marking only) shapes with no closed outer
        /// line. Reads only; nothing is changed when this answers.
        /// </summary>
        internal static string Refusal(ShapeRange range, bool on)
        {
            if (range == null) return null;
            foreach (Shape s in range)
            {
                string name = "";
                try { name = s.Name; } catch { }
                var who = string.IsNullOrWhiteSpace(name) ? "A selected shape" : "\"" + name.Trim() + "\"";
                if (Pieces.IsJoint(s) || LinesGeometry.IsMark(s)) return who + " " + MarkLayerWords;
                if (ToolKit.IsLockedOrLayer(s)) return who + " " + LockedWords;
                // only top-level shapes and groups are emblems (review, 2026-12-09): a shape picked inside a group (Ctrl+click),
                // and so also one inside a compounded piece's hidden originals, is never marked or unmarked by itself
                if (!IsTopLevel(s)) return who + " " + InGroupWords;
                // a built panel counts already and a compounded piece is left alone: never refused, only reported
                if (IsBuiltPanel(s) || IsSet(s) || IsOriginal(s) || IsPart(s)) continue;
                if (!on) continue;
                if (IsGranitePiece(s)) return GraniteWords;
                if (IsEmblemValue(Value(s))) continue;
                if (!HasClosedOutline(s)) return OpenWords(name);
            }
            return null;
        }

        /// <summary>
        /// Puts the mark on (<paramref name="on"/>) or takes it off each selected top-level shape. Call inside one
        /// ToolKit.Run (one undo step), after <see cref="Refusal"/> said yes. A built panel is left as it is (it counts
        /// without a mark, owner Q2) and so is a compounded piece; both are counted for the message.
        /// </summary>
        internal static MarkResult Mark(ShapeRange range, bool on)
        {
            var res = new MarkResult();
            if (range == null) return res;
            foreach (Shape s in range)
            {
                if (IsBuiltPanel(s)) { res.Panels++; continue; }
                if (IsSet(s) || IsOriginal(s) || IsPart(s)) { res.Sets++; continue; }
                bool marked = IsEmblemValue(Value(s));
                if (marked == on) { res.Already++; continue; }
                ToolKit.SetTag(s, Tag, on ? MarkedValue : null);
                res.Changed++;
            }
            return res;
        }
    }
}
