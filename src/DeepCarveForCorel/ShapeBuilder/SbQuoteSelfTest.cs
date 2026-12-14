using System;
using System.Collections.Generic;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The DeepCarve site connection of 2026-12-07, checked without CorelDRAW and without any call (tools\check-build.ps1
    /// runs it: 'SbQuoteSelfTest' is in its list): the price formulas against Calculation_Formulas.pdf's worked examples,
    /// the price book readers and quote bodies against canned answers in the shapes recorded on the site
    /// (docs\QuoteIntegration-2026-12-07.md), the order status words (Q3) and the Admin rule (Q11). Reads no settings,
    /// no files, and never calls DeepCarve.
    /// </summary>
    internal static class SbQuoteSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            // the quote's details note is never sent from a self-test (docs\Pricing-Docker-Plan.md E4): /notes is refused and counted
            bool wasTesting = Pricing.QuoteNote.SelfTesting; var wasPoster = Pricing.QuoteNote.Poster; int notesBefore = SbQuote.NotesCalls;
            Pricing.QuoteNote.SelfTesting = true;
            Pricing.QuoteNote.Poster = (p, b) => System.Threading.Tasks.Task.FromResult(new SbQuote.Answer { Status = 201 });
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.GetType().Name + " " + ex.Message); } }
            bool Is(double? v, double want) => v != null && Math.Abs(v.Value - want) < 0.005;

            Try("granite formulas (PDF section 1)", () =>
            {
                Check(Is(SbSiteFormulas.Granite("Base", 36, 12, 4, 10), 30), "Base 36 x 12 at $10 is $30.00");
                Check(Is(SbSiteFormulas.Granite("Bevel", 24, 12, 4, 20), 40), "Bevel 24 x 12 at $20 is $40.00");
                Check(Is(SbSiteFormulas.Granite("Tablet", 36, 6, 20, 45), 225), "Tablet 36 x 20 at $45 is $225.00");
                Check(Is(SbSiteFormulas.Granite("Slant", 42, 10, 16, 20), 70), "Slant 42 at $20 is $70.00");
                Check(Is(SbSiteFormulas.Granite("Bench Top", 36, 6, 20, 45), 225), "Bench Top follows the Tablet formula");
                Check(SbSiteFormulas.Granite("Custom", 30, 10, 15, 29) == null, "Custom is priced by hand, not by a formula");
                // the same from the builder's sizes: the face is the length times the size that is not the thickness
                Check(Is(SbSiteFormulas.GraniteFromBuilder("Base", "height", 36, 12, 4, 10), 30), "builder Base (thickness = height) is $30.00");
                Check(Is(SbSiteFormulas.GraniteFromBuilder("Bevel", "height", 24, 12, 8, 20), 40), "builder Bevel (thickness = height) is $40.00");
                Check(Is(SbSiteFormulas.GraniteFromBuilder("Tablet", "width", 36, 6, 20, 45), 225), "builder Tablet (thickness = width) is $225.00");
                Check(Is(SbSiteFormulas.GraniteFromBuilder("Slant", "height", 42, 10, 16, 20), 70), "builder Slant is $70.00");
                Check(Is(SbSiteFormulas.Money(90.625), 90.63) && Is(SbSiteFormulas.Money(135.3333), 135.33), "cents round half away from zero");
            });

            Try("finishing formulas (PDF section 2)", () =>
            {
                Check(Is(SbSiteFormulas.FinishSquareFoot("Base", 36, 12, 4, 29), 87), "Swan Base $87.00");
                Check(Is(SbSiteFormulas.FinishSquareFoot("Bevel", 24, 12, 8, 29), 58), "Swan Bevel $58.00");
                Check(Is(SbSiteFormulas.FinishSquareFoot("Flush", 24, 12, 4, 29), 58), "Swan Flush $58.00");
                Check(Is(SbSiteFormulas.FinishSquareFoot("Tablet", 36, 6, 20, 29), 145), "Swan Tablet $145.00");
                Check(Is(SbSiteFormulas.FinishSquareFoot("Slant", 42, 10, 16, 29), 135.33), "Swan Slant $135.33");
                Check(Is(SbSiteFormulas.FinishSquareFoot("Bench Top", 36, 6, 20, 29), 145), "Swan Bench Top $145.00");
                Check(Is(SbSiteFormulas.FinishSquareFoot("Bench Legs", 24, 6, 12, 29), 58), "Swan Bench Legs $58.00");
                Check(Is(SbSiteFormulas.FinishSquareFoot("Bench Pedestal", 24, 6, 18, 29), 87), "Swan Bench Pedestal $87.00");
                Check(Is(SbSiteFormulas.FinishSquareFoot("Custom", 30, 10, 15, 29), 90.63), "Swan Custom $90.63");
                // linear foot: Base, Front yes, Back no, Left and Right yes, rate $10 -> $50; Tablet all sides at $15 -> $140
                Check(Is(SbSiteFormulas.FinishLinearFoot("Base", 36, 12, 4, 1, 2, 10), 50), "linear foot Base example is $50.00");
                Check(Is(SbSiteFormulas.FinishLinearFoot("Tablet", 36, 6, 20, 2, 2, 15), 140), "linear foot Tablet example is $140.00");
                Check(Is(SbSiteFormulas.LinearRun(36, 10), 30) && Is(SbSiteFormulas.LinearRun(20, 15), 25), "one side: (inches / 12) x rate");
                // per unit and per instance, quantity 3
                var table = new[] { (20.0, 60.0), (100, 300), (50, 150), (30, 90), (110, 330), (60, 180), (40, 120), (120, 360), (70, 210) };
                foreach (var (price, cost) in table) Check(Is(SbSiteFormulas.PerUnit(price, 3), cost), "per unit $" + price + " x 3 is $" + cost);
                Check(Is(SbSiteFormulas.Adjustment("Discount", 25), -25) && Is(SbSiteFormulas.Adjustment("Surcharge", 25), 25), "a Discount subtracts, other adjustments add");
            });

            // canned answers in the recorded shapes (made-up ids and prices; no customer data)
            var itemTypes = JObject.Parse(@"{ data: [ { item_type_id: 12, name: 'Base' }, { item_type_id: 15, name: 'Bevel' }, { item_type_id: 14, name: 'Slant' } ] }");
            var matrix = JObject.Parse(@"{ columns: [
                { itemTypeId: 15, bracketId: 'b6', label: '6"" Bevel' }, { itemTypeId: 15, bracketId: 'b8', label: '8"" Bevel' },
                { itemTypeId: 14, bracketId: 's1', label: '10x16' }, { itemTypeId: 14, bracketId: 's2', label: '12 x 18' } ],
              entries: [ { colour: 'Georgia Grey', rows: [ { stoneId: 2008, supplierName: 'Supplier B', isPreferred: true }, { stoneId: 1001, supplierName: 'Supplier A', isPreferred: false } ] } ] }");
            var stones = JObject.Parse(@"{ entries: [
                { name: 'Georgia Grey', supplierId: 1, supplierName: 'Supplier A', isOwn: true, itemTypes: [ { itemTypeId: 15, stoneId: 1001, legacyId: 501, cells: [ { id: 71, bracketId: 'b8', price: 40 } ] } ] },
                { name: 'Georgia Grey', supplierId: 2, supplierName: 'Supplier B', isOwn: false, itemTypes: [ { itemTypeId: 15, stoneId: 2008, legacyId: 502, cells: [ { id: 72, bracketId: 'b8', price: 50 } ] } ] },
                { name: 'Dark Georgia Grey', supplierId: 2, supplierName: 'Supplier B', itemTypes: [ { itemTypeId: 15, stoneId: 2009, legacyId: 503, cells: [ { id: 73, bracketId: 'b8', price: 60 } ] } ] } ] }");

            Try("price book readers", () =>
            {
                Check(SbSiteBook.ItemTypeId(itemTypes, "bevel") == "15" && SbSiteBook.ItemTypeId(itemTypes, "Bench Top") == null, "item type id by name");
                var br = SbSiteBook.Brackets(matrix, "15");
                Check(br.Count == 2 && br[1].Thick == 8, "Bevel brackets 6\" and 8\"");
                Check(SbSiteBook.BracketFor(br, 8)?.Id == "b8" && SbSiteBook.BracketFor(br, 7) == null, "only an exact thickness is a bracket");
                var sl = SbSiteBook.Brackets(matrix, "14");
                Check(SbSiteBook.BracketFor(sl, null, 12, 18)?.Id == "s2" && SbSiteBook.BracketFor(sl, null, 10, 16)?.Id == "s1", "slant brackets by width x height");
                var c = SbSiteBook.Stone(stones, matrix, "Georgia Grey", "15", "b8", out var why);
                Check(c != null && c.StoneId == "2008" && c.CellId == "72" && c.Price == 50 && c.LegacyId == "502", "the Price Matrix's preferred supplier wins: " + why);
                var own = SbSiteBook.Stone(stones, new JObject(), "Georgia Grey", "15", "b8", out why);
                Check(own != null && own.StoneId == "1001", "without a preferred one, the shop's own supplier");
                Check(SbSiteBook.Stone(stones, matrix, "Georgia", "15", "b8", out why) == null && why != null, "Georgia does not match Georgia Grey (no 'contains')");
                Check(SbSiteBook.Stone(stones, matrix, "Georgia Grey", "15", "b6", out why) == null && why != null, "no cell for the bracket: no price");
                Check(SbSiteBook.FinishType("polished") == "Polish" && SbSiteBook.FinishType("starburst") == null, "the site says Polish; Starburst has no site finish type");
                Check(SbSiteBook.UnitOf("per_instance") == "each" && SbSiteBook.UnitOf("per_piece") == "piece" && SbSiteBook.UnitOf("linear_foot") == "linft" && SbSiteBook.UnitOf("square_foot") == "sqft", "pricing types as units");
                var fin = JObject.Parse(@"{ entries: [ { id: 9, name: '2"" Margins', finishTypes: [ { id: 1, name: 'Polish' } ],
                    rates: [ { id: 33, pricingType: 'linear_foot', itemType: { id: 15 }, cells: [ { id: 401, bracketId: 'b8', finishTypeId: 1, price: 26 } ] } ] } ] }");
                var f = SbSiteBook.Finish(fin, "2\" Margins", "Polish", "15", "b8");
                Check(f != null && f.Price == 26 && f.Unit == "linft" && f.CellId == "401" && f.RateId == "33", "finish cell by group, finish type and bracket");
                Check(SbSiteBook.Finish(fin, "2\" Margins", "Sawn", "15", "b8") == null, "no cell for another finish type");
                var svc = JObject.Parse(@"{ entries: [ { id: 5, name: 'Additional Character', pricingType: 'per_instance', cells: [ { id: 801, bracketId: 'b8', price: 3 } ] } ] }");
                var s = SbSiteBook.Service(svc, "Additional Character", "b8");
                Check(s != null && s.Unit == "each" && Is(SbSiteFormulas.PerUnit(s.Price, 10), 30), "Additional Character x 10 is $30.00");
            });

            Try("quote bodies", () =>
            {
                var c = SbSiteBook.Stone(stones, matrix, "Georgia Grey", "15", "b8", out _);
                var line = SbSiteBook.Line(1, "Bevel", "15", c, 24, 12, 8, SbQuote.CheckTotal);
                Check((long)line["fk_item_type_id"] == 15 && (long)line["fk_ps_stone_id"] == 2008 && (long)line["fk_stone_color_pricing_id"] == 502
                      && (long)line["fk_ps_stone_price_id"] == 72 && (string)line["fk_bracket_id"] == "b8" && (double)line["granite_total_price"] == -1
                      && line["order_line_item_id"].Type == JTokenType.Null, "line item fields (section 3); the price check sends the impossible total of -1");
                Check(!SbSiteBook.HasExtras(line) && SbSiteBook.HasExtras(JObject.Parse("{ finishing: [ { total_price: 0 } ], service: [] }"))
                      && SbSiteBook.HasExtras(JObject.Parse("{ finishing: [], service: [ { total_price: 30 } ] }")), "a quote line with finishing or services added on the site is seen");
                var items = new JArray(line);
                var body = new JObject();
                SbSiteBook.Totals(body, items);
                Check((double)body["list_price"] == -1 && (double)body["total_weight"] == 0, "totals around the items");
                var conflict = JObject.Parse(@"{ error: 'PRICING_CHANGED', changes: [ { lineRef: 1, component: 'stone', sent: 1, current: 1222.1 } ],
                    currentLines: [ { lineRef: 1, stoneTotal: 1222.1, finishings: [], services: [] } ] }");
                var cur = SbSiteBook.CurrentLines(conflict);
                Check(cur != null && SbSiteBook.FillTotals(items, cur) && Is((double)items[0]["granite_total_price"], 1222.1), "the 409 answer's stone total goes on the line");
                SbSiteBook.Totals(body, items, 253.33);
                Check(Is((double)body["list_price"], 1222.1) && Is((double)body["net_price"], 1222.1) && Is((double)body["total_weight"], 253.33), "totals after the price check");
                Check(SbSiteBook.CurrentLines(JObject.Parse("{ message: 'Validation Error' }")) == null, "a 400 is not a price answer");
                Check(!SbSiteBook.FillTotals(new JArray(line.DeepClone(), line.DeepClone()), JArray.Parse("[ { lineRef: 7, stoneTotal: 1 } ]")), "a line without a site total is not sent");
                var (no, ver) = SbSiteBook.Created(JObject.Parse("{ data: { quote_no: 'Q-0002-26-2075', version: 1 } }"));
                Check(no == "Q-0002-26-2075" && ver == 1, "201 answer: quote number and version");
                Check(SbSiteBook.QuoteWord("archived") == "Archived" && SbSiteBook.QuoteWord("draft") == "Draft", "quote status words");
                Check(SbSiteBook.VersionItems(JObject.Parse("{ data: { items: [ { order_line_item_id: 9 } ] } }"))?.Count == 1, "version items under data");
            });

            // answers captured on beta on 2026-12-07 from the add-on's own bodies (docs\QuoteIntegration-2026-12-07.md section 14),
            // cut down to the fields read; price book data and quote numbers only, no names, e-mails or tokens
            var betaTypes = JObject.Parse(@"{ data: [ { item_type_id: 15, name: 'Bevel', weight_formula: [
                { type: 'variable', value: 'length' }, { type: 'operator', value: '×' }, { type: 'variable', value: 'width' }, { type: 'operator', value: '×' },
                { type: 'variable', value: 'height' }, { type: 'operator', value: '÷' }, { type: 'number', value: '1728' }, { type: 'operator', value: '×' },
                { type: 'number', value: '200' }, { type: 'operator', value: '×' }, { type: 'number', value: '0.95' } ] },
              { item_type_id: 14, name: 'Slant', weight_formula: [
                { type: 'variable', value: 'length' }, { type: 'operator', value: '×' }, { type: 'paren', value: '(' }, { type: 'variable', value: 'width' },
                { type: 'operator', value: '×' }, { type: 'variable', value: 'height' }, { type: 'paren', value: ')' }, { type: 'operator', value: '÷' },
                { type: 'number', value: '1728' }, { type: 'operator', value: '×' }, { type: 'number', value: '200' }, { type: 'operator', value: '×' }, { type: 'number', value: '0.75' } ] },
              { item_type_id: 12, name: 'Base', weight_formula: [] } ] }");
            var betaMatrix = JObject.Parse(@"{ columns: [
                { itemTypeId: '15', bracketId: '77', label: '8"" Bevel' }, { itemTypeId: '15', bracketId: '86', label: '12"" Bevel' },
                { itemTypeId: '14', bracketId: '103', label: '10"" × 16"" Slant' }, { itemTypeId: '14', bracketId: '97', label: '10"" x 12"" Slant' },
                { itemTypeId: '12', bracketId: '75', label: '8"" Base' }, { itemTypeId: '12', bracketId: '81', label: '12"" Base' } ],
              entries: [ { colour: 'Georgia Grey', rows: [ { stoneId: '2004', stoneIds: [ '2004', '2005', '2007', '2008' ], supplierId: '37', isPreferred: true } ] } ],
              pagination: { hasMore: true, limit: 20, offset: 0, page: 1, pageCount: 4, total: 65 } }");
            var betaStones = JObject.Parse(@"{ entries: [
                { name: 'Georgia Grey', supplierId: 99, supplierName: 'Other Supplier', isOwn: true, itemTypes: [ { itemTypeId: 15, stoneId: 3008, legacyId: 9, cells: [ { bracketId: 86, id: 9, price: 1 } ] } ] },
                { name: 'Georgia Grey', supplierId: 37, supplierName: 'Supplier GG', isOwn: false, itemTypes: [
                  { itemTypeId: 12, stoneId: 2005, legacyId: 1252, cells: [ { bracketId: 75, id: 65, price: 45 } ] },
                  { itemTypeId: 14, stoneId: 2007, legacyId: 1250, cells: [ { bracketId: 103, id: 57, price: 110 } ] },
                  { itemTypeId: 15, stoneId: 2008, legacyId: 1249, cells: [ { bracketId: 77, id: 54, price: 50 }, { bracketId: 86, id: 56, price: 67.5 } ] } ] } ] }");
            JObject Args(string name, double l, double w, double h) => JObject.Parse("{ granite: { name: 'Georgia Grey' }, parts: [ { id: 'main', name: '" + name + "', size: { length: " + l + ", width: " + w + ", height: " + h + " } } ] }");

            Try("quote on beta (2026-12-07)", () =>
            {
                Check(SbQuote.CheckTotal < 0, "the price check total is impossible (-1), so DeepCarve never saves on it");
                Check(SbPricing.MatrixHasMore(betaMatrix, 1) && !SbPricing.MatrixHasMore(JObject.Parse("{ pagination: { hasMore: false, page: 1, pageCount: 1 } }"), 1)
                      && SbPricing.MatrixHasMore(JObject.Parse("{ pagination: { page: 1, pageCount: 3 } }"), 1), "the Price Matrix answers 20 colors a page: more pages are read");
                // the preferred row's stoneId is another item type's stone (2004); the Bevel's 2008 is in its stoneIds
                var c = SbSiteBook.Stone(betaStones, betaMatrix, "Georgia Grey", "15", "86", out var why);
                Check(c != null && c.StoneId == "2008" && c.CellId == "56" && c.SupplierId == "37", "the preferred supplier is found by the row's stoneIds, not only its stoneId: " + why);
                // canned stones, as the harness sent them to beta
                var problems = new List<string>();
                var bevel = SbSiteBook.Items(Args("Bevel", 24, 10, 12), "Bevel", "15", "height", betaStones, betaMatrix, SbQuote.CheckTotal, problems, SbSiteBook.WeightFormula(betaTypes, "Bevel"));
                Check(problems.Count == 0 && bevel.Count == 1 && (long)bevel[0]["fk_bracket_id"] == 86 && (long)bevel[0]["fk_ps_stone_price_id"] == 56
                      && (long)bevel[0]["fk_stone_color_pricing_id"] == 1249 && (double)bevel[0]["granite_total_price"] == -1 && Is((double?)bevel[0]["granite_weight"], 316.67),
                      "Bevel 24 x 10 x 12: 12\" Bevel bracket, cell 56, weight 316.67 lb from the item type's formula");
                var slant = SbSiteBook.Items(Args("Slant", 24, 10, 16), "Slant", "14", "height", betaStones, betaMatrix, SbQuote.CheckTotal, problems, SbSiteBook.WeightFormula(betaTypes, "Slant"));
                Check(problems.Count == 0 && slant.Count == 1 && (long)slant[0]["fk_bracket_id"] == 103 && Is((double?)slant[0]["granite_weight"], 333.33),
                      "Slant 24 x 10 x 16: the 10\" × 16\" bracket; weight with parentheses 333.33 lb");
                var base1 = SbSiteBook.Items(Args("Base", 36, 14, 8), "Base", "12", "height", betaStones, betaMatrix, SbQuote.CheckTotal, problems, SbSiteBook.WeightFormula(betaTypes, "Base"));
                Check(problems.Count == 0 && base1.Count == 1 && base1[0]["granite_weight"] == null && SbSiteBook.ItemsWeight(base1) == null, "Base: no weight formula on beta, so no weight is sent");
                var tall = SbSiteBook.Items(Args("Base", 36, 6, 24), "Base", "12", "height", betaStones, betaMatrix, SbQuote.CheckTotal, problems);
                Check(tall.Count == 0 && problems.Count == 1 && problems[0].Contains("24\"") && problems[0].Contains("8\", 12\""), "Base 24\" high: no bracket, and DeepCarve's sizes are named: " + string.Join("; ", problems));
                Check(Is(SbSiteBook.Formula(betaTypes["data"][0]["weight_formula"], 24, 12, 8), 253.333) && SbSiteBook.Formula(JArray.Parse("[ { type: 'variable', value: 'depth' } ]"), 1, 1, 1) == null
                      && SbSiteBook.Formula(JArray.Parse("[ { type: 'number', value: '2' }, { type: 'operator', value: '+' } ]"), 1, 1, 1) == null, "weight formula: 24 x 12 x 8 Bevel is 253.33 lb (as the site's own quote); unknown tokens give none");
                // 409 PRICING_CHANGED for the Bevel sent with -1
                var conflict = JObject.Parse(@"{ changes: [ { component: 'stone', current: 1277.69, lineRef: 1, ref: null, sent: -1 } ], code: 'PRICING_CHANGED',
                    currentLines: [ { adjustments: [], finishings: [], lineRef: 1, services: [], stoneTotal: 1277.69 } ], error: true,
                    message: 'Prices changed on 1 line since this screen was loaded.', status: 'failed', statusCode: 409, type: 'PRICING_CHANGED' }");
                Check(SbSiteBook.FillTotals(bevel, SbSiteBook.CurrentLines(conflict)) && Is((double)bevel[0]["granite_total_price"], 1277.69), "beta's 409: DeepCarve's $1,277.69 goes on the line");
                var made = SbSiteBook.Created(JObject.Parse(@"{ data: { quote_no: 'Q-0002-26-2076', version: 1 }, error: false, message: 'Quote created successfully', status: 'success', statusCode: 200, type: 'Default' }"));
                Check(made.QuoteNo == "Q-0002-26-2076" && made.Version == 1, "beta's 201: quote number and version");
                // Update Quote: the quote head and the version as beta gives them (prices as text)
                var head = JObject.Parse(@"{ statusCode: 200, data: { quote_no: 'Q-0002-26-2076', status: 'draft', current_version: 1, versions: [ { ver: 1, status: 'active' } ] } }");
                Check(SbSiteBook.Str(head["data"], "status") == "draft", "beta's quote head: status draft under data");
                // Update Quote changes only the version this PC made, while it is the current, active one
                Check(SbQuote.VersionRefusal((JObject)head["data"], "Q-0002-26-2076", 1) == null, "the remembered version 1 is current and active: changed");
                var newer = JObject.Parse(@"{ data: { quote_no: 'Q-0002-26-2076', status: 'draft', current_version: 2, versions: [ { ver: 1, status: 'archived' }, { ver: 2, status: 'active' } ] } }");
                var why2 = SbQuote.VersionRefusal((JObject)newer["data"], "Q-0002-26-2076", 1);
                Check(why2 != null && why2.Contains("newer version") && why2.Contains("Nothing was changed"), "current_version 2: version 1 is not changed (" + why2 + ")");
                var oldVer = JObject.Parse(@"{ quote_no: 'Q-1', status: 'draft', versions: [ { ver: 1, status: 'converted' } ] }");
                Check(SbQuote.VersionRefusal(oldVer, "Q-1", 1) != null && SbQuote.VersionRefusal(new JObject(), "Q-1", 1) == null, "a version that is not active is refused; a head without versions is allowed");
                // the stone must be in the drawing in front, once on its page
                JObject PartTag(string stone, string part) => new JObject { ["stone"] = stone, ["part"] = part, ["builder"] = "sb" };
                var drawn = new List<(int, JObject)> { (1, PartTag("a1", "die")), (1, PartTag("a1", "base")), (2, PartTag("a1", "die")) };
                Check(SbQuote.CopiesOnAPage(drawn, "a1") == 1 && SbQuote.CopiesOnAPage(drawn, "x9") == 0 && SbQuote.CopiesOnAPage(drawn, " ") == 0, "a stone once on its page (and on a layout page): 1; not in the drawing: 0");
                drawn.Add((1, PartTag("a1", "die")));
                Check(SbQuote.CopiesOnAPage(drawn, "a1") == 2, "a stone duplicated on its page: 2 (the copy is given its own id before the quote)");
                // a quote for this stone already on the site (another PC): found by its reference name, not when archived
                var listed = JObject.Parse(@"{ data: [ { quote_no: 'Q-9', reference_name: 'Order 1001, Bevel (Shape Builder)', status: 'archived' },
                    { quote_no: 'Q-7', reference_name: 'Order 1001, Bevel (Shape Builder)', status: 'draft' }, { quote_no: 'Q-8', reference_name: 'Order 10011, Bevel (Shape Builder)', status: 'draft' } ],
                    pagination: { totalRecords: 3 } }");
                var refName = SbQuote.ReferenceName("1001", "Bevel");
                Check(refName == "Order 1001, Bevel (Shape Builder)" && SbQuote.SameQuote(listed, refName) == "Q-7", "the order's quote for this stone is found on the site");
                Check(SbQuote.SameQuote(listed, refName, new HashSet<string> { "Q-7" }) == null && SbQuote.SameQuote(listed, SbQuote.ReferenceName("1002", "Bevel")) == null && SbQuote.SameQuote(null, refName) == null,
                      "a quote kept here for another stone, another order, or no list: not the same quote");
                Check(SbQuote.NotRemembered("Q-7").Contains("could not remember"), "a quote made but not remembered says so");
                var ver = JObject.Parse(@"{ data: { ver: 1, status: 'active', list_price: '1277.69', net_price: '1277.69', total_weight: 0, items: [ { order_line_item_id: 131,
                    item_type: 'Bevel', fk_bracket_id: 86, granite_length: 24, granite_total_price: 1277.69, granite_weight: null, pricing_source: 'engine', applied_multiplier: '2.4000', finishing: [], service: [] } ] } }");
                var have = SbSiteBook.VersionItems(ver);
                Check(have != null && have.Count == 1 && !SbSiteBook.HasExtras((JObject)have[0]) && Is(SbSiteBook.Num(ver["data"]["list_price"]), 1277.69), "beta's version: one line, no extras, prices as text read");
                var longer = SbSiteBook.Items(Args("Bevel", 30, 10, 12), "Bevel", "15", "height", betaStones, betaMatrix, SbQuote.CheckTotal, problems, SbSiteBook.WeightFormula(betaTypes, "Bevel"));
                SbSiteBook.CopyLineIds(longer, have);
                Check((long)longer[0]["order_line_item_id"] == 131 && (int)longer[0]["line_item_no"] == 1 && Is(SbSiteBook.ItemsWeight(longer), 395.83), "Update Quote: the version's line id; the new size's weight 395.83 lb");
                // a 400 says only Validation Error; the field is in errors[]
                var invalid = JObject.Parse(@"{ errors: [ { field: 'x', message: '""items[0].granite_total_price"" is required' } ], message: 'Validation Error', success: false }");
                Check(SbSiteBook.FirstError(invalid) == "items[0].granite_total_price is required" && SbSiteBook.FirstError(conflict) == null, "beta's 400: the field problem is read");
                var said = SbQuote.SiteError(400, invalid.ToString(), "quote");
                Check(said.Contains("Validation Error: items[0].granite_total_price is required"), "a refused quote names the field: " + said);
                Check(SbQuote.SiteError(404, @"{ error: true, message: 'Quote Q-0000-00-0000 not found.', statusCode: 404, type: 'DATA_NOT_FOUND' }", "quote").StartsWith("DeepCarve could not find the quote."), "beta's 404 words");
                Check(SbQuote.SiteError(409, conflict.ToString(), "quote").Contains("Nothing was saved"), "a second 409: prices changed while sending, nothing saved");
                // an error answer that is not an object (an array, a bare text or number) must not throw
                Check(SbSiteBook.FirstError(JArray.Parse("[]")) == null && SbSiteBook.FirstError(new JValue("Bad Gateway")) == null && SbSiteBook.FirstError(new JValue(502)) == null
                      && SbQuote.SiteError(502, "\"Bad Gateway\"", "quote").StartsWith("DeepCarve had a problem (502).") && SbQuote.SiteError(400, "[]", "quote").StartsWith("DeepCarve did not take the quote."),
                      "an array or bare-value error answer gives a plain refusal, not an exception");
                // mixed weights: a Bevel (formula) and a Base (none) weigh the Bevel's lines, so the quote agrees with its lines
                var mixed = new JArray(bevel[0].DeepClone(), base1[0].DeepClone());
                Check(Is(SbSiteBook.ItemsWeight(mixed), 316.67) && SbSiteBook.ItemsWeight(new JArray()) == null, "mixed weights: the lines that have a weight are added; none gives no weight");
            });

            Try("assemblies: one quote line per piece in its own item type (round 14, owner 2026-12-08)", () =>
            {
                // a die (Bevel) on a base: one stone, two pieces, each its own line in its own item type
                var asm = JObject.Parse(@"{ granite: { name: 'Georgia Grey' }, itemType: { id: 'bevel', name: 'Bevel' }, parts: [
                    { id: 'main', name: 'Die', piece: 'main', pieceRole: 'die', primary: true, size: { length: 24, width: 10, height: 12 } },
                    { id: 'p2', name: 'Base', piece: 'p2', pieceRole: 'base', itemType: { id: 'base', name: 'Base' }, size: { length: 36, width: 14, height: 8 } } ] }");
                var types = SbQuote.PartItemTypes(asm);
                Check(types.Count == 2 && (string)types[0]["id"] == "bevel" && (string)types[1]["id"] == "base", "each part's item type: the die falls back to the stone's, the base has its own");
                Check(SbQuote.TypeKey(types[0]) == "bevel" && SbQuote.TypeKey(JObject.Parse("{ name: 'Shop Base' }")) == "Shop Base" && SbQuote.TypeKey(null) == "", "item types are looked up once by id, else name");
                var lineTypes = new[]
                {
                    new SbSiteBook.PartType { Name = "Bevel", Id = "15", Axis = "height", Weight = SbSiteBook.WeightFormula(betaTypes, "Bevel") },
                    new SbSiteBook.PartType { Name = "Base", Id = "12", Axis = "height", Weight = SbSiteBook.WeightFormula(betaTypes, "Base") }
                };
                var problems = new List<string>();
                var lines = SbSiteBook.Items(asm, i => lineTypes[i], betaStones, betaMatrix, SbQuote.CheckTotal, problems);
                Check(problems.Count == 0 && lines.Count == 2, "an assembly of two pieces gives two lines: " + string.Join("; ", problems));
                Check(lines.Count == 2 && (string)lines[0]["item_type"] == "Bevel" && (long)lines[0]["fk_item_type_id"] == 15 && (long)lines[0]["fk_bracket_id"] == 86
                      && (string)lines[1]["item_type"] == "Base" && (long)lines[1]["fk_item_type_id"] == 12 && (long)lines[1]["fk_bracket_id"] == 75 && (int)lines[1]["line_item_no"] == 2,
                      "the die's line is a Bevel in a Bevel bracket, the base's line a Base in a Base bracket");
                Check(lines.Count == 2 && Is((double?)lines[0]["granite_weight"], 316.67) && lines[1]["granite_weight"] == null, "each line has its own item type's weight formula");
                // a stone whose parts name no item type gives exactly the old single-type lines
                var one = Args("Bevel", 24, 10, 12);
                var before = SbSiteBook.Items(one, "Bevel", "15", "height", betaStones, betaMatrix, SbQuote.CheckTotal, problems, SbSiteBook.WeightFormula(betaTypes, "Bevel"));
                var now = SbSiteBook.Items(one, i => lineTypes[0], betaStones, betaMatrix, SbQuote.CheckTotal, problems);
                Check(JToken.DeepEquals(before, now) && SbQuote.PartItemTypes(JObject.Parse("{ itemType: { id: 'tablet' }, parts: [ { id: 'main' }, { id: 'wingL' } ] }")).TrueForAll(t => (string)t["id"] == "tablet"),
                      "a part with no itemType gives the old single-type result");
                Check(SbQuote.PartItemTypes(JObject.Parse("{ itemType: { id: 'tablet' } }")).Count == 1, "no parts: the stone itself is the one line");
                // the refusals name the piece only in an assembly
                Check(SbQuote.TypeRefusal("Base", 1, "Shop Base", null, true) == "Shop Base is not a DeepCarve item type, so it cannot go on a quote from here."
                      && SbQuote.TypeRefusal("Base", 2, "Shop Base", null, true).StartsWith("Base: Shop Base is not a DeepCarve item type")
                      && SbQuote.TypeRefusal(null, 1, null, null, true).StartsWith("This piece is not"), "a refused item type names the piece of an assembly");
                Check(SbQuote.LineCountRefusal(3, 2, "Q-7").StartsWith("A piece was added or removed") && SbQuote.LineCountRefusal(3, 2, "Q-7").Contains("Nothing was changed"),
                      "a piece added after quoting: the change is refused and says why");
                Check(SbQuote.LineCountRefusal(1, 2, "Q-7") == "This stone now has 1 piece and quote Q-7 has 2 lines. Change the quote on the DeepCarve site. Nothing was changed.",
                      "a one-piece stone keeps the old line-count words");
                // round 14 review: the same number of pieces in another order (Base removed, a new Base added) is refused too
                Check(SbQuote.PieceOrderRefusal(new JArray("main", "p2", "p3"), new List<string> { "main", "p3", "p4" }, "Q-7") != null
                      && SbQuote.PieceOrderRefusal(new JArray("main", "p2", "p3"), new List<string> { "main", "p2", "p3" }, "Q-7") == null
                      && SbQuote.PieceOrderRefusal(null, new List<string> { "main", "p3" }, "Q-7") == null
                      && SbQuote.PieceOrderRefusal(new JArray("main"), new List<string> { "main" }, "Q-7") == null,
                      "a revision whose pieces moved between lines is refused; the same pieces, a single stone or an older link pass");
                // a change request: each piece in its own item type (certain mapping), else the stone's
                var ch = JObject.Parse(@"{ parts: [ { id: 'main', name: 'Die', size: { length: 24, width: 10, height: 12 } },
                    { id: 'p2', name: 'Base', itemType: { id: 'x', deepcarve: { name: 'Base', certain: true } }, size: { length: 36, width: 14, height: 8 } } ] }");
                var pieces = SbOrderChange.Pieces(ch, "Bevel", null);
                Check(pieces.Count == 2 && pieces[0].ItemType == "Bevel" && pieces[1].ItemType == "Base", "change request: the base is a Base, the die keeps the stone's type");
            });

            Try("Request Quote (2026-12-07, round 6)", () =>
            {
                // lineRef matching: two pieces, DeepCarve's answer in the other order still gives each piece its own price
                var two = JObject.Parse("{ granite: { name: 'Georgia Grey' }, parts: [ { id: 'die', name: 'Die', size: { length: 24, width: 10, height: 12 } }, { id: 'cap', name: 'Cap', size: { length: 24, width: 10, height: 8 } } ] }");
                var problems = new List<string>();
                JArray Two() => SbSiteBook.Items(two, "Bevel", "15", "height", betaStones, betaMatrix, SbQuote.CheckTotal, problems);
                var items = Two();
                Check(problems.Count == 0 && items.Count == 2 && (int)items[0]["line_item_no"] == 1 && (int)items[1]["line_item_no"] == 2, "two pieces: lines 1 and 2");
                var swapped = JArray.Parse("[ { lineRef: 2, stoneTotal: 900.5 }, { lineRef: 1, stoneTotal: 1277.69 } ]");
                var st = SbSiteBook.StoneTotals(swapped, out var byOrder);
                Check(st != null && !byOrder && Is(st[1], 1277.69) && Is(st[2], 900.5), "StoneTotals: by lineRef");
                Check(SbSiteBook.FillTotals(items, swapped) && Is((double)items[0]["granite_total_price"], 1277.69) && Is((double)items[1]["granite_total_price"], 900.5),
                      "an answer in another order: each piece gets its own lineRef's price (matched by position before round 6)");
                var per = SbQuote.PartTotals(two, items);
                Check(per.Count == 2 && JObject.FromObject(per[0])["id"].ToString() == "die" && Is((double?)JObject.FromObject(per[0])["total"], 1277.69)
                      && JObject.FromObject(per[1])["id"].ToString() == "cap" && Is((double?)JObject.FromObject(per[1])["total"], 900.5), "the price lines get each piece's total by its id");
                items = Two();
                Check(SbSiteBook.FillTotals(items, JArray.Parse("[ { stoneTotal: 10 }, { stoneTotal: 20 } ]")) && Is((double)items[1]["granite_total_price"], 20), "no lineRef at all: in order");
                items = Two();
                Check(!SbSiteBook.FillTotals(items, JArray.Parse("[ { lineRef: 1, stoneTotal: 10 }, { stoneTotal: 20 } ]")) && (double)items[0]["granite_total_price"] == -1,
                      "some with and some without a lineRef: not read, and no line is half filled");
                Check(!SbSiteBook.FillTotals(Two(), JArray.Parse("[ { lineRef: 1, stoneTotal: 10 }, { lineRef: 1, stoneTotal: 20 } ]")), "a lineRef given twice: not read");
                Check(!SbSiteBook.FillTotals(Two(), JArray.Parse("[ { lineRef: 1, stoneTotal: 10 }, { lineRef: 3, stoneTotal: 20 } ]")), "a line with no answer of its own: not read");
                Check(!SbSiteBook.FillTotals(Two(), JArray.Parse("[ { lineRef: 1, stoneTotal: 10 }, { lineRef: 2 } ]")) && SbSiteBook.StoneTotals(JArray.Parse("[ { lineRef: 2 } ]"), out _) == null,
                      "a line with no stoneTotal: not read");
                Check(!SbSiteBook.FillTotals(Two(), JArray.Parse("[ { stoneTotal: 10 } ]")), "no lineRef and fewer answers than lines: not read");

                // the first call is only ever the price check: every line at -1, no finishing or service
                Check(SbQuote.SafeCheckBody(Two()), "a price check body of -1 lines is safe to send");
                var zero = Two(); zero[1]["granite_total_price"] = 0;
                Check(!SbQuote.SafeCheckBody(zero), "a $0 line could match DeepCarve and save a quote: never sent");
                var priced = Two(); SbSiteBook.FillTotals(priced, swapped);
                Check(!SbQuote.SafeCheckBody(priced), "a body with DeepCarve's totals already on it is never the first call");
                var extra = Two(); ((JArray)extra[0]["finishing"]).Add(new JObject { ["total_price"] = 0 });
                Check(!SbQuote.SafeCheckBody(extra) && !SbQuote.SafeCheckBody(new JArray()) && !SbQuote.SafeCheckBody(null), "finishing on the check, or no lines: not sent");

                // status words and the order refusal (owner answer 4: a stone on an order makes no quote)
                Check(SbQuote.Refusal(false, null, "a1") == SbQuote.SignedOutText, "signed out: sign in first");
                Check(SbQuote.Refusal(true, "0002-26-0001", "a1") == "This stone is on order 0002-26-0001: press Request Change to ask DeepCarve for a change.", "an order's drawing: no quote, said plainly");
                Check(SbQuote.Refusal(false, "0002-26-0001", "a1") == SbQuote.SignedOutText && SbQuote.Refusal(true, "0002-26-0001", null).StartsWith("This stone is on order"), "signed out is said first; the order before the stone");
                Check(SbQuote.Refusal(true, null, " ") == SbQuote.NoStoneText && SbQuote.Refusal(true, "", "a1") == null, "not in CorelDRAW yet: put it in first; otherwise a quote is made");
                Check(SbPricing.PricedNote.Contains("Request Quote") && !SbQuote.SignedOutText.Contains("Send to Quote"), "the words name Request Quote");
                var refA = SbQuote.QuoteReference("Bevel", "a1b2c3d4e5f6"); var refB = SbQuote.QuoteReference("Bevel", "ffff0000aaaa");
                Check(refA == "Bevel (Shape Builder a1b2c3d4)" && refA != refB && SbQuote.QuoteReference(" ", "x") == "Stone (Shape Builder x)", "two stones with one name get two references");
                var listedNow = new JObject { ["data"] = new JArray(new JObject { ["quote_no"] = "Q-5", ["reference_name"] = refA, ["status"] = "draft" }) };
                Check(SbQuote.SameQuote(listedNow, refA) == "Q-5" && SbQuote.SameQuote(listedNow, refB) == null, "the site's quote for this stone is found by its own reference only");

                // price lists: read again at every sign-in and at least once a week, never in between
                var now = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
                Check(SbPricing.ListsDue(null, null, now), "never read: read");
                Check(!SbPricing.ListsDue(now.AddHours(-1), now.AddHours(-2), now), "read after the sign-in, an hour ago: kept (no surprise mid-flow)");
                Check(SbPricing.ListsDue(now.AddHours(-3), now.AddHours(-2), now), "read before the last sign-in: read again");
                Check(!SbPricing.ListsDue(now.AddDays(-6.9), null, now) && SbPricing.ListsDue(now.AddDays(-7), null, now) && SbPricing.ListsDue(now.AddDays(-30), now.AddDays(-40), now),
                      "a week old: read again; under a week: kept");
                // the live add-on's sign-in mark is put back afterwards, so a self-test run never reads the lists again
                SbPricing.ReadSignInMark(out bool wasSeen, out DateTime? wasAt);
                try
                {
                    SbPricing.NoteSignIn(false);
                    Check(SbPricing.NoteSignIn(true) && !SbPricing.NoteSignIn(true), "a sign-in is seen once");
                    Check(!SbPricing.NoteSignIn(false) && SbPricing.NoteSignIn(true), "signed out then in again: a new sign-in");
                }
                finally { SbPricing.PutBackSignInMark(wasSeen, wasAt); }
            });

            Try("order status (Q3)", () =>
            {
                Check(DeepCarveMapper.SiteStatus("DesignUploaded") == "Design uploaded" && DeepCarveMapper.SiteStatus("Ready to Ship") == "Ready to Ship"
                      && DeepCarveMapper.SiteStatus("revise") == "Revise" && DeepCarveMapper.SiteStatus("  ") == null, "site status words");
                var o = DeepCarveMapper.MapOrder(JObject.Parse("{ order_number: '0002-26-0001', status: 'Production', lineItemList: [] }"));
                Check(o.Status == "Production" && o.DeepCarveStatus == "Production", "a signed-in order shows its own status, not Draft");
                var none = DeepCarveMapper.MapOrder(JObject.Parse("{ order_number: '0002-26-0002' }"));
                Check(none.Status == DeepCarveMapper.Draft, "no status from DeepCarve: Draft");
            });

            Try("account type (Q11)", () =>
            {
                var ok = DeepCarveSession.ParseSession(@"{ accessToken: 't', user: { email: 'a@example.com', fname: 'A', role: 'admin',
                    permissions: { item_type_configuration: { create: true, read: true, update: true, delete: false } } } }", out _, out _, out var acc);
                Check(ok && acc.Role == "admin" && acc.CanChangeItemTypes == true, "role and item type permission read from the session");
                DeepCarveSession.ParseSession(@"{ accessToken: 't', user: { email: 'a@example.com' } }", out _, out _, out var plain);
                Check(plain.Role == null && plain.CanChangeItemTypes == null && plain.CanEditPricing == null, "no role given: none");
                // owner Q11 (2026-12-07): role admin, or the pricing settings permission; the PC switch no longer counts
                DeepCarveSession.ParseSession(@"{ accessToken: 't', user: { email: 'b@example.com', role: 'manager',
                    permissions: { price_matrix: { read: true, update: true }, item_type_configuration: { update: false } } } }", out _, out _, out var mgr);
                Check(mgr.Role == "manager" && mgr.CanEditPricing == true && mgr.CanChangeItemTypes == false, "pricing settings permission read from the session (price_matrix)");
                DeepCarveSession.ParseSession(@"{ accessToken: 't', user: { email: 'c@example.com', role: 'designer',
                    permissions: { pricing_settings: { update: false }, price_matrix: { update: true } } } }", out _, out _, out var des);
                Check(des.CanEditPricing == false, "pricing_settings is read before price_matrix");
                Check(ShapeBuilderTools.AdminFrom("admin", null).Admin && ShapeBuilderTools.AdminFrom("Admin", false).Admin, "an admin account is Admin");
                Check(ShapeBuilderTools.AdminFrom("manager", true).Admin, "a shop's own role allowed to change pricing settings is Admin (edits and makes shapes)");
                var designer = ShapeBuilderTools.AdminFrom("designer", false);
                Check(!designer.Admin && designer.Why != null && designer.Why.Contains("may not") && designer.Why.Contains("designer"), "an account without the pricing settings permission is not Admin, and says why");
                Check(!ShapeBuilderTools.AdminFrom("owner", null).Admin, "another role with no permission given is not Admin");
                Check(!ShapeBuilderTools.AdminFrom(null, null).Admin && ShapeBuilderTools.AdminFrom(null, null).Why == SbStore.NotAdmin, "signed out (no role) is not Admin and is asked to sign in");
            });

            // finishing on the quote, revisions and copied stones (round 6, batch q2)
            fails.AddRange(SbFinishingSelfTest.SelfTest());
            // service fills (Starburst) on the quote (round 6, batch s1)
            fails.AddRange(SbServicesSelfTest.SelfTest());
            // sandblast designs and etchings on the quote (round 11, owner answer 5)
            fails.AddRange(SbArtSelfTest.SelfTest());
            // sandblast by the square foot and the Custom Corner etching (owner, 2026-12-09)
            fails.AddRange(SbBlastSelfTest.SelfTest());
            // sunk bands by their running length, Shape carved on its own service (owner, 2026-12-14, band builder answer 6)
            fails.AddRange(SbBandsSelfTest.SelfTest());
            // the quote's customer: the funeral home or retailer and its contact (round 7, batch cp)
            fails.AddRange(SbCustomersSelfTest.SelfTest());
            if (SbQuote.NotesCalls != notesBefore) fails.Add("a self-test reached DeepCarve's quote notes (" + (SbQuote.NotesCalls - notesBefore) + " calls)");
            Pricing.QuoteNote.SelfTesting = wasTesting; Pricing.QuoteNote.Poster = wasPoster;
            return fails;
        }
    }
}
