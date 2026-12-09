using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    /// <summary>One read of the selection: the shapes, their plain facts and the view they give. Never kept across messages.</summary>
    internal sealed class WindowSelection
    {
        public bool HasDoc;
        public int Count;
        public ShapeRange Range;
        public readonly List<Shape> Shapes = new List<Shape>();
        public readonly List<ShapeFacts> Facts = new List<ShapeFacts>();
        public string Kind = WindowKinds.NoDoc;
        public bool Locked;
        // filled while the view is built, so the patch and the stale guard need not read them again
        public List<int> Ids;          // the shapes' ids (SelectionKey), null until read
        public string Where;           // "drawing#page" of the key
        public bool CapsRead;          // MinCap below is the smallest letter height of every text in the selection
        public double? MinCap;
    }

    /// <summary>
    /// The only part of the DeepCarve window that reads the drawing for the page (build plan 3.2, WindowRead). Turns the
    /// selection into plain facts, classifies it (WindowKinds) and builds the "view" and the slow "patch" for the page.
    /// Reads in inches (ToolKit.Look). Runs on CorelDRAW's thread, from the window's timer, never inside a CorelDRAW event.
    /// </summary>
    internal static partial class WindowRead
    {
        // ------------------------------------------------------------------ the cheap first pass

        /// <summary>The selection now, classified. Above 200 shapes no facts and no tags are read ("many").</summary>
        public static WindowSelection Read()
        {
            var sel = new WindowSelection();
            var app = ToolKit.App;
            Document doc = null;
            try { doc = app?.ActiveDocument; } catch { }
            if (doc == null) { sel.Kind = WindowKinds.NoDoc; return sel; }
            sel.HasDoc = true;
            try { sel.Range = doc.SelectionRange; sel.Count = sel.Range?.Count ?? 0; } catch { sel.Count = 0; }
            _factsLeft = FactsBudget;
            if (sel.Count > 0 && sel.Count <= WindowKinds.ManyAt)
            {
                foreach (Shape s in sel.Range)
                {
                    sel.Shapes.Add(s);
                    var f = Facts(s);
                    sel.Facts.Add(f);
                    if (f.Locked) sel.Locked = true;
                }
            }
            sel.Kind = WindowKinds.Classify(true, sel.Count, sel.Facts);
            return sel;
        }

        /// <summary>
        /// Facts calls one Read may make in all (the selected shapes and the parts of selected groups). Each reads several
        /// tags; a group of nested groups (traced art) could otherwise mean thousands of reads on every click. When it runs
        /// out, the groups not looked at yet count as "mixed".
        /// </summary>
        internal const int FactsBudget = 400;
        private static int _factsLeft = FactsBudget;

        /// <summary>
        /// The same budget caps every other per-shape read of a view or patch (pieces in a group, texts, lines, raised
        /// letters' parts): past it the rest is not read and the values show as "Mixed", or as this gray word.
        /// </summary>
        internal const string TooManyWords = "Too many to check";

        /// <summary>One shape as facts (type, piece, panel, lettering, group contents, locked, letters).</summary>
        internal static ShapeFacts Facts(Shape s, int depth = 0)
        {
            _factsLeft--;
            var f = new ShapeFacts { Type = TypeOf(s) };
            f.Locked = ToolKit.IsLockedOrLayer(s);
            // emblem plan 5.2 (round 4, 2026-12-09): a selected emblem, compounded piece or loose made part shows the Emblem
            // part. Only the selected shapes themselves (depth 0), and only when they sit straight on a layer: a shape picked
            // inside a group with Ctrl+click is not an emblem by itself.
            if (depth == 0)
            {
                var em = ToolKit.GetTag(s, Emblems.Tag);
                if (!string.IsNullOrEmpty(em) && Emblems.IsTopLevel(s))
                {
                    f.EmblemPiece = Emblems.IsSetValue(em) || Emblems.IsOriginalValue(em);
                    f.EmblemLoose = !f.EmblemPiece && Emblems.IsPartValue(em);   // review 2026-12-09: a loose part is not a piece
                    f.Emblem = f.EmblemPiece || f.EmblemLoose || Emblems.IsEmblemValue(em);
                }
            }
            if (f.Type == "group")
            {
                f.Holds = GroupHolds(s, depth);
                return f;
            }
            if (f.Type == "bitmap" || f.Type == "ole" || f.Type == "powerclip" || f.Type == "other") return f;
            bool panelPiece = false;
            try { panelPiece = PanelsModel.IsPiece(s); } catch { }
            f.Panel = panelPiece;
            // the piece marks read by the one rule (PieceKinds); the window's own unmarked rule (piece type, stone part) follows
            var mark = ToolKit.GetTag(s, Pieces.PieceTag);
            bool marked = PieceKinds.IsMarked(mark);
            bool notPiece = PieceKinds.IsNotPiece(mark);
            if (!notPiece && f.Type != "text")
            {
                if (marked) f.Piece = true;
                else if (!panelPiece)
                {
                    try { if (PieceRoles.Tagged(s) != null) f.Piece = true; } catch { }
                    if (!f.Piece) { try { f.Piece = FillsGranite.IsStonePart(s); } catch { } }
                }
            }
            if (f.Type == "text")
            {
                try { f.Letters = LetteringCount.CountWords(TextGeometry.Words(s)); } catch { }
            }
            else if (!f.Piece && !f.Panel)
            {
                try { f.Lettering = LetteringRoles.TaggedRole(s) != null || PanelsModel.IsLetteringType(EngravingTypes.Of(s)); } catch { }
            }
            return f;
        }

        private static string TypeOf(Shape s)
        {
            try
            {
                try { var pc = s.PowerClip; if (pc != null && pc.Shapes.Count > 0) return "powerclip"; } catch { }
                switch (s.Type)
                {
                    case cdrShapeType.cdrTextShape: return "text";
                    case cdrShapeType.cdrGroupShape: return "group";
                    case cdrShapeType.cdrBitmapShape: return "bitmap";
                    case cdrShapeType.cdrOLEObjectShape: return "ole";
                    case cdrShapeType.cdrCurveShape: return "curve";
                    case cdrShapeType.cdrRectangleShape: return "rect";
                    case cdrShapeType.cdrEllipseShape: return "ellipse";
                    case cdrShapeType.cdrPolygonShape: case cdrShapeType.cdrPerfectShape: return "polygon";
                    default: return "other";
                }
            }
            catch { return "other"; }
        }

        // "piece" when every part of the group is a piece; "lines" when every part is a plain shape; else "mixed"
        private static string GroupHolds(Shape g, int depth)
        {
            if (depth > 1) return "mixed";   // the selected group and the groups in it; deeper ones are not read
            bool allPiece = true, allLines = true;
            int n = 0;
            try
            {
                foreach (Shape c in g.Shapes)
                {
                    if (++n > 60) return allPiece ? "piece" : allLines ? "lines" : "mixed";
                    if (_factsLeft <= 0) return "mixed";
                    var p = WindowKinds.Part(Facts(c, depth + 1));
                    if (p != WindowKinds.Piece) allPiece = false;
                    if (p != WindowKinds.Lines) allLines = false;
                    if (!allPiece && !allLines) return "mixed";
                }
            }
            catch { return "mixed"; }
            if (n == 0) return "lines";
            return allPiece ? "piece" : allLines ? "lines" : "mixed";
        }

        // ------------------------------------------------------------------ the view

        /// <summary>The "view" message for a selection (the page keeps its own open tab per kind).</summary>
        public static JObject View(WindowSelection sel, long seq)
        {
            var kind = sel.Kind;
            if (!sel.HasDoc) return WindowMessages.View(seq, kind, "Open or start a drawing.", false, null, null, null);
            return ToolKit.Look(d =>
            {
                WindowSize size = null;
                object data = null;
                if (sel.Count > 0) size = Size(sel, kind == WindowKinds.Panel);
                switch (kind)
                {
                    case WindowKinds.None: data = PageData(d); break;
                    case WindowKinds.Piece: data = PieceData(sel, size); break;
                    case WindowKinds.Text: data = TextData(sel); break;
                    case WindowKinds.Panel: data = PanelData(sel); break;
                    case WindowKinds.Lines: data = LinesData(sel); break;
                    case WindowKinds.Mixed: data = new { parts = WindowKinds.MixedParts(sel.Facts) }; break;
                    case WindowKinds.Emblem: data = new { count = sel.Count }; break;   // the Emblem tab reads view.emblem
                    case WindowKinds.Many: data = new { count = sel.Count }; break;
                }
                var foot = WindowKinds.Foot(kind, sel.Count, sel.Facts);
                var view = WindowMessages.View(seq, kind, foot, sel.Locked, sel.Locked ? "Locked layer" : null, size, data);
                view["selKey"] = SelectionKey(sel, d);
                view["selCount"] = sel.Count;   // review 2026-12-09: the Emblem tab of any part says "Select fewer shapes" above EmblemReadMax
                var emblem = EmblemWords(sel);
                if (emblem != null)
                {
                    var eo = JObject.FromObject(emblem);
                    // round 5 (plan 9.9 / 11.6, 2026-12-09): paint, the stone's granite and the finish inside
                    var look = EmblemLook(sel);
                    if (look != null) eo["look"] = JObject.FromObject(look);
                    view["emblem"] = eo;
                }
                return view;
            });
        }

        /// <summary>Above this many selected shapes the window shows no Emblems block (two or three tag reads a shape).</summary>
        internal const int EmblemReadMax = 60;

        /// <summary>
        /// The Emblem tab of the window (emblem plan 5.2; round 2, 2026-12-09, a block under the tabs; round 4, 2026-12-09,
        /// the Emblem tab of the Emblem and Panel parts, and still under the tabs of the other parts): how many emblems (a built panel counts once, owner Q2) and compounded pieces are selected. Null when none.
        /// Reads only the selected top-level shapes' tags (no page walk, no geometry); whether they touch is Compound's check.
        /// </summary>
        internal static EmblemRules.WindowWords EmblemWords(WindowSelection sel)
        {
            if (sel == null || sel.Shapes.Count == 0 || sel.Shapes.Count > EmblemReadMax) return null;
            var rows = new List<Emblems.Row>();
            int sets = 0, painted = 0;
            for (int i = 0; i < sel.Shapes.Count; i++)
            {
                var s = sel.Shapes[i];
                if (!Emblems.IsTopLevel(s)) continue;
                var mark = ToolKit.GetTag(s, Emblems.Tag);
                // a made part left loose by CorelDRAW's own Ungroup offers Uncompound too (it finds its hidden originals)
                if (Emblems.IsSetValue(mark) || Emblems.IsOriginalValue(mark) || Emblems.IsPartValue(mark))
                {
                    sets++;
                    // the paint choice is shown only for a piece with a paint of its own (round 5; review, 2026-12-09)
                    if (Emblems.IsSetValue(mark) && !string.IsNullOrEmpty(ToolKit.GetTag(s, Emblems.PaintTag))) painted++;
                    continue;
                }
                rows.Add(new Emblems.Row(i, mark, Emblems.BuiltPanelId(s)));
            }
            return EmblemRules.Window(Emblems.Group(rows).Count, sets, painted);
        }

        /// <summary>Above this many selected shapes the Emblem tab shows no paint and finish (each emblem's outline is read).</summary>
        internal const int EmblemLookMax = 12;

        /// <summary>
        /// The Emblem tab's paint and finish inside (emblem plan 9.9 and 11.6; round 5, 2026-12-09): the one paint (or Mixed),
        /// the granite of the stone under the emblems (owner Q10-5: the stone it is 50% or more on), their finish inside,
        /// and whether Refit or Match the stone is needed. Null for a big selection or no emblem. Reads only.
        /// </summary>
        internal static EmblemColours.Look EmblemLook(WindowSelection sel)
        {
            if (sel == null || sel.Shapes.Count == 0 || sel.Shapes.Count > EmblemLookMax) return null;
            try
            {
                var members = Emblems.Members(sel.Range);
                var sets = sel.Shapes.Where(s => Emblems.IsTopLevel(s) && Emblems.IsSet(s)).ToList();
                if (members.Count == 0 && sets.Count == 0) return null;
                return EmblemColours.Read(members, sets);
            }
            catch (Exception ex) { Log.Write("window: emblem look not read: " + ex.Message); return null; }
        }

        /// <summary>What is selected, as a key (WindowContract.SelectionKey): the drawing and the shapes' ids.</summary>
        internal static string SelectionKey(WindowSelection sel, Document d)
        {
            var ids = new List<int>();
            foreach (var s in sel.Shapes) { try { ids.Add(s.StaticID); } catch { ids.Add(0); } }
            if (sel.Shapes.Count == 0 && sel.Count > 0) ids.Add(-sel.Count);   // "many": no shapes read
            string doc = null;
            try { doc = d.Index.ToString(CultureInfo.InvariantCulture) + ":" + (d.FullFileName ?? d.Title ?? ""); } catch { }
            int page = 0;
            try { page = d.ActivePage.Index; } catch { }
            sel.Ids = ids;
            sel.Where = doc + "#" + page.ToString(CultureInfo.InvariantCulture);
            return WindowContract.SelectionKey(sel.Kind, sel.Where, ids);
        }

        /// <summary>
        /// <see cref="ShapesKey()"/> for a selection whose view was just built: the same key from the ids already read
        /// (above 200 shapes, or before a view, the selection is read again).
        /// </summary>
        internal static string ShapesKey(WindowSelection sel)
        {
            if (sel?.Ids == null || sel.Count > WindowKinds.ManyAt || sel.Shapes.Count != sel.Count) return ShapesKey();
            return WindowContract.SelectionKey("", sel.Where, sel.Ids);
        }

        /// <summary>
        /// The shapes selected right now, as a key: the drawing, the page and the shapes' ids (over 200 shapes: the first and
        /// last 25 and the count). Cheap (no tags), so the bridge reads it again before every change: an edit typed for a
        /// view is refused when the live selection is not that view's (WindowSeqBook.StaleLive).
        /// </summary>
        internal static string ShapesKey()
        {
            try
            {
                var d = ToolKit.App?.ActiveDocument;
                if (d == null) return "nodoc";
                var r = d.SelectionRange;
                int n = r?.Count ?? 0;
                var ids = new List<int>();
                for (int i = 1; i <= n; i++)
                {
                    if (n > WindowKinds.ManyAt && i > 25 && i <= n - 25) { if (i == 26) { ids.Add(-n); i = n - 25; } continue; }
                    try { ids.Add(r[i].StaticID); } catch { ids.Add(0); }
                }
                string doc = null;
                try { doc = d.Index.ToString(CultureInfo.InvariantCulture) + ":" + (d.FullFileName ?? d.Title ?? ""); } catch { }
                int page = 0;
                try { page = d.ActivePage.Index; } catch { }
                return WindowContract.SelectionKey("", doc + "#" + page.ToString(CultureInfo.InvariantCulture), ids);
            }
            catch { return null; }
        }

        /// <summary>
        /// True when any selected shape is locked or on a locked layer. Cheap (no tags); reads every selected shape, also
        /// above 200 shapes, where Read collects no facts (each layer is asked once).
        /// </summary>
        internal static bool SelectionLocked()
        {
            try
            {
                var r = ToolKit.App?.ActiveDocument?.SelectionRange;
                if (r == null) return false;
                var layers = new Dictionary<string, bool>();
                foreach (Shape s in r)
                {
                    if (ToolKit.IsLocked(s)) return true;
                    try
                    {
                        var l = s.Layer;
                        if (l == null) continue;
                        string k = null;
                        try { k = l.Page.Index.ToString(CultureInfo.InvariantCulture) + ":" + l.Name; } catch { }
                        if (k != null && layers.TryGetValue(k, out var editable)) { if (!editable) return true; continue; }
                        bool e = l.Editable;
                        if (k != null) layers[k] = e;
                        if (!e) return true;
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        /// <summary>The Size and position block: the selection's box, X and Y at the anchor (a panel: its middle).</summary>
        private static WindowSize Size(WindowSelection sel, bool panel)
        {
            var size = new WindowSize { fromMiddle = panel, anchor = panel ? 4 : WindowMemory.Anchor };
            try
            {
                sel.Range.GetBoundingBox(out double x, out double y, out double w, out double h, false);
                var a = WindowUnits.AnchorOf(size.anchor, x, y, w, h);
                size.w = w; size.h = h; size.x = a.X; size.y = a.Y;
            }
            catch { }
            try { if (sel.Count == 1) size.rot = sel.Shapes.Count == 1 ? sel.Shapes[0].RotationAngle : (double?)null; } catch { }
            return size;
        }

        /// <summary>The value all of them share, else null ("Mixed" on the page).</summary>
        private static T? Same<T>(IEnumerable<T?> values, Func<T, T, bool> eq = null) where T : struct
        {
            T? first = null;
            bool any = false;
            foreach (var v in values)
            {
                if (v == null) return null;
                if (!any) { first = v; any = true; continue; }
                if (eq != null ? !eq(first.Value, v.Value) : !first.Value.Equals(v.Value)) return null;
            }
            return first;
        }

        private static string SameText(IEnumerable<string> values, string mixed = "mixed")
        {
            string first = null;
            bool any = false;
            foreach (var v in values)
            {
                if (!any) { first = v; any = true; continue; }
                if (!string.Equals(first, v, StringComparison.OrdinalIgnoreCase)) return mixed;
            }
            return first;
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 0.0005;

        // ------------------------------------------------------------------ the slow second pass

        /// <summary>The "patch" for the view now: the slow checks, only for the open tab. Null when there is nothing slow.</summary>
        public static JObject Patch(WindowSelection sel, string tab, long seq)
        {
            if (!sel.HasDoc) return null;
            var kind = sel.Kind;
            tab = WindowKinds.TabFor(kind, tab);
            object data = null;
            try
            {
                data = ToolKit.Look(d =>
                {
                    switch (kind)
                    {
                        case WindowKinds.None:
                            if (tab == "page") return (object)new { grey = WindowPageCache.Gray(d) };
                            return null;
                        case WindowKinds.Text: return TextPatch(sel, tab, d);
                        case WindowKinds.Panel: return tab == "panel" ? PanelPatch(sel) : null;
                        case WindowKinds.Lines: return tab == "stroke" ? LinesPatch(sel) : null;
                        default: return null;
                    }
                });
            }
            catch (Exception ex) { Log.Write("window: slow check failed: " + ex.Message); }
            return data == null ? null : WindowMessages.Patch(seq, kind, data);
        }

        private static object TextPatch(WindowSelection sel, string tab, Document d)
        {
            if (tab == "font" || tab == "cut")
            {
                // the letter heights the view just read, when it read them all; else read here (a newer selection)
                double? cap = sel.CapsRead ? sel.MinCap : null;
                string cut = null;
                var key = sel.CapsRead ? null : TextGeometry.KeyChar();
                int left = FactsBudget;
                foreach (var s in sel.Shapes)
                {
                    if (!sel.CapsRead && left > 0)
                    {
                        try
                        {
                            foreach (var t in ToolKit.Leaves(s).Where(ToolKit.IsText))
                            {
                                if (--left < 0) break;
                                var c = TextGeometry.EstimateCap(t, key);
                                if (c != null && (cap == null || c < cap)) cap = c;
                            }
                        }
                        catch { }
                    }
                    try { cut = cut ?? EngravingTypes.Of(s); } catch { }
                }
                if (left < 0) return new { cutMin = new { word = TooManyWords, cls = WindowStatus.Off, title = (string)null, min = (double?)null, label = (string)null } };
                double min = LetteringCheck.CutMinimum(cut, out var label);
                var word = WindowStatus.Smallest(cap, min);
                return new { cutMin = word == null ? null : new { word.word, word.cls, title = WindowContract.SmallestTitle(EngravingTypes.Current(cut), min), min = WindowUnits.Json(min), label } };
            }
            if (tab == "role")
            {
                var problems = LetteringCheck.Check(sel.Range);
                var check = WindowStatus.Of(problems.Count == 0 ? "Fine" : "Problems");
                var page = WindowPageCache.For(d.ActivePage);
                int limit = (int)Math.Round(ToolSettings.Number(LetteringCheck.FontMixKey, 3));
                var fonts = WindowStatus.Families(page.Families, limit);
                var limits = new Dictionary<string, double>();
                for (int i = 0; i < WindowCounts.Roles.Length; i++) limits[WindowCounts.Roles[i]] = ToolSettings.Number(WindowCounts.LimitKeys[i], 0);
                var counts = WindowCounts.Summarize(page.RoleLetters, limits);
                return new
                {
                    check = new { check.word, check.cls, problems = problems.Take(5).ToList() },
                    fontMix = new { fonts.word, fonts.cls, families = page.Families, limit },
                    counts = WindowContract.CountsForPage(counts),
                };
            }
            return null;
        }

        private static object PanelPatch(WindowSelection sel)
        {
            var problems = PanelsCheck.Check(sel.Range);
            var word = WindowStatus.Of(problems.Count == 0 ? "Fine" : problems.Any(p => p.Crowded) ? "Crowded" : "Roomy");
            object fill = null;
            var panel = PanelShape(sel);
            if (panel != null)
            {
                try
                {
                    var u = PanelsModel.UnitOf(panel, PanelsModel.UnitsNear(panel));
                    if (u != null && u.Contents.Count > 0 && u.Box.W > 0.01 && u.Box.H > 0.01)
                    {
                        var c = u.ContentBox;
                        fill = WindowContract.FillWords(c.W / u.Box.W * 100, c.H / u.Box.H * 100);
                    }
                }
                catch { }
            }
            return new { proportions = new { word.word, word.cls, fill, message = problems.FirstOrDefault()?.Message } };
        }

        private static object LinesPatch(WindowSelection sel)
        {
            int open = 0, left = FactsBudget;
            foreach (var s in sel.Shapes)
            {
                try
                {
                    var r = ToolKit.App.CreateShapeRange();
                    r.Add(s);
                    foreach (var leaf in LinesGeometry.Leaves(r))
                    {
                        if (--left < 0) break;
                        open += LinesGeometry.OpenPaths(leaf).Count;
                    }
                }
                catch { }
                if (left < 0) break;
            }
            // past the read budget: not all were looked at, so neither "Closed" nor a count is sure
            if (left < 0) return new { openCount = open, open = new { word = TooManyWords, cls = WindowStatus.Off, count = open } };
            var w = WindowStatus.OpenLines(open);
            return new { openCount = open, open = new { w.word, w.cls, count = open } };
        }

        private static ShapeRange Also(this ShapeRange r, Action<ShapeRange> a) { a(r); return r; }
    }
}
