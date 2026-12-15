using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// Which stones the 3D Proof shows (owner, 2026-12-07): EVERY stone that Put in CorelDRAW saved in the drawing, read
    /// from the "DeepCarveShape" tag of its parts (SbDraw), on every page that is not a face page. A stone copied on the
    /// page (same stone id) is shown once. The page stacks them as they will be set, by <see cref="Tier"/>.
    /// The rules are pure functions on the tags (<see cref="Pick"/>), so Proof3DSelfTest checks them without CorelDRAW;
    /// <see cref="Read"/> only collects the tags (read only, inside ToolKit.Look).
    /// </summary>
    internal static class Proof3DStone
    {
        /// <summary>The most stones shown at once (more are left out with a note).</summary>
        public const int MaxStones = 8;

        public const string TierBase = "base", TierTop = "top", TierBeside = "beside";

        public const string NoDrawing = "Open the order's drawing first.";
        public const string NoStone = "This drawing has no stone from the Shape Builder yet. Build one and press Place in CorelDRAW, then try again.";
        public const string OnlyLegacy = "This stone was made with the old Shapes tab. Open it in the Shape Builder and press Update, then try again.";
        public const string Unreadable = "The stone in this drawing could not be read back. Open it in the Shape Builder and press Update, then try again.";

        /// <summary>One part found in the drawing: its page (1 = first), whether that page is a face page, its tag, its middle x.</summary>
        internal sealed class PartSeen
        {
            public int Page;
            public bool FacePage;
            public JObject Tag;
            public double X;
        }

        internal sealed class StoneSeen
        {
            public string Stone, Name, ItemType, Granite, Tier;
            /// <summary>The tag text of every part read for this stone (piece, granite, finishes), for the drawing mark.</summary>
            public string TagText = "";
            public JToken Piece, Types;
            public double Order;
            public List<string> Roles = new List<string>();
            /// <summary>Round 14: the pieces' roles in an assembly (die, base, subbase); empty for a stone before round 14.</summary>
            public List<string> PieceRoles = new List<string>();
        }

        internal sealed class Picked
        {
            public List<StoneSeen> Stones = new List<StoneSeen>();
            public List<string> Notes = new List<string>();
            public int Legacy, BadTags, LeftOut;
            public string Refusal;
        }

        private static readonly HashSet<string> BaseRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "base", "base margin", "margin", "sub-base", "subbase", "sub base"
        };

        // pieces that stand on the ground on their own, beside the stack (never stacked on a base)
        private static readonly HashSet<string> BesideRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ledger", "flush", "flat", "footstone", "bench", "bench top", "benchTop", "bench-top", "bench legs", "benchLegs", "bench-leg",
            "bench leg", "bench pedestal", "benchPed", "bench-pedestal", "pedestal", "coping", "wall", "back", "shelf", "door", "cap"
        };

        private static readonly HashSet<string> MainRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "die", "main", "tablet", "upright" };

        /// <summary>
        /// Where a stone goes in the stack, from its parts' roles: "base" (every part is a base: the bottom row), "beside"
        /// (a set that has its own base, a ledger, flush marker, bench or columbarium: on the ground beside the stack), else
        /// "top" (a die, tablet, slant, bevel, vase or a shop shape: on the base row, or on the ground when there is no base).
        /// </summary>
        public static string Tier(IEnumerable<string> roles)
        {
            var list = (roles ?? Enumerable.Empty<string>()).Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).ToList();
            if (list.Count == 0) return TierTop;
            bool anyBase = list.Any(BaseRoles.Contains);
            if (anyBase && list.All(BaseRoles.Contains)) return TierBase;
            if (anyBase || list.Any(BesideRoles.Contains)) return TierBeside;
            return TierTop;
        }

        /// <summary>
        /// Tier, for a stone whose parts may say which piece of an assembly they are (round 14: a tablet or slant on a base,
        /// maybe on a sub-base, built as ONE stone; owner, 2026-12-08). An assembly with a base or sub-base piece stands on
        /// the ground as one item ("base"), never "beside": the builder already put its dies on its base where the owner
        /// typed them, so the page moves it as a whole. A stone with no piece roles (every stone before round 14, and a
        /// single die, whose only piece role is "die") is tiered by its parts' roles as before.
        /// </summary>
        public static string Tier(IEnumerable<string> roles, IEnumerable<string> pieceRoles)
        {
            if ((pieceRoles ?? Enumerable.Empty<string>()).Any(r => IsGroundPiece(r))) return TierBase;
            return Tier(roles);
        }

        private static bool IsGroundPiece(string pieceRole)
        {
            var r = (pieceRole ?? "").Trim().ToLowerInvariant();
            return r == "base" || r == "subbase" || r == "sub-base";
        }

        private static int TierRank(string t) => t == TierBase ? 0 : t == TierTop ? 1 : 2;

        private static bool IsEndView(JObject t)
            => string.Equals((string)t["part"], SbDraw.EndViewRole, StringComparison.OrdinalIgnoreCase) || string.Equals((string)t["view"], "end", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// The stones to show from the parts found, with the refusal (no stone, only old Shapes-tab stones, nothing readable)
        /// or notes. Face pages, previews, end views and parts without a stone id are skipped. A stone is read from the
        /// first page it is on (a copy on another page is the same stone); its piece comes from its main part (die, main,
        /// tablet or upright), else its first part. Sorted base row, top row, beside, then left to right as drawn.
        /// </summary>
        public static Picked Pick(IEnumerable<PartSeen> parts)
        {
            var r = new Picked();
            var order = new List<string>();
            var byStone = new Dictionary<string, List<PartSeen>>();
            foreach (var p in parts ?? Enumerable.Empty<PartSeen>())
            {
                if (p == null || p.FacePage || p.Tag == null) continue;
                if ((bool?)p.Tag["preview"] == true) continue;
                var id = ((string)p.Tag["stone"] ?? "").Trim();
                if (id.Length == 0 || IsEndView(p.Tag)) continue;
                if (!byStone.TryGetValue(id, out var list)) { byStone[id] = list = new List<PartSeen>(); order.Add(id); }
                if (list.Count > 0 && list[0].Page != p.Page) continue;   // the same stone on another page: read once
                list.Add(p);
            }
            foreach (var id in order)
            {
                var list = byStone[id];
                bool builder = list.Any(p => (string)p.Tag["builder"] == SbDraw.Builder);
                if (!builder) { r.Legacy++; continue; }
                var mine = list.Where(p => (string)p.Tag["builder"] == SbDraw.Builder).ToList();
                // round 14: the part the builder marks primary (an assembly's first die) first, so a base's item type is
                // never taken for the stone's
                var main = mine.FirstOrDefault(p => p.Tag["primary"] != null && p.Tag["primary"].Type == JTokenType.Boolean && (bool)p.Tag["primary"])
                           ?? mine.FirstOrDefault(p => MainRoles.Contains(((string)p.Tag["part"] ?? "").Trim()))
                           ?? mine.FirstOrDefault(p => p.Tag["piece"] is JObject) ?? mine[0];
                if (!(main.Tag["piece"] is JObject piece)) { r.BadTags++; continue; }
                var itemType = (string)main.Tag["itemType"] ?? (string)piece["itemType"];
                if (string.IsNullOrWhiteSpace(itemType)) { r.BadTags++; continue; }
                var name = ((string)piece["name"] ?? "").Trim();
                if (name.Length == 0) name = ((string)main.Tag["name"] ?? "").Trim();
                if (name.Length == 0) name = "Stone";
                var s = new StoneSeen
                {
                    Stone = id, Name = name, ItemType = itemType.Trim(), Piece = piece, Types = main.Tag["types"],
                    Granite = (string)piece["granite"] ?? (string)main.Tag["granite"],
                    Order = main.Page * 1e6 + mine.Min(p => p.X),
                    TagText = string.Join("\n", mine.Select(p => p.Tag.ToString(Newtonsoft.Json.Formatting.None)).OrderBy(x => x, StringComparer.Ordinal))
                };
                s.Roles.AddRange(mine.Select(p => ((string)p.Tag["part"] ?? "").Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
                s.PieceRoles.AddRange(mine.Select(p => p.Tag["pieceRole"]).Where(t => t != null && t.Type == JTokenType.String).Select(t => ((string)t).Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
                s.Tier = Tier(s.Roles, s.PieceRoles);
                r.Stones.Add(s);
            }
            r.Stones = r.Stones.OrderBy(s => TierRank(s.Tier)).ThenBy(s => s.Order).ToList();
            if (r.Stones.Count == 0)
            {
                r.Refusal = r.BadTags > 0 ? Unreadable : r.Legacy > 0 ? OnlyLegacy : NoStone;
                return r;
            }
            if (r.Stones.Count > MaxStones)
            {
                r.LeftOut = r.Stones.Count - MaxStones;
                r.Stones = r.Stones.Take(MaxStones).ToList();
                r.Notes.Add("This drawing has more than " + MaxStones + " stones: the first " + MaxStones + " are shown.");
            }
            if (r.Legacy > 0)
                r.Notes.Add((r.Legacy == 1 ? "1 stone made with the old Shapes tab is" : r.Legacy + " stones made with the old Shapes tab are")
                    + " left out. Open it in the Shape Builder and press Update to show it.");
            if (r.BadTags > 0)
                r.Notes.Add((r.BadTags == 1 ? "1 stone" : r.BadTags + " stones") + " could not be read back and " + (r.BadTags == 1 ? "is" : "are") + " left out.");
            return r;
        }

        /// <summary>
        /// Why Save Picture (and Make AR file) cannot run now, or null: signed out, no order drawing, no stone shown.
        /// For the 3D Proof's later buttons; checked here so the words stay in one place.
        /// </summary>
        public static string SaveRefusal(bool signedIn, string order, int stonesShown)
        {
            if (stonesShown <= 0) return "There is no stone to save a picture of. Click Load Again first.";
            if (string.IsNullOrWhiteSpace(order)) return "Save the drawing from its order first (DeepCarve Orders), so the picture goes with the order's proofs.";
            if (!signedIn) return "Sign in to DeepCarve first (DeepCarve Orders), so the picture can be uploaded with the order's proofs.";
            return null;
        }

        // ------------------------------------------------------------------ the drawing (read only)

        /// <summary>Every stone part on every page of the drawing, with its tag. Inches; call inside ToolKit.Look.</summary>
        public static List<PartSeen> Read(Document d)
        {
            var list = new List<PartSeen>();
            int count = 0;
            try { count = d.Pages.Count; } catch { }
            for (int i = 1; i <= count; i++)
            {
                Page page;
                try { page = d.Pages[i]; } catch { continue; }
                bool face = SbLinks.Mark(page) != null;
                if (face) continue;
                List<(Shape Shape, ShapesBuilder.PartTag Tag)> found;
                try { found = ShapesBuilder.Stones(page); }
                catch (Exception ex) { Log.Write("3d proof: a page was not read: " + ex.Message); continue; }
                foreach (var (shape, _) in found)
                {
                    JObject tag = null;
                    try
                    {
                        var text = ToolKit.GetTag(shape, SbDraw.Tag);
                        if (!string.IsNullOrEmpty(text)) tag = JObject.Parse(text);
                    }
                    catch { }
                    if (tag == null) continue;
                    double x = 0;
                    try { x = shape.CenterX; } catch { }
                    list.Add(new PartSeen { Page = i, FacePage = false, Tag = tag, X = x });
                }
            }
            return list;
        }

        /// <summary>
        /// A short mark (a hash, no file name in it) of what the 3D Proof shows: the drawing (file name and title, so two
        /// unsaved drawings differ), its page count, each stone's tags (piece, granite, finishes) and each of its face
        /// pages' design (shape count, ids, boxes and text). Save Picture, Make AR file and the face pictures compare it,
        /// so a stone updated from the Shape Builder or lettering edited on a face page asks for Load Again.
        /// Call inside ToolKit.Look (read only).
        /// </summary>
        public static string DrawingMark(Document d, IEnumerable<StoneSeen> stones)
            => DrawingMark(d, stones, null);

        /// <summary>
        /// The drawing mark from face marks already read (round 14 review: readStone and faceArt read each face page's design
        /// once, not once for the mark and again for the pictures). <paramref name="marks"/> null: they are read here.
        /// </summary>
        public static string DrawingMark(Document d, IEnumerable<StoneSeen> stones, List<FaceMark> marks)
        {
            var list = (stones ?? Enumerable.Empty<StoneSeen>()).ToList();
            string file = "", title = "", pages = "";
            try { file = d.FullFileName ?? ""; } catch { }
            try { title = d.Title ?? ""; } catch { }
            try { pages = d.Pages.Count.ToString(CultureInfo.InvariantCulture); } catch { }
            List<(string Stone, string Key, string Mark)> faces;
            try { faces = (marks ?? FaceMarks(d, list.Select(s => s.Stone).ToList())).Select(x => (x.Face.Stone, x.Face.Key, x.Mark)).ToList(); }
            catch (Exception ex) { faces = null; Log.Write("3d proof: face pages not read for the drawing mark: " + ex.Message); }
            // review 2026-12-09: the carving settings too (Settings > Proofs > 3D carving), so a depth changed or the carving
            // turned off shows at the next automatic look, not only after Load Again
            string carve = "";
            try { carve = Proof3DCarve.SettingsMark(); } catch { }
            return DrawingMarkOf(file + "|" + title + "|" + pages + "|" + carve, list.Select(s => (s.Stone, s.TagText)).ToList(), faces);
        }

        /// <summary>
        /// The drawing mark from its parts (pure; Proof3DSelfTest): the drawing's own words (file, title, page count), each
        /// stone's tags and each face page's own mark (<see cref="FaceMarkOf"/>); faces null: the face pages could not be read.
        /// </summary>
        internal static string DrawingMarkOf(string head, IList<(string Stone, string Tags)> stones, IList<(string Stone, string Key, string Mark)> faces)
        {
            var text = new System.Text.StringBuilder(head ?? "");
            foreach (var s in stones ?? new List<(string, string)>()) text.Append('|').Append(s.Stone).Append('=').Append(s.Tags ?? "");
            if (faces == null) text.Append("|faces unread");
            else foreach (var f in faces) text.Append("|face ").Append(f.Stone).Append(' ').Append(f.Key).Append('=').Append(f.Mark);
            return Fnv(text.ToString());
        }

        /// <summary>
        /// One face page's own mark (round 14, owner 2026-12-08: the 3D Proof shows the face designs by itself when the
        /// drawing changes, and only the faces whose design changed are made into pictures again, Proof3DArt.Export):
        /// the stone, the face key, the page's place and its design (<paramref name="design"/>: the text of
        /// <see cref="DesignText"/>). Pure (Proof3DSelfTest).
        /// </summary>
        internal static string FaceMarkOf(string stone, string key, int page, string design)
            => Fnv((stone ?? "") + " " + (key ?? "") + " " + page.ToString(CultureInfo.InvariantCulture) + ":" + (design ?? ""));

        /// <summary>Every face page of the given stones with its own mark. Call inside ToolKit.Look.</summary>
        public static List<FaceMark> FaceMarks(Document d, ICollection<string> stones)
            => Proof3DArt.FacePages(d, stones).Select(x =>
            {
                var text = DesignText(x.Page);
                return new FaceMark { Face = x.Face, Page = x.Page, Mark = FaceMarkOf(x.Face.Stone, x.Face.Key, x.Face.Page, text), HasDesign = text.Length > 0 };
            }).ToList();

        /// <summary>A face page, its own mark, and whether it has a design (DesignText is empty only when there is none).</summary>
        public sealed class FaceMark { public Proof3DArt.FaceSeen Face; public Page Page; public string Mark; public bool HasDesign; }

        /// <summary>The design on a face page as text for its mark: each shape's id, type, placing, text (with its font size, font and style) and fill (read only; no shape's size is measured).</summary>
        internal static string DesignText(Page page)
        {
            var text = new System.Text.StringBuilder();
            int budget = 4000;
            foreach (var shape in Proof3DArt.Design(page)) AddShape(text, shape, ref budget);
            return text.ToString();
        }

        // one design shape for the mark: id, type, box, text and fill (round 14: a color change shows in the 3D Proof by
        // itself). Round 14 review: also the outline, a fountain fill's colors, the transparency, a curve's node count and
        // length, and a PowerClip's contents, because a face whose mark did not change keeps its old picture. A group or a
        // PowerClip adds its shapes (at most budget shapes in all).
        private static void AddShape(System.Text.StringBuilder text, Shape s, ref int budget)
        {
            if (budget-- <= 0) return;
            try
            {
                text.Append('[').Append(s.StaticID.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(((int)s.Type).ToString(CultureInfo.InvariantCulture));
                // crash review 2026-12-09 (0.1.5): no size is read here any more. This runs on every face page, which is
                // almost never the page in front, on every faceArt (the cheap "unchanged" look too), and a size read on such
                // a page was the last call before the 0.1.4 crash (and only ever gave 0 x 0 there). The shape's placing
                // (its matrix below) and a curve's node count still change the mark when the design is moved, scaled or
                // edited; Update (fresh) makes every picture again in any case.
                try
                {
                    var ft = s.Fill.Type;
                    text.Append(" f").Append(((int)ft).ToString(CultureInfo.InvariantCulture));
                    if (ft == cdrFillType.cdrUniformFill) text.Append(s.Fill.UniformColor.HexValue);
                    else if (ft == cdrFillType.cdrFountainFill)
                        text.Append(' ').Append(s.Fill.Fountain.StartColor.HexValue).Append('-').Append(s.Fill.Fountain.EndColor.HexValue)
                            .Append('@').Append(Math.Round(s.Fill.Fountain.Angle, 2).ToString(CultureInfo.InvariantCulture));
                }
                catch { }
                try
                {
                    var ot = s.Outline.Type;
                    text.Append(" o").Append(((int)ot).ToString(CultureInfo.InvariantCulture));
                    if (ot != cdrOutlineType.cdrNoOutline)
                        text.Append(Math.Round(s.Outline.Width, 4).ToString(CultureInfo.InvariantCulture)).Append(s.Outline.Color.HexValue);
                }
                catch { }
                try { text.Append(" tr").Append(((int)s.Transparency.Type).ToString(CultureInfo.InvariantCulture)).Append(':').Append(s.Transparency.Uniform.ToString(CultureInfo.InvariantCulture)); } catch { }
                // owner, 2026-12-09 (the engraving carved in 3D): a changed engraving type, look, paint or panel style makes the
                // face's picture and carving mask again, even when its colours stay the same
                foreach (var tag in Proof3DCarve.MarkTags)
                {
                    var v = ToolKit.GetTag(s, tag);
                    if (!string.IsNullOrEmpty(v)) text.Append(" #").Append(v.Length > 80 ? Fnv(v) : v);
                }
                // review 2026-12-09: a design moved or scaled on a page not in front must still change the mark: the shape's
                // own placing (its matrix), kept with the shape and read the same on any page
                try
                {
                    s.GetMatrix(out double d11, out double d12, out double d21, out double d22, out double tx, out double ty);
                    text.Append(" m").Append(string.Join(",", new[] { d11, d12, d21, d22, tx, ty }.Select(v => Math.Round(v, 4).ToString(CultureInfo.InvariantCulture))));
                }
                catch { }
                if (s.Type == cdrShapeType.cdrCurveShape)
                {
                    // crash review 2026-12-09 (0.1.5): the node count only (no length or box: both measure the curve)
                    try { text.Append(" n").Append(s.Curve.Nodes.Count.ToString(CultureInfo.InvariantCulture)); } catch { }
                }
                try
                {
                    var clip = s.PowerClip;
                    if (clip != null) { text.Append(" clip"); foreach (Shape inner in clip.Shapes) AddShape(text, inner, ref budget); }
                }
                catch { }
                if (s.Type == cdrShapeType.cdrTextShape)
                {
                    // the story's own values only (no size of the shape is measured: the crash review above)
                    string words = null, font = null; double size = double.NaN; bool bold = false, italic = false;
                    try
                    {
                        var story = s.Text.Story;
                        try { words = story.Text; } catch { }
                        try { size = story.Size; } catch { }
                        try { font = story.Font; } catch { }
                        try { bold = story.Bold; italic = story.Italic; } catch { }
                    }
                    catch { }
                    text.Append(TextMark(words, size, font, bold, italic));
                }
                else if (s.Type == cdrShapeType.cdrGroupShape)
                {
                    foreach (Shape inner in s.Shapes) AddShape(text, inner, ref budget);
                }
                text.Append(']');
            }
            catch { text.Append("[?]"); }
        }

        /// <summary>A text's part of its face's mark (pure): its words, and (owner 2026-12-15, "When I scale text up it is not
        /// showing on the monument face") its font size, font and style, so a text given a bigger font size on its face page
        /// is read again instead of the 3D view keeping the old letters.</summary>
        internal static string TextMark(string words, double size, string font, bool bold, bool italic)
            => " t:" + (words ?? "") + " s" + (double.IsNaN(size) ? "?" : Math.Round(size, 3).ToString(CultureInfo.InvariantCulture)) + " " + (font ?? "") + (bold ? " b" : "") + (italic ? " i" : "");

        /// <summary>FNV-1a hash of the text, as 8 hex digits.</summary>
        internal static string Fnv(string text)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (var c in text ?? "") { h ^= c; h *= 16777619; }
                return h.ToString("x8");
            }
        }
    }
}
