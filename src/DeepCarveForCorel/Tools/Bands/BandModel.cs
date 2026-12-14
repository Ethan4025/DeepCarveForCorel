using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// A band's record (docs\BandBuilder-Plan.md, B2; 2026-12-14): kept as JSON in the tag DeepCarveSunkBand on the band's
    /// strip, so the band can be opened again, changed and redrawn (BandDraw.Rebuild). The name is new on purpose: it is
    /// not the old builder's DeepCarveBand, nor the Shape Builder's DeepCarveShapeBand.
    ///
    /// Owner, 2026-12-14 (answers to the plan): the pattern's finish is chosen per band ("left standing polished, or blasted
    /// down into the band floor": <see cref="PatternRef.Finish"/>), and so is the fitting ("stretch slightly so whole
    /// sections fit, or keep exact size with cut ends": <see cref="PatternRef.Fit"/>). The name is not part of the band
    /// builder ("After placing the band we will add in the name"), so the record has no name gap. The plan's "sideMargin" is
    /// left out too: a band always runs edge to edge (plan part A) and nothing read it.
    /// </summary>
    internal sealed class BandRecord
    {
        [JsonProperty("v")] public int V = 1;
        /// <summary>The band's own GUID ("N" form). A pasted copy that shares it gets a new one before it is rebuilt.</summary>
        [JsonProperty("id")] public string Id;
        [JsonProperty("piece", NullValueHandling = NullValueHandling.Ignore)] public PieceRef Piece;
        /// <summary>"top" (along the top, at <see cref="Offset"/> below it) or "straight" (at <see cref="Y"/> up from the bottom).</summary>
        [JsonProperty("place")] public string Place = "top";
        [JsonProperty("offset")] public double Offset;
        /// <summary>The band's height across (inches).</summary>
        [JsonProperty("height")] public double Height;
        /// <summary>A straight band: its bottom edge, up from the stone's bottom (inches).</summary>
        [JsonProperty("y")] public double Y;
        /// <summary>"plain" (a frosted sunk strip) or "pattern".</summary>
        [JsonProperty("fill")] public string Fill = "plain";
        [JsonProperty("pattern", NullValueHandling = NullValueHandling.Ignore)] public PatternRef Pattern;
        /// <summary>An end band that wraps onto the front and back (plan B5 step 8; drawn by BandWrap, one piece per face
        /// page, every piece with the same id and this same wrap).</summary>
        [JsonProperty("wrap", NullValueHandling = NullValueHandling.Ignore)] public WrapRef Wrap;
        /// <summary>Which piece of a wrapped band this page holds: "main", "end", "front", "back" (plan B2).</summary>
        [JsonProperty("part")] public string Part = "main";
        /// <summary>
        /// A wrapped band's piece on one face page: the page borders the band carries on across ("left", "right"), so the 3D
        /// proof's carving draws no wall there (plan B5 step 9: "no wall is drawn at a wrapped corner"). Null for a band
        /// that ends on its own face.
        /// </summary>
        [JsonProperty("open", NullValueHandling = NullValueHandling.Ignore)] public List<string> Open;
        /// <summary>
        /// Owner, 2026-12-14 (answer 6 on pricing): "By length, and a check box if it is shape carved. (we will add a feature
        /// for shape carving later)". Ticked in the Band window; the band is then priced on the quote as a shape carved band
        /// (its own DeepCarve service and shop rate, SbBands). Off by default. Nothing is carved differently yet.
        /// </summary>
        [JsonProperty("shapeCarved")] public bool ShapeCarved;
        /// <summary>
        /// The band's running length (inches) along its middle line, worked out when it is drawn: for a band on one face the
        /// strip's length (<see cref="BandGeometry.Strip.Length"/>); for a wrapped band the whole run round every face it
        /// covers (BandRing.Layout.Length), the same on each of its pieces, so the quote counts it once (SbBands). 0 on a
        /// band drawn before 2026-12-14 (the quote then measures its box and says so).
        /// </summary>
        [JsonProperty("length")] public double Length;
        /// <summary>
        /// A wrapped band's piece: its own share of the run (inches, along the middle line, on this face page only), and how
        /// many face pages the band was drawn on. The quote prices the whole run (<see cref="Length"/>) once when it finds
        /// every piece of the band; a copy of only some of its pieces (one pasted on its own, or the copy left with the old id
        /// when the band took a new one) is priced by those pieces' own lengths (SbBands). 0 on a band drawn before.
        /// </summary>
        [JsonProperty("pieceLength", DefaultValueHandling = DefaultValueHandling.Ignore)] public double PieceLength;
        [JsonProperty("pieces", DefaultValueHandling = DefaultValueHandling.Ignore)] public int Pieces;

        /// <summary>The stone piece the band is on (BandKeys): a Shape Builder part, or a face page's outline. Empty for a
        /// plain drawn stone.</summary>
        internal sealed class PieceRef
        {
            [JsonProperty("stone", NullValueHandling = NullValueHandling.Ignore)] public string Stone;
            [JsonProperty("pieceId", NullValueHandling = NullValueHandling.Ignore)] public string PieceId;
            [JsonProperty("partId", NullValueHandling = NullValueHandling.Ignore)] public string PartId;
            [JsonProperty("faceKey", NullValueHandling = NullValueHandling.Ignore)] public string FaceKey;
        }

        internal sealed class PatternRef
        {
            /// <summary>A built-in pattern's key (ShapesMoldings: "greek-key", "egg-dart" ...), or null for a drawn section.</summary>
            [JsonProperty("builtin", NullValueHandling = NullValueHandling.Ignore)] public string Builtin;
            /// <summary>The section frame's id (BandSection.Record.Id): links go by GUID in tags, never by StaticID.</summary>
            [JsonProperty("sectionId", NullValueHandling = NullValueHandling.Ignore)] public string SectionId;
            /// <summary>The centre piece's frame id, or null.</summary>
            [JsonProperty("centreId", NullValueHandling = NullValueHandling.Ignore)] public string CentreId;
            [JsonProperty("gap")] public double Gap;
            [JsonProperty("mirror")] public bool Mirror;
            /// <summary>"whole" (stretch slightly so whole sections fit) or "exact" (keep the size, ends cut). Per band.</summary>
            [JsonProperty("fit")] public string Fit = "whole";
            /// <summary>"raised" (left standing polished, the default: plan part A step 7) or "sunk" (blasted down into the band
            /// floor). Per band (owner, 2026-12-14).</summary>
            [JsonProperty("patternFinish")] public string Finish = "raised";
        }

        internal sealed class WrapRef
        {
            [JsonProperty("endKey")] public string EndKey;
            [JsonProperty("front")] public double Front;
            [JsonProperty("back")] public double Back;
            /// <summary>All the way: a full ring round the tablet (owner, 2026-12-14).</summary>
            [JsonProperty("all")] public bool All;
        }

        [JsonIgnore] public bool Straight => Place == "straight";
        [JsonIgnore] public bool Patterned => Fill == "pattern" && Pattern != null;
        [JsonIgnore] public bool Raised => Pattern == null || Pattern.Finish != "sunk";

        public string ToJson() => JsonConvert.SerializeObject(this);

        public BandRecord Clone() => Parse(ToJson());

        /// <summary>A new band id.</summary>
        internal static string NewId() => Guid.NewGuid().ToString("N");

        /// <summary>The record in a tag, its words put right (unknown words take the defaults), or null when there is none or
        /// it cannot be read.</summary>
        public static BandRecord Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                var r = JsonConvert.DeserializeObject<BandRecord>(json);
                if (r == null || string.IsNullOrEmpty(r.Id)) return null;
                r.Place = r.Place == "straight" ? "straight" : "top";
                r.Fill = r.Fill == "pattern" ? "pattern" : "plain";
                if (string.IsNullOrEmpty(r.Part)) r.Part = "main";
                if (double.IsNaN(r.Length) || double.IsInfinity(r.Length) || r.Length < 0) r.Length = 0;
                if (double.IsNaN(r.PieceLength) || double.IsInfinity(r.PieceLength) || r.PieceLength < 0) r.PieceLength = 0;
                if (r.Pieces < 0) r.Pieces = 0;
                if (r.Open != null)
                {
                    r.Open = r.Open.Where(o => o == "left" || o == "right" || o == "top" || o == "bottom").Distinct().ToList();
                    if (r.Open.Count == 0) r.Open = null;
                }
                if (r.Wrap != null)
                {
                    if (string.IsNullOrWhiteSpace(r.Wrap.EndKey)) r.Wrap = null;
                    else
                    {
                        if (double.IsNaN(r.Wrap.Front) || double.IsInfinity(r.Wrap.Front)) r.Wrap.Front = 0;
                        if (double.IsNaN(r.Wrap.Back) || double.IsInfinity(r.Wrap.Back)) r.Wrap.Back = 0;
                    }
                }
                if (r.Pattern != null)
                {
                    r.Pattern.Fit = r.Pattern.Fit == "exact" ? "exact" : "whole";
                    r.Pattern.Finish = r.Pattern.Finish == "sunk" ? "sunk" : "raised";
                    if (string.IsNullOrWhiteSpace(r.Pattern.Builtin)) r.Pattern.Builtin = null;
                    if (string.IsNullOrWhiteSpace(r.Pattern.SectionId)) r.Pattern.SectionId = null;
                    if (string.IsNullOrWhiteSpace(r.Pattern.CentreId)) r.Pattern.CentreId = null;
                }
                return r;
            }
            catch (Exception ex) { Log.Write("bands: a band record was not read: " + ex.Message); return null; }
        }

        /// <summary>Why this record cannot be drawn, in plain words, or null when it can.</summary>
        public string Refusal()
        {
            if (!(Height > 0)) return "The band height must be more than 0.";
            if (!Straight && Offset < 0) return "The offset from the top cannot be less than 0.";
            if (Straight && Y < 0) return "The height from the bottom cannot be less than 0.";
            if (Fill == "pattern")
            {
                if (Pattern == null || (Pattern.Builtin == null && Pattern.SectionId == null)) return "Pick a pattern, or design your own section.";
                if (Pattern.Builtin != null && BandModel.Builtin(Pattern.Builtin) == null) return "That built-in pattern is not known.";
            }
            if (Wrap != null)
            {
                // plan B5 step 8 (owner, 2026-12-14): "Part way" keeps a distance onto the front and onto the back; "All the
                // way" is a full ring round the tablet
                if (!BandRing.IsEnd(Wrap.EndKey)) return "Only a band on an end of the tablet (its end face page) can wrap onto the front and back.";
                if (!Wrap.All)
                {
                    if (Wrap.Front < 0 || Wrap.Back < 0) return "How far the band goes on to the front and the back cannot be less than 0.";
                    if (Wrap.Front <= 0 && Wrap.Back <= 0) return "Type how far the band goes on to the front or the back, or pick All the way round.";
                }
            }
            return null;
        }
    }

    /// <summary>
    /// The band builder's pure helpers (plan B2/B3/B4; 2026-12-14): the tags, which pasted copies need a new id, the strip
    /// for a record, the built-in patterns as section art, and the pattern of one band laid out per style, each style in
    /// layers whose pieces never overlap (so CorelDRAW can weld them: <see cref="Layers"/>). No CorelDRAW calls here;
    /// <see cref="BandModelSelfTest"/> checks it.
    /// </summary>
    internal static class BandModel
    {
        /// <summary>The band record's tag, on the strip (plan B2).</summary>
        public const string Tag = BandSection.BandRecordTag;
        /// <summary>On every shape a band is made of: "&lt;role&gt; &lt;band id&gt;" (role <see cref="GroupRole"/>,
        /// <see cref="StripRole"/> or <see cref="PatternRole"/>).</summary>
        public const string PartTag = "DeepCarveSunkBandPart";
        public const string GroupRole = "group", StripRole = "strip", PatternRole = "pattern";

        internal static string PartValue(string role, string id) => role + " " + id;

        /// <summary>A part tag's role and band id, or nulls.</summary>
        internal static (string Role, string Id) ReadPart(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return (null, null);
            var t = value.Trim();
            int sp = t.IndexOf(' ');
            if (sp <= 0 || sp == t.Length - 1) return (null, null);
            return (t.Substring(0, sp), t.Substring(sp + 1).Trim());
        }

        /// <summary>
        /// Which bands need a new id (plan B2: a pasted copy keeps its tags, so two bands share an id): every one after the
        /// first with the same id, by index. <paramref name="keep"/> (an index), when given, keeps its id and the others
        /// sharing it are the ones listed.
        /// </summary>
        internal static List<int> Duplicates(IList<string> ids, int keep = -1)
        {
            var result = new List<int>();
            if (ids == null) return result;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (keep >= 0 && keep < ids.Count && !string.IsNullOrEmpty(ids[keep])) seen.Add(ids[keep]);
            for (int i = 0; i < ids.Count; i++)
            {
                if (i == keep || string.IsNullOrEmpty(ids[i])) continue;
                if (!seen.Add(ids[i])) result.Add(i);
            }
            return result;
        }

        /// <summary>The band's strip on a stone outline (plan B4), before it is cut to the outline in CorelDRAW.</summary>
        internal static BandGeometry.Strip StripFor(BandRecord r, ShapesLine outline)
        {
            if (r == null) return new BandGeometry.Strip { Refusal = "The band has no settings." };
            var why = r.Refusal();
            if (why != null) return new BandGeometry.Strip { Refusal = why };
            return r.Straight ? BandGeometry.Straight(outline, r.Y, r.Height) : BandGeometry.AlongTop(outline, r.Offset, r.Height);
        }

        // ------------------------------------------------------------------ finish

        /// <summary>
        /// The finish of a band's pattern (owner, 2026-12-14: chosen per band): left standing polished is K30 and
        /// "Polish letter in panel" (kept at the face by the 3D proof's carve, plan B3; never "Square raised", which stands
        /// 0.125" proud); blasted down into the band floor is K100 and "Double sinkage" (a second sinkage below the floor).
        /// </summary>
        internal static (int K, string Engrave) PatternFinish(bool raised) => raised
            ? (FillsFinish.K(GraniteFinish.Polish), EngravingTypes.PolishInPanel)
            : (FillsFinish.K(GraniteFinish.Lettering), EngravingTypes.DoubleSinkage);

        /// <summary>The strip: frosted (K10) and "Sunk panel" (plan B3, as PanelsBuilder's sunk panel).</summary>
        internal static (int K, string Engrave) StripFinish() => (FillsFinish.K(GraniteFinish.Frost), EngravingTypes.SunkPanel);

        // ------------------------------------------------------------------ built-in patterns

        /// <summary>The built-in patterns a band can repeat: the molding patterns drawn as a repeat (egg-and-dart, dentil,
        /// Greek key, scroll, fluting, serpentine). Ogee and scotia are shaded strips (a proof look, never cut), so not here.</summary>
        internal static IEnumerable<ShapesMoldings.Pattern> Builtins => ShapesMoldings.Patterns.Where(p => !p.Continuous);

        internal static ShapesMoldings.Pattern Builtin(string key) =>
            string.IsNullOrEmpty(key) ? null : Builtins.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// A built-in pattern's repeat as section art for a band <paramref name="height"/> high: the repeat is
        /// height × the pattern's aspect long. Each part (channel, egg, dart ...) is one style; its outline lines are a
        /// drawing look and are left out. Null for an unknown key.
        /// </summary>
        internal static BandGeometry.Art BuiltinArt(string key, double height)
        {
            var pat = Builtin(key);
            if (pat == null || !(height > 0)) return null;
            double w = Math.Max(0.05, height * pat.Aspect);
            var sk = new ShapesSketch((u, v) => (u * w, v * height));
            pat.Unit(sk);
            sk.End();
            var art = new BandGeometry.Art { W = w, H = height };
            foreach (var part in sk.Parts)
            {
                if (part.Ops == 0 || part.Omit || part.K < 0) continue;
                var item = new BandGeometry.ArtItem
                {
                    Style = BandGeometry.StyleKey("K" + part.K.ToString(CultureInfo.InvariantCulture) + " " + part.Name, 0, null),
                    Filled = true,
                    Outline = 0
                };
                item.Subs.AddRange(SubsOf(part.Path));
                if (item.Subs.Count > 0) art.Items.Add(item);
            }
            return art;
        }

        /// <summary>A <see cref="ShapesPath"/> as sub-paths (pure).</summary>
        internal static List<BandGeometry.Sub> SubsOf(ShapesPath path)
        {
            var list = new List<BandGeometry.Sub>();
            BandGeometry.Sub cur = null;
            double x = 0, y = 0;
            foreach (var (op, p) in path.Ops)
            {
                switch (op)
                {
                    case 'M':
                        cur = new BandGeometry.Sub();
                        list.Add(cur);
                        x = p[0]; y = p[1];
                        break;
                    case 'L':
                        if (cur == null) { cur = new BandGeometry.Sub(); list.Add(cur); }
                        cur.Segs.Add(BandGeometry.Seg.Line(x, y, p[0], p[1]));
                        x = p[0]; y = p[1];
                        break;
                    case 'C':
                        if (cur == null) { cur = new BandGeometry.Sub(); list.Add(cur); }
                        cur.Segs.Add(BandGeometry.Seg.Bezier(x, y, p[0], p[1], p[2], p[3], p[4], p[5]));
                        x = p[4]; y = p[5];
                        break;
                    case 'Z':
                        if (cur != null)
                        {
                            cur.Closed = true;
                            if (cur.Segs.Count > 0) { x = cur.Segs[0].X0; y = cur.Segs[0].Y0; }
                        }
                        break;
                }
            }
            list.RemoveAll(s => s.Segs.Count == 0);
            return list;
        }

        // ------------------------------------------------------------------ the pattern of one band

        /// <summary>One style of the pattern: its pieces in layers. In one layer no two pieces' boxes meet or touch, so each
        /// layer is ONE CorelDRAW curve that fills right (its sub-paths never overlap); the layers are then welded together
        /// (pieces that touch across a section's edge join with no seam: plan B4 "Seams").</summary>
        internal sealed class StyleRun
        {
            public string Style;
            public bool Filled;
            public double Outline;
            public readonly List<List<BandGeometry.Sub>> Layers = new List<List<BandGeometry.Sub>>();
            public int Pieces;
        }

        internal sealed class PatternPlan
        {
            public BandGeometry.TilePlan Tiles;
            public readonly List<StyleRun> Styles = new List<StyleRun>();
            public string Refusal;
            /// <summary>Plain words for the band window (the section frame stretched to the band: <see cref="FrameNote"/>).</summary>
            public readonly List<string> Notes = new List<string>();
            /// <summary>For the band window: "12 sections, stretched 2%".</summary>
            public string Summary => Refusal ?? Tiles?.Summary;
        }

        /// <summary>
        /// Band builder review, 2026-12-14: the section is drawn the band's height across whatever its frame's height, so a
        /// frame that is not as high as the band says so: "The section frame is 1.5 in high; the section is stretched to the
        /// 2 in band." (squeezed when the frame is higher). Null when they match (to 0.01 in). Pure.
        /// </summary>
        internal static string FrameNote(double frameHeight, double bandHeight)
        {
            if (!(frameHeight > 0) || !(bandHeight > 0) || Math.Abs(frameHeight - bandHeight) < 0.01) return null;
            string In(double v) => v.ToString("0.##", CultureInfo.InvariantCulture) + " in";
            return "The section frame is " + In(frameHeight) + " high; the section is " + (frameHeight < bandHeight ? "stretched" : "squeezed")
                   + " to the " + In(bandHeight) + " band.";
        }

        /// <summary>
        /// The pattern of a band (plan B4 "Repeat plan" and "Mapping"; B5 step 5): the sections laid along the strip's middle
        /// (whole or exact, mirror, centre piece: the record's choices), each section's shapes bent along the band (exact for
        /// a straight band) and the centre piece placed in its slot; then, per style, the pieces (one shape of one section)
        /// sorted into layers that never overlap (<see cref="Layers"/>). The art's height is the band's height across.
        /// </summary>
        internal static PatternPlan Pattern(BandGeometry.Strip strip, BandRecord rec, BandGeometry.Art section, BandGeometry.Art centre)
        {
            var plan = new PatternPlan();
            if (strip == null || strip.Refusal != null) { plan.Refusal = strip?.Refusal ?? "The band has no strip."; return plan; }
            if (rec?.Pattern == null) { plan.Refusal = "The band has no pattern."; return plan; }
            if (section == null || !(section.W > 0) || !(section.H > 0)) { plan.Refusal = "The section has no size."; return plan; }
            if (section.Items.Count == 0) { plan.Refusal = "The section is empty. Draw one section inside its frame first."; return plan; }
            var frameNote = FrameNote(section.H, strip.Height);
            if (frameNote != null) plan.Notes.Add(frameNote);
            bool hasCentre = centre != null && centre.W > 0 && centre.H > 0 && centre.Items.Count > 0;
            var o = new BandGeometry.TileOptions
            {
                Width = section.W,
                Gap = Math.Max(0, rec.Pattern.Gap),
                Whole = rec.Pattern.Fit != "exact",
                Centre = hasCentre ? centre.W : 0,
                Mirror = rec.Pattern.Mirror
            };
            plan.Tiles = BandGeometry.PlanTiles(strip.Length, o);
            if (plan.Tiles.Refusal != null) { plan.Refusal = plan.Tiles.Refusal; return plan; }

            double h = strip.Height, s0 = strip.S0;
            bool affine = !strip.Bends;
            double step = Math.Max(0.02, Math.Min(0.1, h / 8));
            var pieces = new Dictionary<string, (BandGeometry.ArtItem First, List<List<BandGeometry.Sub>> List)>(StringComparer.Ordinal);
            var order = new List<string>();
            void Place(BandGeometry.Art art, double a, double b, bool mirror)
            {
                var band = BandGeometry.AlongLine(strip.Middle, s0 + a, s0 + b, h);
                Func<double, double, (double X, double Y)> map = (x, y) => band(mirror ? 1 - x / art.W : x / art.W, y / art.H);
                foreach (var item in art.Items)
                {
                    var key = item.Style ?? "";
                    if (!pieces.TryGetValue(key, out var run)) { run = (item, new List<List<BandGeometry.Sub>>()); pieces[key] = run; order.Add(key); }
                    var mapped = BandGeometry.Warp(item.Subs, map, step, affine);
                    if (mapped.Count > 0) run.List.Add(mapped);
                }
            }
            foreach (var t in plan.Tiles.Tiles) Place(section, t.S0, t.S1, t.Mirrored);
            if (hasCentre && plan.Tiles.Centre != null) Place(centre, plan.Tiles.Centre.Value.S0, plan.Tiles.Centre.Value.S1, false);

            foreach (var key in order)
            {
                var (first, list) = pieces[key];
                var run = new StyleRun { Style = key, Filled = first.Filled, Outline = first.Outline, Pieces = list.Count };
                // a stroke is as wide as it is drawn: two pieces closer than that meet once stroked
                run.Layers.AddRange(Layers(list, Math.Max(1e-3, first.Outline)));
                plan.Styles.Add(run);
            }
            return plan;
        }

        /// <summary>
        /// Sorts pieces (each a list of sub-paths) into layers so that in one layer no two pieces' boxes overlap or come
        /// within <paramref name="touch"/> of each other (pure; boxes take bezier handles in, so they are never too small).
        /// Pieces are taken left to right; each goes in the first layer it fits. A band's sections touch only their
        /// neighbours, so a plain repeat takes two layers. Every piece is in exactly one layer, in the order given.
        /// </summary>
        internal static List<List<BandGeometry.Sub>> Layers(IList<List<BandGeometry.Sub>> pieces, double touch = 1e-3)
        {
            var result = new List<List<BandGeometry.Sub>>();
            if (pieces == null || pieces.Count == 0) return result;
            var boxes = pieces.Select(BoxOf).ToList();
            var byLeft = Enumerable.Range(0, pieces.Count).OrderBy(i => boxes[i].L).ThenBy(i => i).ToList();
            var layerOf = new int[pieces.Count];
            var active = new List<List<int>>();
            foreach (int i in byLeft)
            {
                var b = boxes[i];
                int chosen = -1;
                for (int k = 0; k < active.Count && chosen < 0; k++)
                {
                    active[k].RemoveAll(j => boxes[j].R < b.L - touch);
                    if (!active[k].Any(j => Meet(boxes[j], b, touch))) chosen = k;
                }
                if (chosen < 0) { active.Add(new List<int>()); chosen = active.Count - 1; }
                active[chosen].Add(i);
                layerOf[i] = chosen;
            }
            for (int k = 0; k < active.Count; k++) result.Add(new List<BandGeometry.Sub>());
            for (int i = 0; i < pieces.Count; i++) result[layerOf[i]].AddRange(pieces[i]);
            return result;
        }

        internal static bool Meet((double L, double B, double R, double T) a, (double L, double B, double R, double T) b, double touch) =>
            a.L <= b.R + touch && b.L <= a.R + touch && a.B <= b.T + touch && b.B <= a.T + touch;

        /// <summary>The box of sub-paths (nodes and handles; pure).</summary>
        internal static (double L, double B, double R, double T) BoxOf(IEnumerable<BandGeometry.Sub> subs)
        {
            double l = double.MaxValue, b = double.MaxValue, r = double.MinValue, t = double.MinValue;
            void Add(double x, double y) { if (x < l) l = x; if (x > r) r = x; if (y < b) b = y; if (y > t) t = y; }
            foreach (var s in subs)
                foreach (var g in s.Segs)
                {
                    Add(g.X0, g.Y0); Add(g.X1, g.Y1);
                    if (g.Curve) { Add(g.C1X, g.C1Y); Add(g.C2X, g.C2Y); }
                }
            return l > r ? (0, 0, 0, 0) : (l, b, r, t);
        }
    }
}
