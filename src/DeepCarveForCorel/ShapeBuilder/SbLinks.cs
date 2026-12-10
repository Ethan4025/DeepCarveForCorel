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
    /// <summary>
    /// The two-way link between the Shape Builder's engraving face pages and the stone on its main page
    /// (docs\ShapeBuilder_Bridge.md 3.9a). Every face that was imported has a PARTNER on the main page:
    ///   front   the part's front view (a "<part>.front" face, and the wing faces): the stone part itself;
    ///   end     the part's end view (the "<part>.right" face: the end view is the right end as seen from outside);
    ///   view    any other face (back, top, left end, edges, corners, additions), and a front or right end whose view is
    ///           not on the page (end view turned off, an old stone): a small labeled outline of the face, true scale,
    ///           in a row under the stone (tag "DeepCarveFaceView"; never a piece, never plotted).
    /// Since 2026-12-06 the face views and the end view show their face's granite in its finish, copied from the face
    /// page's outline (the fill only: no granite tag, piece "0", never plotted, never priced), and follow a granite click
    /// on that outline at the next link (tag "DeepCarveFaceDress" holds what they were filled from).
    /// The design is kept as ordinary shapes on BOTH sides ("linked copies", tag "DeepCarveFaceTwin" {stone, key, layer}),
    /// so every DeepCarve tool (letter counts, lettering styles, panels, finishes) still sees it and it is drawn and edited
    /// directly on either side. <see cref="Sync"/> copies the side that changed to the other one: a fingerprint of each
    /// side's design (shape ids, types, boxes, fills, outlines, text, node counts) is kept in the face page's mark
    /// ("sync": { f, m }); when only one side differs from it, that side is copied; when both do, the page the user just
    /// left wins (the face page when that is not known). It runs, one undo step "Link face designs" and only when
    /// something changed: when the user switches pages in a drawing with linked faces (<see cref="Start"/>), about a
    /// second after an edit on such a drawing (drawn, typed, moved, deleted, or a DeepCarve tool's work; never while the
    /// mouse button is down or text is being typed, never right after Ctrl+Z / Ctrl+Y), and from the Shape Builder (Link
    /// Drawing Now, importing faces, updating the stone with its face pages).
    /// What counts as design: on a face page every unlocked shape that did not come from the builder; on the main page
    /// the linked copies of that face, and new unlocked shapes that lie inside the partner (the smallest partner that holds
    /// them), never stone parts, granite pieces, joint lines, dimensions, the proof info bar or the face views.
    /// Symbols (Document.SymbolLibrary, ShapeRange.ConvertToSymbol, Layer.CreateSymbol) were looked at and not used: a
    /// symbol's shapes are only reachable in Edit Symbol mode, so DeepCarve's tools no longer see the lettering in it, and
    /// adding newly drawn shapes to a symbol needs SymbolDefinition.EnterEditMode, which is the kind of odd API use
    /// CorelDRAW 2026 has crashed on.
    /// </summary>
    internal static partial class SbLinks
    {
        public const string TwinTag = "DeepCarveFaceTwin";
        public const string ViewTag = "DeepCarveFaceView";
        public const string OutlineTag = "DeepCarveFaceOutline";
        /// <summary>On a drawing: "1" once it has linked face pages (the page-switch sync only looks at such drawings).</summary>
        public const string DocTag = "DeepCarveFaceLinks";
        /// <summary>On a face view or end view: the <see cref="DressKey"/> of the face page fill it shows.</summary>
        public const string DressTag = "DeepCarveFaceDress";
        private const double Tol = 0.05;
        private const float LabelPt = 18f;

        internal sealed class Link
        {
            public Page FacePage, MainPage;
            public JObject Mark, Spec;
            public string Stone, Key, Kind;   // Kind: front, end, view, or null (no partner on the main page)
            public Shape Partner;
            public double W, H, FX, FY, MX, MY;
            public double MOX, MOY;           // the main page's origin, in the same frame as FX/FY (the active page's)
            public double PL, PB, PR, PT;     // the partner's box (the main page area that belongs to this face)
        }

        // ------------------------------------------------------------------ marks

        /// <summary>A face page's mark (the <see cref="SbFaces.Tag"/> page property), or null. SbFaces reads it here too.</summary>
        internal static JObject Mark(Page p)
        {
            try
            {
                if (!p.Properties.Exists(SbFaces.Tag, 1)) return null;
                return JObject.Parse(Convert.ToString(p.Properties[SbFaces.Tag, 1]));
            }
            catch { return null; }
        }

        internal static void WriteMark(Page p, JObject mark)
        {
            try { p.Properties[SbFaces.Tag, 1] = mark.ToString(Formatting.None); }
            catch (Exception ex) { Log.Write("shape builder: face page mark not written: " + ex.Message); }
        }

        private static JObject Json(Shape s, string tag)
        {
            var t = ToolKit.GetTag(s, tag);
            if (string.IsNullOrEmpty(t) || !t.TrimStart().StartsWith("{")) return null;
            try { return JObject.Parse(t); } catch { return null; }
        }

        /// <summary>
        /// A number from a mark or the page's args (a JSON number, or text read with the invariant culture), else
        /// <paramref name="fallback"/> (missing, null or not a number). Shared by SbLinks (NaN) and SbFaces (0).
        /// </summary>
        internal static double JNum(JToken t, double fallback)
        {
            if (t == null || t.Type == JTokenType.Null) return fallback;
            if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) return (double)t;
            return double.TryParse(t.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
        }

        private static bool Pair(JToken t, out double x, out double y)
        {
            x = y = 0;
            if (!(t is JArray a) || a.Count < 2) return false;
            x = JNum(a[0], double.NaN); y = JNum(a[1], double.NaN);
            return !double.IsNaN(x) && !double.IsNaN(y) && Math.Abs(x) < 10000 && Math.Abs(y) < 10000;
        }

        // ------------------------------------------------------------------ finding the links

        /// <summary>Every linked face page of the drawing (of this stone, when given), with its partner on the main page.</summary>
        internal static List<Link> Links(Document d, string stone = null)
        {
            var links = new List<Link>();
            var plain = new List<Page>();   // the pages with no face page mark (where a stone can be)
            foreach (Page p in d.Pages)
            {
                var m = Mark(p);
                if (m == null) { plain.Add(p); continue; }
                if (!(m["link"] is JObject spec)) continue;
                var st = (string)m["stone"];
                if (string.IsNullOrEmpty(st) || (stone != null && st != stone)) continue;
                double w = JNum(m["w"], double.NaN), h = JNum(m["h"], double.NaN);
                double fx = 0, fy = 0;
                try { fx = p.LeftX; fy = p.BottomY; } catch { }
                if (double.IsNaN(w) || double.IsNaN(h)) { try { w = p.SizeWidth; h = p.SizeHeight; } catch { w = h = 0; } }
                links.Add(new Link { FacePage = p, Mark = m, Spec = spec, Stone = st, Key = (string)m["key"] ?? "", W = w, H = h, FX = fx, FY = fy });
            }
            // a face page made more than once for one face: the newest page is the linked one
            links = links.GroupBy(l => l.Stone + "|" + l.Key).Select(g => g.OrderByDescending(l => Index(l.FacePage)).First()).ToList();
            // each page's stone parts are read at most once in this pass (2026-12-07; before, every stone read every page
            // again to find its main page, and its main page once more for its parts). Never kept past this pass: every
            // look reads the drawing as it is now (Undo needs the fingerprints from before and after a link)
            var scan = new PageScan<Page, (Shape Shape, ShapesBuilder.PartTag Tag)>(plain, ShapesBuilder.Stones, x => x.Tag.Stone);
            foreach (var g in links.GroupBy(l => l.Stone))
            {
                int mi = scan.MainIndex(g.Key);
                if (mi < 0) continue;
                var main = plain[mi];
                var parts = StoneParts(scan.On(mi), g.Key);
                var views = ViewShapes(main, g.Key);
                foreach (var l in g) { l.MainPage = main; try { l.MOX = main.LeftX; l.MOY = main.BottomY; } catch { } Partner(l, parts, views); }
            }
            return links;
        }

        private static int Index(Page p) { try { return p.Index; } catch { return 0; } }

        /// <summary>The page the stone is on (not a face page): the first page holding one of its parts.</summary>
        internal static Page MainPage(Document d, string stone)
        {
            if (string.IsNullOrEmpty(stone)) return null;
            foreach (Page p in d.Pages)
            {
                if (Mark(p) != null) continue;
                try { if (ShapesBuilder.Stones(p).Any(x => x.Tag.Stone == stone)) return p; } catch { }
            }
            return null;
        }

        /// <summary>
        /// Each page's list read at most once, on first use (pure but for the reader; FaceLinksSelfTest). A page whose read
        /// fails counts as holding nothing, as before. One per <see cref="Links"/> pass, never kept longer.
        /// </summary>
        internal sealed class PageScan<TPage, TPart>
        {
            private readonly IList<TPage> _pages;
            private readonly Func<TPage, List<TPart>> _read;
            private readonly Func<TPart, string> _stoneOf;
            private readonly List<TPart>[] _done;
            /// <summary>How many pages were read (for the self-test).</summary>
            public int Reads;

            public PageScan(IList<TPage> pages, Func<TPage, List<TPart>> read, Func<TPart, string> stoneOf)
            {
                _pages = pages; _read = read; _stoneOf = stoneOf;
                _done = new List<TPart>[pages.Count];
            }

            public List<TPart> On(int i)
            {
                if (_done[i] == null)
                {
                    Reads++;
                    try { _done[i] = _read(_pages[i]) ?? new List<TPart>(); } catch { _done[i] = new List<TPart>(); }
                }
                return _done[i];
            }

            /// <summary>The first page holding a part of this stone, or -1.</summary>
            public int MainIndex(string stone)
            {
                if (string.IsNullOrEmpty(stone)) return -1;
                for (int i = 0; i < _pages.Count; i++) if (On(i).Any(x => _stoneOf(x) == stone)) return i;
                return -1;
            }
        }

        private static List<(Shape S, JObject T)> StoneParts(Page main, string stone)
        {
            List<(Shape Shape, ShapesBuilder.PartTag Tag)> all;
            try { all = ShapesBuilder.Stones(main); } catch { return new List<(Shape, JObject)>(); }
            return StoneParts(all, stone);
        }

        private static List<(Shape S, JObject T)> StoneParts(List<(Shape Shape, ShapesBuilder.PartTag Tag)> all, string stone)
        {
            var list = new List<(Shape, JObject)>();
            try
            {
                foreach (var (s, t) in all)
                {
                    if (t.Stone != stone) continue;
                    var raw = Json(s, SbDraw.Tag);
                    if (raw != null) list.Add((s, raw));
                }
            }
            catch { }
            return list;
        }

        private static List<(Shape S, JObject T)> ViewShapes(Page main, string stone)
        {
            var list = new List<(Shape, JObject)>();
            try
            {
                foreach (Shape s in main.Shapes.FindShapes())
                {
                    var t = Json(s, ViewTag);
                    if (t != null && (string)t["stone"] == stone) list.Add((s, t));
                }
            }
            catch { }
            return list;
        }

        // the face's partner: its part's front view or end view when the face is that view and the view is on the page,
        // else its labeled face view (null when there is none yet)
        private static void Partner(Link l, List<(Shape S, JObject T)> parts, List<(Shape S, JObject T)> views)
        {
            var want = (string)l.Spec["view"];
            var part = (string)l.Spec["part"];
            Shape found = null;
            if ((want == "front" || want == "end") && !string.IsNullOrEmpty(part))
            {
                bool end = want == "end";
                found = parts.Where(x => (string)x.T["partId"] == part && (((string)x.T["view"] == "end") == end) && ((string)x.T["part"] == SbDraw.EndViewRole) == end)
                    .Select(x => x.S).FirstOrDefault();
            }
            if (found != null)
            {
                l.Kind = want; l.Partner = found;
                Box(found, out l.PL, out l.PB, out l.PR, out l.PT);
                if (Pair(l.Spec["at"], out var ax, out var ay)) { l.MX = l.PL + ax; l.MY = l.PB + ay; }
                else { l.MX = (l.PL + l.PR) / 2 - l.W / 2; l.MY = (l.PB + l.PT) / 2 - l.H / 2; }
                return;
            }
            var v = views.FirstOrDefault(x => (string)x.T["key"] == l.Key && !((bool?)x.T["label"] ?? false));
            if (v.S == null) return;
            l.Kind = "view"; l.Partner = v.S;
            Box(v.S, out l.PL, out l.PB, out l.PR, out l.PT);
            if (Pair(v.T["at"], out var vx, out var vy)) { l.MX = l.PL + vx; l.MY = l.PB + vy; }
            else { l.MX = (l.PL + l.PR) / 2 - l.W / 2; l.MY = (l.PB + l.PT) / 2 - l.H / 2; }
        }

        // true when the face's front or end view is on the main page (no face view needed)
        private static bool HasOwnView(Link l, List<(Shape S, JObject T)> parts)
        {
            var want = (string)l.Spec["view"];
            var part = (string)l.Spec["part"];
            if (!(want == "front" || want == "end") || string.IsNullOrEmpty(part)) return false;
            bool end = want == "end";
            return parts.Any(x => (string)x.T["partId"] == part && (((string)x.T["view"] == "end") == end) && ((string)x.T["part"] == SbDraw.EndViewRole) == end);
        }

        private static void Box(Shape s, out double l, out double b, out double r, out double t)
        {
            s.GetBoundingBox(out var x, out var y, out var w, out var h);
            l = x; b = y; r = x + w; t = y + h;
        }

        // ------------------------------------------------------------------ what each side's design is

        private static bool Usable(Layer l)
        {
            try { return !l.Master && !l.IsSpecialLayer && l.Visible && l.Editable && !ShapesPreview.IsPreviewLayer(l) && l.Name != Pieces.JointLayerName && l.Name != DeepCarve.Corel.Proofs.ProofInfoBar.LayerName; }
            catch { return false; }
        }

        private static IEnumerable<Shape> TopShapes(Page p)
        {
            var list = new List<Shape>();
            foreach (Layer l in p.Layers)
            {
                if (!Usable(l)) continue;
                try { foreach (Shape s in l.Shapes) list.Add(s); } catch { }
            }
            return list;
        }

        private static bool Plain(Shape s)
        {
            try
            {
                if (s.Locked) return false;
                var t = s.Type;
                if (t == cdrShapeType.cdrGuidelineShape || t == cdrShapeType.cdrNoShape || t == cdrShapeType.cdrLinearDimensionShape || t == cdrShapeType.cdrConnectorShape) return false;
                return true;
            }
            catch { return false; }
        }

        /// <summary>The design on a face page: every unlocked shape that did not come from the builder.</summary>
        internal static List<Shape> FaceDesign(Link l)
            => TopShapes(l.FacePage).Where(s => Plain(s) && ToolKit.GetTag(s, SbFaces.Tag) == null && ToolKit.GetTag(s, ViewTag) == null).ToList();

        // never design on the main page: stone parts, pieces, joint lines, the proof info bar, face views
        // twin: the shape is a linked copy of a face's design. A granite-filled shape drawn on a face page is design there,
        // so its copy on the main page is too (before 2026-12-06 it was taken for a granite piece: never counted, never
        // replaced, and a new copy piled up on every link)
        private static bool NotDesign(Shape s, bool twin = false)
        {
            if (ToolKit.GetTag(s, SbDraw.Tag) != null || ToolKit.GetTag(s, ViewTag) != null || ToolKit.GetTag(s, Pieces.JointTag) != null || ToolKit.GetTag(s, Pieces.ProofInfoTag) != null) return true;
            // owner, 2026-12-08: a margin or chamfer band drawn over a stone part (SbDraw.DrawBands) is part of the stone
            if (ToolKit.GetTag(s, SbDraw.BandTag) != null) return true;
            var piece = ToolKit.GetTag(s, Pieces.PieceTag);
            if (piece == "1" || (piece != null && piece.TrimStart().StartsWith("{"))) return true;
            // a granite piece (not a panel, which is part of the design)
            if (!twin && ToolKit.GetTag(s, FillsGranite.TagName) != null && ToolKit.GetTag(s, PanelsBuilder.Tag) == null && ToolKit.GetTag(s, PanelUnit.IdTag) == null) return true;
            return false;
        }

        // shapes said in the log as lying across faces (once per CorelDRAW session, by StaticID and face)
        private static readonly HashSet<string> _acrossSaid = new HashSet<string>();

        /// <summary>The design of each linked face on its main page (only links with a partner), by link.</summary>
        internal static Dictionary<Link, List<Shape>> MainDesigns(List<Link> links)
        {
            var result = new Dictionary<Link, List<Shape>>();
            foreach (var l in links) if (l.Partner != null) result[l] = new List<Shape>();
            foreach (var g in links.Where(l => l.Partner != null).GroupBy(l => Index(l.MainPage)))
            {
                var here = g.ToList();
                foreach (var s in TopShapes(here[0].MainPage))
                {
                    if (!Plain(s)) continue;
                    var twin = Json(s, TwinTag);
                    if (NotDesign(s, twin != null)) continue;
                    double l0, b0, r0, t0;
                    try { Box(s, out l0, out b0, out r0, out t0); } catch { continue; }
                    var best = OwnerOf(l0, b0, r0, t0, twin == null ? null : (string)twin["stone"], twin == null ? null : (string)twin["key"],
                        twin != null, here, links, out var across, twin != null || Lettering(s, 0));
                    if (best == null) continue;
                    result[best].Add(s);
                    if (across != null && across.Count > 1)
                    {
                        string id = "?";
                        try { id = s.StaticID.ToString(CultureInfo.InvariantCulture); } catch { }
                        if (_acrossSaid.Add(id + "|" + KeyOf(best)))
                            Log.Write("shape builder: a shape lying across faces " + string.Join(", ", across.Select(x => x.Key)) + " on the stone is linked to " + best.Key + " (the face holding its middle)");
                    }
                }
            }
            return result;
        }

        // lettering or a panel (a text, a panel, or a group holding one): with linked copies, the only shapes that may lie
        // across faces and still be linked (review, 2026-12-09: a picture or a note already lying across the tablet and the
        // base, never linked before, is not suddenly copied to a face page after the update)
        private static bool Lettering(Shape s, int depth)
        {
            try
            {
                if (s.Type == cdrShapeType.cdrTextShape) return true;
                if (ToolKit.GetTag(s, PanelsBuilder.Tag) != null || ToolKit.GetTag(s, PanelUnit.IdTag) != null) return true;
                if (s.Type != cdrShapeType.cdrGroupShape || depth >= 3) return false;
                foreach (Shape c in s.Shapes) if (Lettering(c, depth + 1)) return true;
            }
            catch { }
            return false;
        }

        private static bool Touches(Link l, double l0, double b0, double r0, double t0)
            => l0 <= l.PR + Tol && r0 >= l.PL - Tol && b0 <= l.PT + Tol && t0 >= l.PB - Tol;

        private static bool Holds(Link l, double l0, double b0, double r0, double t0)
            => !(l0 < l.PL - Tol || r0 > l.PR + Tol || b0 < l.PB - Tol || t0 > l.PT + Tol);

        /// <summary>
        /// Which face a shape on the stone's page belongs to, or null: not linked (pure; FaceLinksSelfTest). l0..t0: its box;
        /// twinStone / twinKey: its linked-copy tag (isTwin false: none); here: the links whose partner is on this page; all:
        /// every link of the drawing. A linked copy counts for its own face while it still touches that face's partner.
        /// Owner, 2026-12-09 ("it is only linking one at a time"): a linked copy pasted or moved onto another face's partner
        /// (lettering copied from the Front onto the Right End or the Base on the stone) now belongs to that face, as a new
        /// shape there (before, it was never linked to any face, and only the Front stayed linked). A copy that lies on no
        /// face stays unlinked, as before. across, span: see <see cref="PickFace"/>. When the copy's own face also goes face
        /// page to stone in the same pass (it changed there, or was rebuilt), the move is undone in the plan: see
        /// <see cref="Settle"/>.
        /// </summary>
        internal static Link OwnerOf(double l0, double b0, double r0, double t0, string twinStone, string twinKey, bool isTwin, List<Link> here, List<Link> all, out List<Link> across, bool span = true)
        {
            across = null;
            if (isTwin)
            {
                var owner = here.FirstOrDefault(l => l.Stone == twinStone && l.Key == twinKey);
                if (owner != null && Touches(owner, l0, b0, r0, t0)) return owner;
                if (owner == null)
                {
                    // its face is linked on another page: not this page's
                    if (all.Any(l => l.Stone == twinStone && l.Key == twinKey)) return null;
                    // a copy of a face of this stone whose face page is gone (deleted): it stays on the stone, unlinked
                    // (never handed to another face of the stone)
                    if (here.Any(l => l.Stone == twinStone)) return null;
                }
                // its own face's partner no longer holds it (copied or moved onto another face): taken as a new shape
            }
            return PickFace(l0, b0, r0, t0, here, out across, span);
        }

        /// <summary>
        /// The face a new shape on the stone's page goes to, or null (pure; FaceLinksSelfTest). The partner that holds it;
        /// when several do (a part's front, wing faces: one partner), the face whose own frame holds its middle, then the
        /// smallest partner, then the smallest face, then the front face. Owner, 2026-12-09: a shape lying across two faces
        /// (a panel or a lettering group over the tablet's front and the base) went to no face; now it goes to the face whose
        /// partner holds its middle, else the one it overlaps most, and across lists every face it touches. Not when it is
        /// mostly off the stone's faces (a note beside the stone) or covers a whole face (a frame round the stone), and only
        /// when span: lettering, a panel or a linked copy (any other shape across faces, a picture, stays unlinked as before).
        /// </summary>
        internal static Link PickFace(double l0, double b0, double r0, double t0, List<Link> here, out List<Link> across, bool span = true)
        {
            across = null;
            double cx = (l0 + r0) / 2, cy = (b0 + t0) / 2;
            var best = Rank(here.Where(l => Holds(l, l0, b0, r0, t0)), cx, cy).FirstOrDefault();
            if (best != null || !span) return best;
            // a line has no area: measured as a thin strip
            const double thin = 1e-3;
            double sl = l0, sr = r0, sb = b0, st = t0;
            if (sr - sl < thin) { sl = cx - thin / 2; sr = cx + thin / 2; }
            if (st - sb < thin) { sb = cy - thin / 2; st = cy + thin / 2; }
            double Over(Link l) => Math.Max(0, Math.Min(sr, l.PR) - Math.Max(sl, l.PL)) * Math.Max(0, Math.Min(st, l.PT) - Math.Max(sb, l.PB));
            var touched = here.Where(l => Over(l) > 0).ToList();
            if (touched.Count == 0) return null;
            if (here.Any(l => l.PL >= l0 - Tol && l.PR <= r0 + Tol && l.PB >= b0 - Tol && l.PT <= t0 + Tol)) return null;
            double area = (sr - sl) * (st - sb);
            if (touched.Sum(Over) / area < 0.5) return null;
            across = touched;
            return Rank(touched.Where(l => cx >= l.PL - Tol && cx <= l.PR + Tol && cy >= l.PB - Tol && cy <= l.PT + Tol), cx, cy).FirstOrDefault()
                ?? touched.OrderByDescending(Over).First();
        }

        private static IEnumerable<Link> Rank(IEnumerable<Link> faces, double cx, double cy)
            => faces
                .OrderBy(l => cx >= l.MX - Tol && cx <= l.MX + l.W + Tol && cy >= l.MY - Tol && cy <= l.MY + l.H + Tol ? 0 : 1)
                .ThenBy(l => Math.Round((l.PR - l.PL) * (l.PT - l.PB), 4))
                .ThenBy(l => Math.Round(l.W * l.H, 4))
                .ThenBy(l => l.Key.EndsWith(".front", StringComparison.Ordinal) ? 0 : 1);

        // ------------------------------------------------------------------ fingerprints

        private static string R(double v) => Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);

        // positions are taken from the shape's own page origin (ox, oy): CorelDRAW reports boxes from the active page, so
        // without it the same drawing fingerprints differently on every page switch (and looks edited)
        private static void Sig(StringBuilder sb, Shape s, int depth, double ox, double oy)
        {
            try
            {
                sb.Append(s.StaticID).Append(':').Append((int)s.Type);
                s.GetBoundingBox(out var x, out var y, out var w, out var h);
                sb.Append(':').Append(R(x - ox)).Append(',').Append(R(y - oy)).Append(',').Append(R(w)).Append(',').Append(R(h));
                try
                {
                    var ft = s.Fill.Type;
                    sb.Append(":f").Append((int)ft);
                    if (ft == cdrFillType.cdrUniformFill) sb.Append(s.Fill.UniformColor.HexValue);
                }
                catch { }
                try { sb.Append(":o").Append(R(s.Outline.Width)); } catch { }
                if (s.Type == cdrShapeType.cdrTextShape) { try { sb.Append(":t").Append(s.Text.Story.Text); } catch { } }
                else if (s.Type == cdrShapeType.cdrCurveShape) { try { sb.Append(":n").Append(s.Curve.Nodes.Count); } catch { } }
                else if (s.Type == cdrShapeType.cdrGroupShape && depth < 4)
                {
                    sb.Append('[');
                    try { foreach (Shape c in s.Shapes) Sig(sb, c, depth + 1, ox, oy); } catch { }
                    sb.Append(']');
                }
            }
            catch { sb.Append('?'); }
            sb.Append(';');
        }

        internal static readonly string Empty = Hash(new Shape[0]);

        internal static string Hash(IEnumerable<Shape> shapes, double ox = 0, double oy = 0)
        {
            var sb = new StringBuilder();
            foreach (var s in shapes) Sig(sb, s, 0, ox, oy);
            using (var sha = SHA1.Create())
            {
                var b = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                return BitConverter.ToString(b, 0, 10).Replace("-", "").ToLowerInvariant();
            }
        }

        /// <summary>
        /// The Shape Builder's "linkFaces" { stone? } -> { copied, message }: links now (the active page wins when both sides
        /// changed), one undo step, nothing when nothing changed. Since 2026-12-08 it also links face pages imported before
        /// the stone was drawn (with the stone given and on a page: <see cref="Adopt"/>) and lays out the face views that
        /// are missing (<see cref="LayMissing"/>), in the same step.
        /// </summary>
        internal static object LinkNow(JObject args)
        {
            var doc = ToolKit.Doc;
            var stone = (string)args?["stone"];
            var s = string.IsNullOrEmpty(stone) ? null : stone;
            int linked = ToolKit.Look(d => Links(d, s).Count(l => l.Partner != null));
            bool missing = ToolKit.Look(d => Missing(d, s).Count > 0);
            bool orphans = s != null && ToolKit.Look(d => Orphans(d) > 0 && MainPage(d, s) != null);
            if (linked == 0 && !missing && !orphans)
            {
                bool any = ToolKit.Look(d => Links(d, null).Count > 0);
                throw new ToolStop(any ? "The stone of these face pages is not in this drawing, so there is nothing to link them with."
                    : "This drawing has no linked face pages. Use Import into CorelDRAW in the Shape Builder first.");
            }
            Page active = null;
            try { active = doc.ActivePage; } catch { }
            if (!missing && !orphans && !ToolKit.Look(d => Needed(d, s, active)))
                return new { copied = 0, message = "The face pages and the stone already match." };
            int n;
            var notes = new List<string>();
            Busy = true;
            try
            {
                n = ToolKit.Run("Link face designs", d =>
                {
                    // one step record for the whole press (Sync's own Begin inside is then a nested one and does nothing)
                    bool opened = Begin(d);
                    try
                    {
                        if (!missing && !orphans) return Sync(d, s, active, null, notes);
                        // what was drawn on either side is linked first (the active page wins), before any view moves
                        int first = Sync(d, s, active, null, notes);
                        if (orphans) Adopt(d, s, null, notes, false);
                        // the copies put on the new views count too, else the message could say nothing was copied
                        LayMissing(d, s, notes, out int laid);
                        return first + laid + Sync(d, s, active, null, notes);
                    }
                    finally { End(d, opened); }
                });
                // laying out the views brings the stone's page to the front: the page the user was on comes back
                if ((missing || orphans) && active != null) { try { active.Activate(); } catch { } }
            }
            finally { Busy = false; }
            var said = notes.Distinct().ToList();
            foreach (var x in said) Log.Write("shape builder: " + x);
            var message = n == 0 ? (said.Count > 0 ? "Nothing was copied." : missing || orphans ? "The face views are on the stone's page now." : "The face views on the stone's page now show their faces' granite.")
                : n == 1 ? "1 face design is now the same on its face page and on the stone." : n + " face designs are now the same on their face pages and on the stone.";
            if (said.Count > 0) message += " " + string.Join(" ", said);
            return new { copied = n, message };
        }

        /// <summary>
        /// The face views and end view of this stone given their face pages' granite again (after the stone was redrawn
        /// without its face pages: its new end view does not show it yet). Inches; inside the stone's own undo step. Nothing
        /// when the drawing has no linked faces. Since 2026-12-08 the face views that are missing (a face with no partner
        /// on the stone's page) are laid out first (<see cref="LayMissing"/>).
        /// </summary>
        internal static void DressViews(Document d, string stone, List<string> notes = null)
        {
            if (d == null || string.IsNullOrEmpty(stone) || ToolKit.GetDocTag(d, DocTag) != "1") return;
            try { LayMissing(d, stone, notes); }
            catch (Exception ex) { Log.Write("shape builder: the missing face views of the updated stone were not laid out: " + ex.Message); }
            try
            {
                int n = Redress(Links(d, stone), true);
                if (n > 0) Log.Write("shape builder: " + n + " views of the updated stone given their face pages' granite");
            }
            catch (Exception ex) { Log.Write("shape builder: the views of the updated stone were not given their face pages' granite: " + ex.Message); }
        }

        /// <summary>The number of face pages of this stone in the drawing (any, linked or not).</summary>
        internal static object Count(JObject args)
        {
            var stone = (string)args?["stone"];
            if (string.IsNullOrEmpty(stone)) return new { count = 0, keys = new string[0] };
            try
            {
                var doc = ToolKit.App?.ActiveDocument;
                if (doc == null) return new { count = 0, keys = new string[0] };
                int n = 0;
                // round 17 (owner, 2026-12-08): the face keys that have a page too, so the builder sends a face switched off
                // (Engravable off) in an update only when it already has a page (contract C1)
                var keys = new List<string>();
                foreach (Page p in doc.Pages)
                {
                    var m = Mark(p);
                    if (m == null || (string)m["stone"] != stone) continue;
                    // owner, 2026-12-09: a page kept unlinked when its face was unchecked is not one of the stone's face pages any more
                    if ((bool?)m["unlinked"] == true) continue;
                    n++;
                    var k = (string)m["key"];
                    if (!string.IsNullOrEmpty(k) && !keys.Contains(k)) keys.Add(k);
                }
                return new { count = n, keys };
            }
            catch { return new { count = 0, keys = new string[0] }; }
        }
    }
}
