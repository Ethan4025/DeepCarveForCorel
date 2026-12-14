using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// Sandblast designs and etchings on the quote (round 11, 2026-12-08, owner answer 5; docs\OwnerAnswers-2026-12-07.md).
    /// The user marks a design or an etching on a face page with Mark for the quote (Panels > Special panels): the shape tag
    /// "DeepCarveQuoteArt" = one of <see cref="Kinds"/>. At Request Quote the add-on reads the marks on the stone's face pages
    /// (SbServices.Find, read only, at the press) and puts them on each piece's quote line as DeepCarve services. The add-on
    /// only sends quantities: DeepCarve prices every row (total -1 on the price check, DeepCarve's 409 answer gives the price).
    ///  - Sandblast design: since the owner's answer of 2026-12-09 it is measured with the piece's lettering and panels and
    ///    priced by the square foot on DeepCarve's "Sandblast" service (SbBlast; a piece with only a family name keeps the
    ///    family name's price). The marked design's bounding box is its area. No row of its own is made here any more.
    ///  - Corner etching: since the owner's answer of 2026-12-09 ("Yes, but rename it to Custom Corner etching") a corner
    ///    etching is priced by SbBlast's "Custom Corner etching" (once per piece with an etching), which replaces "Laser
    ///    Etching - Corner Artwork". The count goes on Corner Artwork only when Custom Corner etching is set to Not sent.
    ///  - Premade etched scene: the count, on "Laser Etching - Full Scene (30" or Less)" or "(32" or More)" by the scene's
    ///    larger side (31" or less is the small one; Settings).
    ///  - Custom etching: the count (one per marked etching), on "Laser Etching - Custom Scene" (per instance, one custom
    ///    scene each, $0 on DeepCarve today); its square inches are only in the words of the note (round 11 review: the
    ///    owner's "per custom square inch" was a maybe, and square inches as the quantity of a per-scene service would
    ///    multiply its price by the square inches).
    ///  - Every piece with sandblast designs gets one sentence in the note with their square inches on the front
    ///    (included) and on other faces (round 11 review: the front figure is said, never thrown away).
    /// A service DeepCarve does not have, or prices by the square or linear foot (that would price the piece's own size, not
    /// the art), is not sent and the note says so. The names are in Settings (Stones > Quote: sandblast and etching).
    /// DeepCarve's $0 finishing groups "Etched" (Polish) and "Sandblast Design" (Dusted) are put on a piece that has an
    /// etching or a sandblast design, when DeepCarve's finishing list for the piece has them (production only today; on a
    /// list without them nothing is said). Everything but <see cref="Collect"/> and the Mark tool is pure (SbArtSelfTest).
    /// </summary>
    internal static class SbArt
    {
        public const string Tag = "DeepCarveQuoteArt";

        public const string Sandblast = "sandblast";
        public const string Corner = "etch-corner";
        public const string Scene = "etch-scene";
        public const string Custom = "etch-custom";

        /// <summary>The kinds a shape can be marked with, in the order the Mark tool lists them.</summary>
        internal static readonly string[] Kinds = { Sandblast, Corner, Scene, Custom };

        internal static readonly string[] KindWords =
        {
            "Sandblast design (priced by the square foot with the lettering)",
            "Corner etching",
            "Premade etched scene",
            "Custom etching"
        };

        internal static bool IsKind(string k) => k != null && Kinds.Contains(k);
        internal static bool IsEtching(string k) => k == Corner || k == Scene || k == Custom;

        // ------------------------------------------------------------------ settings

        internal const string SandblastKey = "shapebuilder.quote-svc-sandblast";
        internal const string CornerKey = "shapebuilder.quote-svc-etch-corner";
        internal const string SceneSmallKey = "shapebuilder.quote-svc-etch-scene-small";
        internal const string SceneLargeKey = "shapebuilder.quote-svc-etch-scene-large";
        internal const string SceneLimitKey = "shapebuilder.quote-etch-scene-limit";
        internal const string CustomKey = "shapebuilder.quote-svc-etch-custom";
        internal const string MarkersKey = "shapebuilder.quote-art-markers";
        // owner, 2026-12-09: the shop's sandblast rate and minimum, and the Custom Corner service and its price (SbBlast)
        internal const string SandblastRateKey = "shapebuilder.quote-sandblast-rate";
        internal const string SandblastMinKey = "shapebuilder.quote-sandblast-minimum";
        internal const string CustomCornerKey = "shapebuilder.quote-svc-etch-custom-corner";
        internal const string CustomCornerPriceKey = "shapebuilder.quote-etch-custom-corner-price";
        // owner, 2026-12-14 (band builder, answer 6: "By length, and a check box if it is shape carved"): the sunk band's
        // DeepCarve services by the linear foot, plain and shape carved, and the shop's rates said in the note (SbBands)
        internal const string BandKey = "shapebuilder.quote-svc-band";
        internal const string BandShapeKey = "shapebuilder.quote-svc-band-shape";
        internal const string BandRateKey = "shapebuilder.quote-band-rate";
        internal const string BandShapeRateKey = "shapebuilder.quote-band-shape-rate";

        /// <summary>The DeepCarve service names (and the scene size limit) the marks go on.</summary>
        internal sealed class Config
        {
            /// <summary>DeepCarve's square-foot sandblast service (owner, 2026-12-09; "Sandblast" on the services price menu).</summary>
            public string Sandblast = "Sandblast";
            public string Corner = "Laser Etching - Corner Artwork";
            public string SceneSmall = "Laser Etching - Full Scene (30\" or Less)";
            public string SceneLarge = "Laser Etching - Full Scene (32\" or More)";
            public string Custom = "Laser Etching - Custom Scene";
            /// <summary>A premade scene whose larger side is this many inches or less goes on SceneSmall.</summary>
            public double SceneLimit = 31;
            /// <summary>Put DeepCarve's $0 "Etched" and "Sandblast Design" finishing on a piece that has them.</summary>
            public bool Markers = true;
            /// <summary>The shop's sandblast price per square foot (owner, 2026-12-09: $151). Said in the quote note only:
            /// DeepCarve's own price of its Sandblast service is the price.</summary>
            public double SandblastRate = 151;
            /// <summary>The shop's sandblast minimum per piece (owner, 2026-12-09: $280). Said in the quote note only.</summary>
            public double SandblastMin = 280;
            /// <summary>The DeepCarve service put once on each piece with an etching in its design, a corner etching too
            /// (owner, 2026-12-09: "Yes, but rename it to Custom Corner etching").</summary>
            public string CustomCorner = CustomCornerName;
            /// <summary>The shop's price of the Custom Corner etching (owner, 2026-12-09: $350). Said in the quote note only.</summary>
            public double CustomCornerPrice = 350;
            /// <summary>Owner, 2026-12-14 (answer 6): the DeepCarve service a sunk band goes on, by the linear foot (its running
            /// length; SbBands). One row per band.</summary>
            public string Band = BandName;
            /// <summary>The same for a band with Shape carved ticked in the Band window (its own price; the shape carving
            /// itself comes later).</summary>
            public string BandShape = BandShapeName;
            /// <summary>The shop's price per linear foot of a sunk band, said in the quote note only (0: not said, DeepCarve
            /// prices it). The owner has set no rate yet.</summary>
            public double BandRate;
            /// <summary>The shop's price per linear foot of a shape carved band, said in the quote note only.</summary>
            public double BandShapeRate;

            internal const string BandName = "Sunk Band";
            internal const string BandShapeName = "Sunk Band, Shape Carved";

            /// <summary>The name the add-on shows and sends (owner, 2026-12-09).</summary>
            internal const string CustomCornerName = "Custom Corner etching";

            /// <summary>The names DeepCarve's service may still have (before the owner's rename of 2026-12-09): matched when
            /// DeepCarve has no service called <see cref="CustomCornerName"/>.</summary>
            internal static readonly string[] CustomCornerOld = { "Laser Etching - Custom Corner", "Custom Corner" };

            /// <summary>Round 11's placeholder sandblast service (square inches on faces other than the front).</summary>
            internal const string OldSandblast = "Sandblast - Additional Face";

            /// <summary>Review (owner, 2026-12-09): a sandblast service saved in Settings as round 11's placeholder now means
            /// DeepCarve's square-foot "Sandblast" (the placeholder never existed on DeepCarve). Pure.</summary>
            internal static string Migrated(string name)
                => string.Equals((name ?? "").Trim(), OldSandblast, StringComparison.OrdinalIgnoreCase) ? new Config().Sandblast : name;

            /// <summary>Owner, 2026-12-09: a Custom Corner service saved in Settings under an old name ("Laser Etching - Custom
            /// Corner", "Custom Corner") now reads "Custom Corner etching" (DeepCarve's service is still found by its old name,
            /// <see cref="CustomCornerNames"/>). Pure.</summary>
            internal static string MigratedCorner(string name)
                => CustomCornerOld.Any(o => string.Equals((name ?? "").Trim(), o, StringComparison.OrdinalIgnoreCase)) ? CustomCornerName : name;

            /// <summary>
            /// The DeepCarve names tried for the Custom Corner etching service <paramref name="name"/>, in order: the name
            /// itself, then (when it is "Custom Corner etching") the old names DeepCarve's service may still have. Pure.
            /// </summary>
            internal static IEnumerable<string> CustomCornerNames(string name)
            {
                if (string.IsNullOrWhiteSpace(name)) yield break;
                yield return name.Trim();
                if (!string.Equals(name.Trim(), CustomCornerName, StringComparison.OrdinalIgnoreCase)) yield break;
                foreach (var o in CustomCornerOld) yield return o;
            }

            /// <summary>A copy (the Pricing docker's matches are put into a copy, never into the settings' own).</summary>
            internal Config Copy() => (Config)MemberwiseClone();

            internal static Config FromSettings()
            {
                var c = new Config();
                string T(string key, string def) { var v = (ToolSettings.Text(key) ?? "").Trim(); return v.Length == 0 ? def : v; }
                c.Sandblast = Migrated(T(SandblastKey, c.Sandblast));
                c.Corner = T(CornerKey, c.Corner);
                c.SceneSmall = T(SceneSmallKey, c.SceneSmall);
                c.SceneLarge = T(SceneLargeKey, c.SceneLarge);
                c.Custom = T(CustomKey, c.Custom);
                var lim = ToolSettings.Number(SceneLimitKey, 31);
                if (lim > 0 && lim < 1000) c.SceneLimit = lim;
                c.Markers = ToolSettings.Number(MarkersKey, 1) >= 0.5;
                c.CustomCorner = MigratedCorner(T(CustomCornerKey, c.CustomCorner));
                double Money(string key, double def) { var v = ToolSettings.Number(key, def); return v >= 0 && v < 1000000 ? v : def; }
                c.SandblastRate = Money(SandblastRateKey, c.SandblastRate);
                c.SandblastMin = Money(SandblastMinKey, c.SandblastMin);
                c.CustomCornerPrice = Money(CustomCornerPriceKey, c.CustomCornerPrice);
                c.Band = T(BandKey, c.Band);
                c.BandShape = T(BandShapeKey, c.BandShape);
                c.BandRate = Money(BandRateKey, c.BandRate);
                c.BandShapeRate = Money(BandShapeRateKey, c.BandShapeRate);
                return c;
            }
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            var d = new Config();
            yield return new SettingDef { Key = SandblastKey, Group = "Shapes", Label = "Sandblast: DeepCarve service (square foot)", Unit = "", Kind = "text", DefaultText = d.Sandblast,
                Help = "The DeepCarve service that gets each piece's sandblast area in square feet (lettering, marked designs and panels), unless the piece has only a family name. DeepCarve prices it." };
            yield return new SettingDef { Key = SandblastRateKey, Group = "Shapes", Label = "Sandblast: shop rate per square foot", Unit = "$", Default = d.SandblastRate, Min = 0, Max = 100000,
                Help = "Said in the quote note with the square feet (owner, 2026-12-09: $151). DeepCarve's own price of its Sandblast service is the price." };
            yield return new SettingDef { Key = SandblastMinKey, Group = "Shapes", Label = "Sandblast: shop minimum per piece", Unit = "$", Default = d.SandblastMin, Min = 0, Max = 100000,
                Help = "Said in the quote note (owner, 2026-12-09: $280). DeepCarve's own price of its Sandblast service is the price." };
            yield return new SettingDef { Key = CornerKey, Group = "Shapes", Label = "Corner etching: DeepCarve service", Unit = "", Kind = "text", DefaultText = d.Corner,
                Help = "Used only when Custom Corner etching is set to Not sent in the Pricing docker: then it gets the number of corner etchings on each piece. Otherwise a corner etching is priced as Custom Corner etching (owner, 2026-12-09)." };
            yield return new SettingDef { Key = SceneSmallKey, Group = "Shapes", Label = "Premade scene, small: DeepCarve service", Unit = "", Kind = "text", DefaultText = d.SceneSmall,
                Help = "The DeepCarve service for a premade etched scene up to the scene size limit." };
            yield return new SettingDef { Key = SceneLargeKey, Group = "Shapes", Label = "Premade scene, large: DeepCarve service", Unit = "", Kind = "text", DefaultText = d.SceneLarge,
                Help = "The DeepCarve service for a premade etched scene bigger than the scene size limit." };
            yield return new SettingDef { Key = SceneLimitKey, Group = "Shapes", Label = "Premade scene size limit", Unit = "in", Default = 31, Min = 1, Max = 200,
                Help = "A premade scene whose longer side is this size or less is a small scene." };
            yield return new SettingDef { Key = CustomKey, Group = "Shapes", Label = "Custom etching: DeepCarve service", Unit = "", Kind = "text", DefaultText = d.Custom,
                Help = "The DeepCarve service that gets the number of custom etchings on each piece (their square inches are in the note). DeepCarve prices it." };
            yield return new SettingDef { Key = CustomCornerKey, Group = "Shapes", Label = "Custom Corner etching: DeepCarve service", Unit = "", Kind = "text", DefaultText = d.CustomCorner,
                Help = "Put once on each piece that has an etching, a corner etching too (owner, 2026-12-09). A DeepCarve service still called Laser Etching - Custom Corner or Custom Corner is found too. DeepCarve prices it." };
            yield return new SettingDef { Key = CustomCornerPriceKey, Group = "Shapes", Label = "Custom Corner etching: shop price", Unit = "$", Default = d.CustomCornerPrice, Min = 0, Max = 100000,
                Help = "Said in the quote note (owner, 2026-12-09: $350). DeepCarve's own price of the service is the price." };
            yield return new SettingDef { Key = BandKey, Group = "Shapes", Label = "Sunk band: DeepCarve service (linear foot)", Unit = "", Kind = "text", DefaultText = d.Band,
                Help = "The DeepCarve service that gets each sunk band made with the Band tool, at its running length in linear feet (a wrapped band once, round every face it covers). DeepCarve prices it." };
            yield return new SettingDef { Key = BandShapeKey, Group = "Shapes", Label = "Shape carved band: DeepCarve service (linear foot)", Unit = "", Kind = "text", DefaultText = d.BandShape,
                Help = "Used instead for a band with Shape carved ticked in the Band window, so it can have its own price. DeepCarve prices it." };
            yield return new SettingDef { Key = BandRateKey, Group = "Shapes", Label = "Sunk band: shop rate per linear foot", Unit = "$", Default = d.BandRate, Min = 0, Max = 100000,
                Help = "Said in the quote note with the band's length (0: not said). DeepCarve's own price of the service is the price." };
            yield return new SettingDef { Key = BandShapeRateKey, Group = "Shapes", Label = "Shape carved band: shop rate per linear foot", Unit = "$", Default = d.BandShapeRate, Min = 0, Max = 100000,
                Help = "Said in the quote note with the band's length (0: not said). DeepCarve's own price of the service is the price." };
            yield return new SettingDef { Key = MarkersKey, Group = "Shapes", Label = "Etched and Sandblast Design finishing", Unit = "on/off", Default = 1, Min = 0, Max = 1,
                Help = "Puts DeepCarve's Etched or Sandblast Design finishing ($0) on a piece that has an etching or a sandblast design, when DeepCarve offers it." };
        }

        // ------------------------------------------------------------------ the Mark tool

        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = "panels.quote-art", Group = "Panels", Section = "Special panels", Caption = "Mark for the quote", Run = RunMark,
                Tip = "Marks the selected design or etching on a face page for Request Quote: sandblast design, corner etching, premade scene " +
                      "or custom etching. Sandblast is measured in square feet with the lettering; DeepCarve prices it all."
            };
        }

        private static void RunMark(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the design or etching on the face page first.");
            var shapes = FillsSpecial.TopLevel(sel);
            if (shapes.Count == 0) throw new ToolStop("Select the design or etching on the face page first.");
            if (shapes.Any(s => !FillsSpecial.Editable(s))) throw new ToolStop("A selected shape is locked (or on a locked layer). Unlock it first.");
            // round 11 review: only the stone's face pages are read at Request Quote, so a mark anywhere else would be lost
            Page page = null;
            try { page = shapes[0].Page; } catch { page = null; }
            if (!IsFacePage(page)) throw new ToolStop("Mark it on the stone's face page (Place in CorelDRAW or Update makes one for each checked face). Marks on this page are not read for the quote.");
            var now = ToolKit.GetTag(shapes[0], Tag);
            int at = Array.IndexOf(Kinds, now);
            var options = KindWords.Concat(new[] { "Not on the quote (take the mark off)" }).ToArray();
            var r = ToolDialogs.Form("Mark for the quote", "What is the selection on the quote?",
                new FormField { Key = "kind", Label = "Kind", Kind = "choice", Options = options, Value = at < 0 ? 0 : at });
            if (r == null) return;
            int pick = Math.Max(0, Math.Min(options.Length - 1, (int)r["kind"]));
            var kind = pick < Kinds.Length ? Kinds[pick] : null;
            // round 11 review: a corner etching or a premade scene is counted once per marked shape, so several loose shapes
            // marked together would be billed several times; the user groups the design first (nothing is changed here)
            if (!CountsOne(kind, shapes.Count))
                throw new ToolStop("A corner etching, a premade scene or a custom etching is counted once for each marked shape, and " + shapes.Count +
                                   " shapes are selected. Group the design first (Ctrl+G), then mark it. To mark several etchings, mark them one at a time.");
            ToolKit.Run("Mark for the quote", d => { foreach (var s in shapes) ToolKit.SetTag(s, Tag, kind); });
        }

        /// <summary>
        /// False when <paramref name="count"/> top-level shapes would each be counted as one corner etching or premade scene
        /// (more than one selected): the Mark tool asks for the design to be grouped first. Pure (SbArtSelfTest).
        /// </summary>
        internal static bool CountsOne(string kind, int count) => !(kind == Corner || kind == Scene || kind == Custom) || count <= 1;   // custom: counted since the round 11 review

        // a page Request Quote reads: a face page of a stone (SbLinks mark with a stone), not a linked copy page
        private static bool IsFacePage(Page page)
        {
            if (page == null) return false;
            try { if (FillsGranite.IsCopyPage(page)) return false; } catch { return false; }
            var mark = SbLinks.Mark(page);
            return mark != null && ((string)mark["stone"] ?? "").Trim().Length > 0;
        }

        // ------------------------------------------------------------------ the drawing (at the press only)

        /// <summary>One marked shape on a face page: the piece, the face (the page key after its dot), the kind and its size.</summary>
        internal sealed class Mark
        {
            public string Part, Face, Kind;
            public double W, H;
            /// <summary>From the face page's mark (owner, 2026-12-08): true on the piece's primary face (the face Shape
            /// Builder imported first), false on its other faces, null on a face page made before 2026-12-08.</summary>
            public bool? Primary;
            /// <summary>Round 11 review: why a mark was not counted ("clip": inside a PowerClip; "hidden": a hidden shape), else null.</summary>
            public string Why;
            public double SqIn => Math.Max(0, W) * Math.Max(0, H);
        }

        /// <summary>
        /// The marked shapes on one face page (its visible, printable layers, not "Notes"; into groups; a marked group counts
        /// once, as a whole, by its bounding box). An etched portrait panel (FillsEtch) with no mark goes to
        /// <paramref name="unmarked"/>. Read only, on the UI thread, inside SbServices.Find (no undo step, never in an event).
        /// </summary>
        internal static void Collect(Page page, string part, string face, List<Mark> marks, List<Mark> unmarked, List<Mark> skipped = null, List<SbBlast.Item> blast = null)
        {
            foreach (Layer l in page.Layers)
            {
                bool ok;
                try { ok = !l.IsSpecialLayer && !l.Master && l.Visible && l.Printable && !string.Equals((l.Name ?? "").Trim(), "Notes", StringComparison.OrdinalIgnoreCase); }
                catch { ok = false; }
                if (!ok) continue;
                foreach (Shape s in l.Shapes) Walk(s, part, face, marks, unmarked, skipped, null, 0, blast);
            }
        }

        // round 11 review: a marked shape or an etched panel inside a PowerClip ("clip") or hidden ("hidden") is not counted
        // (as Starburst inside a PowerClip, round 7) and goes to skipped, so the note says it: never left off quietly
        private static void Walk(Shape s, string part, string face, List<Mark> marks, List<Mark> unmarked, List<Mark> skipped, string why, int depth, List<SbBlast.Item> blast = null)
        {
            if (depth > 30) return;
            if (why == null)
            {
                bool visible = true;
                try { visible = s.Visible; } catch { visible = true; }
                if (!visible) why = "hidden";
            }
            var kind = ToolKit.GetTag(s, Tag);
            bool etchPanel = ToolKit.GetTag(s, FillsEtch.Tag) == "1";
            if (IsKind(kind) || etchPanel)
            {
                double x = 0, y = 0, w = 0, h = 0;
                try { s.GetBoundingBox(out x, out y, out w, out h); } catch { }
                var m = new Mark { Part = part, Face = face, Kind = IsKind(kind) ? kind : null, W = w, H = h, Why = why };
                if (why != null) skipped?.Add(m);
                else (m.Kind != null ? marks : unmarked).Add(m);
                // owner, 2026-12-09: a marked sandblast design is part of the piece's sandblast area (SbBlast)
                if (why == null && m.Kind == Sandblast) blast?.Add(new SbBlast.Item { Part = part, Face = face, Kind = SbBlast.Design, X = x, Y = y, W = w, H = h });
                // review (owner, 2026-12-09): an etching is not sandblast; its box is taken out of a frost panel around it
                else if (why == null && (IsEtching(m.Kind) || m.Kind == null)) blast?.Add(new SbBlast.Item { Part = part, Face = face, Kind = SbBlast.Etch, X = x, Y = y, W = w, H = h });
                return;
            }
            // owner, 2026-12-09: lettering and panels are measured for the sandblast area (SbBlast.Read); a lettering group is
            // one item, its parts only looked into for marks
            if (why == null && blast != null && SbBlast.Read(s, part, face, blast)) blast = null;
            bool group = false;
            try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
            var kids = new List<Shape>();
            if (group) { try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { } }
            foreach (var c in kids) Walk(c, part, face, marks, unmarked, skipped, why, depth + 1, blast);
            // the PowerClip's contents: looked into only to say them
            PowerClip pc = null;
            try { pc = s.PowerClip; } catch { pc = null; }
            if (pc == null) return;
            var clip = new List<Shape>();
            try { foreach (Shape c in pc.Shapes) clip.Add(c); } catch { }
            foreach (var c in clip) Walk(c, part, face, marks, unmarked, skipped, why ?? "clip", depth + 1);
        }

        /// <summary>The face of a face page mark: its key after the first dot ("main.back" is "back"), or "".</summary>
        internal static string FaceOf(JObject mark)
        {
            var key = (string)mark?["key"] ?? "";
            int dot = key.IndexOf('.');
            return dot >= 0 ? key.Substring(dot + 1) : "";
        }

        // ------------------------------------------------------------------ the quote (pure)

        /// <summary>
        /// True for the face whose sandblast is included: since 2026-12-08 the piece's primary face, the face Shape Builder
        /// imported first (the face page's "primary" mark). For older face pages (no "primary"): the front ("front", the
        /// wings of a tablet), a slant's slant face ("face"), and the top of the flat markers (Bevel, Flush, Pet Marker,
        /// VA Marker), where their design goes. An unknown face ("") is false: it is said, never billed (see Put).
        /// </summary>
        internal static bool Front(Mark m, string dcType) => m != null && (m.Primary ?? IsFront(dcType, m.Face));

        /// <summary>The rule for face pages made before 2026-12-08, which do not say which face was imported first.</summary>
        internal static bool IsFront(string dcType, string face)
        {
            switch (face ?? "")
            {
                case "front": case "face": case "wingL": case "wingR": return true;
                case "top":
                    var t = (dcType ?? "").Trim().ToLowerInvariant();
                    return t == "bevel" || t == "flush" || t == "pet marker" || t == "va marker";
                default: return false;
            }
        }

        // the part a mark belongs to: its own id, the only piece of a one-piece stone, else none (not placed)
        internal static string PartIn(string part, IList<string> ids)
        {
            var p = part ?? "";
            if (ids.Contains(p)) return p;
            return ids.Count == 1 ? ids[0] : null;
        }

        /// <summary>True when piece <paramref name="part"/> has at least one mark (so its services list is read).</summary>
        internal static bool Any(IEnumerable<Mark> marks, string part, IList<string> partIds)
        {
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            return (marks ?? Enumerable.Empty<Mark>()).Any(m => m != null && IsKind(m.Kind) && PartIn(m.Part, ids) == (part ?? ""));
        }

        /// <summary>One service row a piece needs: the DeepCarve service name, the quantity and the words for it.</summary>
        internal sealed class Need
        {
            public string Service, Words;
            public double Qty;
        }

        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        static double R2(double v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

        /// <summary>
        /// What one piece needs on its line from its etching marks (all faces of the piece), in a fixed order: corner, small
        /// scene, large scene, custom. Sandblast designs are measured by SbBlast (owner, 2026-12-09). Two kinds set to the
        /// same service name add up.
        /// Pure.
        /// </summary>
        internal static List<Need> Needs(IEnumerable<Mark> marks, string dcType, Config c, out List<string> unknownFace)
        {
            c = c ?? new Config();
            unknownFace = new List<string>();
            var list = (marks ?? Enumerable.Empty<Mark>()).Where(m => m != null && IsKind(m.Kind)).ToList();
            var needs = new List<Need>();
            void Add(string service, double qty, string words)
            {
                if (qty <= 0 || string.IsNullOrWhiteSpace(service)) return;
                var have = needs.FirstOrDefault(n => SbSiteBook.SameName(n.Service, service));
                if (have != null) { have.Qty = R2(have.Qty + qty); have.Words += ", " + words; return; }
                needs.Add(new Need { Service = service.Trim(), Qty = R2(qty), Words = words });
            }
            // owner, 2026-12-09: a sandblast design is no longer a row of its own (SbBlast prices the piece's whole sandblast
            // area by the square foot)
            // owner, 2026-12-09: a corner etching is priced as Custom Corner etching (SbBlast), which replaces Corner Artwork;
            // the count goes on Corner Artwork only when Custom Corner etching is set to Not sent (SbBlast.Put also sends it on
            // Corner Artwork when DeepCarve has no Custom Corner etching, or does not price it by count)
            int corners = string.IsNullOrWhiteSpace(c.CustomCorner) ? list.Count(m => m.Kind == Corner) : 0;
            if (corners > 0) Add(c.Corner, corners, corners + (corners == 1 ? " corner etching" : " corner etchings"));
            var scenes = list.Where(m => m.Kind == Scene).ToList();
            int small = scenes.Count(m => Math.Max(m.W, m.H) <= c.SceneLimit + 1e-9), large = scenes.Count - small;
            if (small > 0) Add(c.SceneSmall, small, small + (small == 1 ? " premade scene" : " premade scenes"));
            if (large > 0) Add(c.SceneLarge, large, large + (large == 1 ? " large premade scene" : " large premade scenes"));
            // round 11 review: one per custom etching (a per-scene service), the square inches in the words only
            var customs = list.Where(m => m.Kind == Custom).ToList();
            var customSq = R2(customs.Sum(m => m.SqIn));
            if (customs.Count > 0) Add(c.Custom, customs.Count, customs.Count + (customs.Count == 1 ? " custom etching, " : " custom etchings, ") + N(customSq) + " sq in");
            return needs;
        }

        /// <summary>
        /// Puts each piece's etching rows on its quote line after the plan's own rows (Starburst), and adds
        /// them to <paramref name="plan"/> so revisions, Keep / Replace and DeepCarve's prices in the note work as for Starburst.
        /// Only services DeepCarve prices by count (per piece or per instance: rate x quantity) are sent; the quantity is the
        /// count or the square inches. Marks on a face page that belongs to no piece of the stone are said. Pure (SbArtSelfTest).
        /// </summary>
        internal static void Put(JArray items, IList<string> partIds, IList<string> partNames, string dcType, IEnumerable<Mark> marks,
                                 Func<int, JToken> servicesOf, Func<int, string> bracketOf, double total, SbServices.Plan plan, Config c)
            => Put(items, partIds, partNames, i => dcType, marks, servicesOf, bracketOf, total, plan, c);

        /// <summary>
        /// Put, with each line's own DeepCarve item type (round 14, assemblies: a die and its base are one stone, each piece
        /// its own item type, owner 2026-12-08). The type only matters for face pages made before 2026-12-08 (no primary
        /// mark: IsFront's flat-marker rule); every piece's primary face keeps its sandblast included.
        /// </summary>
        internal static void Put(JArray items, IList<string> partIds, IList<string> partNames, Func<int, string> dcTypeOf, IEnumerable<Mark> marks,
                                 Func<int, JToken> servicesOf, Func<int, string> bracketOf, double total, SbServices.Plan plan, Config c)
        {
            if (items == null || plan == null) return;
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            var all = (marks ?? Enumerable.Empty<Mark>()).Where(m => m != null && IsKind(m.Kind)).ToList();
            if (all.Count == 0) return;
            if (plan.Count.Length < items.Count) { var grown = new int[items.Count]; Array.Copy(plan.Count, grown, plan.Count.Length); plan.Count = grown; }
            bool many = items.Count > 1;
            if (all.Any(m => m.Kind != Sandblast && PartIn(m.Part, ids) == null))
                plan.Said.Add("A sandblast design or etching on a face page that belongs to no piece of this stone is not on the quote: add it on the quote in DeepCarve.");
            for (int i = 0; i < items.Count && i < ids.Count; i++)
            {
                var mine = all.Where(m => PartIn(m.Part, ids) == ids[i]).ToList();
                if (mine.Count == 0) continue;
                var label = partNames != null && i < partNames.Count && !string.IsNullOrWhiteSpace(partNames[i]) ? partNames[i].Trim() : "Piece " + (i + 1);
                var on = many ? " on " + label : "";
                string dcType;
                try { dcType = dcTypeOf?.Invoke(i); } catch { dcType = null; }
                var needs = Needs(mine, dcType, c, out var unknown);
                foreach (var u in unknown)
                    plan.Said.Add("A " + u + on + " is on a face page whose face is not known, so it is not on the quote: add it on the quote in DeepCarve.");
                if (needs.Count == 0) continue;
                JToken list;
                try { list = servicesOf?.Invoke(i); } catch { list = null; }
                foreach (var n in needs)
                {
                    if (list == null)
                    {
                        plan.NoList.Add(i);
                        plan.Said.Add("DeepCarve's service list could not be read, so the " + n.Words + on + " is not on the quote: add it on the quote in DeepCarve.");
                        continue;
                    }
                    var cell = SbSiteBook.Service(list, n.Service, bracketOf?.Invoke(i));
                    if (cell == null)
                    {
                        plan.Said.Add(SbServices.NoService(n.Service) + ", so the " + n.Words + on + " is not on the quote: add it on the quote in DeepCarve, or set the service in Settings.");
                        continue;
                    }
                    // rate x quantity only: square or linear foot would price the piece's own size, not the art
                    if (cell.Pricing != "perpiece" && cell.Pricing != "perinstance")
                    {
                        plan.Said.Add("DeepCarve's " + n.Service + " service is not priced by count, so the " + n.Words + on + " is not on the quote: add it on the quote in DeepCarve.");
                        continue;
                    }
                    if (!(items[i]["service"] is JArray rows)) items[i]["service"] = rows = new JArray();
                    var name = SbSiteBook.Str(Entries(list).FirstOrDefault(e => SbSiteBook.SameName(SbSiteBook.Str(e, "name"), n.Service)), "name") ?? n.Service;
                    rows.Insert(plan.Count[i], SbServices.Row(cell, name, n.Qty, total));
                    plan.Count[i]++;
                    var said = n.Service + " (" + n.Words + ")" + on + " is on the quote.";
                    plan.Added.Add((i, n.Service, said));
                    plan.Said.Add(said);
                }
            }
        }

        static IEnumerable<JObject> Entries(JToken list)
            => (list as JArray ?? (list as JObject)?["entries"] as JArray ?? ((list as JObject)?["data"] as JObject)?["entries"] as JArray ?? new JArray()).OfType<JObject>();

        /// <summary>
        /// The words for etched portrait panels with no mark: they are not on the quote until marked. Pure.
        /// </summary>
        internal static List<string> Unmarked(IEnumerable<Mark> unmarked, IList<string> partIds, IList<string> partNames)
        {
            var said = new List<string>();
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            foreach (var g in (unmarked ?? Enumerable.Empty<Mark>()).Where(m => m != null).GroupBy(m => PartIn(m.Part, ids) ?? ""))
            {
                int i = ids.IndexOf(g.Key);
                var label = i >= 0 && partNames != null && i < partNames.Count && !string.IsNullOrWhiteSpace(partNames[i]) ? partNames[i].Trim() : i >= 0 ? "Piece " + (i + 1) : "";
                var on = ids.Count > 1 && label.Length > 0 ? " on " + label : "";
                int n = g.Count();
                said.Add((n == 1 ? "An etched panel" : n + " etched panels") + on + (n == 1 ? " has" : " have") +
                         " no kind for the quote, so " + (n == 1 ? "it is" : "they are") + " not on it: select " + (n == 1 ? "it" : "them") +
                         " and use Mark for the quote (Panels > Special panels), then Request Quote again.");
            }
            return said;
        }

        /// <summary>
        /// Round 11 review: the words for marked designs and etched panels that were not counted because they are inside a
        /// PowerClip or hidden (<see cref="Mark.Why"/>), one sentence per piece and reason. Pure (SbArtSelfTest).
        /// </summary>
        internal static List<string> Skipped(IEnumerable<Mark> skipped, IList<string> partIds, IList<string> partNames)
        {
            var said = new List<string>();
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            foreach (var g in (skipped ?? Enumerable.Empty<Mark>()).Where(m => m != null && m.Why != null)
                              .GroupBy(m => (Part: PartIn(m.Part, ids) ?? "", Why: m.Why == "clip" ? "clip" : "hidden")))
            {
                int i = ids.IndexOf(g.Key.Part);
                var label = i >= 0 && partNames != null && i < partNames.Count && !string.IsNullOrWhiteSpace(partNames[i]) ? partNames[i].Trim() : i >= 0 ? "Piece " + (i + 1) : "";
                var on = ids.Count > 1 && label.Length > 0 ? " on " + label : i < 0 ? " on a face page that belongs to no piece of this stone" : "";
                int n = g.Count();
                var what = n == 1 ? "A sandblast design or etching" : n + " sandblast designs or etchings";
                said.Add(g.Key.Why == "clip"
                    ? what + on + (n == 1 ? " is" : " are") + " inside a PowerClip, so " + (n == 1 ? "it is" : "they are") +
                      " not on the quote: take " + (n == 1 ? "it" : "them") + " out of the PowerClip and press Request Quote again, or add " + (n == 1 ? "it" : "them") + " on the quote in DeepCarve."
                    : what + on + (n == 1 ? " is" : " are") + " hidden, so " + (n == 1 ? "it is" : "they are") +
                      " not on the quote: show " + (n == 1 ? "it" : "them") + " and press Request Quote again, or add " + (n == 1 ? "it" : "them") + " on the quote in DeepCarve.");
            }
            return said;
        }

        /// <summary>The builder key of the $0 marker finishing (never a page line: left out of Add in DeepCarve).</summary>
        internal const string EtchedKey = "art.etched", SandblastKeyMark = "art.sandblast";
        internal static bool IsMarkerKey(string key) => key == EtchedKey || key == SandblastKeyMark;

        /// <summary>
        /// DeepCarve's $0 finishing for a piece with an etching ("Etched", finish Polish) or a sandblast design on any face
        /// ("Sandblast Design", finish Dusted), only when <paramref name="rates"/> (the piece's finish-rates list) has a group
        /// of that name. Pure.
        /// </summary>
        internal static List<SbFinishing.Want> MarkerWants(IEnumerable<Mark> marks, string part, IList<string> partIds, JToken rates, Config c)
        {
            var wants = new List<SbFinishing.Want>();
            if (c != null && !c.Markers) return wants;
            var ids = (partIds ?? new List<string>()).Select(x => x ?? "").ToList();
            var mine = (marks ?? Enumerable.Empty<Mark>()).Where(m => m != null && IsKind(m.Kind) && PartIn(m.Part, ids) == (part ?? "")).ToList();
            if (mine.Count == 0) return wants;
            var groups = (rates is JArray a ? a : (rates?["entries"] as JArray) ?? (rates?["data"]?["entries"] as JArray) ?? new JArray()).OfType<JObject>()
                         .Select(g => SbSiteBook.Str(g, "name")).Where(n => n != null).ToList();
            bool Has(string name) => groups.Any(g => SbSiteBook.SameName(g, name));
            if (mine.Any(m => IsEtching(m.Kind)) && Has("Etched"))
                wants.Add(new SbFinishing.Want { Key = EtchedKey, Label = "Etched", Finish = "Polish", Groups = { "Etched" } });
            if (mine.Any(m => m.Kind == Sandblast) && Has("Sandblast Design"))
                wants.Add(new SbFinishing.Want { Key = SandblastKeyMark, Label = "Sandblast Design", Finish = "Dusted", Groups = { "Sandblast Design" } });
            return wants;
        }

        /// <summary>The part ids of the quote's lines, as SbQuote names them (the page's ids; "main" for a one-piece stone with none).</summary>
        internal static List<string> PartIds(List<JObject> parts)
            => parts.Select((p, i) => ((string)p["id"] ?? (parts.Count == 1 ? "main" : "#" + i)).Trim()).ToList();
    }
}
