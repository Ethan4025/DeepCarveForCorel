using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// Finishing on the quote (2026-12-07, round 6, batch q2; docs\FinishingMatch-2026-12-07.md sections 1-3 and 7). The page
    /// sends, for each piece, the finishing the user billed (a face changed from the shop's standard or set to "Bill it", an
    /// edge, an addition), with the piece's top and end shapes. This file says which DeepCarve finishing group, side and
    /// finish each one is (Map), then finds them by exact name in DeepCarve's own finish-rates list for that granite and
    /// item type and makes the quote's finishing entries (Build). The add-on never works out square or linear feet: it sends
    /// the group, the sides and the finish, and DeepCarve prices them. A face at the standard finish is not sent (the page
    /// sends only billed faces). Anything with no group, finish or side on DeepCarve's list is not sent: the page shows it
    /// as Add in DeepCarve with the reason. Pure: no calls, no settings, no CorelDRAW (SbQuoteSelfTest, canned beta lists).
    /// </summary>
    internal static class SbFinishing
    {
        /// <summary>One thing to put on the quote: the builder line it came from, and DeepCarve's group (first name found
        /// wins), finish type and sides. Why is set when there is no DeepCarve match (not sent).</summary>
        public sealed class Want
        {
            public string Key, Label, Finish, Why;
            /// <summary>Owner, 2026-12-08: a face at the shop's standard finish (the page sends those too since then). One
            /// that DeepCarve has no group, finish or price for is left off quietly (Built.Quiet), never an Add in DeepCarve
            /// row: before, it was never sent at all.</summary>
            public bool Standard;
            public List<string> Groups = new List<string>();
            public List<string> Sides = new List<string>();
            public int Qty = 1;
        }

        static string S(JToken o, string n) => SbSiteBook.Str(o, n);

        static readonly string[] SideNames = { "top", "bottom", "left", "right", "front", "back" };

        /// <summary>The DeepCarve finish type of a builder finish: Polished is "Polish" (the site's word). A finish the shop
        /// added is matched by its own name. Starburst is a service, not a finish (owner answer 3): null.</summary>
        public static string FinishName(string builderId, string builderName)
        {
            var id = (builderId ?? "").Trim().ToLowerInvariant();
            if (id == "starburst") return null;
            var known = SbSiteBook.FinishType(id);
            if (known != null) return known;
            return string.IsNullOrWhiteSpace(builderName) ? null : builderName.Trim();
        }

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
                case "top:french": case "top:gothic": return new List<string>();
            }
            if (string.IsNullOrWhiteSpace(name)) return new List<string>();
            var n = name.Trim();
            return n.EndsWith(" Top", StringComparison.OrdinalIgnoreCase) ? new List<string> { n } : new List<string> { n, n + " Top" };
        }

        static bool StraightSide(string sideType) => string.IsNullOrEmpty(sideType) || sideType == "side:straight";

        // an edge's two faces, from { faces: [a, b] } or { edge: "a~b" }
        static List<string> EdgeFaces(JObject ask)
        {
            if (ask["faces"] is JArray fa) return fa.Select(x => (string)x).Where(x => x != null).ToList();
            var e = S(ask, "edge");
            return e == null ? new List<string>() : e.Split('~').ToList();
        }

        static bool IsEdge(JObject ask, string type, string group)
            => S(ask, "type") == type || S(ask, "group") == group;

        // the margin's size: "2" (an empty size is the margin's own default, 2")
        static bool TwoInch(JObject ask)
        {
            var s = (S(ask, "size") ?? "").Trim();
            if (s.Length == 0) return true;
            var first = s.Split('x', 'X', '×')[0].Trim().TrimEnd('"');
            return double.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && Math.Abs(v - 2) < 0.001;
        }

        /// <summary>
        /// What each billed face, edge and addition of one piece is in DeepCarve, for the DeepCarve item type
        /// <paramref name="dcType"/> (Tablet, Base, Bevel, Slant, Flush; any other gets Add in DeepCarve for all).
        /// <paramref name="part"/>: { finishing: [ asks ], shape: { top, topName, outline, left, right } }.
        /// </summary>
        public static List<Want> Map(string dcType, JObject part)
        {
            var wants = new List<Want>();
            var shape = part?["shape"] as JObject;
            var type = (dcType ?? "").Trim();
            foreach (var ask in (part?["finishing"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
            {
                var w = new Want { Key = S(ask, "key"), Label = S(ask, "label"), Standard = ask["standard"]?.Type == JTokenType.Boolean && (bool)ask["standard"] };
                var kind = S(ask, "kind");
                // a face in Starburst is priced as DeepCarve's Starburst service (SbServices), never as finishing: no entry and
                // no Add in DeepCarve (round 7, batch sb; the page no longer sends one, this is for an older page)
                if (kind == "face" && string.Equals(S(ask, "finish"), "starburst", StringComparison.OrdinalIgnoreCase)) continue;
                w.Finish = FinishName(S(ask, "finish"), S(ask, "finishName"));
                var q = SbSiteBook.Num(ask["qty"]);
                w.Qty = q == null || q.Value < 1 ? 1 : (int)Math.Round(q.Value);
                void Group(string side, params string[] groups) { w.Groups.AddRange(groups); if (side != null) w.Sides.Add(side); }
                string no = null;
                if (kind == "face") no = MapFace(type, S(ask, "face"), shape, Group);
                else if (kind == "edge") no = MapEdge(type, ask, Group);
                else if (kind == "addition") no = MapAddition(type, S(ask, "addition"), S(ask, "variant"), Group);
                else no = "This has no DeepCarve finishing group";
                if (no == null && w.Groups.Count == 0) no = "This has no DeepCarve finishing group";
                if (no == null && w.Finish == null)
                    no = string.Equals(S(ask, "finish"), "starburst", StringComparison.OrdinalIgnoreCase)
                        ? "Starburst is a service, not a finish" : "This finish has no DeepCarve name";
                w.Why = no == null ? null : no + ": add it on the quote in DeepCarve.";
                wants.Add(w);
            }
            return wants;
        }

        static string MapFace(string type, string face, JObject shape, Action<string, string[]> group)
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
                                return "A tapered, convex or concave end has no DeepCarve finishing group yet";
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

        static string MapEdge(string type, JObject ask, Action<string, string[]> group)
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
                    if (margin && TwoInch(ask)) { group(side, new[] { "2\" Margins" }); return null; }
                    return margin ? "Only a 2\" margin has a DeepCarve group" : "This edge has no DeepCarve finishing group";
                }
                default:
                    return "This edge has no DeepCarve finishing group";
            }
        }

        static string MapAddition(string type, string addition, string variant, Action<string, string[]> group)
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

        /// <summary>What was built for one piece: the finishing entries (in order), the builder lines of each entry, and the
        /// builder lines not sent with their reason.</summary>
        public sealed class Built
        {
            public JArray Entries = new JArray();
            public List<List<string>> Keys = new List<List<string>>();
            public List<(string Key, string Why)> NotSent = new List<(string, string)>();
            /// <summary>Owner, 2026-12-08: standard faces DeepCarve has nothing for, left off with their reason (logged only).</summary>
            public List<(string Key, string Why)> Quiet = new List<(string, string)>();

            /// <summary>A row not sent: a standard face goes to Quiet, anything else to NotSent (Add in DeepCarve).</summary>
            public void Hold(Want w, string why)
            {
                if (w != null && w.Standard) Quiet.Add((w.Key, why));
                else NotSent.Add((w?.Key, why));
            }
        }

        /// <summary>
        /// The quote's finishing entries for one piece: each want found by exact name in DeepCarve's finish-rates list
        /// (GET /api/pricing/finish-rates/for-line-item for the piece's granite and item type), its finish type on that
        /// group's own list, its rate for the item type, the sides allowed (when the rate lists any), and a price cell for the
        /// size bracket (or one with no bracket). Same group and finish: one entry with all the sides (linear foot, per
        /// piece) or the quantities added (each); a square-foot group is priced by the piece's size, not by its sides, so two
        /// faces are never put on one square-foot entry. Every total is <paramref name="total"/> (the price check's -1).
        /// </summary>
        public static Built Build(List<Want> wants, JToken rates, string itemTypeId, string bracketId, double total)
        {
            var built = new Built();
            var groups = (rates is JArray a ? a : (rates?["entries"] as JArray) ?? (rates?["data"]?["entries"] as JArray) ?? new JArray()).OfType<JObject>().ToList();
            var merged = new Dictionary<string, int>();
            foreach (var w in wants ?? new List<Want>())
            {
                if (w.Why != null) { built.Hold(w, w.Why); continue; }
                string why = null;
                JObject g = null;
                foreach (var name in w.Groups) { g = groups.FirstOrDefault(x => SbSiteBook.SameName(S(x, "name"), name)); if (g != null) break; }
                if (g == null) why = "DeepCarve has no " + string.Join(" or ", w.Groups) + " finishing for this item type";
                JObject ft = null, rate = null, cell = null;
                if (why == null)
                {
                    ft = (g["finishTypes"] as JArray)?.OfType<JObject>().FirstOrDefault(f => SbSiteBook.SameName(S(f, "name"), w.Finish));
                    if (ft == null) why = S(g, "name") + " is not offered in " + w.Finish + " in DeepCarve";
                }
                if (why == null)
                {
                    rate = (g["rates"] as JArray)?.OfType<JObject>().FirstOrDefault(r => { var t = S(r["itemType"], "id"); return t == null || itemTypeId == null || t == itemTypeId; });
                    if (rate == null) why = S(g, "name") + " has no DeepCarve rate for this item type";
                }
                if (why == null)
                {
                    var allowed = ((rate["itemType"] as JObject)?["allowedSides"] as JArray)?.Select(x => ((string)x ?? "").Trim().ToLowerInvariant()).Where(x => x.Length > 0).ToList();
                    var bad = allowed != null && allowed.Count > 0 ? w.Sides.FirstOrDefault(s => !allowed.Contains(s)) : null;
                    if (bad != null) why = "DeepCarve does not offer " + S(g, "name") + " on the " + bad;
                }
                if (why == null)
                {
                    var ftId = S(ft, "id");
                    var cells = (rate["cells"] as JArray)?.OfType<JObject>().Where(c => S(c, "finishTypeId") == ftId).ToList() ?? new List<JObject>();
                    cell = cells.FirstOrDefault(c => bracketId != null && S(c, "bracketId") == bracketId)
                           ?? cells.FirstOrDefault(c => S(c, "bracketId") == null)
                           ?? (cells.Count == 1 ? cells[0] : null);
                    if (cell == null) why = S(g, "name") + ", " + w.Finish + " has no DeepCarve price in this size";
                }
                if (why != null) { built.Hold(w, why + ": add it on the quote in DeepCarve."); continue; }

                var unit = SbSiteBook.UnitOf(S(rate, "pricingType"));
                // review, owner 2026-12-08: a standard face never shares a DeepCarve line with a billed one (the builder shows
                // each billed line's own price, and the standard faces' price on a line of their own)
                var mkey = S(g, "id") + "|" + S(ft, "id") + (w.Standard ? "|standard" : "");
                // a linear-foot run on a side the entry already has, from another builder line (a tablet's front/top and
                // back/top chamfers are both "top"): its own entry, so DeepCarve bills two runs, not one (review, 2026-12-08)
                bool again = unit == "linft" && merged.TryGetValue(mkey, out var had)
                    && (w.Key == null || !built.Keys[had].Contains(w.Key))
                    && w.Sides.Any(s => { var v = built.Entries[had][s]; return v != null && v.Type == JTokenType.Boolean && (bool)v; });
                if (unit != "sqft" && !again && merged.TryGetValue(mkey, out var at))
                {
                    var e = (JObject)built.Entries[at];
                    foreach (var s in w.Sides) e[s] = true;
                    if (unit == "each") e["quantity"] = (int)e["quantity"] + w.Qty;
                    if (w.Key != null && !built.Keys[at].Contains(w.Key)) built.Keys[at].Add(w.Key);
                    continue;
                }
                // a square-foot face given twice (two builder lines for one face): one entry
                if (unit == "sqft" && merged.TryGetValue(mkey + "|" + string.Join(",", w.Sides), out var same))
                {
                    if (w.Key != null && !built.Keys[same].Contains(w.Key)) built.Keys[same].Add(w.Key);
                    continue;
                }
                var entry = Entry(g, rate, cell, ft, w, unit == "each" ? w.Qty : 1, total);
                built.Entries.Add(entry);
                built.Keys.Add(w.Key == null ? new List<string>() : new List<string> { w.Key });
                merged[unit == "sqft" ? mkey + "|" + string.Join(",", w.Sides) : mkey] = built.Entries.Count - 1;
            }
            return built;
        }

        static JToken Id(string s) => s == null ? (JToken)JValue.CreateNull() : long.TryParse(s, out var n) ? (JToken)n : s;

        // one finishing entry in the shape of section 3 (QuoteIntegration): the ids, names, quantity, total and the six sides.
        // No size: DeepCarve works out the feet from the stone's own size and the sides (section 5). fk_finish_service_name
        // and fk_finish_service_type_name are left out until a beta check proves their values: a wrong id would be saved on
        // the quote with no error (checker, batch q2 fix).
        static JObject Entry(JObject g, JObject rate, JObject cell, JObject ft, Want w, int qty, double total)
        {
            var e = new JObject
            {
                ["fk_finish_rate_group_id"] = Id(S(g, "id")),
                ["fk_finish_rate_id"] = Id(S(rate, "id")),
                ["fk_finish_rate_price_id"] = Id(S(cell, "id")),
                ["fk_finish_type_id"] = Id(S(ft, "id")),
                ["group_name"] = S(g, "name"),
                ["type_name"] = S(ft, "name"),
                ["quantity"] = qty,
                ["total_price"] = total
            };
            foreach (var s in SideNames) e[s] = w.Sides.Contains(s);
            return e;
        }

        /// <summary>
        /// The signature of a finishing entry, to tell the add-on's own entries from ones added on the DeepCarve site at the
        /// next revision: group, finish type, the sides that are on, and the quantity.
        /// </summary>
        public static string Sig(JObject f)
        {
            if (f == null) return "";
            var sides = SideNames.Where(s => { var v = f[s]; return v != null && (v.Type == JTokenType.Boolean ? (bool)v : v.Type == JTokenType.Integer ? (long)v != 0 : string.Equals((string)v, "true", StringComparison.OrdinalIgnoreCase)); });
            var q = SbSiteBook.Num(f["quantity"]) ?? 1;
            return (S(f, "group_name") ?? "").Trim().ToLowerInvariant() + "|" + (S(f, "type_name") ?? "").Trim().ToLowerInvariant() + "|" + string.Join(",", sides) + "|" + q.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
