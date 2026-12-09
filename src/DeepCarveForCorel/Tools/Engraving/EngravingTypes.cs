using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The engraving types of the shop (how a letter, line or panel is cut into the stone), kept on shapes as the
    /// tag "DeepCarveEngrave". The shop's usual types are built in (the first seven have their own looks and tools; the
    /// rest, added 2026-12-04, are mostly tags); the shop can add its own names (Settings), which are tags only.
    ///
    /// Tags written here (keep in step with ToolKit's list):
    ///   "DeepCarveEngrave"      on a shape or group: its engraving type, e.g. "V sunk".
    ///   "DeepCarvePaint"        on a shape or group: its paint or leaf (JSON, see PaintTag); listed as an engraving type.
    ///   "DeepCarveLook"         on a group a DeepCarve look built (Bas-relief look, Etched portrait panel): its type,
    ///                           e.g. "Bas-relief" or "Laser etching"; listed as an engraving type, kept apart from
    ///                           DeepCarveEngrave so the carving's own cut type inside the group is still listed.
    ///   "DeepCarveEngravePart"  on a piece of an outline letter: "band" (the outline band), "inside" (the letter's
    ///                           inside) or "letters" (the original lettering, kept hidden at the back of the group
    ///                           so the outline can be rebuilt after the words are edited; also tagged
    ///                           DeepCarvePlot = "omit" so it never reaches a plot page).
    /// </summary>
    public static class EngravingTypes
    {
        public const string Tag = "DeepCarveEngrave";
        public const string PartTag = "DeepCarveEngravePart";
        internal const string ExtrasKey = "lettering.engrave-extras";

        public const string SkinCut = "Skin cut";
        public const string USunk = "U sunk";
        public const string VSunk = "V sunk";
        public const string DustedInPolish = "Dusted letter in polish";
        public const string PolishInPanel = "Polish letter in panel";
        public const string DustedOutline = "Dusted outline letter";
        public const string PolishOutline = "Polish outline letter";

        // More carving and lettering types (CM manual terms, 2026-12-04). Tags only unless a tool gives them a look
        // (LookK below, the Paint tool, Bas-relief look, Etched portrait panel). The first seven stay first, unchanged.
        public const string VTooled = "V-tooled";
        /// <summary>An old name: Sandblast sunk is the same cut as V sunk (owner, 2026-12-06). Drawings tagged with it keep
        /// their tag; it is read as V sunk everywhere (<see cref="Current"/>).</summary>
        public const string SandblastSunk = "Sandblast sunk";
        public const string RoundRaised = "Round raised";
        public const string SquareRaised = "Square raised";
        public const string DoubleOutline = "Double outline";
        // Dusted (owner, 2026-12-06): MemorialDESIGNER's "frosted" is Dusted in DeepCarve. These four were Frost inlaid,
        // Frost edge, Frosted and Outline frosted until then; the old names are still read (OldNames below).
        public const string DustedInlaid = "Dusted inlaid";
        public const string DustedEdge = "Dusted edge";
        public const string PolishedInlaid = "Polished inlaid";
        public const string PolishedEdge = "Polished edge";
        public const string Dusted = "Dusted";
        public const string OutlineDusted = "Outline dusted";
        public const string DoubleSinkage = "Double sinkage";
        public const string RaisedPanel = "Raised panel";
        public const string SunkPanel = "Sunk panel";
        public const string FramedPanel = "Framed panel";
        public const string ScreenPanel = "Screen (lace) panel";
        public const string ShapeCarving = "Shape carving";
        public const string BasRelief = "Bas-relief";
        public const string HighRelief = "High relief";
        public const string LaserEtching = "Laser etching";
        public const string HandEtching = "Hand diamond etching";
        public const string ColorEtching = "Color etching";
        public const string GoldLeaf = "Gold leaf";
        public const string SilverLeaf = "Silver leaf";
        public const string CopperLeaf = "Copper leaf";
        public const string LithichromePaint = "Lithichrome paint";

        /// <summary>The built-in engraving types that Set engraving type offers, in the order the shop lists them (new types
        /// are only ever added at the end, so the first seven keep their place and their words). Paint and leaf are not
        /// here: they are only ever put on with the Paint tool (tag DeepCarvePaint, see <see cref="PaintTypes"/>).</summary>
        public static readonly string[] BuiltIn =
        {
            SkinCut, USunk, VSunk, DustedInPolish, PolishInPanel, DustedOutline, PolishOutline,
            VTooled, RoundRaised, SquareRaised, DoubleOutline, DustedInlaid, DustedEdge, PolishedInlaid, PolishedEdge,
            Dusted, OutlineDusted, DoubleSinkage, RaisedPanel, SunkPanel, FramedPanel, ScreenPanel, ShapeCarving,
            BasRelief, HighRelief, LaserEtching, HandEtching, ColorEtching
        };

        /// <summary>Old type names and the type each is read as now. A drawing is never rewritten: its tag is read as the new name.</summary>
        private static readonly Dictionary<string, string> OldNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [SandblastSunk] = VSunk,
            // renamed 2026-12-06 (drawings, proofs.json, color table rules and settings may still say these)
            ["Frost inlaid"] = DustedInlaid,
            ["Frost edge"] = DustedEdge,
            ["Frosted"] = Dusted,
            ["Outline frosted"] = OutlineDusted,
        };

        /// <summary>A type name as it is now: an old name (Sandblast sunk, Frost edge...) gives the type it became (V sunk,
        /// Dusted edge...); any other name is returned as it is.</summary>
        public static string Current(string name)
            => name != null && OldNames.TryGetValue(name.Trim(), out var now) ? now : name;

        /// <summary>The paint and leaf types (Paint tool only; listed on the proof after the cut types).</summary>
        public static readonly string[] PaintTypes = { GoldLeaf, SilverLeaf, CopperLeaf, LithichromePaint };

        /// <summary>Every type name DeepCarve knows (the built-in cut types, then paint and leaf), in list order.</summary>
        public static string[] Known => BuiltIn.Concat(PaintTypes).ToArray();

        /// <summary>
        /// True for a type that is lettering (or a line) rather than a panel, a relief, a carving, an etching or a paint:
        /// tools that count letters skip the rest. The shop's own types count as lettering unless their name says panel.
        /// </summary>
        public static bool IsLettering(string type)
        {
            var t = Canonical(type);
            if (PaintTypes.Any(p => p.Equals(t, StringComparison.OrdinalIgnoreCase))) return false;
            switch (t)
            {
                case RaisedPanel: case SunkPanel: case FramedPanel: case ScreenPanel: case ShapeCarving:
                case BasRelief: case HighRelief: case LaserEtching: case HandEtching: case ColorEtching:
                    return false;
            }
            return t.IndexOf("panel", StringComparison.OrdinalIgnoreCase) < 0;
        }

        /// <summary>
        /// On a painted shape or group: its paint or leaf, as JSON {"paint":"Blue","type":"Lithichrome paint","was":100}
        /// ("was" = the plain gray K it had before, or -1). Written by the Paint tool (FillsPaints). Kept apart from
        /// <see cref="Tag"/> so a V sunk letter that is painted keeps its cut type; both are listed on the proof.
        /// </summary>
        public const string PaintTag = "DeepCarvePaint";

        /// <summary>The shop's own extra engraving types (Settings). Tags only: they do not change how the shape looks.</summary>
        public static List<string> Extras
        {
            get
            {
                var saved = ToolSettings.Get<List<string>>(ExtrasKey) ?? new List<string>();
                return saved.Select(Clean).Where(s => s.Length > 0 && !IsBuiltIn(s))
                            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }
            set
            {
                var list = (value ?? new List<string>()).Select(Clean).Where(s => s.Length > 0 && !IsBuiltIn(s))
                                                         .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                ToolSettings.Put(ExtrasKey, list);
            }
        }

        /// <summary>Every engraving type Set engraving type offers: the built-in ones, then the shop's own (no paint or leaf).</summary>
        public static List<string> All => BuiltIn.Concat(Extras).ToList();

        /// <summary>True for a name DeepCarve has built in (cut types and paint/leaf types); the shop can't add these again.</summary>
        public static bool IsBuiltIn(string name) => Known.Any(b => b.Equals(name ?? "", StringComparison.OrdinalIgnoreCase)) || OldNames.ContainsKey((name ?? "").Trim());

        public static bool IsOutline(string name) =>
            DustedOutline.Equals(name ?? "", StringComparison.OrdinalIgnoreCase) || PolishOutline.Equals(name ?? "", StringComparison.OrdinalIgnoreCase);

        /// <summary>The list's own spelling of a name (any case), or the name tidied.</summary>
        public static string Canonical(string name)
        {
            var c = Current(Clean(name));
            return Known.Concat(Extras).FirstOrDefault(t => t.Equals(c, StringComparison.OrdinalIgnoreCase)) ?? c;
        }

        /// <summary>A name with "|" taken out and its spaces made single (also used by Engraving by color).</summary>
        internal static string Clean(string s) => System.Text.RegularExpressions.Regex.Replace((s ?? "").Replace('|', ' '), @"\s+", " ").Trim();

        /// <summary>Checks that old Sandblast sunk tags read as V sunk (check build). Pure: reads no settings.</summary>
        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            Check(Current("Sandblast sunk") == VSunk, "Sandblast sunk reads as V sunk");
            Check(Current(" sandblast SUNK ") == VSunk, "Sandblast sunk reads as V sunk in any case and spacing");
            Check(Current(Clean("Sandblast   sunk")) == VSunk, "Sandblast sunk with extra spaces reads as V sunk");
            Check(Current("Skin cut") == "Skin cut" && Current(null) == null, "other names are left as they are");
            Check(IsBuiltIn("Sandblast sunk"), "the shop can't add Sandblast sunk as its own type");
            Check(!BuiltIn.Any(b => b.Equals(SandblastSunk, StringComparison.OrdinalIgnoreCase)), "Sandblast sunk is not offered any more");
            var min = LetteringCheck.CutMins.FirstOrDefault(c => c.Type.Equals(Current(SandblastSunk), StringComparison.OrdinalIgnoreCase));
            Check(min != null && min.Key == "lettering.min-v-sunk", "Sandblast sunk letters are checked at the V sunk smallest size");
            // the Frost names became Dusted (2026-12-06): old tags read as the new names, the old names are not offered
            Check(Current("Frost inlaid") == DustedInlaid && Current("frost EDGE") == DustedEdge && Current("Frosted") == Dusted
                  && Current("Outline frosted") == OutlineDusted, "the old Frost names read as the Dusted names");
            Check(IsBuiltIn("Frost edge") && !BuiltIn.Any(b => b.IndexOf("frost", StringComparison.OrdinalIgnoreCase) >= 0), "the Frost names are not offered any more");
            var edge = LetteringCheck.CutMins.FirstOrDefault(c => c.Type.Equals(Current("Frost edge"), StringComparison.OrdinalIgnoreCase));
            Check(edge != null && edge.Key == "lettering.min-frost-edge" && edge.Type == DustedEdge, "old Frost edge letters keep the shop's saved smallest size");
            Check(LetteringCheck.CutMins.All(c => BuiltIn.Contains(c.Type)), "every smallest size names a cut type of the list");
            Check(LetteringCheck.Advice("Frost edge", Lightness.Light, null, null, true) is string adv && adv.StartsWith(DustedEdge + " reads light"),
                  "the advisor reads an old Frost edge tag as Dusted edge");
            return fails;
        }

        // ------------------------------------------------------------ tags

        /// <summary>The engraving type kept on a shape (not its parts), or null. A type the color table wrote
        /// (<see cref="EngravingByColor"/>, marker tag DeepCarveEngraveBy = "color") is read again from the shape's fill, so
        /// it follows a recolor or a changed table; a type set by the user is returned as it is.</summary>
        public static string Of(Shape s)
        {
            var t = ToolKit.GetTag(s, Tag);
            if (string.IsNullOrWhiteSpace(t)) return null;
            try
            {
                if (EngravingByColor.IsAuto(s))
                {
                    var live = EngravingByColor.TypeFor(s, out bool known);
                    if (known) return Current(live);
                }
            }
            catch { }
            return Current(t);
        }

        /// <summary>Sets (null: removes) the engraving type as set by the user: the color table's marker comes off, so the
        /// color rule never changes it afterwards.</summary>
        internal static void Set(Shape s, string type)
        {
            ToolKit.SetTag(s, Tag, string.IsNullOrWhiteSpace(type) ? null : type);
            try { ToolKit.SetTag(s, EngravingByColor.ByTag, null); } catch { }
        }

        /// <summary>True when the shape carries a DeepCarveEngrave tag of its own (set by the user or by the color table),
        /// not only a type its fill color gives it.</summary>
        internal static bool HasTag(Shape s) => !string.IsNullOrWhiteSpace(ToolKit.GetTag(s, Tag));

        internal static string PartOf(Shape s) => ToolKit.GetTag(s, PartTag);

        /// <summary>
        /// The engraving types used in these shapes (also inside groups), each once, in the list's order (the shop's
        /// own names after the built-in ones): cut types, looks (Bas-relief, etchings) and paints. A group with a cut
        /// type counts once for it; its parts are not looked at for cut types.
        /// </summary>
        public static List<string> In(IEnumerable<Shape> shapes)
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in shapes ?? Enumerable.Empty<Shape>())
            {
                foreach (var hit in Tagged(s))
                {
                    // a paint or leaf engraving type counts only while the shape still shows paint (not after Ctrl+Z of the paint)
                    if (PaintTypes.Any(p => p.Equals(hit.Value, StringComparison.OrdinalIgnoreCase)) && !FillsPaints.StillPainted(hit.Key)) continue;
                    found.Add(hit.Value);
                }
                foreach (var hit in LookTagged(s)) found.Add(hit.Value);
                foreach (var hit in PaintTagged(s, true))
                {
                    if (FillsPaints.StillPainted(hit.Key)) { found.Add(hit.Value); continue; }
                    var shown = FillsPaints.ExactColorIn(hit.Key);   // a mark left over after Ctrl+Z: the paint shown now
                    if (shown != null) found.Add(Canonical(shown.Type));
                }
            }
            var ordered = Known.Concat(Extras).Where(found.Contains).ToList();
            ordered.AddRange(found.Where(f => !ordered.Contains(f, StringComparer.OrdinalIgnoreCase)).OrderBy(f => f));
            return ordered;
        }

        /// <summary>The tagged shapes in a shape (itself, or for a group the tagged shapes inside it), with their type. A part
        /// with no type of its own (and no typed group around it) gets the type of its fill color when the shop's color
        /// table has a row for it (<see cref="EngravingByColor.TypeFor(Shape)"/>).</summary>
        internal static IEnumerable<KeyValuePair<Shape, string>> Tagged(Shape s)
        {
            string t = null;
            try { t = Of(s); } catch { }
            if (t != null) { yield return new KeyValuePair<Shape, string>(s, t); yield break; }
            bool group = false;
            try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
            if (!group)
            {
                string byColor = null;
                try { byColor = EngravingByColor.TypeFor(s); } catch { }
                if (byColor != null) yield return new KeyValuePair<Shape, string>(s, byColor);
                yield break;
            }
            var kids = new List<Shape>();
            try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
            foreach (var c in kids)
                foreach (var hit in Tagged(c)) yield return hit;
        }

        /// <summary>The shapes on a page with a cut type (tag DeepCarveEngrave only; every layer, not the master page),
        /// with their type, each shape once. Paints: <see cref="PaintsOnPage"/>; looks: <see cref="LooksOnPage"/>;
        /// all three: <see cref="AllOnPage"/>; lettering only: <see cref="LetteringOnPage"/>.</summary>
        internal static List<KeyValuePair<Shape, string>> OnPage(Page page) => Scan(page, Tagged);

        /// <summary>The painted shapes on a page (tag DeepCarvePaint), with their paint's type.</summary>
        internal static List<KeyValuePair<Shape, string>> PaintsOnPage(Page page) => Scan(page, PaintTagged);

        /// <summary>The groups on a page a DeepCarve look built (tag DeepCarveLook: Bas-relief, etched panels), with their type.</summary>
        internal static List<KeyValuePair<Shape, string>> LooksOnPage(Page page) => Scan(page, LookTagged);

        /// <summary>Everything listed as an engraving type on a page: cut types, looks and paints (a shape can appear once
        /// per kind, e.g. V sunk and Gold leaf). For a "what is on this page" list, not for counting letters.</summary>
        internal static List<KeyValuePair<Shape, string>> AllOnPage(Page page)
        {
            var list = OnPage(page);
            list.AddRange(LooksOnPage(page));
            list.AddRange(PaintsOnPage(page));
            return list;
        }

        /// <summary>The lettering on a page with a cut type (no panels, reliefs, carvings, etchings or paints), each shape once.</summary>
        internal static List<KeyValuePair<Shape, string>> LetteringOnPage(Page page) =>
            OnPage(page).Where(h => IsLettering(h.Value)).ToList();

        private static List<KeyValuePair<Shape, string>> Scan(Page page, Func<Shape, IEnumerable<KeyValuePair<Shape, string>>> find)
        {
            var list = new List<KeyValuePair<Shape, string>>();
            var seen = new HashSet<int>();
            if (page == null) return list;
            foreach (Layer l in page.Layers)
            {
                foreach (Shape s in l.Shapes)
                {
                    try { if (Proofs.ProofInfoBar.IsInfoBar(s)) continue; } catch { continue; }
                    foreach (var hit in find(s))
                    {
                        int id = 0;
                        try { id = hit.Key.StaticID; } catch { }
                        if (id != 0 && !seen.Add(id)) continue;
                        list.Add(hit);
                    }
                }
            }
            return list;
        }

        // ------------------------------------------------------------ looks (Bas-relief, etched panels)

        /// <summary>On a group a DeepCarve look built: its type ("Bas-relief", "Laser etching", "Hand diamond etching").</summary>
        public const string LookTag = "DeepCarveLook";

        /// <summary>The look type kept on a group, or null.</summary>
        public static string LookOf(Shape s)
        {
            var t = ToolKit.GetTag(s, LookTag);
            return string.IsNullOrWhiteSpace(t) ? null : t;
        }

        internal static void SetLook(Shape s, string type) => ToolKit.SetTag(s, LookTag, string.IsNullOrWhiteSpace(type) ? null : type);

        /// <summary>The groups with a look in a shape (itself and every group inside it), with the look's type.</summary>
        internal static IEnumerable<KeyValuePair<Shape, string>> LookTagged(Shape s)
        {
            string t = null;
            try { t = LookOf(s); } catch { }
            if (t != null) yield return new KeyValuePair<Shape, string>(s, Canonical(t));
            bool group = false;
            try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
            if (!group) yield break;
            var kids = new List<Shape>();
            try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
            foreach (var c in kids)
                foreach (var hit in LookTagged(c)) yield return hit;
        }

        // ------------------------------------------------------------ paint and leaf

        /// <summary>The paint kept on a shape (not its parts), or null.</summary>
        public static PaintMark PaintOf(Shape s)
        {
            var json = ToolKit.GetTag(s, PaintTag);
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                var o = Newtonsoft.Json.Linq.JObject.Parse(json);
                var m = new PaintMark { Paint = (string)o["paint"], Type = (string)o["type"], Was = (int?)o["was"] ?? -1 };
                if (string.IsNullOrWhiteSpace(m.Paint)) return null;
                if (string.IsNullOrWhiteSpace(m.Type)) m.Type = LithichromePaint;
                return m;
            }
            catch { return new PaintMark { Paint = json.Trim(), Type = LithichromePaint, Was = -1 }; }
        }

        /// <summary>Keeps a paint on a shape (null removes it).</summary>
        internal static void SetPaint(Shape s, PaintMark m)
        {
            if (m == null) { ToolKit.SetTag(s, PaintTag, null); return; }
            var o = new Newtonsoft.Json.Linq.JObject { ["paint"] = m.Paint, ["type"] = m.Type, ["was"] = m.Was };
            ToolKit.SetTag(s, PaintTag, o.ToString(Newtonsoft.Json.Formatting.None));
        }

        /// <summary>The painted shapes in a shape (itself, or for a group the painted shapes inside it), with their paint's
        /// engraving type (Lithichrome paint, Gold leaf, Silver leaf, Copper leaf). A paint mark counts only while the shape
        /// still shows paint (<see cref="FillsPaints.StillPainted"/>): tags are not covered by CorelDRAW's undo, so after
        /// Ctrl+Z of a Paint the mark stays on a shape that shows its gray again, and the fill wins.</summary>
        internal static IEnumerable<KeyValuePair<Shape, string>> PaintTagged(Shape s) => PaintTagged(s, false);

        /// <summary>As <see cref="PaintTagged(Shape)"/>; <paramref name="stale"/> true also returns marks left over after
        /// Ctrl+Z (for taking the paint off, which clears them).</summary>
        internal static IEnumerable<KeyValuePair<Shape, string>> PaintTagged(Shape s, bool stale)
        {
            PaintMark m = null;
            try { m = PaintOf(s); } catch { }
            if (m != null)
            {
                if (stale || FillsPaints.StillPainted(s)) yield return new KeyValuePair<Shape, string>(s, Canonical(m.Type));
                yield break;
            }
            bool group = false;
            try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
            if (!group) yield break;
            var kids = new List<Shape>();
            try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
            foreach (var c in kids)
                foreach (var hit in PaintTagged(c, stale)) yield return hit;
        }

        /// <summary>
        /// The paints used in these shapes, one line per paint type with its colors, e.g. "Lithichrome paint: Blue, Gold"
        /// and "Gold leaf" (for the proof info bar or a quote line; <see cref="In"/> gives the plain type names).
        /// </summary>
        public static List<string> PaintsIn(IEnumerable<Shape> shapes)
        {
            var byType = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in shapes ?? Enumerable.Empty<Shape>())
                foreach (var hit in PaintTagged(s, true))
                {
                    var m = PaintOf(hit.Key);
                    if (m == null) continue;
                    string type = hit.Value, paint = m.Paint;
                    if (!FillsPaints.StillPainted(hit.Key))
                    {
                        // a mark left over after Ctrl+Z: the paint the shape shows now, if it is one of the list (else nothing)
                        var shown = FillsPaints.ExactColorIn(hit.Key);
                        if (shown == null) continue;
                        type = Canonical(shown.Type); paint = shown.Name;
                    }
                    if (!byType.TryGetValue(type, out var names)) byType[type] = names = new List<string>();
                    if (!names.Contains(paint, StringComparer.OrdinalIgnoreCase) && !paint.Equals(type, StringComparison.OrdinalIgnoreCase))
                        names.Add(paint);
                }
            // emblem plan 9.7 (round 5, 2026-12-09): paint on emblem lines (DeepCarveLinePaint, while the line still shows
            // it) joins the same line; hidden originals and leaf overlays are not read (ToolKit.Leaves, role "leaf")
            foreach (var s in shapes ?? Enumerable.Empty<Shape>())
                foreach (var leaf in ToolKit.Leaves(s))
                {
                    if (ToolKit.IsText(leaf) || EmblemColours.IsLeafOverlay(leaf)) continue;
                    if (string.IsNullOrEmpty(ToolKit.GetTag(leaf, EmblemColours.LinePaintTag))) continue;
                    var p = EmblemColours.LinePaintOf(leaf);
                    if (p == null) continue;
                    var type = Canonical(p.Type);
                    if (!byType.TryGetValue(type, out var names)) byType[type] = names = new List<string>();
                    if (!names.Contains(p.Name, StringComparer.OrdinalIgnoreCase) && !p.Name.Equals(type, StringComparison.OrdinalIgnoreCase))
                        names.Add(p.Name);
                }
            var known = Known;
            return byType.OrderBy(p => { int i = Array.FindIndex(known, b => b.Equals(p.Key, StringComparison.OrdinalIgnoreCase)); return i < 0 ? 999 : i; })
                         .Select(p => p.Value.Count == 0 ? p.Key : p.Key + ": " + string.Join(", ", p.Value)).ToList();
        }

        // ------------------------------------------------------------ the look

        /// <summary>
        /// The shop finish key a type is shown with on a whole shape: dusted = the Dusted finish (key 15, its own shade since
        /// 2026-12-06; it was the Steeled shade, K10, before), polish = Polish (K30), skin cut / U sunk / V sunk = Lettering
        /// (cut) (K100, the V-cut lettering gray). Null: the type does not change the look (outline letters are built by
        /// their own tool; the shop's own types are tags only).
        /// </summary>
        internal static int? LookK(string type)
        {
            switch (Canonical(type))
            {
                case SkinCut:
                case USunk:
                case VSunk: return FillsFinish.K(GraniteFinish.Lettering);
                case DustedInPolish: return FillsFinish.K(GraniteFinish.Dusted);
                case PolishInPanel: return FillsFinish.K(GraniteFinish.Polish);
                case VTooled:
                case DoubleSinkage: return FillsFinish.K(GraniteFinish.Lettering);
                case Dusted:
                case DustedInlaid: return FillsFinish.K(GraniteFinish.Dusted);
                default: return null;
            }
        }

        /// <summary>Gives the shape (every unlocked part of it) the gray of its type, with no outline. False when the
        /// type has no look of its own.</summary>
        internal static bool ApplyLook(Shape s, string type)
        {
            var k = LookK(type);
            if (k == null) return false;
            foreach (var leaf in ToolKit.Leaves(s))
            {
                if (ToolKit.IsLocked(leaf)) continue;
                try { if (leaf.CanHaveFill) leaf.Fill.ApplyUniformFill(ToolKit.Shade(k.Value)); } catch { }
                try { if (leaf.CanHaveOutline) leaf.Outline.SetNoOutline(); } catch { }
            }
            return true;
        }
    }

    /// <summary>A paint kept on a shape (tag DeepCarvePaint): the paint's name, its engraving type and the gray K it had before.</summary>
    public sealed class PaintMark
    {
        public string Paint;
        public string Type;
        public int Was = -1;
    }
}
