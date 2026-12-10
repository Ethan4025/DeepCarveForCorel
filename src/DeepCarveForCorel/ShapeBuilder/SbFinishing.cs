using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DeepCarve.Corel.Pricing;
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
            /// <summary>Owner, 2026-12-09: a row that costs nothing (a 2" margin on a Tablet, PricingMapDefaults.NoCharge):
            /// never sent, never asked of DeepCarve, never "Not on the quote"; left off quietly (Built.Quiet, logged only).</summary>
            public bool Free;
            public List<string> Groups = new List<string>();
            public List<string> Sides = new List<string>();
            public int Qty = 1;
            /// <summary>Owner, 2026-12-09: a non-straight tablet end sent as a plain Straight Side is 1.5 x its price in
            /// DeepCarve. Said in the quote note only ("x 1.5"), and only when the group found is Straight Side; the add-on
            /// never multiplies a price.</summary>
            public double Factor = 1;
            /// <summary>"shop table" (the Pricing docker's confirmed row) or "built in" (PricingMapDefaults).</summary>
            public string MatchedBy = BuiltIn;
            /// <summary>The builder's own finish (its id or the shop's name for it), and the line's Pricing docker row key.</summary>
            public string BuilderFinish, RowKey;
        }

        static string S(JToken o, string n) => SbSiteBook.Str(o, n);

        // owner, 2026-12-10 (third review): inches as the builder writes them (6", 12.5"), and the edge key of a segment's key
        static string Inch(JToken v) { var n = SbSiteBook.Num(v); return (n == null ? "?" : Math.Round(n.Value, 2).ToString("0.##", CultureInfo.InvariantCulture)) + "\""; }
        static string EdgeOf(string key) { var i = key.IndexOf('#'); return i < 0 ? key : key.Substring(0, i); }

        static readonly string[] SideNames = PricingMapDefaults.SideNames;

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

        /// <summary>The Tablet (or Slant) top group of a top shape (the built-in rule, Pricing\PricingMapDefaults.TopGroups:
        /// French Curve and Gothic are Half Serp Top since the owner's answer of 2026-12-09).</summary>
        public static List<string> TopGroups(JObject shape, string fallback) => PricingMapDefaults.TopGroups(shape, fallback);

        /// <summary>
        /// What each billed face, edge and addition of one piece is in DeepCarve, for the DeepCarve item type
        /// <paramref name="dcType"/> (Tablet, Base, Bevel, Slant, Flush; any other gets Add in DeepCarve for all).
        /// <paramref name="part"/>: { finishing: [ asks ], shape: { top, topName, outline, left, right } }.
        /// <paramref name="map"/>: the shop's matches from the Pricing docker (docs\Pricing-Docker-Plan.md E3.1). A confirmed
        /// row there wins; a row set to Not sent holds the line back; with no row (or no map) the built-in rule
        /// (PricingMapDefaults) is used, so a null or empty map gives exactly the built-in answer.
        /// </summary>
        public static List<Want> Map(string dcType, JObject part, PricingMap map = null)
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
                w.BuilderFinish = S(ask, "finishName") ?? S(ask, "finish");
                w.Finish = FinishName(S(ask, "finish"), S(ask, "finishName"));
                var q = SbSiteBook.Num(ask["qty"]);
                w.Qty = q == null || q.Value < 1 ? 1 : (int)Math.Round(q.Value);
                var pick = PricingMapDefaults.BuiltIn(type, ask, shape);
                var row = PricingMapDefaults.RowOf(type, ask, shape);
                w.RowKey = row.Key;
                string no = pick.Why;
                w.Groups.AddRange(pick.Groups);
                if (no == null && pick.Side != null) w.Sides.Add(pick.Side);
                w.Factor = pick.Factor;
                // the shop's own row in the Pricing docker (owner, 2026-12-09: anyone may set it)
                var hit = map?.Resolve(type, row.Kind, row.Key, null);
                // owner, 2026-12-09: no charge (a 2" margin on a Tablet): left off quietly, unless the shop's own row says otherwise
                if (hit == null && (no == PricingMapDefaults.NoCharge || no == PricingMapDefaults.WithBorder)) { w.Free = true; w.Groups.Clear(); w.Why = no; wants.Add(w); continue; }
                if (hit != null && hit.NotSent) { w.MatchedBy = ShopTable; w.Groups.Clear(); w.Factor = 1; no = null; w.Why = PricingMap.NotSentWhy; }
                else if (hit != null)
                {
                    w.MatchedBy = ShopTable;
                    w.Groups.Clear(); w.Groups.Add(hit.Name);
                    w.Sides.Clear(); if (row.Side != null) w.Sides.Add(row.Side);
                    // the built-in factor is kept (review, 2026-12-09): a tapered end the shop matched to Straight Side is still
                    // said as "x 1.5" (owner, 2026-12-09); Build says it only when the group found is Straight Side, so a row
                    // matched to Tapered Sides (or any other group) never gets it
                    no = null;
                }
                // owner, 2026-12-10 (third review): a border on the front and the back (Shell Rock on both faces) is on both sides of
                // its entry; it was sent on the front only and DeepCarve did not bill the back
                if (kind == "border" && w.Sides.Count > 0) { w.Sides.Clear(); w.Sides.AddRange(PricingMapDefaults.BorderSides(ask)); }
                // owner, 2026-12-10 (third review): an entry carries no length (DeepCarve works the feet out from the stone and
                // the sides), so an edge that runs part of its side would be billed for the whole side, and a segment of a
                // profile in another finish for the whole edge again. The part run is held back with its stretch for the person
                // to add in DeepCarve; a segment in another finish is held back when its edge is already on the quote (the edge
                // is billed once, in its own finish), else it stands for the edge
                if (no == null && ask["run"] is JObject run)
                    no = "This edge runs " + Inch(run["from"]) + " to " + Inch(run["to"]) + " of its side only, and DeepCarve bills the whole side";
                if (no == null && ask["segment"] != null && wants.Any(o => o.Key != null && w.Key != null && o.Why == null && EdgeOf(o.Key) == EdgeOf(w.Key)))
                    no = "Segment " + S(ask, "segment") + " of this edge is in another finish; DeepCarve bills the edge once, in its own finish";
                // the shop's own finish type for this builder finish
                var fin = map?.Resolve(type, "finish", null, S(ask, "finish"));
                if (fin != null && !fin.NotSent && !string.IsNullOrWhiteSpace(fin.Name)) w.Finish = fin.Name.Trim();
                if (w.Why != null) { wants.Add(w); continue; }
                if (no == null && w.Finish == null)
                    no = string.Equals(S(ask, "finish"), "starburst", StringComparison.OrdinalIgnoreCase)
                        ? "Starburst is a service, not a finish" : "This finish has no DeepCarve name";
                if (no == null && fin != null && fin.NotSent) w.Why = PricingMap.NotSentWhy;
                else w.Why = no == null ? null : no + ": add it on the quote in DeepCarve.";
                wants.Add(w);
            }
            return wants;
        }

        /// <summary>Want.MatchedBy: the shop's own row in the Pricing docker, or the built-in rule.</summary>
        public const string ShopTable = "shop table", BuiltIn = "built in";

        /// <summary>What was built for one piece: the finishing entries (in order), the builder lines of each entry, and the
        /// builder lines not sent with their reason.</summary>
        public sealed class Built
        {
            public JArray Entries = new JArray();
            public List<List<string>> Keys = new List<List<string>>();
            public List<(string Key, string Why)> NotSent = new List<(string, string)>();
            /// <summary>Owner, 2026-12-08: standard faces DeepCarve has nothing for, left off with their reason (logged only).</summary>
            public List<(string Key, string Why)> Quiet = new List<(string, string)>();

            /// <summary>Each want as it was placed (for the quote note, docs\Pricing-Docker-Plan.md E4): the entry it is on
            /// (-1: held back), DeepCarve's group and finish type, the unit, and the factor said in the note.</summary>
            public List<Placed> Placed = new List<Placed>();

            /// <summary>A row not sent: a standard face or a no-charge row (owner, 2026-12-09) goes to Quiet, anything else
            /// to NotSent (Add in DeepCarve).</summary>
            public void Hold(Want w, string why)
            {
                if (w != null && w.Free) { Quiet.Add((w.Key, w.Why ?? why)); Placed.Add(new Placed { W = w, Entry = -1, Why = w.Why ?? why }); return; }
                if (w != null && w.Standard) Quiet.Add((w.Key, why));
                else NotSent.Add((w?.Key, why));
                if (w != null) Placed.Add(new Placed { W = w, Entry = -1, Why = why });
            }
        }

        /// <summary>One want on the quote (or held back): see Built.Placed.</summary>
        public sealed class Placed
        {
            public Want W;
            public int Entry = -1;
            public string Group, GroupId, FinishType, Unit, Why;
            public double Factor = 1;
        }

        /// <summary>
        /// The quote's finishing entries for one piece: each want found by exact name in DeepCarve's finish-rates list
        /// (GET /api/pricing/finish-rates/for-line-item for the piece's granite and item type), its finish type on that
        /// group's own list, its rate for the item type, the sides allowed (when the rate lists any), and a price cell for the
        /// size bracket (or one with no bracket). Same group and finish: one entry with all the sides (linear foot, per
        /// piece) or the quantities added (each); a square-foot group is priced by the piece's size, not by its sides, so two
        /// faces are never put on one square-foot entry. Every total is <paramref name="total"/> (the price check's -1).
        /// </summary>
        public static Built Build(List<Want> wants, JToken rates, string itemTypeId, string bracketId, double total, string itemTypeName = null)
        {
            var built = new Built();
            var groups = (rates is JArray a ? a : (rates?["entries"] as JArray) ?? (rates?["data"]?["entries"] as JArray) ?? new JArray()).OfType<JObject>().ToList();
            var merged = new Dictionary<string, int>();
            foreach (var w in wants ?? new List<Want>())
            {
                if (w.Why != null) { built.Hold(w, w.Why); continue; }
                var found = Find(groups, w, itemTypeId, bracketId, itemTypeName, out var why);
                if (found == null) { built.Hold(w, why + ": add it on the quote in DeepCarve."); continue; }
                JObject g = found.Value.G, ft = found.Value.Ft, rate = found.Value.Rate, cell = found.Value.Cell;

                var unit = SbSiteBook.UnitOf(S(rate, "pricingType"));
                // owner, 2026-12-09: the factor is said only when the group found is Straight Side (a tapered end sent as one)
                var placed = new Placed { W = w, Group = S(g, "name"), GroupId = S(g, "id"), FinishType = S(ft, "name"), Unit = unit,
                                          Factor = SbSiteBook.SameName(S(g, "name"), "Straight Side") ? w.Factor : 1 };
                built.Placed.Add(placed);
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
                    placed.Entry = at;
                    continue;
                }
                // a square-foot face given twice (two builder lines for one face): one entry
                if (unit == "sqft" && merged.TryGetValue(mkey + "|" + string.Join(",", w.Sides), out var same))
                {
                    if (w.Key != null && !built.Keys[same].Contains(w.Key)) built.Keys[same].Add(w.Key);
                    placed.Entry = same;
                    continue;
                }
                var entry = Entry(g, rate, cell, ft, w, unit == "each" ? w.Qty : 1, total);
                built.Entries.Add(entry);
                built.Keys.Add(w.Key == null ? new List<string>() : new List<string> { w.Key });
                merged[unit == "sqft" ? mkey + "|" + string.Join(",", w.Sides) : mkey] = built.Entries.Count - 1;
                placed.Entry = built.Entries.Count - 1;
            }
            return built;
        }

        /// <summary>
        /// The DeepCarve entry for one want (docs\Pricing-Docker-Plan.md E3.2, owner 2026-12-09: "Base Straight Side and 2"
        /// Margins are in DeepCarve; the add-on's lookup is what missed them"). For each group name in order, EVERY entry of
        /// that name is tried (DeepCarve lists a group once per supplier, the same finishNameId): its finish type, a rate for
        /// this item type, the sides that rate allows, and a price cell (the size bracket's, else one with no bracket, else the
        /// only one). The first entry that passes all four is used. A cell priced $0 is a match (DeepCarve leaves it off the
        /// customer's quote); a missing cell or a cell with no price is not. When none passes, the reason is that of the entry
        /// that got furthest. Pure.
        /// </summary>
        static (JObject G, JObject Ft, JObject Rate, JObject Cell)? Find(List<JObject> groups, Want w, string itemTypeId, string bracketId, string itemTypeName, out string why)
        {
            string far = null;
            int best = -1;
            bool any = false;
            void Miss(int stage, string reason) { if (stage > best) { best = stage; far = reason; } }
            foreach (var name in w.Groups)
                foreach (var g in groups.Where(x => SbSiteBook.SameName(S(x, "name"), name)))
                {
                    any = true;
                    var gname = S(g, "name");
                    var ft = (g["finishTypes"] as JArray)?.OfType<JObject>().FirstOrDefault(f => SbSiteBook.SameName(S(f, "name"), w.Finish));
                    if (ft == null) { Miss(0, gname + " is not offered in " + w.Finish + " in DeepCarve"); continue; }
                    var forType = (g["rates"] as JArray)?.OfType<JObject>().Where(r => { var t = S(r["itemType"], "id"); return t == null || itemTypeId == null || t == itemTypeId; }).ToList() ?? new List<JObject>();
                    if (forType.Count == 0)
                    {
                        Miss(1, string.IsNullOrWhiteSpace(itemTypeName) ? "DeepCarve has no rate for " + gname + " for this item type at this granite's supplier"
                                                                       : "DeepCarve has no " + itemTypeName.Trim() + " rate for " + gname + " at this granite's supplier");
                        continue;
                    }
                    var ftId = S(ft, "id");
                    foreach (var rate in forType)
                    {
                        var allowed = ((rate["itemType"] as JObject)?["allowedSides"] as JArray)?.Select(x => ((string)x ?? "").Trim().ToLowerInvariant()).Where(x => x.Length > 0).ToList();
                        var bad = allowed != null && allowed.Count > 0 ? w.Sides.FirstOrDefault(s => !allowed.Contains(s)) : null;
                        if (bad != null) { Miss(2, "DeepCarve does not offer " + gname + " on the " + bad); continue; }
                        var cells = (rate["cells"] as JArray)?.OfType<JObject>().Where(c => S(c, "finishTypeId") == ftId && SbSiteBook.Num(c["price"]) != null).ToList() ?? new List<JObject>();
                        var cell = cells.FirstOrDefault(c => bracketId != null && S(c, "bracketId") == bracketId)
                                   ?? cells.FirstOrDefault(c => S(c, "bracketId") == null)
                                   ?? (cells.Count == 1 ? cells[0] : null);
                        if (cell == null) { Miss(3, gname + ", " + w.Finish + " has no DeepCarve price in this size"); continue; }
                        why = null;
                        return (g, ft, rate, cell);
                    }
                }
            why = any ? far : "DeepCarve has no " + string.Join(" or ", w.Groups) + " finishing for this item type";
            return null;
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
