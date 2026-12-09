using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DeepCarve.Corel.Connection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The self-test of the order change request (Connection\OrderChange.cs; round 7 batch cr): canned order details shaped like
    /// the order layout file (lineItemList with order_line_item_id, revision, updated_at, email, fk_org_id), every name and
    /// e-mail made up. The order read, the POST, the clipboard, the settings store and the log are swapped for in-memory
    /// stand-ins: no network call, no CorelDRAW, nothing written. Run by tools\check-build.ps1.
    /// </summary>
    internal static class OrderChangeSelfTest
    {
        private const string Order = "0010-26-2044";
        private const string Family = "Quillfeather";

        private static JObject Detail(Action<JObject> change = null)
        {
            // round 9: shaped like the order details behind the beta capture (QuoteIntegration section 17); every value made up
            var d = JObject.Parse(@"{ ""success"": true, ""data"": { ""id"": 812, ""revision"": 3, ""updated_at"": ""2026-12-07T15:00:00.000Z"", ""order_number"": ""0010-26-2044"",
  ""order_status"": ""Confirmed"", ""first_name"": ""Testa"", ""last_name"": ""Quillfeather"", ""family_name"": ""Quillfeather"", ""email"": ""test@example.com"",
  ""phone"": ""5550100"", ""street_address"": ""1 Sample Way"", ""city"": ""Testville"", ""state"": ""GA"", ""zip_code"": ""30000"", ""fk_org_id"": 2,
  ""organization_name"": null, ""fk_cemetry_id"": 77, ""foundation"": ""Standard"", ""fk_foundation_id"": ""12"", ""foundation_cost"": null,
  ""total_amount"": ""1236.40"", ""designId"": ""D-100"", ""doc_type"": null, ""delivery_address_line_1"": ""2 Sample Rd"", ""delivery_city"": ""Testburg"",
  ""delivery_state"": ""GA"", ""delivery_county"": ""Sample County"", ""delivery_zip_code"": ""30001"", ""latitude"": ""33.1"", ""longitude"": ""-84.2"",
  ""cemetry"": { ""cemetry_id"": 77, ""name"": ""Sample Cemetery"", ""physical_address"": ""3 Sample Ln"", ""physical_city"": ""Testburg"", ""physical_state"": ""GA"",
    ""physical_zip"": ""30002"", ""physical_county"": ""Sample County"", ""latitude"": ""33.2"", ""longitude"": ""-84.3"" },
  ""foundation_details"": { ""foundation_id"": ""12"", ""foundation_name"": ""Standard"" },
  ""decedent_info"": { ""names_date_format"": ""Month D, YYYY"", ""wedding_date_format"": null, ""decedents"": [], ""epitaphs"": [], ""weddings"": [], ""inscription_note"": null },
  ""ref_file_urls"": [],
  ""lineItemList"": [
    { ""order_line_item_id"": 501, ""line_item_no"": 1, ""item_type"": ""Bevel"", ""fk_item_type_id"": 15, ""granite_length"": ""24"", ""granite_width"": ""10"", ""granite_height"": ""12"",
      ""granite_quantity"": 1, ""stone_color_name"": ""Georgia Grey"", ""fk_stone_color_pricing_id"": 900, ""fk_supplier_id"": 22, ""supplier_name"": ""Sample Supplier"",
      ""fk_ps_stone_id"": ""2008"", ""fk_ps_stone_price_id"": ""3001"", ""fk_bracket_id"": 4, ""pricing_source"": ""engine"", ""size_limits_applied"": false, ""fk_quote_id"": null,
      ""granite_total_price"": 1236.4, ""granite_weight"": 253.33, ""total_finishing_price"": 0, ""total_service_price"": 0, ""markup_amount"": ""727.19"", ""applied_multiplier"": ""2.4000"",
      ""finishing"": [], ""service"": [] },
    { ""order_line_item_id"": 502, ""line_item_no"": 2, ""item_type"": ""Base"", ""granite_length"": ""36"", ""granite_width"": ""14"", ""granite_height"": ""8"",
      ""stone_color_name"": ""Georgia Grey"", ""finishing"": [], ""service"": [] } ] } }");
            change?.Invoke((JObject)d["data"]);
            return d;
        }

        private static OrderChange.PieceNow Bevel(double l, string granite, bool? starburst)
            => new OrderChange.PieceNow { Part = "main", Name = "Bevel", ItemType = "Bevel", L = l, W = 10, H = 12, Granite = granite, Starburst = starburst };

        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }

            // ---- the stand-ins, put back at the end
            var oldOn = OrderChange.SendOn; var oldLoad = OrderChange.Load; var oldSave = OrderChange.Save; var oldNow = OrderChange.Now;
            var oldSite = OrderChange.SiteOf; var oldWrite = OrderChange.Write; var oldGet = OrderChange.GetOrder; var oldPost = OrderChange.Post;
            var oldCopy = OrderChange.Copy; var oldOpen = OrderChange.Open; var oldWeb = OrderChange.WebOf;
            var store = new Dictionary<string, JObject>();
            var logs = new List<string>();
            var posts = new List<string>();
            var opens = new List<string>();
            bool openOk = true;
            string clip = null;
            bool on = false;
            JObject current = Detail();
            // the 201 answer as the beta capture shows it (section 17)
            ApiResult postAnswer = new ApiResult { Status = 201, Body = @"{ ""success"": true, ""message"": ""Change request created successfully."", ""data"": { ""id"": 44,
  ""request_number"": ""ORR-20261207-00012"", ""fk_order_id"": 812, ""order_number"": ""0010-26-2044"", ""type"": ""Change"", ""status"": ""Pending"", ""reason"": ""r"" } }" };
            try
            {
                OrderChange.SendOn = () => on;
                OrderChange.Load = k => store.TryGetValue(k, out var v) ? (JObject)v.DeepClone() : null;
                OrderChange.Save = (k, v) => store[k] = (JObject)v.DeepClone();
                OrderChange.Now = () => new DateTime(2026, 12, 7, 22, 0, 0, DateTimeKind.Utc);
                OrderChange.SiteOf = () => "test site";
                OrderChange.Write = t => logs.Add(t);
                OrderChange.GetOrder = n => Task.FromResult(new ApiResult { Status = 200, Body = current.ToString(Formatting.None) });
                OrderChange.Post = json => { posts.Add(json); return Task.FromResult(postAnswer); };
                OrderChange.Copy = t => { clip = t; return true; };
                OrderChange.Open = u => { opens.Add(u); return openOk; };
                OrderChange.WebOf = () => "https://web.example.test";

                var x1 = (JObject)Detail()["data"];
                var x1Text = x1.ToString(Formatting.None);

                // 1. size, granite, Starburst: exactly 3 diffs, in that order
                var pieces = new List<OrderChange.PieceNow> { Bevel(30, "Jet Black", true) };
                var ids = OrderChange.Match(x1, pieces, null, null, out var asks, out var refusal);
                Check(refusal == null && asks.Count == 0 && ids.Count == 1 && ids[0] == "501", "1: the Bevel is order item 501");
                var diffs = OrderChange.Diffs(x1, pieces, ids);
                Check(diffs.Count == 3, "1: 3 diffs, got " + diffs.Count);
                if (diffs.Count == 3)
                {
                    Check((string)diffs[0]["label"] == "Item 1 Bevel: size" && (string)diffs[0]["old"] == "24 x 10 x 12" && (string)diffs[0]["new"] == "30 x 10 x 12", "1: size diff " + diffs[0]);
                    Check((string)diffs[1]["label"] == "Item 1 Bevel: granite" && (string)diffs[1]["old"] == "Georgia Grey" && (string)diffs[1]["new"] == "Jet Black", "1: granite diff " + diffs[1]);
                    Check((string)diffs[2]["label"] == "Item 1 Bevel: Starburst" && (string)diffs[2]["old"] == "None" && (string)diffs[2]["new"] == "Yes", "1: Starburst diff (round 8: Yes, not square feet) " + diffs[2]);
                }

                // 2. the same stone as the order: no diffs ("24" = 24, the granite's case aside), and the plain refusal
                var same = new List<OrderChange.PieceNow> { Bevel(24, "georgia grey", false) };
                Check(OrderChange.Diffs(x1, same, ids).Count == 0, "2: the same stone gives no diffs");
                var dSame = new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = same };
                Check(OrderChange.Fill(dSame, x1, out _) == OrderChange.NoDiffWords(Order), "2: no change to ask for");
                Check(OrderChange.Diffs(x1, new List<OrderChange.PieceNow> { Bevel(24, "Georgia Grey", null) }, ids).Count == 0, "2: Starburst not looked at: no Starburst diff");
                // round 8: only whether a Starburst is there counts; an order line with an old square-feet quantity is "Yes"
                var sbRow = (JObject)x1.DeepClone();
                ((JObject)((JArray)sbRow["lineItemList"])[0])["service"] = JArray.Parse(@"[ { ""service_type_name"": ""Starburst"", ""quantity"": 3.47 } ]");
                Check(OrderChange.StarburstOf((JObject)((JArray)sbRow["lineItemList"])[0]) && OrderChange.Diffs(sbRow, new List<OrderChange.PieceNow> { Bevel(24, "Georgia Grey", true) }, ids).Count == 0,
                      "2: a Starburst on the order (any quantity) and Starburst in the drawing: no Starburst diff");
                var sbGone = OrderChange.Diffs(sbRow, new List<OrderChange.PieceNow> { Bevel(24, "Georgia Grey", false) }, ids);
                Check(sbGone.Count == 1 && (string)sbGone[0]["old"] == "Yes" && (string)sbGone[0]["new"] == "None", "2: Starburst taken off the drawing: Yes to None");

                // 3. snapshot_x2 changes only line 501's sizes; line 502 and x1 stay as they were
                var x2 = OrderChange.Snapshot2(x1, pieces, ids);
                var l1 = (JObject)x2["lineItemList"][0]; var l2 = (JObject)x2["lineItemList"][1];
                Check((string)l1["granite_length"] == "30" && l1["granite_length"].Type == JTokenType.String, "3: line 501 length written as text 30");
                Check((string)l1["granite_width"] == "10" && (string)l1["granite_height"] == "12", "3: line 501 width and height unchanged");
                // round 9 fix: the granite stays the order's own (name and ids together); a new granite is only in the diffs
                Check((string)l1["stone_color_name"] == "Georgia Grey" && (int)l1["fk_supplier_id"] == 22 && (string)l1["fk_ps_stone_id"] == "2008"
                      && (int)l1["fk_bracket_id"] == 4 && (string)l1["supplier_name"] == "Sample Supplier", "3: line 501 granite name and ids stay the order's own");
                Check(diffs.Any(d => ((string)d["label"]).EndsWith("granite", StringComparison.Ordinal) && (string)d["new"] == "Jet Black"), "3: the new granite is in the diffs");
                Check(OrderChange.SizesChanged(x1, x2) && !OrderChange.SizesChanged(x1, (JObject)x1.DeepClone()), "3: sizes changed is told");
                Check(JToken.DeepEquals(l2, x1["lineItemList"][1]), "3: line 502 untouched");
                Check(x1.ToString(Formatting.None) == x1Text, "3: snapshot_x1 not changed by snapshot_x2");
                Check(((JArray)x2["lineItemList"]).Count == 2 && !x2.ToString().Contains("_removed"), "3: no line added or removed");

                // 4. the body: exactly the 11 keys in the site's order, type Change; refusals
                var body = OrderChange.Body(x1, x2, diffs, "  Customer asked for a longer Bevel.  ", OrderChange.Payload(x2), out var why);
                var keys = body?.Properties().Select(p => p.Name).ToList() ?? new List<string>();
                Check(string.Join(",", keys) == "order_id,order_number,type,reason,family_name,customer_email,fk_org_id,payload,diffs,snapshot_x1,snapshot_x2",
                      "4: the 11 keys, got " + string.Join(",", keys));
                Check(body != null && (string)body["type"] == "Change" && (int)body["order_id"] == 812 && (string)body["order_number"] == Order && (int)body["fk_org_id"] == 2,
                      "4: type, order id, number and organization");
                Check(body != null && (string)body["reason"] == "Customer asked for a longer Bevel.", "4: the reason is trimmed");
                Check(OrderChange.Body(x1, x2, diffs, "   ", null, out why) == null && why == OrderChange.NoReasonWords, "4: an empty reason is refused");
                Check(OrderChange.Body(x1, x2, diffs, new string('a', 1001), null, out why) == null && why == OrderChange.ReasonTooLong, "4: a reason over 1,000 is refused");
                Check(OrderChange.Body(x1, x2, new JArray(), "r", null, out why) == null, "4: no diffs is refused");
                var noOrg = (JObject)x1.DeepClone(); noOrg["fk_org_id"] = null;
                Check(OrderChange.Body(noOrg, x2, diffs, "r", null, out why) == null, "4: fk_org_id null is refused");

                // 4b (round 9). payload: the capture's 37 keys in order, customer and cemetery copied from the order, money types
                var pl = body?["payload"] as JObject;
                Check(pl != null && string.Join(",", pl.Properties().Select(p => p.Name)) == string.Join(",", OrderChange.PayloadKeys) && OrderChange.PayloadKeys.Length == 37,
                      "4b: payload has the capture's keys: " + (pl == null ? "none" : string.Join(",", pl.Properties().Select(p => p.Name))));
                if (pl != null)
                {
                    Check(pl["memorial_cost"].Type == JTokenType.String && (string)pl["memorial_cost"] == "1236.4", "4b: memorial_cost is text, the order's own lines: " + pl["memorial_cost"]);
                    Check(pl["total_amount"].Type == JTokenType.Float && (double)pl["total_amount"] == 1236.4, "4b: total_amount is a number, the OLD total: " + pl["total_amount"]);
                    Check(pl["foundation_cost"].Type == JTokenType.Null, "4b: foundation_cost null as the order has it");
                    Check((string)pl["customer"]["familyName"] == Family && (string)pl["customer"]["street"] == "1 Sample Way" && (string)pl["customer"]["zip"] == "30000",
                          "4b: customer block copied from the order");
                    Check((int)pl["cemetery"]["cemetry_id"] == 77 && (string)pl["cemetery"]["cemeteryName"] == "Sample Cemetery" && (string)pl["cemetery"]["county"] == "Sample County",
                          "4b: cemetery block copied from the order's cemetry");
                    Check(OrderChange.NotReadKeys.All(k => pl[k] != null && pl[k].Type == JTokenType.Null), "4b: keys not in the order details are null, never made up");
                    Check((string)pl["delivery_county"] == "Sample County" && (string)pl["designId"] == "D-100" && (int)pl["fk_cemetry_id"] == 77, "4b: same-name keys copied");
                    var it = pl["items"] as JArray; var mf = pl["materialFinish"] as JArray;
                    Check(it != null && it.Count == 2 && mf != null && mf.Count == 2, "4b: items and materialFinish have both lines");
                    if (it != null && it.Count == 2)
                    {
                        var r0 = (JObject)it[0];
                        Check(string.Join(",", r0.Properties().Select(p => p.Name)) == string.Join(",", OrderChange.RowKeys), "4b: an items row has the capture's keys: " + string.Join(",", r0.Properties().Select(p => p.Name)));
                        Check((string)r0["granite_length"] == "30" && (string)r0["stone_color_name"] == "Georgia Grey" && (string)r0["fk_ps_stone_id"] == "2008",
                              "4b: items carry the NEW size and the order's own granite (name and ids together)");
                        Check((string)mf[0]["stone_color_name"] == "Georgia Grey", "4b: materialFinish keeps the order's own granite");
                        Check((double)r0["granite_total_price"] == 1236.4 && (int)r0["fk_supplier_id"] == 22 && r0["fk_stone_color_pricing_id"].Type == JTokenType.Null,
                              "4b: the price stays the order's own (DeepCarve re-prices), supplier as read, fk_stone_color_pricing_id null");
                        Check(r0["specs"] is JArray && r0["finishing"] is JArray && r0["service"] is JArray, "4b: specs, finishing and service are lists");
                    }
                    Check((string)pl["decedent_info"]["names_date_format"] == "Month D, YYYY", "4b: decedent_info copied");
                }
                // snapshots in the capture's shape: x1 without materialFinish and totalWeight, x2 with them
                var s1 = body?["snapshot_x1"] as JObject; var s2 = body?["snapshot_x2"] as JObject;
                Check(s1 != null && string.Join(",", s1.Properties().Select(p => p.Name)) == "doc_type,customer,cemetery,foundation,lineItems,totalPrice,decedentInfo,costs,files,meta",
                      "4b: snapshot_x1 keys: " + (s1 == null ? "none" : string.Join(",", s1.Properties().Select(p => p.Name))));
                Check(s2 != null && string.Join(",", s2.Properties().Select(p => p.Name)) == "doc_type,customer,cemetery,foundation,lineItems,materialFinish,totalPrice,totalWeight,decedentInfo,costs,files,meta",
                      "4b: snapshot_x2 keys: " + (s2 == null ? "none" : string.Join(",", s2.Properties().Select(p => p.Name))));
                if (s1 != null && s2 != null)
                {
                    Check((string)s1["lineItems"][0]["granite_length"] == "24" && (string)s1["lineItems"][0]["markup_amount"] == "727.19" && (string)s1["lineItems"][0]["pricing_source"] == "engine",
                          "4b: snapshot_x1 has the full old rows");
                    Check((string)s2["materialFinish"]["items"][0]["granite_length"] == "30" && s2["materialFinish"]["items"][0]["shape_id"] != null
                          && s2["materialFinish"]["items"][0]["granite_base_price"] != null, "4b: snapshot_x2 materialFinish has the new rows with shape_id and granite_base_price");
                    Check((string)s1["meta"]["orderStatus"] == "Confirmed" && (int)s1["meta"]["id"] == 812 && (string)s1["meta"]["orderNumber"] == Order
                          && (bool)s1["meta"]["isQuoteConverted"] == false && (bool)s1["meta"]["isDesignLinked"] == true, "4b: meta");
                    Check((int)s1["cemetery"]["cemeteryId"] == 77 && (string)s1["foundation"]["foundation_name"] == "Standard" && (string)s1["foundation"]["foundation_id"] == "12",
                          "4b: cemetery and foundation blocks");
                    Check((string)s1["costs"]["memorialCost"] == "1236.4" && (double)s1["costs"]["total"] == 1236.4 && (double)s2["totalPrice"] == 1236.4, "4b: costs keep the order's prices");
                    Check((string)s1["decedentInfo"]["namesDateFormat"] == "Month D, YYYY" && s1["decedentInfo"]["decedents"] is JArray, "4b: decedentInfo");
                    Check(s2["totalWeight"].Type == JTokenType.Null, "4b: a size changed: snapshot_x2 totalWeight is null (the weights are the old ones)");
                    Check((string)s2["materialFinish"]["items"][0]["stone_color_name"] == "Georgia Grey" && (string)s2["lineItems"][0]["stone_color_name"] == "Georgia Grey",
                          "4b: snapshot_x2 keeps the order's own granite");
                }
                // only a granite change, no size change: totalWeight is the order's own
                var gOnly = OrderChange.Body(x1, OrderChange.Snapshot2(x1, new List<OrderChange.PieceNow> { Bevel(24, "Jet Black", null) }, ids), diffs, "r", null, out why);
                Check(gOnly != null && (double)gOnly["snapshot_x2"]["totalWeight"] == 253.33, "4b: no size change: totalWeight kept");
                // order_id and fk_org_id go as numbers when the details give them as text
                var textIds = (JObject)x1.DeepClone(); textIds["id"] = "812"; textIds["fk_org_id"] = "2";
                var bText = OrderChange.Body(textIds, x2, diffs, "r", null, out why);
                Check(bText != null && bText["order_id"].Type == JTokenType.Integer && (long)bText["order_id"] == 812 && bText["fk_org_id"].Type == JTokenType.Integer,
                      "4b: order_id and fk_org_id are whole numbers");
                // the status under "status" (no "order_status") is read too
                var stOnly = (JObject)x1.DeepClone(); stOnly.Remove("order_status"); stOnly["status"] = "Ready to Deliver";
                Check(OrderChange.Fill(new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = pieces }, stOnly, out _) == OrderChange.LeftWords
                      && (string)OrderChange.Snapshot(stOnly, false)["meta"]["orderStatus"] == "Ready to Deliver", "4b: status read from \"status\" too");
                // the money rows: the old price, then "Price to be set by DeepCarve" (never a made-up price)
                var money = OrderChange.PriceDiffs(x1, ids, diffs);
                Check(money.Count == 3 && (string)money[0]["label"] == "Item 1 Bevel: granite price" && (string)money[0]["old"] == "$1236.40" && (string)money[0]["new"] == OrderChange.PriceWords
                      && (string)money[1]["label"] == "Item 1 Bevel: services price" && (string)money[1]["old"] == "$0.00" && (string)money[1]["new"] == OrderChange.PriceWords
                      && (string)money[2]["label"] == "Memorial Cost" && (string)money[2]["old"] == "1236.4" && (string)money[2]["new"] == OrderChange.PriceWords, "4b: price diffs: " + money.ToString(Formatting.None));
                Check(OrderChange.PriceDiffs(x1, ids, new JArray()).Count == 0, "4b: no change, no price rows");
                // round 9 review: a Starburst-only change never says the granite price changes (the services price does)
                var sbMoney = OrderChange.PriceDiffs(x1, ids, new JArray { diffs[2] });
                Check(sbMoney.Count == 2 && (string)sbMoney[0]["label"] == "Item 1 Bevel: services price" && (string)sbMoney[1]["label"] == "Memorial Cost",
                      "4b: Starburst only: the services price and Memorial Cost, no granite price: " + sbMoney.ToString(Formatting.None));

                // 5. switched off: Copy, nothing sent, the clipboard has the reason and every label
                on = false; posts.Clear(); clip = null;
                var draft = new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = pieces };
                var w = JObject.FromObject(OrderChange.DraftAsync(draft, true).GetAwaiter().GetResult());
                Check((string)w["mode"] == "copy" && (string)w["off"] == OrderChange.OffWords, "5: off: the window says so");
                Check(((JArray)w["diffs"]).Count == 3 && (string)w["title"] == "Ask DeepCarve to change order " + Order, "5: the window's diffs and title");
                var r5 = JObject.FromObject(OrderChange.SendAsync((string)w["id"], "Taller die, new granite", false, true).GetAwaiter().GetResult());
                Check(posts.Count == 0, "5: off: no POST");
                Check((bool?)r5["copied"] == true && clip != null && clip.Contains("Taller die, new granite") && diffs.All(d => clip.Contains((string)d["label"])), "5: the clipboard has the reason and every label");
                Check(store.TryGetValue(OrderChange.LinesKey, out var linesStore) && (string)linesStore[Order.ToUpperInvariant() + "|s1|main"] == "501", "5: the piece's order item is remembered");
                Check(!store.ContainsKey(OrderChange.RequestsKey), "5: off: no request noted");
                // owner answer 7: after copying, the order's Change Request page opens (the session's web host)
                Check(opens.Count == 1 && opens[0] == "https://web.example.test/admin/orders/order-list/edit/" + Order + "?mode=modify", "5: the Change Request page opens: " + string.Join(" | ", opens));
                Check((string)r5["message"] == OrderChange.CopiedWords && (bool?)r5["opened"] == true, "5: the copied words say the page is opening: " + r5["message"]);
                Check(clip.StartsWith("Taller die, new granite", StringComparison.Ordinal), "5: the clipboard starts with the reason (ready to paste)");
                // the page could not be opened: the plain words say where to paste
                openOk = false; opens.Clear();
                var w5b = JObject.FromObject(OrderChange.DraftAsync(new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = pieces }, true).GetAwaiter().GetResult());
                var r5b = JObject.FromObject(OrderChange.SendAsync((string)w5b["id"], "r", false, true).GetAwaiter().GetResult());
                Check((string)r5b["message"] == OrderChange.CopiedNotOpenedWords && opens.Count == 1 && posts.Count == 0, "5: not opened: plain words, nothing sent: " + r5b["message"]);
                // the copy failed (round 9 review): the page is NOT opened by the send (the window tries its own copy first, while
                // it still has the focus); the open action opens it then, once per window; pressing Copy again opens no second tab
                OrderChange.Copy = t => false; openOk = true; opens.Clear();
                var w5c = JObject.FromObject(OrderChange.DraftAsync(new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = pieces }, true).GetAwaiter().GetResult());
                var r5c = JObject.FromObject(OrderChange.SendAsync((string)w5c["id"], "r", false, true).GetAwaiter().GetResult());
                Check((bool?)r5c["copied"] == false && (bool?)r5c["opened"] == false && opens.Count == 0, "5: not copied: the send opens no page: " + r5c);
                var p5c = JObject.FromObject(OrderChange.OpenPage((string)w5c["id"], true));
                Check((bool?)p5c["opened"] == true && (string)p5c["message"] == OrderChange.CopiedWords && opens.Count == 1, "5: the window copied: the open action opens the page: " + p5c);
                var r5d = JObject.FromObject(OrderChange.SendAsync((string)w5c["id"], "r", false, true).GetAwaiter().GetResult());
                var p5d = JObject.FromObject(OrderChange.OpenPage((string)w5c["id"], false));
                Check((bool?)r5d["opened"] == true && (string)r5d["message"] == OrderChange.NotCopiedWords && (string)p5d["message"] == OrderChange.NotCopiedWords && opens.Count == 1,
                      "5: not copied: the page opens once, not again on a second press: " + opens.Count);
                OrderChange.Forget((string)w5c["id"]);
                Check((string)JObject.FromObject(OrderChange.OpenPage((string)w5c["id"], true))["error"] == OrderChange.OutOfDateWords && opens.Count == 1, "5: a closed window opens no page");
                // neither copied nor opened: the words say how to reach the page
                openOk = false; opens.Clear();
                var w5e = JObject.FromObject(OrderChange.DraftAsync(new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = pieces }, true).GetAwaiter().GetResult());
                var r5e = JObject.FromObject(OrderChange.SendAsync((string)w5e["id"], "r", false, true).GetAwaiter().GetResult());
                var p5e = JObject.FromObject(OrderChange.OpenPage((string)w5e["id"], false));
                Check((string)r5e["message"] == OrderChange.NotCopiedNotOpenedWords && (string)p5e["message"] == OrderChange.NotCopiedNotOpenedWords && posts.Count == 0,
                      "5: not copied, not opened: the order list words: " + r5e["message"]);
                OrderChange.Forget((string)w5e["id"]);
                OrderChange.Copy = t => { clip = t; return true; };
                openOk = true; opens.Clear();
                // the page's address is only ever the order number on the session's https host
                Check(OrderChange.PageUrl("../x") == null && OrderChange.PageUrl("") == null, "5: a strange order number opens nothing");
                OrderChange.WebOf = () => "http://web.example.test";
                Check(OrderChange.PageUrl(Order) == null, "5: never an http address");
                OrderChange.WebOf = () => "https://web.example.test";

                // 6. on: revision 3 -> 4 between the two reads gives the changed-while-open words, nothing sent
                on = true; posts.Clear(); current = Detail();
                var d6 = new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = pieces };
                var w6 = JObject.FromObject(OrderChange.DraftAsync(d6, true).GetAwaiter().GetResult());
                Check((string)w6["mode"] == "send" && (w6["off"] == null || w6["off"].Type == JTokenType.Null), "6: on: send mode: " + w6.ToString(Formatting.None));
                current = Detail(d => { d["revision"] = 4; d["designId"] = "D-101"; });
                var r6 = JObject.FromObject(OrderChange.SendAsync((string)w6["id"], "r", false, true).GetAwaiter().GetResult());
                Check((bool?)r6["changed"] == true && (string)r6["message"] == OrderChange.ChangedWhileOpenWords(Order) && posts.Count == 0, "6: changed while open, nothing sent");

                // ... then sent again: one POST with the 11 keys, the ORR number, the log clean
                logs.Clear();
                var r6b = JObject.FromObject(OrderChange.SendAsync((string)w6["id"], "Customer asked for it", false, true).GetAwaiter().GetResult());
                Check((bool?)r6b["ok"] == true && (string)r6b["number"] == "ORR-20261207-00012" && posts.Count == 1, "6: sent once, " + r6b);
                Check((string)r6b["message"] == OrderChange.DoneWords("ORR-20261207-00012", Order), "6: done words");
                if (posts.Count == 1)
                {
                    var sent = JObject.Parse(posts[0]);
                    Check(sent.Properties().Count() == 11 && (string)sent["type"] == "Change" && ((JArray)sent["diffs"]).Count == 6, "6: the POST has the 11 keys and 6 diffs (3 changes, 3 price rows)");
                    Check((string)sent["snapshot_x1"]["meta"]["designId"] == "D-101" && (string)sent["payload"]["designId"] == "D-101", "6: snapshot_x1 and payload are the order read just before sending");
                    Check((string)sent["diffs"][3]["new"] == OrderChange.PriceWords && (string)sent["diffs"][4]["label"] == "Item 1 Bevel: services price" && (string)sent["diffs"][5]["label"] == "Memorial Cost", "6: the sent diffs end with the price rows");
                    Check(opens.Count == 0, "6: sending opens no page");
                }
                // 11. no e-mail, family name or token in any log line
                Check(logs.Count > 0 && logs.All(l => !l.Contains("@") && !l.Contains(Family) && !l.Contains("Bearer") && !l.Contains("Customer asked")), "11: the log is clean: " + string.Join(" | ", logs));
                Check(logs.Any(l => l == "change request: ORR-20261207-00012 sent (3 changes)"), "11: the log says the number and the count");
                var noted = store.TryGetValue(OrderChange.RequestsKey, out var req) ? req.ToString(Formatting.None) : "";
                Check(noted.Contains("ORR-20261207-00012") && !noted.Contains("@") && !noted.Contains(Family), "11: this PC notes the number, no name or e-mail");

                // the same changes again: refused at the window; other changes: the window says one is waiting, Send asks first
                var dAgain = new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = pieces };
                var wAgain = JObject.FromObject(OrderChange.DraftAsync(dAgain, true).GetAwaiter().GetResult());
                Check((string)wAgain["error"] == OrderChange.SameSentWords("ORR-20261207-00012"), "same changes sent twice are refused: " + wAgain);
                var other = new List<OrderChange.PieceNow> { Bevel(32, "Jet Black", true) };
                var w7 = JObject.FromObject(OrderChange.DraftAsync(new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = other }, true).GetAwaiter().GetResult());
                Check((string)w7["waiting"] == "ORR-20261207-00012", "a request waiting is shown: " + w7);
                posts.Clear();
                var r7 = JObject.FromObject(OrderChange.SendAsync((string)w7["id"], "r", false, true).GetAwaiter().GetResult());
                Check((string)r7["ask"] == OrderChange.WaitingWords(Order, "ORR-20261207-00012") && posts.Count == 0, "Send asks first when one is waiting");
                // 8. an answer with no number: the "may have it" words, noted as Unknown, no second POST
                postAnswer = new ApiResult { Status = 201, Body = "{}" };
                var r7b = JObject.FromObject(OrderChange.SendAsync((string)w7["id"], "r", true, true).GetAwaiter().GetResult());
                Check((string)r7b["error"] == OrderChange.MayHaveWords && posts.Count == 1, "8: {} gives the may-have words, one POST");
                // round 7 review: the same changes after an Unknown answer are not refused for good: the window opens and Send
                // asks "Send another one?" first (the user checked DeepCarve and found none)
                var w8 = JObject.FromObject(OrderChange.DraftAsync(new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = other }, true).GetAwaiter().GetResult());
                Check(w8["error"] == null && (string)w8["waiting"] == "(number not read)", "8: after Unknown the window opens and says one may be waiting: " + w8);
                posts.Clear();
                var r8 = JObject.FromObject(OrderChange.SendAsync((string)w8["id"], "r", false, true).GetAwaiter().GetResult());
                Check((string)r8["ask"] == OrderChange.WaitingWords(Order, null) && posts.Count == 0, "8: Send asks first after Unknown: " + r8);
                // a gateway fault (504): the may-have words, kept as Unknown, never "Nothing was sent"
                postAnswer = new ApiResult { Status = 504, Body = "{}" };
                var r8b = JObject.FromObject(OrderChange.SendAsync((string)w8["id"], "r", true, true).GetAwaiter().GetResult());
                Check((string)r8b["error"] == OrderChange.MayHaveWords && posts.Count == 1, "8: a 504 gives the may-have words: " + r8b);
                // round 9: a 409 (the order left production while the window was open) shows DeepCarve's own words
                postAnswer = new ApiResult { Status = 409, Body = @"{ ""success"": false, ""message"": ""This order has left production for Delivery or Shipping, so changes can no longer be requested."" }" };
                posts.Clear();
                var r8c = JObject.FromObject(OrderChange.SendAsync((string)w8["id"], "r", true, true).GetAwaiter().GetResult());
                Check((string)r8c["error"] == "This order has left production for Delivery or Shipping, so changes can no longer be requested. Nothing was sent." && posts.Count == 1,
                      "8: a 409 shows DeepCarve's words: " + r8c);
                Check(OrderChange.SiteWords(409, "{}", Order) == OrderChange.Refused409Words + " Nothing was sent.", "8: a 409 with no words: neutral words, not 'left production' (round 9 review)");
                // the add-on never approves or denies: every call it made is the one POST body (no status key, no admin note)
                Check(posts.All(p => { var o = JObject.Parse(p); return o["status"] == null && o["admin_note"] == null && o.Properties().Count() == 11; }), "8: only change request bodies are posted");
                // a window opened as Copy never sends, even if sending is turned on while it is open
                on = false; posts.Clear();
                var wc = JObject.FromObject(OrderChange.DraftAsync(new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = new List<OrderChange.PieceNow> { Bevel(34, "Jet Black", true) } }, true).GetAwaiter().GetResult());
                on = true;
                var rc = JObject.FromObject(OrderChange.SendAsync((string)wc["id"], "r", true, true).GetAwaiter().GetResult());
                Check((string)wc["mode"] == "copy" && (bool?)rc["copied"] == true && posts.Count == 0, "a Copy window copies even after sending is turned on: " + rc);

                // 7. two Bevel lines and nothing remembered: the window asks, with 2 choices
                var two = (JObject)Detail(d => ((JObject)d["lineItemList"][1])["item_type"] = "Bevel")["data"];
                var ids7 = OrderChange.Match(two, new List<OrderChange.PieceNow> { Bevel(30, "Jet Black", null) }, null, null, out var asks7, out var ref7);
                Check(ref7 == null && ids7[0] == null && asks7.Count == 1 && asks7[0].Lines.Count == 2, "7: two Bevel lines: asked, 2 choices");
                var ids7b = OrderChange.Match(two, new List<OrderChange.PieceNow> { Bevel(30, "Jet Black", null) }, null, new Dictionary<string, string> { ["main"] = "502" }, out asks7, out ref7);
                Check(ids7b[0] == "502" && asks7.Count == 0, "7: a remembered order item is used");
                Check(OrderChange.Match(x1, new List<OrderChange.PieceNow> { new OrderChange.PieceNow { Part = "main", ItemType = "Slant" } }, null, null, out _, out var ref7c)[0] == null
                      && ref7c == OrderChange.NotOnOrderWords(Order), "7: a Slant is not on the order");

                // 8. the answer's number: under data or at the top
                Check(OrderChange.Answer(JToken.Parse(@"{ ""data"": { ""id"": 44, ""request_number"": ""ORR-20261207-00012"", ""status"": ""Pending"" } }")).Number == "ORR-20261207-00012", "8: number under data");
                Check(OrderChange.Answer(JToken.Parse(@"{ ""id"": 45, ""request_number"": ""ORR-20261207-00013"" }")).Number == "ORR-20261207-00013", "8: number at the top");
                Check(OrderChange.Answer(JToken.Parse("{}")).Number == null, "8: {} has no number");

                // 9. the proof offer
                Check(OrderChange.Offer(Order, "Confirmed", 2, "a.png", true, false) != null, "9: Confirmed v2 offers");
                Check(OrderChange.Offer(Order, "Production", 2, "a.png", true, false) != null, "9: Production v2 offers");
                // round 9: left production: the page shows the plain words instead of asking
                foreach (var left in new[] { "READY_TO_SHIP", "Ready to Deliver", "Delivered", "Shipped" })
                {
                    var o9 = OrderChange.Offer(Order, left, 4, "a.png", true, false);
                    Check(o9 != null && (string)JObject.FromObject(o9)["refused"] == OrderChange.LeftWords, "9: " + left + " is refused plainly");
                }
                Check(OrderChange.Offer(Order, "Confirmed", 3, "a.png", true, false) is object o9b && JObject.FromObject(o9b)["refused"] == null, "9: Confirmed is not refused");
                Check(!OrderChange.LeftProduction("Production") && !OrderChange.LeftProduction("Confirmed") && !OrderChange.LeftProduction("DesignUploaded")
                      && !OrderChange.LeftProduction("") && !OrderChange.LeftProduction("Revise"), "9: before production is not left");
                Check(OrderChange.LeftProduction("READY_TO_DELIVER") && OrderChange.LeftProduction("ready to ship") && OrderChange.LeftProduction("Delivered")
                      && OrderChange.LeftProduction("Completed") && OrderChange.LeftProduction("Installed"), "9: after production is left");
                Check(OrderChange.Offer(Order, "Revise", 3, "a.png", true, false) == null, "9: Revise v3: none");
                Check(OrderChange.Offer(Order, "DesignUploaded", 3, "a.png", true, false) == null, "9: Design uploaded: none");
                Check(OrderChange.Offer(Order, "Confirmed", 1, "a.png", true, false) == null, "9: v1: none");
                Check(OrderChange.Offer(Order, "Confirmed", 3, "a.png", false, false) == null, "9: not uploaded: none");
                Check(OrderChange.Offer(Order, "Confirmed", 3, "a.png", true, true) == null, "9: a sample: none");
                current = Detail(d => d["order_status"] = "DELIVERED");
                var w9 = JObject.FromObject(OrderChange.DraftAsync(new OrderChange.Draft { Order = Order, Proof = true, ProofOld = 2, ProofNew = 3, ProofFile = Order + "-v3.png" }, true).GetAwaiter().GetResult());
                Check((string)w9["error"] == OrderChange.LeftWords, "9: a Delivered order is refused");
                current = Detail(d => d["order_status"] = "Ready to Deliver");
                var w9r = JObject.FromObject(OrderChange.DraftAsync(new OrderChange.Draft { Order = Order, Stone = "s1", Pieces = new List<OrderChange.PieceNow> { Bevel(40, "Jet Black", null) } }, true).GetAwaiter().GetResult());
                Check((string)w9r["error"] == OrderChange.LeftWords && w9r["id"] == null, "9: Request Change on a Ready to Deliver order is refused before any window: " + w9r);
                current = Detail();
                var w9b = JObject.FromObject(OrderChange.DraftAsync(new OrderChange.Draft { Order = Order, Proof = true, ProofOld = 2, ProofNew = 3, ProofFile = Order + "-v3.png" }, true).GetAwaiter().GetResult());
                Check(((JArray)w9b["diffs"]).Count == 1 && (string)w9b["diffs"][0]["label"] == "Design proof" && (string)w9b["diffs"][0]["new"] == "v3 (" + Order + "-v3.png)", "9: the proof's one diff");

                // 10. the summary: at most 300 characters, every label in it
                var many = new JArray(Enumerable.Range(1, 12).Select(i => OrderChange.Diff("Item " + i + " Bevel: size", "24 x 10 x 12", "30 x 10 x 12")));
                var sum = OrderChange.Summary(many);
                Check(sum.Length <= 300 && many.All(d => sum.Contains((string)d["label"])), "10: summary of 12: " + sum.Length + " characters");
                Check(OrderChange.Summary(diffs) == "Design changed in CorelDRAW: Item 1 Bevel: size 24 x 10 x 12 to 30 x 10 x 12; Item 1 Bevel: granite Georgia Grey to Jet Black; Item 1 Bevel: Starburst None to Yes.",
                      "10: the summary's words: " + OrderChange.Summary(diffs));

                // refusals with no call made
                var so = JObject.FromObject(OrderChange.DraftAsync(new OrderChange.Draft { Order = Order, Pieces = pieces }, false).GetAwaiter().GetResult());
                Check((string)so["error"] == OrderChange.SignedOutWords, "signed out is refused");
                OrderChange.GetOrder = n => Task.FromResult(new ApiResult { Status = 404, Body = "{}" });
                var nf = JObject.FromObject(OrderChange.DraftAsync(new OrderChange.Draft { Order = Order, Pieces = pieces }, true).GetAwaiter().GetResult());
                Check((string)nf["error"] == OrderChange.NotFoundWords(Order), "404 is refused plainly");
                var oo = JObject.FromObject(OrderChange.SendAsync("no-such-window", "r", false, true).GetAwaiter().GetResult());
                Check((string)oo["error"] == OrderChange.OutOfDateWords, "an old window id is refused");
            }
            catch (Exception ex) { fails.Add("threw " + ex.GetType().Name + ": " + ex.Message); }
            finally
            {
                OrderChange.SendOn = oldOn; OrderChange.Load = oldLoad; OrderChange.Save = oldSave; OrderChange.Now = oldNow;
                OrderChange.SiteOf = oldSite; OrderChange.Write = oldWrite; OrderChange.GetOrder = oldGet; OrderChange.Post = oldPost;
                OrderChange.Copy = oldCopy; OrderChange.Open = oldOpen; OrderChange.WebOf = oldWeb;
            }
            return fails;
        }
    }
}
