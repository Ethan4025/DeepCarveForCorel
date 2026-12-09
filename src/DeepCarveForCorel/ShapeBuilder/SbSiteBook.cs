using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// Reads DeepCarve's price book answers in the shapes recorded on the site (docs\QuoteIntegration-2026-12-07.md
    /// sections 2, 3 and 6), and builds and reads the quote bodies the site was proven to take on beta (section 4).
    /// Pure: no calls, no settings, no CorelDRAW. Everything is looked up by name; ids are never assumed (beta's and
    /// production's differ). Checked by SbQuoteSelfTest with canned answers (never a live call).
    /// </summary>
    internal static class SbSiteBook
    {
        // ------------------------------------------------------------------ small readers

        public static string Str(JToken o, params string[] names)
        {
            foreach (var n in names)
            {
                var v = o?[n];
                if (v != null && v.Type != JTokenType.Null && v.Type != JTokenType.Object && v.Type != JTokenType.Array) return v.ToString();
            }
            return null;
        }

        public static double? Num(JToken t)
        {
            if (t == null) return null;
            if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) return (double)t;
            if (t.Type == JTokenType.String && double.TryParse((string)t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return v;
            return null;
        }

        internal static bool Bool(JToken t) => t != null && (t.Type == JTokenType.Boolean ? (bool)t : t.Type == JTokenType.Integer ? (long)t != 0
            : t.Type == JTokenType.String && ((string)t).Trim().Equals("true", StringComparison.OrdinalIgnoreCase));

        /// <summary>Names match when they are the same words (case and spacing aside): never "contains" (QuoteIntegration 13).</summary>
        public static bool SameName(string a, string b)
            => a != null && b != null && string.Equals(Regex.Replace(a.Trim(), @"\s+", " "), Regex.Replace(b.Trim(), @"\s+", " "), StringComparison.OrdinalIgnoreCase);

        static JArray Arr(JToken t, string name)
        {
            if (t is JArray a) return a;
            var v = t?[name];
            if (v is JArray va) return va;
            if (t?["data"] is JObject d && d[name] is JArray dv) return dv;
            return new JArray();
        }

        // ------------------------------------------------------------------ item types

        /// <summary>GET /api/item-types { data: [ { item_type_id, name … } ] }: the id of the item type of that name, or null.</summary>
        public static string ItemTypeId(JToken itemTypes, string name)
        {
            foreach (var row in Arr(itemTypes, "data").OfType<JObject>())
                if (SameName(Str(row, "name"), name)) return Str(row, "item_type_id", "id");
            return null;
        }

        /// <summary>GET /api/item-types: the item type's weight_formula tokens, or null when it has none (beta: Bevel and Slant only).</summary>
        public static JArray WeightFormula(JToken itemTypes, string name)
        {
            foreach (var row in Arr(itemTypes, "data").OfType<JObject>())
                if (SameName(Str(row, "name"), name)) return row["weight_formula"] is JArray f && f.Count > 0 ? f : null;
            return null;
        }

        /// <summary>
        /// A DeepCarve formula as the site stores it: tokens { type: variable | number | operator | paren, value } (beta
        /// 2026-12-07, Bevel weight: length × width × height ÷ 1728 × 200 × 0.95). Variables length, width and height;
        /// operators × ÷ + - (and * /); parentheses. Null for any other token or a formula that does not read.
        /// </summary>
        public static double? Formula(JToken tokens, double length, double width, double height)
        {
            var list = (tokens as JArray)?.OfType<JObject>().Select(t => (Type: (Str(t, "type") ?? "").ToLowerInvariant(), Value: (Str(t, "value") ?? "").Trim())).ToList();
            if (list == null || list.Count == 0) return null;
            int i = 0;
            bool bad = false;
            double Atom()
            {
                if (i >= list.Count) { bad = true; return 0; }
                var t = list[i++];
                if (t.Type == "paren" && t.Value == "(") { var v = Sum(); if (i < list.Count && list[i].Value == ")") i++; else bad = true; return v; }
                if (t.Type == "operator" && t.Value == "-") return -Atom();
                if (t.Type == "number" && double.TryParse(t.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return n;
                if (t.Type == "variable")
                    switch (t.Value.ToLowerInvariant()) { case "length": return length; case "width": return width; case "height": return height; }
                bad = true; return 0;
            }
            double Product()
            {
                var v = Atom();
                while (!bad && i < list.Count && list[i].Type == "operator" && "×*÷/".Contains(list[i].Value) && list[i].Value.Length == 1)
                {
                    var op = list[i++].Value; var r = Atom();
                    if (op == "×" || op == "*") v *= r; else if (r == 0) bad = true; else v /= r;
                }
                return v;
            }
            double Sum()
            {
                var v = Product();
                while (!bad && i < list.Count && list[i].Type == "operator" && (list[i].Value == "+" || list[i].Value == "-"))
                {
                    var op = list[i++].Value; var r = Product();
                    v = op == "+" ? v + r : v - r;
                }
                return v;
            }
            var result = Sum();
            if (bad || i != list.Count || double.IsNaN(result) || double.IsInfinity(result)) return null;
            return result;
        }

        /// <summary>
        /// The quote's weight: the granite_weight x quantity of the lines that have one (so it agrees with the lines when
        /// only some item types have a weight formula), or null when no line has one.
        /// </summary>
        public static double? ItemsWeight(JArray items)
        {
            double sum = 0;
            bool any = false;
            foreach (var it in items?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
            {
                var w = Num(it["granite_weight"]);
                if (w == null) continue;
                any = true;
                sum += w.Value * (Num(it["granite_quantity"]) ?? 1);
            }
            return any ? Math.Round(sum, 2, MidpointRounding.AwayFromZero) : (double?)null;
        }

        // ------------------------------------------------------------------ size brackets

        public sealed class Bracket
        {
            public string Id, Label;
            public double? Thick;            // 8" Bevel -> 8
            public double? W, H;             // a slant's 10x16 -> 10, 16
        }

        static readonly Regex Pair = new Regex(@"(\d+(?:\.\d+)?)\s*(?:""|in\b|”|″)?\s*[x×X]\s*(\d+(?:\.\d+)?)", RegexOptions.CultureInvariant);
        static readonly Regex Lead = new Regex(@"^\s*(\d+(?:\.\d+)?)", RegexOptions.CultureInvariant);

        /// <summary>A bracket label as sizes: "8\" Bevel" is 8 thick; "10x16" or "10 x 16" is 10 by 16 (a slant's width x height).</summary>
        public static Bracket ParseBracket(string id, string label)
        {
            var b = new Bracket { Id = id, Label = label };
            var s = label ?? "";
            var m = Pair.Match(s);
            if (m.Success)
            {
                b.W = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                b.H = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                return b;
            }
            m = Lead.Match(s);
            if (m.Success) b.Thick = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            return b;
        }

        /// <summary>GET /api/pricing/price-matrix columns: [ { itemTypeId, bracketId, label } ]: the item type's size brackets.</summary>
        public static List<Bracket> Brackets(JToken matrix, string itemTypeId)
        {
            var list = new List<Bracket>();
            if (itemTypeId == null) return list;
            foreach (var c in Arr(matrix, "columns").OfType<JObject>())
            {
                if (Str(c, "itemTypeId", "item_type_id") != itemTypeId) continue;
                var id = Str(c, "bracketId", "bracket_id");
                if (id == null || list.Any(x => x.Id == id)) continue;
                list.Add(ParseBracket(id, Str(c, "label") ?? ""));
            }
            return list;
        }

        /// <summary>
        /// The bracket for a thickness (or for a slant's width x height). Only an exact size is a bracket: a thickness that is
        /// not one of the brackets has no price (QuoteIntegration 6).
        /// </summary>
        public static Bracket BracketFor(List<Bracket> brackets, double? thick, double? w = null, double? h = null)
        {
            bool Eq(double? a, double? b) => a != null && b != null && Math.Abs(a.Value - b.Value) < 0.01;
            if (w != null && h != null)
            {
                var pair = brackets.FirstOrDefault(b => Eq(b.W, w) && Eq(b.H, h));
                if (pair != null) return pair;
            }
            return thick == null ? null : brackets.FirstOrDefault(b => Eq(b.Thick, thick));
        }

        // ------------------------------------------------------------------ granite

        public sealed class StoneCell
        {
            public string Name, SupplierId, SupplierName, StoneId, LegacyId, CellId, BracketId;
            public double Price;
        }

        /// <summary>
        /// GET /api/pricing/stones/for-line-item { entries: [ { name, supplierId, supplierName, isOwn, itemTypes: [ { itemTypeId,
        /// stoneId, legacyId, cells: [ { id, bracketId, price } ] } ] } ] }: the color's price cell for the item type and
        /// bracket. Several suppliers can carry one color: the one the Price Matrix marks isPreferred, else the shop's own
        /// (isOwn), else the first. Null with <paramref name="why"/> when there is none.
        /// </summary>
        public static StoneCell Stone(JToken stones, JToken matrix, string color, string itemTypeId, string bracketId, out string why, string supplierId = null)
        {
            why = null;
            var named = Arr(stones, "entries").OfType<JObject>().Where(e => SameName(Str(e, "name"), color)).ToList();
            if (named.Count == 0) { why = "DeepCarve has no granite named " + (color ?? "(none)") + "."; return null; }
            JObject ForType(JObject e) => (e["itemTypes"] as JArray)?.OfType<JObject>().FirstOrDefault(t => Str(t, "itemTypeId", "item_type_id") == itemTypeId);
            var withType = named.Where(e => ForType(e) != null).ToList();
            if (withType.Count == 0) { why = color + " is not offered for this item type in DeepCarve."; return null; }
            // the Price Matrix's preferred supplier for this color
            var preferred = new HashSet<string>();
            foreach (var entry in Arr(matrix, "entries").OfType<JObject>())
            {
                if (!SameName(Str(entry, "colour", "color"), color)) continue;
                foreach (var row in (entry["rows"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                {
                    if (!Bool(row["isPreferred"])) continue;
                    if (Str(row, "stoneId") is string sid) preferred.Add(sid);
                    // beta 2026-12-07: a row's stoneId is one item type's stone; its stoneIds list holds the stone of every
                    // item type (Georgia Grey: stoneId 2004, Bevel's 2008 only in stoneIds)
                    foreach (var s in (row["stoneIds"] as JArray) ?? new JArray())
                        if (s.Type == JTokenType.String || s.Type == JTokenType.Integer) preferred.Add(s.ToString());
                }
            }
            // the supplier the shop picked in the Pricing docker's Colours tab comes first (docs\Pricing-Docker-Plan.md E3.1)
            var pick = (supplierId == null ? null : withType.FirstOrDefault(e => Str(e, "supplierId") == supplierId))
                       ?? withType.FirstOrDefault(e => preferred.Contains(Str(ForType(e), "stoneId") ?? "\0"))
                       ?? withType.FirstOrDefault(e => Bool(e["isOwn"])) ?? withType[0];
            var t2 = ForType(pick);
            var cell = (t2["cells"] as JArray)?.OfType<JObject>().FirstOrDefault(c => Str(c, "bracketId", "bracket_id") == bracketId);
            var price = cell == null ? null : Num(cell["price"]);
            if (price == null) { why = color + " has no DeepCarve price in this size."; return null; }
            return new StoneCell
            {
                Name = Str(pick, "name"), SupplierId = Str(pick, "supplierId"), SupplierName = Str(pick, "supplierName"),
                StoneId = Str(t2, "stoneId"), LegacyId = Str(t2, "legacyId"), CellId = Str(cell, "id"), BracketId = bracketId, Price = price.Value
            };
        }

        // ------------------------------------------------------------------ finishing and services

        /// <summary>A site pricing type as the builder's unit: sqft, linft, each (per unit, per instance), piece (flat).</summary>
        public static string UnitOf(string pricingType)
        {
            var u = Regex.Replace((pricingType ?? "").ToLowerInvariant(), "[^a-z]", "");
            if (u.Length == 0) return null;
            if (u.Contains("sqft") || u.Contains("square")) return "sqft";
            if (u.Contains("linft") || u.Contains("linear") || u == "lf") return "linft";
            if (u.Contains("piece") || u == "flat") return "piece";
            if (u.Contains("unit") || u.Contains("instance") || u == "each") return "each";
            return u;
        }

        /// <summary>The site's finish type for a builder finish id. Starburst has none recorded (stays Request for Quote).</summary>
        public static string FinishType(string builderFinish)
        {
            switch ((builderFinish ?? "").Trim().ToLowerInvariant())
            {
                case "polished": return "Polish";       // the site says Polish, not Polished
                case "rock": return "Rock Pitch";
                case "sawn": return "Sawn";
                case "steeled": return "Steeled";
                default: return null;
            }
        }

        public sealed class Cell { public string GroupId, RateId, CellId, TypeId, Unit, Pricing; public double Price; }

        /// <summary>
        /// GET /api/pricing/finish-rates/for-line-item { entries: [ { id, name, finishTypes: [ { id, name } ], rates: [ { id,
        /// pricingType, itemType: { id }, cells: [ { id, bracketId, finishTypeId, price } ] } ] } ] }: the price of a finish
        /// group of exactly that name, in that finish type, for the item type and bracket.
        /// </summary>
        public static Cell Finish(JToken rates, string groupName, string finishType, string itemTypeId, string bracketId)
        {
            if (groupName == null || finishType == null) return null;
            foreach (var g in Arr(rates, "entries").OfType<JObject>())
            {
                if (!SameName(Str(g, "name"), groupName)) continue;
                var ft = (g["finishTypes"] as JArray)?.OfType<JObject>().FirstOrDefault(f => SameName(Str(f, "name"), finishType));
                var ftId = Str(ft, "id");
                if (ftId == null) continue;
                foreach (var r in (g["rates"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                {
                    var rt = Str(r["itemType"], "id");
                    if (rt != null && itemTypeId != null && rt != itemTypeId) continue;
                    // the same order as SbFinishing.Build (E3.2): the bracket's cell, else one with no bracket, else the only one; a
                    // cell priced $0 is a match, a cell with no price is not
                    var cells = (r["cells"] as JArray)?.OfType<JObject>().Where(c => Str(c, "finishTypeId") == ftId && Num(c["price"]) != null).ToList() ?? new List<JObject>();
                    var cell = (bracketId == null ? null : cells.FirstOrDefault(c => Str(c, "bracketId") == bracketId))
                               ?? cells.FirstOrDefault(c => Str(c, "bracketId") == null) ?? (cells.Count == 1 ? cells[0] : null);
                    var price = cell == null ? null : Num(cell["price"]);
                    if (price != null) return new Cell { GroupId = Str(g, "id"), RateId = Str(r, "id"), CellId = Str(cell, "id"), TypeId = ftId, Unit = UnitOf(Str(r, "pricingType")), Price = price.Value };
                }
            }
            return null;
        }

        /// <summary>
        /// GET /api/pricing/services/for-line-item { entries: [ { id, name, pricingType, cells: [ { id, bracketId, price } ] } ] }:
        /// the price of the service of exactly that name for the bracket (per_instance and per_piece: rate x quantity, the
        /// site's "Per piece" basis; Starburst since 2026-12-08: per piece, one cell at 350, minimum charge 350, sent at
        /// quantity 1 per piece that has it, docs\OwnerAnswers-2026-12-07.md). DeepCarve's 409 answer is the price; it is never
        /// worked out here (round 7, batch sb). The cell: the bracket's own, else the one with no bracket, else the only one.
        /// </summary>
        public static Cell Service(JToken services, string name, string bracketId)
        {
            if (name == null) return null;
            foreach (var s in Arr(services, "entries").OfType<JObject>())
            {
                if (!SameName(Str(s, "name"), name)) continue;
                var cells = (s["cells"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
                var cell = cells.FirstOrDefault(c => bracketId != null && Str(c, "bracketId") == bracketId)
                           ?? cells.FirstOrDefault(c => Str(c, "bracketId") == null) ?? (cells.Count == 1 ? cells[0] : null);
                var price = cell == null ? null : Num(cell["price"]);
                if (price != null) return new Cell { GroupId = Str(s, "id"), CellId = Str(cell, "id"), Unit = UnitOf(Str(s, "pricingType")) ?? "each",
                                                     Pricing = Regex.Replace((Str(s, "pricingType") ?? "").ToLowerInvariant(), "[^a-z]", ""), Price = price.Value };
            }
            return null;
        }

        // ------------------------------------------------------------------ quote bodies (proven on beta, section 4)

        /// <summary>
        /// One quote line item (section 3) for one Shape Builder piece: the granite. Its finishing is put on afterwards
        /// (SbFinishing.Build, round 6 batch q2); services stay empty (added on the site).
        /// </summary>
        public static JObject Line(int lineNo, string itemTypeName, string itemTypeId, StoneCell stone, double length, double width, double height, double total)
        {
            JToken Id(string s) => s == null ? (JToken)JValue.CreateNull() : long.TryParse(s, out var n) ? (JToken)n : s;
            return new JObject
            {
                ["order_line_item_id"] = null,
                ["line_item_no"] = lineNo,
                ["item_type"] = itemTypeName,
                ["fk_item_type_id"] = Id(itemTypeId),
                ["stone_color_name"] = stone.Name,
                ["supplier_name"] = stone.SupplierName,
                ["fk_supplier_id"] = Id(stone.SupplierId),
                ["fk_stone_color_pricing_id"] = Id(stone.LegacyId),
                ["fk_ps_stone_id"] = Id(stone.StoneId),
                ["fk_ps_stone_price_id"] = Id(stone.CellId),
                ["fk_bracket_id"] = Id(stone.BracketId),
                ["priceKey"] = Id(stone.BracketId),
                ["granite_length"] = length,
                ["granite_width"] = width,
                ["granite_height"] = height,
                ["granite_quantity"] = 1,
                ["granite_total_price"] = total,
                ["finishing"] = new JArray(),
                ["service"] = new JArray()
            };
        }

        /// <summary>
        /// The quote's line items for a Shape Builder stone (the quote.send arguments: parts with name, granite and size, or
        /// the piece's own granite and size): one granite line per piece with <paramref name="total"/> as its stone total.
        /// A piece with no size bracket or no granite price is named in <paramref name="problems"/> and left out. Pure: the
        /// same code SbQuote sends with, so a test (or a harness) sees the exact lines the add-on would send.
        /// </summary>
        public static JArray Items(JObject args, string itemTypeName, string itemTypeId, string axis, JToken stones, JToken matrix, double total, List<string> problems, JArray weightFormula = null, List<StoneCell> cells = null)
        {
            var one = new PartType { Name = itemTypeName, Id = itemTypeId, Axis = axis, Weight = weightFormula };
            return Items(args, i => one, stones, matrix, total, problems, cells);
        }

        /// <summary>
        /// One piece's DeepCarve item type for its quote line (round 14, assemblies): the name and id DeepCarve knows it by,
        /// the size that picks its bracket (axis) and its weight formula.
        /// </summary>
        public sealed class PartType
        {
            public string Name, Id, Axis;
            public JArray Weight;
        }

        /// <summary>
        /// The quote's line items when each piece may be its own item type (round 14: an assembly is one stone with a die, a
        /// base and maybe a sub-base, each its own quote line in its own item type; owner, 2026-12-08). <paramref name="typeOf"/>
        /// gives part i's item type (the stone's when the page sent none for it). The size brackets are read per item-type id.
        /// A one-piece stone gives exactly the lines it gave before. Pure.
        /// </summary>
        public static JArray Items(JObject args, Func<int, PartType> typeOf, JToken stones, JToken matrix, double total, List<string> problems, List<StoneCell> cells = null,
                                   Pricing.PricingMap map = null)
        {
            var bracketsOf = new Dictionary<string, List<Bracket>>(StringComparer.Ordinal);
            var items = new JArray();
            var parts = (args?["parts"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
            if (parts.Count == 0) parts.Add(new JObject { ["name"] = (string)args?["name"], ["granite"] = args?["granite"], ["size"] = args?["size"] });
            int no = 0;
            foreach (var p in parts)
            {
                no++;
                var type = typeOf?.Invoke(no - 1) ?? new PartType();
                string itemTypeName = type.Name, itemTypeId = type.Id, axis = type.Axis;
                var weightFormula = type.Weight;
                var bkey = itemTypeId ?? "";
                if (!bracketsOf.TryGetValue(bkey, out var brackets)) bracketsOf[bkey] = brackets = Brackets(matrix, itemTypeId);
                var sz = p["size"] as JObject;
                double L = Num(sz?["length"]) ?? 0, W = Num(sz?["width"]) ?? 0, H = Num(sz?["height"]) ?? 0;
                var color = (string)p["granite"]?["name"] ?? (string)args?["granite"]?["name"];
                var label = (string)p["name"] ?? ("Piece " + no);
                double thick = axis == "width" ? W : axis == "length" ? L : H;
                var b = BracketFor(brackets, thick, W, H);
                if (b == null)
                {
                    var sizes = brackets.Where(x => x.Thick != null).Select(x => x.Thick.Value.ToString("0.##", CultureInfo.InvariantCulture) + "\"").ToList();
                    problems?.Add(label + ": DeepCarve has no " + itemTypeName + " size bracket for " + thick.ToString("0.##", CultureInfo.InvariantCulture) + "\""
                                  + (sizes.Count > 0 ? " (DeepCarve's: " + string.Join(", ", sizes) + ")" : ""));
                    continue;
                }
                // the shop's Colours row in the Pricing docker (by the builder's granite id, else its name): DeepCarve's granite and
                // supplier for it; none (or no map): the granite by its own name, as before (docs\Pricing-Docker-Plan.md E3.1)
                string supplier = null;
                var hit = map?.Colour((string)p["granite"]?["id"] ?? (string)args?["granite"]?["id"], color);
                if (hit != null && hit.NotSent) { problems?.Add(label + ": the granite " + (color ?? "(none)") + " is set to Not sent in the Pricing docker, so this piece cannot go on a quote from here"); continue; }
                if (hit != null) { color = hit.Name; supplier = hit.SupplierId; }
                var cell = Stone(stones, matrix, color, itemTypeId, b.Id, out var why, supplier);
                if (cell == null) { problems?.Add(label + ": " + (why ?? "no DeepCarve price").TrimEnd('.')); continue; }
                var line = Line(items.Count + 1, itemTypeName, itemTypeId, cell, L, W, H, total);
                // the item type's own weight formula, as the site's New Quote screen fills it (beta: Bevel and Slant have one;
                // a quote made without it shows no weight)
                if (weightFormula != null && Formula(weightFormula, L, W, H) is double lb && lb > 0)
                    line["granite_weight"] = SbSiteFormulas.Money(lb);
                items.Add(line);
                // each line's granite cell: its stoneId picks the piece's finish-rates list (round 6, batch q2)
                cells?.Add(cell);
            }
            return items;
        }

        /// <summary>
        /// Update Quote: the version's own line ids and numbers on the new lines, in the version's order, so the lines are
        /// changed and not added (QuoteIntegration section 4, step 5).
        /// </summary>
        public static void CopyLineIds(JArray items, JArray have)
        {
            for (int i = 0; i < items.Count && i < have.Count; i++)
            {
                var old = have[i] as JObject;
                if (old == null) continue;
                items[i]["order_line_item_id"] = old["order_line_item_id"]?.DeepClone() ?? JValue.CreateNull();
                if (old["line_item_no"] != null && old["line_item_no"].Type != JTokenType.Null) items[i]["line_item_no"] = old["line_item_no"].DeepClone();
            }
        }

        /// <summary>
        /// The totals around the items: net and list price = the sum of the lines. total_weight: what the caller passes (the
        /// lines' weight from the item types' weight formulas, ItemsWeight; when no line has one, the version's own weight on
        /// a change, else 0).
        /// </summary>
        public static void Totals(JObject body, JArray items, double weight = 0)
        {
            double sum = 0;
            foreach (var it in items.OfType<JObject>())
            {
                sum += Num(it["granite_total_price"]) ?? 0;
                foreach (var f in (it["finishing"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>()) sum += Num(f["total_price"]) ?? 0;
                foreach (var s in (it["service"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>()) sum += Num(s["total_price"]) ?? 0;
            }
            body["items"] = items;
            body["total_weight"] = weight;
            body["net_price"] = SbSiteFormulas.Money(sum);
            body["list_price"] = SbSiteFormulas.Money(sum);
        }

        /// <summary>
        /// The 409 PRICING_CHANGED answer's currentLines: [ { lineRef, stoneTotal, finishings, services } ] (at the top or under
        /// data / error / details), or null when the answer is not that.
        /// </summary>
        public static JArray CurrentLines(JToken answer)
        {
            if (!(answer is JObject o)) return null;
            if (o["currentLines"] is JArray a) return a;
            foreach (var k in new[] { "data", "error", "details", "errors" })
                if (o[k] is JObject inner && inner["currentLines"] is JArray b) return b;
            return null;
        }

        /// <summary>
        /// The 409 answer's stone totals by line: lineRef -> stoneTotal. Every entry must have a stoneTotal (else null).
        /// When every entry has a lineRef, they are matched by it (DeepCarve may answer in another order). Only when no entry
        /// has a lineRef are they taken in order (<paramref name="byOrder"/> true; key 1, 2, ...). Some with and some without
        /// a lineRef, or a lineRef given twice: null (not readable). Pure (SbQuoteSelfTest).
        /// </summary>
        public static Dictionary<int, double> StoneTotals(JArray currentLines, out bool byOrder)
        {
            byOrder = false;
            if (currentLines == null) return null;
            var cur = currentLines.OfType<JObject>().ToList();
            if (cur.Count == 0 || cur.Count != currentLines.Count) return null;
            int withRef = cur.Count(c => c["lineRef"] != null && c["lineRef"].Type != JTokenType.Null);
            if (withRef != 0 && withRef != cur.Count) return null;
            byOrder = withRef == 0;
            var totals = new Dictionary<int, double>();
            for (int i = 0; i < cur.Count; i++)
            {
                var total = Num(cur[i]["stoneTotal"]);
                if (total == null) return null;
                int key;
                if (byOrder) key = i + 1;
                else
                {
                    var r = Num(cur[i]["lineRef"]);
                    if (r == null || r.Value != Math.Floor(r.Value)) return null;
                    key = (int)r.Value;
                }
                if (totals.ContainsKey(key)) return null;
                totals[key] = total.Value;
            }
            return totals;
        }

        /// <summary>
        /// Puts the site's stone totals (409 currentLines) on the items, matched by lineRef to each item's line_item_no (in
        /// order only when the answer has no lineRef at all and the counts agree). False when a line got no total (the body is
        /// then not sent). Before 2026-12-07 (round 6) it matched by position whenever the counts agreed, so an answer in
        /// another order would have swapped two pieces' prices.
        /// </summary>
        public static bool FillTotals(JArray items, JArray currentLines)
        {
            if (items == null || currentLines == null || items.Count == 0) return false;
            var totals = StoneTotals(currentLines, out var byOrder);
            if (totals == null) return false;
            if (byOrder && totals.Count != items.Count) return false;
            var cur = currentLines.OfType<JObject>().ToList();
            var got = new List<double>();
            var fins = new List<double[]>();
            var svcs = new List<double[]>();
            for (int i = 0; i < items.Count; i++)
            {
                int key;
                if (byOrder) key = i + 1;
                else
                {
                    var no = Num(items[i]["line_item_no"]);
                    if (no == null) return false;
                    key = (int)no.Value;
                }
                if (!totals.TryGetValue(key, out var total)) return false;
                got.Add(total);
                // the line's own answer (the same lineRef, or the same place when there is none) for its finishing and services
                var line = byOrder ? cur[key - 1] : cur.First(c => Num(c["lineRef"]) == key);
                var f = ByRank(line["finishings"] as JArray, Priced(items[i]["finishing"] as JArray).Count);
                var s = ByRank(line["services"] as JArray, Priced(items[i]["service"] as JArray).Count);
                if (f == null || s == null) return false;
                fins.Add(f); svcs.Add(s);
            }
            // only when every line and every finishing and service has its total (a half-filled body is never sent)
            for (int i = 0; i < items.Count; i++)
            {
                items[i]["granite_total_price"] = got[i];
                var f = Priced(items[i]["finishing"] as JArray);
                for (int k = 0; k < f.Count; k++) f[k]["total_price"] = fins[i][k];
                var s = Priced(items[i]["service"] as JArray);
                for (int k = 0; k < s.Count; k++) s[k]["total_price"] = svcs[i][k];
            }
            return true;
        }

        /// <summary>A line's finishing or service rows that DeepCarve prices (a price adjustment keeps its own value).</summary>
        public static List<JObject> Priced(JArray rows)
            => (rows ?? new JArray()).OfType<JObject>().Where(r => !Bool(r["is_price_adjustment"])).ToList();

        /// <summary>
        /// The 409 answer's finishings or services of one line [ { ref, total } ] as totals for the <paramref name="count"/>
        /// rows sent, in the order sent: by ref when every entry has one (DeepCarve's ref is the row's place; 0-based,
        /// 1-based or counted with other rows, the order of the refs is the order of the rows), in order when none has one.
        /// Null when it cannot be read (a count that differs, a ref given twice or not a whole number, a missing total).
        /// Pure (SbQuoteSelfTest).
        /// </summary>
        public static double[] ByRank(JArray answers, int count)
        {
            var list = (answers ?? new JArray()).OfType<JObject>().ToList();
            if (count == 0) return list.Count == 0 ? new double[0] : null;
            if (list.Count != count) return null;
            var totals = new double[count];
            int withRef = list.Count(x => x["ref"] != null && x["ref"].Type != JTokenType.Null);
            if (withRef != 0 && withRef != count) return null;
            var order = Enumerable.Range(0, count).ToList();
            if (withRef == count)
            {
                var refs = list.Select(x => Num(x["ref"])).ToList();
                if (refs.Any(r => r == null || r.Value != Math.Floor(r.Value)) || refs.Distinct().Count() != count) return null;
                order = Enumerable.Range(0, count).OrderBy(i => refs[i].Value).ToList();
            }
            // order[rank] = the answer entry for the rank-th row sent
            for (int rank = 0; rank < count; rank++)
            {
                var t = Num(list[order[rank]]["total"]);
                if (t == null) return null;
                totals[rank] = t.Value;
            }
            return totals;
        }

        /// <summary>
        /// A 400 answer's first field problem: { message: "Validation Error", errors: [ { field, message } ] } (beta 2026-12-07)
        /// gives "\"items[0].granite_total_price\" is required"; the quotes around the field name are dropped. Null when none.
        /// </summary>
        public static string FirstError(JToken answer)
        {
            // only an object has "errors": an array or a bare value (e.g. "Bad Gateway") would throw on the indexer
            var first = ((answer as JObject)?["errors"] as JArray)?.OfType<JObject>().FirstOrDefault();
            var m = Str(first, "message");
            if (string.IsNullOrWhiteSpace(m)) return null;
            m = Regex.Replace(m.Replace("\"", ""), @"\s+", " ").Trim();
            return m.Length > 160 ? m.Substring(0, 160) : m;
        }

        /// <summary>201 { data: { quote_no, version } } (or at the top): the quote number and version, else (null, 0).</summary>
        public static (string QuoteNo, int Version) Created(JToken answer)
        {
            var d = answer?["data"] is JObject inner ? inner : answer as JObject;
            var no = Str(d, "quote_no", "quoteNo");
            var v = Num(d?["version"]);
            return (no, v == null ? 1 : (int)v.Value);
        }

        /// <summary>The quote status as plain words (site values: draft, sent, confirmed, archived).</summary>
        public static string QuoteWord(string status)
        {
            switch ((status ?? "").Trim().ToLowerInvariant())
            {
                case "draft": return "Draft";
                case "sent": return "Sent";
                case "confirmed": return "Confirmed";
                case "archived": return "Archived";
                default: return string.IsNullOrWhiteSpace(status) ? null : status.Trim();
            }
        }

        /// <summary>
        /// GET /api/quoting/{quote}/versions/{n} { items: [...] } (or under data): the version's line items, to change them
        /// with their order_line_item_id filled in (section 4, step 5).
        /// </summary>
        public static JArray VersionItems(JToken answer)
        {
            if (answer is JObject o)
            {
                if (o["items"] is JArray a) return a;
                if (o["data"] is JObject d && d["items"] is JArray b) return b;
            }
            return null;
        }

        /// <summary>
        /// A quote line that has finishing, services or adjustments (added on the site): Update Quote sends granite lines only,
        /// so changing such a line from here could drop them. Sending them back as read was never proven, so the change is
        /// refused instead (checker note, 2026-12-07).
        /// </summary>
        public static bool HasExtras(JObject line)
        {
            if (line == null) return false;
            foreach (var k in new[] { "finishing", "finishings", "service", "services", "adjustments" })
                if (line[k] is JArray a && a.Count > 0) return true;
            return false;
        }

        /// <summary>A row added on the DeepCarve site to a quote line this PC made (finishing, a service or an adjustment).</summary>
        public sealed class Extra { public int Line; public string Kind; public JObject Row; public string Words; }

        static List<JObject> Rows(JObject line, params string[] names)
        {
            foreach (var n in names) if (line?[n] is JArray a) return a.OfType<JObject>().ToList();
            return new List<JObject>();
        }

        /// <summary>
        /// The rows of a quote version's lines that the add-on did not send (round 6, batch q2; owner answer 5: ask each time
        /// whether to keep them). <paramref name="sent"/>: for each line, the signatures of the finishing entries the add-on
        /// sent last time (SbFinishing.Sig); a finishing row that matches one of them is the add-on's own. Every service and
        /// adjustment is the site's (the add-on sends none). A link kept before batch q2 has no signatures: all its finishing
        /// counts as the site's (so the user is asked, never surprised). <paramref name="sentSvc"/> (round 6, batch s1): for each
        /// line, the signatures of the service rows the add-on sent (the Starburst service, SbServices.Sig); a service row with
        /// the same service name as one of them is the add-on's own (SbServices.TakeOwn: quantity 1 since round 8; a link saved
        /// before round 8 by name only), and is not asked about (it is sent again). Pure (SbQuoteSelfTest).
        /// </summary>
        public static List<Extra> SiteExtras(JArray have, JArray sent, JArray sentSvc = null)
        {
            var list = new List<Extra>();
            if (have == null) return list;
            for (int i = 0; i < have.Count; i++)
            {
                var line = have[i] as JObject;
                if (line == null) continue;
                var pre = have.Count > 1 ? "Line " + (i + 1) + ": " : "";
                var mine = ((sent != null && i < sent.Count ? sent[i] : null) as JArray)?.Select(x => (string)x).ToList() ?? new List<string>();
                var mineSvc = ((sentSvc != null && i < sentSvc.Count ? sentSvc[i] : null) as JArray)?.Select(x => (string)x).ToList() ?? new List<string>();
                foreach (var f in Rows(line, "finishing", "finishings"))
                {
                    if (mine.Remove(SbFinishing.Sig(f))) continue;
                    var sides = new[] { "front", "back", "top", "bottom", "left", "right" }.Where(s => Bool(f[s])).ToList();
                    list.Add(new Extra { Line = i, Kind = "finishing", Row = f,
                        Words = pre + (Str(f, "group_name") ?? "Finishing") + (Str(f, "type_name") is string t ? ", " + t : "") + (sides.Count > 0 ? " (" + string.Join(", ", sides) + ")" : "") });
                }
                var svcRows = Rows(line, "service", "services");
                var ownSvc = SbServices.OwnRows(mineSvc, svcRows);   // exact signature first, then TakeOwn (round 8: quantity 1)
                for (int k = 0; k < svcRows.Count; k++)
                {
                    var s = svcRows[k];
                    if (Bool(s["is_price_adjustment"]))
                        list.Add(new Extra { Line = i, Kind = "adjustment", Row = s, Words = pre + (Str(s, "price_adjustment_type") ?? "Price adjustment") });
                    else if (ownSvc.Contains(k)) continue;   // the add-on's own service row (Starburst, quantity 1; round 8)
                    else
                    {
                        var q = Num(s["quantity"]);
                        list.Add(new Extra { Line = i, Kind = "service", Row = s,
                            Words = pre + (Str(s, "service_type_name", "group_name", "service_group_name") ?? "Service") + (q != null && q.Value != 1 ? " x " + q.Value.ToString("0.##", CultureInfo.InvariantCulture) : "") });
                    }
                }
                // adjustments read back in a list of their own: they cannot be sent back from here (their sent shape is unknown)
                foreach (var a in Rows(line, "adjustments"))
                    list.Add(new Extra { Line = i, Kind = "adjustment-list", Row = a, Words = pre + (Str(a, "price_adjustment_type", "name", "type") ?? "Price adjustment") });
            }
            return list;
        }

        /// <summary>A row the add-on sent last time that is gone from the quote line (deleted on the DeepCarve site).</summary>
        public sealed class Gone { public int Line; public string Kind; public int Row; public string Sig; public string Words; }

        /// <summary>
        /// The rows the add-on sent last time (<paramref name="sent"/>, <paramref name="sentSvc"/>: the signatures kept with the
        /// quote link) that are no longer on the quote's lines (<paramref name="have"/>), and that this revision would put back:
        /// the same group and finish (or the same service) is among the add-on's own rows on that line now (<paramref name="items"/>,
        /// the first <paramref name="ownFin"/>[i] finishing rows and <paramref name="ownSvc"/>[i] service rows). Round 6 review:
        /// these are asked about with the rows added in DeepCarve (Keep leaves them off, Replace sends them), never put back
        /// quietly. Row is the index of the add-on's row on the line now. A link with no signatures gives none. Pure (SbFinishingSelfTest).
        /// </summary>
        public static List<Gone> SiteRemoved(JArray have, JArray sent, JArray sentSvc, JArray items, IList<int> ownFin, IList<int> ownSvc)
        {
            var list = new List<Gone>();
            if (have == null || items == null) return list;
            for (int i = 0; i < have.Count && i < items.Count; i++)
            {
                var line = have[i] as JObject;
                if (line == null) continue;
                var pre = have.Count > 1 ? "Line " + (i + 1) + ": " : "";
                var left = ((sent != null && i < sent.Count ? sent[i] : null) as JArray)?.Select(x => (string)x).Where(x => !string.IsNullOrEmpty(x)).ToList() ?? new List<string>();
                foreach (var f in Rows(line, "finishing", "finishings")) left.Remove(SbFinishing.Sig(f));
                var fin = (items[i] as JObject)?["finishing"] as JArray ?? new JArray();
                int nFin = ownFin != null && i < ownFin.Count ? Math.Min(ownFin[i], fin.Count) : 0;
                var used = new HashSet<int>();
                foreach (var g in left)
                {
                    var p = g.Split('|');
                    if (p.Length < 2) continue;
                    for (int k = 0; k < nFin; k++)
                    {
                        var f = fin[k] as JObject;
                        if (f == null || used.Contains(k) || !SameName(Str(f, "group_name"), p[0]) || !SameName(Str(f, "type_name"), p[1])) continue;
                        used.Add(k);
                        var sides = new[] { "front", "back", "top", "bottom", "left", "right" }.Where(s => Bool(f[s])).ToList();
                        list.Add(new Gone { Line = i, Kind = "finishing", Row = k, Sig = g,
                            Words = pre + (Str(f, "group_name") ?? "Finishing") + (Str(f, "type_name") is string t ? ", " + t : "") + (sides.Count > 0 ? " (" + string.Join(", ", sides) + ")" : "") });
                        break;
                    }
                }
                var leftSvc = ((sentSvc != null && i < sentSvc.Count ? sentSvc[i] : null) as JArray)?.Select(x => (string)x).Where(x => !string.IsNullOrEmpty(x)).ToList() ?? new List<string>();
                SbServices.OwnRows(leftSvc, Rows(line, "service", "services"));   // exact signature first, then TakeOwn (round 8: quantity 1)
                var svc = (items[i] as JObject)?["service"] as JArray ?? new JArray();
                int nSvc = ownSvc != null && i < ownSvc.Count ? Math.Min(ownSvc[i], svc.Count) : 0;
                var usedSvc = new HashSet<int>();
                foreach (var g in leftSvc)
                {
                    var p = g.Split('|');
                    if (p.Length < 2) continue;
                    for (int k = 0; k < nSvc; k++)
                    {
                        var s = svc[k] as JObject;
                        var name = Str(s, "service_type_name", "group_name", "service_group_name");
                        if (s == null || usedSvc.Contains(k) || !SameName(name, p[1])) continue;
                        usedSvc.Add(k);
                        list.Add(new Gone { Line = i, Kind = "service", Row = k, Sig = g, Words = pre + name });
                        break;
                    }
                }
            }
            return list;
        }

        /// <summary>The signature of a list of site rows, so the user's Keep / Replace answer is used only for the rows asked about.</summary>
        public static string ExtrasSig(List<Extra> extras)
            => string.Join(";", (extras ?? new List<Extra>()).Select(x => x.Kind + ":" + x.Words));
    }
}
