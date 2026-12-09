using System;
using System.Collections.Generic;
using System.Linq;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The self-test of "Changed in DeepCarve" (Connection\OrderWatch.cs): canned order rows and details shaped like the order
    /// layout file of 2026-12-07 (lineItemList, finishing, service, decedents, epitaphs, revision, updated_at), every name
    /// made up. The store is an in-memory object: no network call, no CorelDRAW, nothing written. Run by tools\check-build.ps1.
    /// </summary>
    internal static class OrderWatchSelfTest
    {
        private const string Order = "9999-26-0077";

        // one order's details; the list row of the same order carries the same lineItemList
        private static JObject Detail(Action<JObject> change = null)
        {
            var d = JObject.Parse(@"{
  ""id"": 77, ""order_number"": ""9999-26-0077"", ""order_status"": ""Confirmed"", ""revision"": 3, ""updated_at"": ""2026-12-07T10:00:00.000Z"",
  ""email"": ""someone@example.com"", ""fk_org_id"": 5, ""family_name"": ""Quillfeather"", ""notes"": ""call first"", ""net_price"": 1200,
  ""decedents"": [ { ""first_name"": ""Alder"", ""last_name"": ""Quillfeather"", ""date_of_birth"": ""1931-02-03"", ""date_of_death"": ""2019-11-21"", ""is_active"": true } ],
  ""epitaphs"": [ { ""epitaph"": ""Forever in the meadow"", ""placement"": ""Bottom"", ""is_active"": true } ],
  ""weddings"": [],
  ""decedent_info"": { ""names_date_format"": ""Month D, YYYY"" },
  ""lineItemList"": [
    { ""line_item_no"": 1, ""item_type"": ""Bevel"", ""stone_color_name"": ""Georgia Grey"", ""granite_length"": 24, ""granite_width"": ""10"", ""granite_height"": 24.00,
      ""granite_quantity"": 1, ""granite_total_price"": 500,
      ""finishing"": [ { ""group_name"": ""Face"", ""type_name"": ""Polish"", ""quantity"": 1.67, ""total_price"": 80, ""front"": true, ""back"": false } ],
      ""service"": [ { ""service_type_name"": ""Vase Hole"", ""group_name"": ""Vase Hole"", ""quantity"": 1, ""total_price"": 40, ""is_price_adjustment"": false },
                     { ""group_name"": ""Discount"", ""is_price_adjustment"": true, ""adjusted_price"": -50 } ] },
    { ""line_item_no"": 2, ""item_type"": ""Base"", ""stone_color_name"": ""Georgia Grey"", ""granite_length"": 36, ""granite_width"": 14, ""granite_height"": 6,
      ""finishing"": [], ""service"": [] }
  ]
}");
            change?.Invoke(d);
            return d;
        }

        private static JArray Items(JObject d) => (JArray)d["lineItemList"];
        private static JObject Line(JObject d, int i) => (JObject)Items(d)[i];

        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }

            var store = new JObject();
            int saves = 0;
            var now = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
            var wasOn = OrderWatch.On; var wasLoad = OrderWatch.Load; var wasSave = OrderWatch.Save; var wasNow = OrderWatch.Now; var wasSite = OrderWatch.SiteOf;
            var wasOwn = OrderWatch.OwnUploadAt;
            OrderWatch.OwnUploadAt = id => null;            // never the real proofs list on this PC
            OrderWatch.On = true;
            OrderWatch.Load = () => (JObject)store.DeepClone();
            OrderWatch.Save = all => { store = (JObject)all.DeepClone(); saves++; };
            OrderWatch.Now = () => now;
            OrderWatch.ForgetList();
            try
            {
                // 1. the same pieces written another way give the same Items
                var a = Detail();
                var b = Detail(d =>
                {
                    var l = Line(d, 0);
                    l["granite_length"] = "24"; l["granite_width"] = 10; l["granite_height"] = "24.00";
                    var reordered = new JObject(l.Properties().Reverse());          // keys in another order
                    Items(d)[0] = reordered;
                    ((JArray)reordered["finishing"])[0] = new JObject(((JObject)((JArray)reordered["finishing"])[0]).Properties().Reverse());
                });
                Check(OrderWatch.Items(Items(a)) == OrderWatch.Items(Items(b)), "1: key order and \"24\" / 24 / 24.00 give the same Items");
                var swapped = Detail(d => { var first = Items(d)[0]; Items(d).RemoveAt(0); Items(d).Add(first); });
                Check(OrderWatch.Items(Items(a)) == OrderWatch.Items(Items(swapped)), "1: the lines in another order give the same Items");

                // 2. notes, totals, updated_at, revision, status and price adjustments change neither Items nor the inscription
                // hash (the status is compared on its own since round 8: see "status" below)
                var noise = Detail(d =>
                {
                    d["notes"] = "other words"; d["net_price"] = 999; d["revision"] = 4; d["updated_at"] = "2026-12-08T09:00:00.000Z"; d["order_status"] = "Production";
                    Line(d, 0)["granite_total_price"] = 777; ((JObject)((JArray)Line(d, 0)["finishing"])[0])["total_price"] = 1; ((JObject)((JArray)Line(d, 0)["finishing"])[0])["quantity"] = 2.5;
                    ((JObject)((JArray)Line(d, 0)["service"])[1])["adjusted_price"] = -80;
                });
                Check(OrderWatch.Items(Items(a)) == OrderWatch.Items(Items(noise)), "2: totals, finishing feet and price adjustments do not change Items");
                Check(OrderWatch.Ins(Order, a) == OrderWatch.Ins(Order, noise), "2: notes and status do not change the inscription hash");

                // 3. words
                var la = OrderWatch.Lines(Items(a));
                var taller = OrderWatch.Lines(Items(Detail(d => Line(d, 0)["granite_height"] = 26)));
                var w = OrderWatch.Words(la, taller);
                Check(w.Count == 1 && w[0] == "Item 1 Bevel: size 24 x 10 x 24 → 24 x 10 x 26", "3: height words (" + string.Join(" | ", w) + ")");
                w = OrderWatch.Words(la, OrderWatch.Lines(Items(Detail(d => Line(d, 1)["stone_color_name"] = "Jet Black"))));
                Check(w.Count == 1 && w[0] == "Item 2 Base: granite Georgia Grey → Jet Black", "3: granite words (" + string.Join(" | ", w) + ")");
                // round 8: Starburst is one flat price per piece (quantity 1), worded like any other service
                w = OrderWatch.Words(la, OrderWatch.Lines(Items(Detail(d => ((JArray)Line(d, 0)["service"]).Add(JObject.Parse(@"{ ""service_type_name"": ""Starburst"", ""quantity"": 1, ""total_price"": 350 }"))))));
                Check(w.Count == 1 && w[0] == "Item 1 Bevel: Starburst added", "3: Starburst words (" + string.Join(" | ", w) + ")");
                var sb1 = OrderWatch.Lines(Items(Detail(d => ((JArray)Line(d, 0)["service"]).Add(JObject.Parse(@"{ ""service_type_name"": ""Starburst"", ""quantity"": 3.25 }")))));
                var sb2 = OrderWatch.Lines(Items(Detail(d => ((JArray)Line(d, 0)["service"]).Add(JObject.Parse(@"{ ""service_type_name"": ""Starburst"", ""quantity"": ""1"" }")))));
                w = OrderWatch.Words(sb1, sb2);
                Check(w.Count == 1 && w[0] == "Item 1 Bevel: Starburst x 3.25 → x 1", "3: an old Starburst quantity changed to 1 (" + string.Join(" | ", w) + ")");
                Check(w.All(x => x.IndexOf("sq ft", StringComparison.Ordinal) < 0), "3: no square feet in the words");
                w = OrderWatch.Words(la, OrderWatch.Lines(Items(Detail(d => ((JObject)((JArray)Line(d, 0)["finishing"])[0])["back"] = true))));
                Check(w.Count == 2 && w.Contains("Item 1 Bevel: finishing Face / Polish (front, back) added") && w.Contains("Item 1 Bevel: finishing Face / Polish (front) removed"),
                      "3: finishing sides words (" + string.Join(" | ", w) + ")");
                w = OrderWatch.Words(la, OrderWatch.Lines(Items(Detail(d => ((JArray)Line(d, 0)["service"]).RemoveAt(0)))));
                Check(w.Count == 1 && w[0] == "Item 1 Bevel: Vase Hole removed", "3: service removed words (" + string.Join(" | ", w) + ")");

                // 4. a line added or removed
                w = OrderWatch.Words(la, OrderWatch.Lines(Items(Detail(d => Items(d).Add(JObject.Parse(@"{ ""line_item_no"": 3, ""item_type"": ""Base"", ""granite_length"": 30 }"))))));
                Check(w.Count == 1 && w[0] == "Item 3 Base added", "4: line added (" + string.Join(" | ", w) + ")");
                w = OrderWatch.Words(la, OrderWatch.Lines(Items(Detail(d => Items(d).RemoveAt(1)))));
                Check(w.Count == 1 && w[0] == "Item 2 removed", "4: line removed (" + string.Join(" | ", w) + ")");

                // 6. first sight: no notice, entry stored
                var first = OrderWatch.CompareDetail(Order, a);
                Check(first.Count == 0, "6: first sight has no notice");
                Check(store[Order] is JObject && store[Order]["d"] is JObject, "6: first sight is stored");
                Check(OrderWatch.CompareDetail(Order, Detail()).Count == 0, "6: the same details again: no notice");
                var noiseSameStatus = (JObject)noise.DeepClone(); noiseSameStatus["order_status"] = "Confirmed";
                Check(OrderWatch.CompareDetail(Order, noiseSameStatus).Count == 0, "2: notes, totals, revision and updated_at raise no notice");

                // 5. the inscription; nothing personal kept
                var renamed = Detail(d => ((JObject)((JArray)d["decedents"])[0])["first_name"] = "Alden");
                w = OrderWatch.CompareDetail(Order, renamed);
                Check(w.Count == 1 && w[0] == OrderWatch.InscriptionWords, "5: inscription words (" + string.Join(" | ", w) + ")");
                Check(OrderWatch.CompareDetail(Order, renamed).Count == 0, "5: seen once opened");
                var epitaph = Detail(d => { ((JObject)((JArray)d["decedents"])[0])["first_name"] = "Alden"; ((JObject)((JArray)d["epitaphs"])[0])["epitaph"] = "Other words"; });
                Check(OrderWatch.CompareDetail(Order, epitaph).SequenceEqual(new[] { OrderWatch.InscriptionWords }), "5: epitaph change");
                var kept = store.ToString(Formatting.None);
                Check(kept.IndexOf("@", StringComparison.Ordinal) < 0 && kept.IndexOf("Quillfeather", StringComparison.Ordinal) < 0 && kept.IndexOf("Alde", StringComparison.Ordinal) < 0
                      && kept.IndexOf("meadow", StringComparison.Ordinal) < 0 && kept.IndexOf("Other words", StringComparison.Ordinal) < 0 && kept.IndexOf("1931", StringComparison.Ordinal) < 0,
                      "5: the store keeps no names, e-mail, dates or epitaph");
                var detailWords = OrderWatch.CompareDetail(Order, Detail(d => { ((JObject)((JArray)d["decedents"])[0])["first_name"] = "Alden"; ((JObject)((JArray)d["epitaphs"])[0])["epitaph"] = "Other words"; Line(d, 0)["granite_height"] = 26; }));
                Check(detailWords.Count == 1 && detailWords[0] == "Item 1 Bevel: size 24 x 10 x 24 → 24 x 10 x 26", "3: details compare the pieces (" + string.Join(" | ", detailWords) + ")");

                // 8. a list row and the details of the same order give the same Items
                var row = Detail(d => { d.Remove("decedents"); d.Remove("epitaphs"); d.Remove("decedent_info"); d["status"] = d["order_status"]; });
                Check(OrderWatch.Items(Items(row)) == OrderWatch.Items(Items(Detail())), "8: list row and details give the same Items");

                // list: an order opened before any list read gets its list state without a notice; a change then shows on the row
                var list1 = DeepCarveMapper.MapOrders(new[] { row });
                OrderWatch.CompareList(new[] { row }, list1);
                Check(list1.Count == 1 && list1[0].ChangedInDeepCarve == null, "6: first list sight has no notice");
                Check(store[Order]?["l"] is JObject, "6: first list sight is stored");
                var other = JObject.Parse(@"{ ""order_number"": ""9999-26-0099"", ""lineItemList"": [ { ""line_item_no"": 1, ""item_type"": ""Flush"" } ] }");
                var rowTaller = Detail(d => { d.Remove("decedents"); Line(d, 0)["granite_height"] = 30; });
                var list2 = DeepCarveMapper.MapOrders(new[] { rowTaller, other });
                OrderWatch.CompareList(new[] { rowTaller, other }, list2);
                var o77 = list2.Find(o => o.OrderId == Order); var o99 = list2.Find(o => o.OrderId == "9999-26-0099");
                Check(o77?.ChangedInDeepCarve != null && o77.ChangedInDeepCarve.SequenceEqual(new[] { "Item 1 Bevel: size 24 x 10 x 24 → 24 x 10 x 30" }),
                      "list: the changed order has its words (" + string.Join(" | ", o77?.ChangedInDeepCarve ?? new List<string>()) + ")");
                Check(o99 != null && o99.ChangedInDeepCarve == null && store["9999-26-0099"] == null, "list: an order never opened here is neither flagged nor kept");
                OrderWatch.Acknowledge(Order);
                var list3 = DeepCarveMapper.MapOrders(new[] { rowTaller });
                OrderWatch.CompareList(new[] { rowTaller }, list3);
                Check(list3[0].ChangedInDeepCarve == null, "6: after Acknowledge the same rows give no notice");
                int before = saves;
                OrderWatch.Acknowledge(Order);
                Check(saves == before, "Acknowledge with nothing new does not write the settings file again the same day");

                // the details read on open also report the list's change and save it as seen
                OrderWatch.CompareList(new[] { row }, DeepCarveMapper.MapOrders(new[] { row }));        // back to 24 on the list
                var openWords = OrderWatch.CompareDetail(Order, Detail(d => { ((JObject)((JArray)d["decedents"])[0])["first_name"] = "Alden"; ((JObject)((JArray)d["epitaphs"])[0])["epitaph"] = "Other words"; Line(d, 0)["granite_height"] = 26; }));
                Check(openWords.SequenceEqual(new[] { "Item 1 Bevel: size 24 x 10 x 30 → 24 x 10 x 24" }), "open: the list's change is in the words (" + string.Join(" | ", openWords) + ")");
                var list4 = DeepCarveMapper.MapOrders(new[] { row });
                OrderWatch.CompareList(new[] { row }, list4);
                Check(list4[0].ChangedInDeepCarve == null, "open: once opened the row has no notice");

                // round 7 review: the list read before a change, the change seen first in the details on open; the next list
                // read (now with the change) says nothing, and Acknowledge does not save the old list as seen
                var row28 = Detail(d => { d.Remove("decedents"); d.Remove("epitaphs"); d.Remove("decedent_info"); Line(d, 0)["granite_height"] = 28; });
                var openStale = OrderWatch.CompareDetail(Order, Detail(d => { ((JObject)((JArray)d["decedents"])[0])["first_name"] = "Alden"; ((JObject)((JArray)d["epitaphs"])[0])["epitaph"] = "Other words"; Line(d, 0)["granite_height"] = 28; }));
                Check(openStale.SequenceEqual(new[] { "Item 1 Bevel: size 24 x 10 x 26 → 24 x 10 x 28" }), "stale list: the details tell the change once (" + string.Join(" | ", openStale) + ")");
                OrderWatch.Acknowledge(Order);
                var listStale = DeepCarveMapper.MapOrders(new[] { row });
                OrderWatch.CompareList(new[] { row }, listStale);
                Check(listStale[0].ChangedInDeepCarve == null, "stale list: the same old list read again says nothing");
                var listCaught = DeepCarveMapper.MapOrders(new[] { row28 });
                OrderWatch.CompareList(new[] { row28 }, listCaught);
                Check(listCaught[0].ChangedInDeepCarve == null, "stale list: the list with the change says nothing (it was seen on open)");
                var listAgain = DeepCarveMapper.MapOrders(new[] { row });
                OrderWatch.CompareList(new[] { row }, listAgain);
                Check(listAgain[0].ChangedInDeepCarve != null, "stale list: a later real change on the list is still told");

                // another site (a beta build on the same PC): this site's entries count as not seen there, and the other way round
                OrderWatch.SiteOf = () => "beta.example.test";
                var listB = DeepCarveMapper.MapOrders(new[] { rowTaller });
                OrderWatch.CompareList(new[] { rowTaller }, listB);
                Check(listB[0].ChangedInDeepCarve == null, "site: another site's entry raises no notice on the list");
                Check(OrderWatch.CompareDetail(Order, Detail(d => Line(d, 0)["granite_height"] = 30)).Count == 0, "site: another site's entry is first sight on open");
                Check((string)store[Order]?["site"] == "beta.example.test", "site: the entry now carries the other site");
                OrderWatch.SiteOf = wasSite;
                OrderWatch.ForgetList();
                Check(OrderWatch.CompareDetail(Order, Detail()).Count == 0 && (string)store[Order]?["site"] == wasSite(), "site: back on this site, first sight again");

                // status (round 8, owner answer 4): "Status: A to B" in the order list's words; first sight, an older read and
                // this PC's own proof upload give no notice
                Check(OrderWatch.StatusOf(new JObject { ["status"] = "Ready to Ship" }, false) == "Ready to Ship", "status: list word");
                Check(OrderWatch.StatusOf(new JObject { ["status"] = true, ["order_status"] = "DesignUploaded" }, true) == "Design uploaded", "status: details read order_status, only text counts");
                Check(OrderWatch.StatusOf(new JObject { ["status"] = " " }, false) == null, "status: none given");
                OrderWatch.ForgetList();
                const string S = "9999-26-0088";
                DateTime? upload = null;
                OrderWatch.OwnUploadAt = id => id == S ? upload : null;
                JObject SRow(string status, int height = 24) => Detail(d =>
                {
                    d["order_number"] = S; d.Remove("decedents"); d.Remove("epitaphs"); d.Remove("decedent_info");
                    d.Remove("order_status"); d["status"] = status; Line(d, 0)["granite_height"] = height;
                });
                JObject SDet(string status) => Detail(d => { d["order_number"] = S; d["order_status"] = status; });
                List<string> ListWords(JObject r, DateTime? started = null)
                {
                    var l = DeepCarveMapper.MapOrders(new[] { r });
                    OrderWatch.CompareList(new[] { r }, l, started);
                    return l[0].ChangedInDeepCarve;
                }
                string Kept() => (string)store[S]?["st"];
                string Said(List<string> x) => x == null ? "none" : string.Join(" | ", x);

                // an order opened before round 8 (no status kept): the first list sight saves the status silently
                Check(OrderWatch.CompareDetail(S, SDet("Revise")).Count == 0, "status: first open, no notice");
                ((JObject)store[S]).Remove("st"); ((JObject)store[S]).Remove("sat");
                now = now.AddMinutes(1);
                var sw0 = ListWords(SRow("Confirmed"));
                Check(sw0 == null && Kept() == "Confirmed", "status: first sight saved without a notice (" + Said(sw0) + ", " + Kept() + ")");
                // a change on the list is told on the row, in DeepCarve's words, until the order is opened
                now = now.AddMinutes(1);
                var sw1 = ListWords(SRow("Production"));
                Check(sw1 != null && sw1.SequenceEqual(new[] { "Status: Confirmed to Production" }), "status: list change words (" + Said(sw1) + ")");
                Check(Kept() == "Confirmed", "status: a list change is not saved before the order is opened");
                now = now.AddMinutes(1);
                Check(ListWords(SRow("Production")) != null, "status: the notice stays until the order is opened");
                OrderWatch.Acknowledge(S);
                Check(Kept() == "Production", "status: opening the order saves the list's status (" + Kept() + ")");
                now = now.AddMinutes(1);
                Check(ListWords(SRow("Production")) == null, "status: after opening, the same status says nothing");
                // the details read on open tell a status change once
                now = now.AddMinutes(1);
                var swD = OrderWatch.CompareDetail(S, SDet("Ready to Ship"));
                Check(swD.SequenceEqual(new[] { "Status: Production to Ready to Ship" }), "status: details words (" + Said(swD) + ")");
                Check(OrderWatch.CompareDetail(S, SDet("Ready to Ship")).Count == 0, "status: details seen once opened");
                // a list read that started before those details: no stale notice, and opening does not put the old status back
                var swOld = ListWords(SRow("Production"), now.AddSeconds(-30));
                Check(swOld == null && Kept() == "Ready to Ship", "status: an older list read says nothing and saves nothing (" + Said(swOld) + ")");
                OrderWatch.Acknowledge(S);
                Check(Kept() == "Ready to Ship", "status: Acknowledge keeps the newer status from the details (" + Kept() + ")");
                // this PC's own proof upload: the move to Design uploaded after it is saved silently
                now = now.AddMinutes(1);
                Check(ListWords(SRow("Ready to Ship")) == null, "status: newer list, same status");
                upload = now.AddSeconds(10);
                now = now.AddMinutes(1);
                var swOwn = ListWords(SRow("DesignUploaded"));
                Check(swOwn == null && Kept() == "Design uploaded", "status: after this PC's own proof upload, Design uploaded is not told (" + Said(swOwn) + ", " + Kept() + ")");
                // ... but any other move after an upload is told
                upload = now.AddSeconds(10);
                now = now.AddMinutes(1);
                var swOther = ListWords(SRow("Confirmed"));
                Check(swOther != null && swOther.SequenceEqual(new[] { "Status: Design uploaded to Confirmed" }), "status: another status after an upload is told (" + Said(swOther) + ")");
                OrderWatch.Acknowledge(S);
                // ... and an upload from well before the status was last seen does not hide a move to Design uploaded
                upload = now.AddMinutes(-5);
                now = now.AddMinutes(1);
                var swLate = ListWords(SRow("DesignUploaded"));
                Check(swLate != null && swLate.SequenceEqual(new[] { "Status: Confirmed to Design uploaded" }), "status: an older upload hides nothing (" + Said(swLate) + ")");
                OrderWatch.Acknowledge(S);
                // the status and a piece change together: the status first
                now = now.AddMinutes(1);
                var swBoth = ListWords(SRow("Revise", 30));
                Check(swBoth != null && swBoth.SequenceEqual(new[] { "Status: Design uploaded to Revise", "Item 1 Bevel: size 24 x 10 x 24 → 24 x 10 x 30" }),
                      "status: with a piece change (" + Said(swBoth) + ")");
                // a row with no status says nothing about it and keeps the status
                OrderWatch.Acknowledge(S);
                now = now.AddMinutes(1);
                var rowNone = SRow("Revise", 30); rowNone.Remove("status");
                Check(ListWords(rowNone) == null && Kept() == "Revise", "status: no status on the row, nothing told, nothing lost");
                // round 8 review: the list waits ("lwait") and the order's details could not be read on open; opening still
                // saves the list's status, so the row does not tell it again
                OrderWatch.Acknowledge(S);
                var waitH = (string)store[S]?["l"]?["h"];
                ((JObject)store[S]).Remove("l"); store[S]["lwait"] = waitH;
                now = now.AddMinutes(1);
                var swWait = ListWords(SRow("Production", 30));
                Check(waitH != null && swWait != null && swWait.SequenceEqual(new[] { "Status: Revise to Production" }), "status: told while the list waits (" + Said(swWait) + ")");
                OrderWatch.Acknowledge(S);
                Check(Kept() == "Production" && (string)store[S]?["lwait"] == waitH && store[S]?["l"] == null, "status: opening saves the status and keeps the list waiting (" + Kept() + ")");
                now = now.AddMinutes(1);
                Check(ListWords(SRow("Production", 30)) == null, "status: after opening while the list waits, no notice again");
                // round 8 review: this PC's upload time is written whole seconds and only once the upload is done, so it may
                // fall just before the last status read; within the margin it still counts as this PC's own
                OrderWatch.CompareDetail(S, SDet("Production"));
                upload = now.AddSeconds(-1);
                now = now.AddMinutes(1);
                var swMargin = ListWords(SRow("DesignUploaded", 30));
                Check(swMargin == null && Kept() == "Design uploaded", "status: an own upload just before the last read still counts (" + Said(swMargin) + ", " + Kept() + ")");
                OrderWatch.OwnUploadAt = id => null;

                // 7. at most 500 orders; the oldest goes
                OrderWatch.ForgetList();
                var many = new JObject();
                for (int i = 0; i < OrderWatch.MaxOrders; i++)
                    many["9000-26-" + i.ToString("0000")] = new JObject { ["at"] = now.AddMinutes(-OrderWatch.MaxOrders + i).ToString("o"), ["d"] = new JObject { ["h"] = "x" } };
                store = many;
                OrderWatch.CompareDetail("9999-26-0500", Detail());
                Check(store.Count == OrderWatch.MaxOrders, "7: capped at 500 (" + store.Count + ")");
                Check(store["9000-26-0000"] == null && store["9000-26-0001"] != null && store["9999-26-0500"] != null, "7: the oldest is dropped");

                // off (DeepCarve Files): nothing kept, nothing flagged
                OrderWatch.On = false;
                store = new JObject();
                Check(OrderWatch.CompareDetail(Order, Detail()).Count == 0 && store.Count == 0, "off: nothing kept");
            }
            catch (Exception ex) { fails.Add("threw " + ex.GetType().Name + ": " + ex.Message); }
            finally
            {
                OrderWatch.On = wasOn; OrderWatch.Load = wasLoad; OrderWatch.Save = wasSave; OrderWatch.Now = wasNow; OrderWatch.SiteOf = wasSite;
                OrderWatch.OwnUploadAt = wasOwn;
                OrderWatch.ForgetList();
            }
            return fails;
        }
    }
}
