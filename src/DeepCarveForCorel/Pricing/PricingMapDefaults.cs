using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Pricing
{
    /// <summary>
    /// The built-in finishing rules: which DeepCarve finishing group, side and quantity each face, edge and addition of a
    /// Shape Builder piece is, when the shop's Pricing docker has no confirmed row for it (docs\Pricing-Docker-Plan.md E2.4,
    /// E3.1). These are SbFinishing's MapFace, MapEdge, MapAddition and TopGroups of 2026-12-08, moved here unchanged except
    /// for the owner's two rules of 2026-12-09:
    ///  - French Curve and Gothic tops are priced as a Half Serp top (owner, 2026-12-09);
    ///  - a tablet end that is not straight (tapered in or out, convex, concave) is sent as DeepCarve's "Tapered Sides" (or
    ///    "Taper Sides") when DeepCarve has it, else as a plain Straight Side with Factor 1.5: the quote note says "x 1.5". The
    ///    add-on never multiplies a price (owner, 2026-12-09).
    /// and the owner's answers of 2026-12-09 to docs\Night-Queue.md question 2:
    ///  - a Base's top is DeepCarve's "Flat Top" ("a base flat top is fine"); "Face" only when DeepCarve has no Base Flat Top;
    ///  - a 2" margin on a Tablet costs nothing ("you can set the price to 0, there are no 2" margins on a tablet"): it is
    ///    never asked of DeepCarve and never held back as missing, only logged (<see cref="NoCharge"/>).
    /// It also names each row (<see cref="RowOf"/>: the key the Pricing docker and the shop's table use) and lists every
    /// row the builder can send, per item type (<see cref="Catalogue"/>). Pure: no calls, no settings, no CorelDRAW.
    /// </summary>
    internal static class PricingMapDefaults
    {
        /// <summary>The item types whose finishing the docker lists (CertainItemTypes' DeepCarve names, in this order).</summary>
        internal static readonly string[] ItemTypes = { "Tablet", "Base", "Bevel", "Flush", "Slant", "Bench Top" };

        /// <summary>The factor said in the quote note for a non-straight tablet end priced as Straight Side (owner, 2026-12-09).</summary>
        internal const double EndFactor = 1.5;

        /// <summary>The groups a non-straight tablet end is tried as, in order (owner, 2026-12-09). Factor only on the last.</summary>
        internal static readonly string[] EndGroups = { "Tapered Sides", "Taper Sides", "Straight Side" };

        /// <summary>The reason of a row that costs nothing and is never sent (owner, 2026-12-09: a 2" margin on a Tablet).
        /// SbFinishing leaves it off quietly (logged only): never "Not on the quote", never a missing DeepCarve rate.</summary>
        internal const string NoCharge = "No charge: there are no 2\" margins on a tablet (owner, 2026-12-09)";

        /// <summary>Owner, 2026-12-10 (third review): a border's margin (the scalloped border's bevelled margin) is part of the
        /// border on DeepCarve, "a row of scallops with a bevelled margin". Sent on its own it was a second Scalloped Border
        /// entry, and DeepCarve billed the border twice. Left off quietly as NoCharge is; a shop's own row for it still wins.</summary>
        internal const string WithBorder = "Part of the border on DeepCarve: a border's margin is not sent on its own (owner, 2026-12-10)";

        /// <summary>The groups a Base's top is tried as, in order (owner, 2026-12-09: "a base flat top is fine").</summary>
        internal static readonly string[] BaseTopGroups = { "Flat Top", "Face" };

        static string S(JToken o, string n) => SbSiteBook.Str(o, n);

        internal static readonly string[] SideNames = { "top", "bottom", "left", "right", "front", "back" };

        // ------------------------------------------------------------------ the rules (moved from SbFinishing)

        /// <summary>The Tablet (or Slant) top group of a top shape: the builder's own shapes by name; a shop's own shape by
        /// its name, or its name plus " Top" (exact names only). Empty when the shape has no DeepCarve group.</summary>
        public static List<string> TopGroups(JObject shape, string fallback)
        {
            var id = S(shape, "top");
            var name = S(shape, "topName");
            switch (id)
            {
                case null: case "": return fallback == null ? new List<string>() : new List<string> { fallback };
                case "top:flat": return new List<string> { "Flat Top" };
                case "top:serp": return new List<string> { "Serp Top" };
                case "top:oval": return new List<string> { "Oval Top" };
                case "top:halfserp": return new List<string> { "Half Serp Top" };
                // the builder calls it "Rooftop (Gable)"; DeepCarve has both Roof Top and Gable Top: Gable Top is used
                case "top:gable": return new List<string> { "Gable Top" };
                // owner, 2026-12-09: French Curve and Gothic tops are priced the same as a Half Serp top
                case "top:french": case "top:gothic": return new List<string> { "Half Serp Top" };
            }
            if (string.IsNullOrWhiteSpace(name)) return new List<string>();
            var n = name.Trim();
            return n.EndsWith(" Top", StringComparison.OrdinalIgnoreCase) ? new List<string> { n } : new List<string> { n, n + " Top" };
        }

        static bool StraightSide(string sideType) => string.IsNullOrEmpty(sideType) || sideType == "side:straight";

        // an edge's two faces, from { faces: [a, b] } or { edge: "a~b" }
        internal static List<string> EdgeFaces(JObject ask)
        {
            if (ask["faces"] is JArray fa) return fa.Select(x => (string)x).Where(x => x != null).ToList();
            var e = S(ask, "edge");
            return e == null ? new List<string>() : e.Split('~').ToList();
        }

        static bool IsEdge(JObject ask, string type, string group)
            => S(ask, "type") == type || S(ask, "group") == group;

        // the margin's size: "2" (an empty size is the margin's own default, 2")
        internal static bool TwoInch(JObject ask)
        {
            var s = (S(ask, "size") ?? "").Trim();
            if (s.Length == 0) return true;
            var first = s.Split('x', 'X', '×')[0].Trim().TrimEnd('"');
            return double.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && Math.Abs(v - 2) < 0.001;
        }

        /// <summary>A billed face: its group(s) and side through <paramref name="group"/>, or the reason it has none.
        /// <paramref name="factor"/> is told 1.5 for a non-straight tablet end (owner, 2026-12-09).</summary>
        internal static string MapFace(string type, string face, JObject shape, Action<string, string[]> group, Action<double> factor = null)
        {
            bool special = S(shape, "outline") == "special";
            switch (type)
            {
                case "Tablet":
                    switch (face)
                    {
                        case "front": group("front", new[] { "Face" }); return null;
                        case "back": group("back", new[] { "Back" }); return null;
                        case "top":
                            if (special) return "A special outline's top has no DeepCarve finishing group";
                            var tops = TopGroups(shape, "Flat Top");
                            if (tops.Count == 0) return "The " + (S(shape, "topName") ?? "top") + " shape has no DeepCarve top group";
                            group("top", tops.ToArray()); return null;
                        case "left": case "right":
                            if (special) return "A special outline's ends have no DeepCarve finishing group";
                            if (!StraightSide(S(shape, face)))
                            {
                                // owner, 2026-12-09: tapered, convex and concave ends are 1.5 x the Straight Side price in DeepCarve
                                // once DeepCarve has them; until then a plain Straight Side, and the quote note says "x 1.5"
                                group(face, EndGroups);
                                factor?.Invoke(EndFactor);
                                return null;
                            }
                            group(face, new[] { "Straight Side" }); return null;
                        case "bottom": return "A tablet's bottom has no DeepCarve finishing group";
                        default: return "A recessed wing face has no DeepCarve finishing group";
                    }
                case "Base": case "Flush": case "Bevel":
                    switch (face)
                    {
                        case "top":
                            // a Bevel with an oval top: the Oval Top group in place of Face (FinishingMatch question 7: not both)
                            if (type == "Bevel" && S(shape, "top") == "top:oval") { group("top", new[] { "Oval Top" }); return null; }
                            // owner, 2026-12-09: a base's top is DeepCarve's Flat Top (Face only when DeepCarve has no Base Flat Top)
                            if (type == "Base") { group("top", BaseTopGroups); return null; }
                            group("top", new[] { "Face" }); return null;
                        case "front": case "back": case "left": case "right": group(face, new[] { "Straight Side" }); return null;
                        case "bottom": return "A bottom has no DeepCarve finishing group";
                        default: return "This face has no DeepCarve finishing group";
                    }
                case "Slant":
                    switch (face)
                    {
                        case "face": group("front", new[] { "Face" }); return null;
                        case "back": group("back", new[] { "Back" }); return null;
                        case "frontNosing": group("front", new[] { "Front Nosing" }); return null;
                        case "topNosing":
                            var tops = TopGroups(shape, "Flat Top");
                            if (tops.Count == 0) return "The " + (S(shape, "topName") ?? "top") + " shape has no DeepCarve top group";
                            group("top", tops.ToArray()); return null;
                        // Straight Sides is priced per piece: both ends are one line
                        case "left": case "right": group(face, new[] { "Straight Sides" }); return null;
                        default: return "A slant's bottom has no DeepCarve finishing group";
                    }
                default:
                    return type.Length == 0 ? "This piece has no DeepCarve item type" : "Finishing on a " + type + " is not matched to DeepCarve yet";
            }
        }

        internal static string MapEdge(string type, JObject ask, Action<string, string[]> group)
        {
            var faces = EdgeFaces(ask);
            if (faces.Count != 2) return "This edge has no DeepCarve finishing group";
            bool margin = IsEdge(ask, "edge:margin", "e_margin");
            bool pencil = IsEdge(ask, "edge:pencil", "e_pencil");
            string Other(string top) => faces[0] == top ? faces[1] : faces[1] == top ? faces[0] : null;
            switch (type)
            {
                case "Base": case "Bevel": case "Flush":
                {
                    var side = Other("top");
                    if (side != "front" && side != "back" && side != "left" && side != "right") return "Only the top edges have a DeepCarve edge group";
                    // owner, 2026-12-10: the Bevel Front edge (2" in, down to a nosing) is DeepCarve's Bevel Front on a base
                    if (IsEdge(ask, "edge:bevelfront", "e_bevelfront")) { if (type != "Base") return "Only a base has a DeepCarve Bevel Front group"; group(side, new[] { "Bevel Front" }); return null; }
                    if (margin && TwoInch(ask)) { group(side, new[] { "2\" Margins" }); return null; }
                    if (pencil && type == "Flush") { group(side, new[] { "Pencil Round" }); return null; }
                    return margin ? "Only a 2\" margin has a DeepCarve group" : "This edge has no DeepCarve finishing group";
                }
                case "Slant":
                {
                    // the slant face's end edges; its nosing edges have no DeepCarve side
                    var side = Other("face");
                    if (side != "left" && side != "right") return "Only the slant face's end edges have a DeepCarve edge group";
                    if (margin && TwoInch(ask)) { group(side, new[] { "2\" Margins" }); return null; }
                    return margin ? "Only a 2\" margin has a DeepCarve group" : "This edge has no DeepCarve finishing group";
                }
                case "Tablet":
                {
                    // owner, 2026-12-08: a tablet's chamfers and bevels (the face pages "Front/Right E", "Front/Top Edg") are
                    // DeepCarve's Chamfers, on the side the edge runs along (top, left or right; linear foot, so one entry
                    // holds every side); a margin is 2" Margins. Before, every tablet edge was Add in DeepCarve.
                    string side = Other("front") ?? Other("back");
                    if (side != "top" && side != "left" && side != "right") return "Only the edges of a tablet's front and back have a DeepCarve edge group";
                    if (IsEdge(ask, "edge:bevel", "e_bevel") || IsEdge(ask, "edge:dimchamfer", "e_dimchamfer")) { group(side, new[] { "Chamfers", "Chamfer" }); return null; }
                    // owner, 2026-12-09: "you can set the price to 0, there are no 2" margins on a tablet": no charge, never sent
                    if (margin && TwoInch(ask)) return NoCharge;
                    return margin ? "Only a 2\" margin has a DeepCarve group" : "This edge has no DeepCarve finishing group";
                }
                default:
                    return "This edge has no DeepCarve finishing group";
            }
        }

        // the DeepCarve group of a Shape Builder border's finishing group (sb-data.js DEF_MEMBERS b_scallop, b_shell)
        static string BorderGroup(string group)
        {
            switch (group)
            {
                case "b_scallop": return "Scalloped Border";
                case "b_shell": return "Shell Rock Border";
                default: return null;
            }
        }

        // a border ask's name for its row key: its group without "b_", else its type without "border:"
        static string BorderName(JObject ask)
        {
            var g = S(ask, "group");
            if (g != null && g.StartsWith("b_", StringComparison.Ordinal)) return g.Substring(2);
            var t = S(ask, "type");
            if (t != null && t.StartsWith("border:", StringComparison.Ordinal)) return t.Substring(7);
            return t ?? g ?? "other";
        }

        /// <summary>
        /// Owner, 2026-12-10: a Shape Builder border (on the face of an upright piece, per linear foot): its group b_scallop
        /// is DeepCarve's "Scalloped Border" and b_shell "Shell Rock Border", on the front, as MapEdge matches e_bevelfront to
        /// "Bevel Front". The scalloped border's bevelled margin (part "margin") is part of the border there (WithBorder).
        /// A border type of the shop's own with another group, or none, has no DeepCarve group.
        /// </summary>
        internal static string MapBorder(string type, JObject ask, Action<string, string[]> group)
        {
            var g = BorderGroup(S(ask, "group"));
            if (g == null) return "This border has no DeepCarve finishing group";
            if (S(ask, "part") == "margin") return WithBorder;
            group("front", new[] { g });
            return null;
        }

        /// <summary>Owner, 2026-12-10 (third review): the faces a border's ask is on (its "faces": the front, or the front and
        /// the back), as the sides of its DeepCarve entry, so a band on both faces is billed on both. The front when none.</summary>
        internal static List<string> BorderSides(JObject ask)
        {
            var f = (ask?["faces"] as JArray)?.Select(x => (x?.ToString() ?? "").Trim().ToLowerInvariant()).Where(x => x == "front" || x == "back").Distinct().ToList();
            return f != null && f.Count > 0 ? f : new List<string> { "front" };
        }

        internal static string MapAddition(string type, string addition, string variant, Action<string, string[]> group)
        {
            switch (type + "|" + addition)
            {
                case "Tablet|notch":
                    switch ((variant ?? "center").ToLowerInvariant())
                    {
                        case "end": group(null, new[] { "End Notch" }); return null;
                        case "deep": group(null, new[] { "Deep Notch" }); return null;
                        default: group(null, new[] { "Notch (up to 3\")", "Notch" }); return null;
                    }
                // a name chamfer runs along the top of the tablet (linear foot, the top's length)
                case "Tablet|nameChamfer": group("top", new[] { "Chamfers" }); return null;
                case "Tablet|spotJoint": group(null, new[] { "Spot Joint" }); return null;
                case "Base|bevelFront": group("front", new[] { "Bevel Front" }); return null;
                case "Bevel|dowel": case "Flush|dowel": group(null, new[] { "Dowel Hole" }); return null;
            }
            return "This addition has no DeepCarve finishing group";
        }

        // ------------------------------------------------------------------ the row of a builder line (for the shop's table)

        /// <summary>One builder line's row in the Pricing docker: its kind (face, top, end, edge, addition), key and the
        /// side a confirmed row puts it on (null: no side, e.g. an addition).</summary>
        internal sealed class RowRef
        {
            public string Kind, Key, Side;
        }

        // the row key of a top shape: the builder's own "top:..." id; a shop's own shape by its name
        static string TopKey(JObject shape)
        {
            var id = S(shape, "top");
            if (string.IsNullOrEmpty(id)) return "top:flat";
            if (id.StartsWith("top:", StringComparison.Ordinal)) return id;
            return "top:custom:" + (S(shape, "topName") ?? id).Trim();
        }

        static string EdgeName(JObject ask)
        {
            var t = S(ask, "type");
            if (t != null && t.StartsWith("edge:", StringComparison.Ordinal)) return t.Substring(5);
            var g = S(ask, "group");
            if (g != null && g.StartsWith("e_", StringComparison.Ordinal)) return g.Substring(2);
            return t ?? g ?? "other";
        }

        /// <summary>
        /// The Pricing docker row of one finishing ask of a piece of DeepCarve item type <paramref name="type"/>: the same
        /// row the docker lists (<see cref="Catalogue"/>), so a confirmed row there is found for it. Pure.
        /// </summary>
        internal static RowRef RowOf(string type, JObject ask, JObject shape)
        {
            var kind = S(ask, "kind");
            var r = new RowRef();
            if (kind == "face")
            {
                var face = S(ask, "face") ?? "";
                bool special = S(shape, "outline") == "special";
                r.Side = SideNames.Contains(face) ? face : null;
                switch (type)
                {
                    case "Tablet":
                        if (face == "front" || face == "back") { r.Kind = "face"; r.Key = "face:" + face; }
                        else if (face == "top") { r.Kind = "top"; r.Key = special ? "top:special" : TopKey(shape); }
                        else if (face == "left" || face == "right")
                        {
                            r.Kind = "end";
                            var st = S(shape, face);
                            r.Key = special ? "end:special" : "end:" + (string.IsNullOrEmpty(st) ? "straight" : st.StartsWith("side:", StringComparison.Ordinal) ? st.Substring(5) : st);
                        }
                        else if (face == "bottom") { r.Kind = "face"; r.Key = "face:bottom"; }
                        else { r.Kind = "face"; r.Key = "face:wing"; r.Side = null; }
                        return r;
                    case "Slant":
                        r.Kind = "face";
                        switch (face)
                        {
                            case "face": r.Key = "face:face"; r.Side = "front"; return r;
                            case "back": r.Key = "face:back"; return r;
                            case "frontNosing": r.Key = "face:frontNosing"; r.Side = "front"; return r;
                            case "topNosing": r.Kind = "top"; r.Key = TopKey(shape); r.Side = "top"; return r;
                            case "left": case "right": r.Key = "face:ends"; return r;
                            default: r.Key = "face:bottom"; r.Side = null; return r;
                        }
                    default:
                        // Base, Flush, Bevel, Bench Top and any other
                        r.Kind = "face";
                        if (face == "top")
                        {
                            if (type == "Bevel" && S(shape, "top") == "top:oval") { r.Kind = "top"; r.Key = "top:oval"; }
                            else r.Key = "face:top";
                        }
                        else if (face == "front" || face == "back" || face == "left" || face == "right") r.Key = "face:sides";
                        else if (face == "bottom") r.Key = "face:bottom";
                        else { r.Key = "face:" + (face.Length == 0 ? "other" : face); r.Side = null; }
                        return r;
                }
            }
            if (kind == "edge")
            {
                r.Kind = "edge";
                var name = EdgeName(ask);
                r.Key = "edge:" + name + (name == "margin" ? (TwoInch(ask) ? ":2" : ":other") : "");
                var faces = EdgeFaces(ask);
                string Other(string top) => faces.Count != 2 ? null : faces[0] == top ? faces[1] : faces[1] == top ? faces[0] : null;
                string side;
                switch (type)
                {
                    case "Slant": side = Other("face"); if (side != "left" && side != "right") side = null; break;
                    case "Tablet": side = Other("front") ?? Other("back"); if (side != "top" && side != "left" && side != "right") side = null; break;
                    default: side = Other("top"); if (side != "front" && side != "back" && side != "left" && side != "right") side = null; break;
                }
                r.Side = side;
                return r;
            }
            if (kind == "border")
            {
                // owner, 2026-12-10: "border:scallop", and "border:scallop:margin" for its bevelled margin
                r.Kind = "border";
                r.Key = "border:" + BorderName(ask) + (S(ask, "part") == "margin" ? ":margin" : "");
                r.Side = "front";
                return r;
            }
            if (kind == "addition")
            {
                r.Kind = "addition";
                var add = S(ask, "addition") ?? "other";
                r.Key = "add:" + add + (add == "notch" ? ":" + (S(ask, "variant") ?? "center").ToLowerInvariant() : "");
                r.Side = type == "Tablet" && add == "nameChamfer" ? "top" : type == "Base" && add == "bevelFront" ? "front" : null;
                return r;
            }
            r.Kind = kind ?? "other";
            r.Key = "other:" + (kind ?? "");
            return r;
        }

        // ------------------------------------------------------------------ the built-in answer of one row

        /// <summary>The built-in groups (in the order tried), side, factor and reason (null when it has a group) of one row.</summary>
        internal sealed class Pick
        {
            public List<string> Groups = new List<string>();
            public string Side, Why;
            public double Factor = 1;
        }

        /// <summary>The built-in rule for one finishing ask (face, edge or addition) of a piece of <paramref name="type"/>. Pure.</summary>
        internal static Pick BuiltIn(string type, JObject ask, JObject shape)
        {
            var p = new Pick();
            void Group(string side, params string[] groups) { p.Groups.AddRange(groups); if (side != null) p.Side = side; }
            var kind = S(ask, "kind");
            if (kind == "face") p.Why = MapFace(type ?? "", S(ask, "face"), shape, Group, f => p.Factor = f);
            else if (kind == "edge") p.Why = MapEdge(type ?? "", ask, Group);
            else if (kind == "addition") p.Why = MapAddition(type ?? "", S(ask, "addition"), S(ask, "variant"), Group);
            else if (kind == "border") p.Why = MapBorder(type ?? "", ask, Group);
            else p.Why = "This has no DeepCarve finishing group";
            if (p.Why == null && p.Groups.Count == 0) p.Why = "This has no DeepCarve finishing group";
            return p;
        }

        // ------------------------------------------------------------------ every row the builder can send (the docker's list)

        /// <summary>One row of the Finishes tab: item type, kind, key, our words, and a sample ask (to work out its built-in answer).</summary>
        internal sealed class CatalogueRow
        {
            public string ItemType, Kind, Key, Name;
            public JObject Ask, Shape;
        }

        // the builder's additions (ui\shapebuilder\sb-data.js DEF_ADDS), with the notch's three kinds
        static readonly (string Id, string Name)[] Additions =
        {
            ("notch:center", "Notch (center)"), ("notch:end", "Notch (end)"), ("notch:deep", "Notch (deep)"),
            ("nameChamfer", "Name Chamfer"), ("spotJoint", "Spot Joint"), ("bevelFront", "Bevel Front or Chamfer"), ("dowel", "Dowel or Lug Hole"),
            ("flutes", "Flutes"), ("cutout", "Wire Saw Cut-Out"), ("dropWash", "Drop Wash"), ("facets", "Facets"), ("pencilRound", "Pencil Round"),
            ("recess", "Recessed Area on Face"), ("stipple", "Stipple or Thermal Finish"), ("taperedEnds", "Tapered Ends"), ("coreHole", "Core Hole"),
            ("ceramic", "Ceramic Picture Recess"), ("vaseCut", "Vase Cut"), ("wings", "Recessed Wings")
        };

        // the builder's edges (sb-data.js edge:*), the margin split by size (only a 2" margin has a DeepCarve group)
        static readonly (string Id, string Name)[] Edges =
        {
            ("margin:2", "2\" Margin edge"), ("margin:other", "Margin edge (not 2\")"), ("bevel", "Bevel or Chamfer edge"), ("bevelfront", "Bevel Front edge"),
            ("dimchamfer", "Diminishing Chamfer edge"), ("pencil", "Pencil Round edge"), ("wash", "Drop Wash edge"), ("og", "OG Edge")
        };

        // the builder's borders (sb-data.js border:*, by their groups b_scallop and b_shell), the scalloped one's margin
        static readonly (string Id, string Name)[] Borders =
        {
            ("scallop", "Scalloped Border"), ("scallop:margin", "Scalloped Border margin"), ("shell", "Shell Rock Border")
        };

        // the builder's top shapes (sb-data.js top:*)
        static readonly (string Id, string Name)[] Tops =
        {
            ("top:flat", "Flat Top"), ("top:serp", "Serp Top"), ("top:oval", "Oval Top"), ("top:halfserp", "Half Serp"),
            ("top:gable", "Rooftop (Gable)"), ("top:french", "French Curve (3/4 Serp)"), ("top:gothic", "Gothic Top")
        };

        static readonly (string Id, string Name)[] Ends =
        {
            ("straight", "Straight end"), ("taperIn", "Tapered In end"), ("taperOut", "Tapered Out end"), ("convex", "Convex end"), ("concave", "Concave end")
        };

        static JObject Face(string face) => new JObject { ["kind"] = "face", ["face"] = face };

        /// <summary>Every finishing row the builder can send for one DeepCarve item type, in the docker's order. Pure.</summary>
        internal static List<CatalogueRow> Catalogue(string type)
        {
            var list = new List<CatalogueRow>();
            void Add(string kind, string key, string name, JObject ask, JObject shape = null)
                => list.Add(new CatalogueRow { ItemType = type, Kind = kind, Key = key, Name = name, Ask = ask, Shape = shape ?? new JObject() });
            string edgeA, edgeB;
            switch (type)
            {
                case "Tablet":
                    Add("face", "face:front", "Front face", Face("front"));
                    Add("face", "face:back", "Back face", Face("back"));
                    foreach (var t in Tops) Add("top", t.Id, "Top: " + t.Name, Face("top"), new JObject { ["top"] = t.Id, ["topName"] = t.Name });
                    Add("top", "top:special", "Top of a special outline", Face("top"), new JObject { ["outline"] = "special" });
                    foreach (var e in Ends) Add("end", "end:" + e.Id, e.Name, Face("left"), new JObject { ["left"] = "side:" + e.Id });
                    Add("end", "end:special", "Ends of a special outline", Face("left"), new JObject { ["outline"] = "special" });
                    Add("face", "face:bottom", "Bottom", Face("bottom"));
                    Add("face", "face:wing", "Recessed wing face", Face("wingL"));
                    // owner, 2026-12-10: the builder's borders (sb-data.js border:*; a tablet's face) and the scalloped margin
                    foreach (var b in Borders)
                    {
                        var parts = b.Id.Split(':');
                        var ask = new JObject { ["kind"] = "border", ["type"] = "border:" + parts[0], ["group"] = "b_" + parts[0], ["part"] = parts.Length > 1 ? parts[1] : "border" };
                        Add("border", "border:" + b.Id, b.Name, ask);
                    }
                    edgeA = "front"; edgeB = "top";
                    break;
                case "Slant":
                    Add("face", "face:face", "Slant face", Face("face"));
                    Add("face", "face:back", "Back", Face("back"));
                    Add("face", "face:frontNosing", "Front nosing", Face("frontNosing"));
                    foreach (var t in Tops) Add("top", t.Id, "Top nosing: " + t.Name, Face("topNosing"), new JObject { ["top"] = t.Id, ["topName"] = t.Name });
                    Add("face", "face:ends", "Ends", Face("left"));
                    Add("face", "face:bottom", "Bottom", Face("bottom"));
                    edgeA = "left"; edgeB = "face";
                    break;
                default:
                    Add("face", "face:top", "Top", Face("top"));
                    if (type == "Bevel") Add("top", "top:oval", "Oval top", Face("top"), new JObject { ["top"] = "top:oval" });
                    Add("face", "face:sides", "Front, back and ends", Face("front"));
                    Add("face", "face:bottom", "Bottom", Face("bottom"));
                    edgeA = "front"; edgeB = "top";
                    break;
            }
            foreach (var e in Edges)
            {
                var name = e.Id.StartsWith("margin", StringComparison.Ordinal) ? "margin" : e.Id;
                var ask = new JObject { ["kind"] = "edge", ["faces"] = new JArray(edgeA, edgeB), ["type"] = "edge:" + name };
                if (name == "margin") ask["size"] = e.Id == "margin:2" ? "2" : "1";
                Add("edge", "edge:" + e.Id, e.Name, ask);
            }
            foreach (var a in Additions)
            {
                var parts = a.Id.Split(':');
                var ask = new JObject { ["kind"] = "addition", ["addition"] = parts[0] };
                if (parts.Length > 1) ask["variant"] = parts[1];
                Add("addition", "add:" + a.Id, a.Name, ask);
            }
            return list;
        }

        /// <summary>The builder's own finishes (sb-data.js DEF_FIN; Starburst is a service, not a finish) and their
        /// built-in DeepCarve finish types.</summary>
        internal static readonly (string Id, string Name)[] Finishes =
        {
            ("polished", "Polished"), ("steeled", "Steeled"), ("sawn", "Sawn"), ("rock", "Rock Pitch")
        };

        /// <summary>The services rows (Services tab): our key, our words, and the built-in DeepCarve service name
        /// (Starburst; the sandblast and etching names from Settings, SbArt.Config).</summary>
        internal static List<(string Key, string Name, string BuiltIn)> Services(SbArt.Config c)
        {
            c = c ?? new SbArt.Config();
            return new List<(string, string, string)>
            {
                ("starburst", "Starburst", "Starburst"),
                // owner, 2026-12-09: sandblast by the square foot (lettering, designs and panels; not a family name alone)
                ("sandblast", "Sandblast (square feet)", c.Sandblast),
                // owner, 2026-12-09: a corner etching is priced as Custom Corner etching; this row is used only when that is Not sent
                ("etch-corner", "Corner etching (when Custom Corner etching is Not sent)", c.Corner),
                ("etch-scene-small", "Premade etched scene, small", c.SceneSmall),
                ("etch-scene-large", "Premade etched scene, large", c.SceneLarge),
                ("etch-custom", "Custom etching", c.Custom),
                // owner, 2026-12-09: once on each piece with an etching in its design, a corner etching too ("Custom Corner etching")
                ("etch-custom-corner", "Custom Corner etching (once per piece with an etching)", c.CustomCorner),
                // owner, 2026-12-14 (band builder, answer 6): "By length, and a check box if it is shape carved"
                ("band", "Sunk band (linear feet)", c.Band),
                ("band-shape", "Sunk band, shape carved (linear feet)", c.BandShape)
            };
        }
    }
}
