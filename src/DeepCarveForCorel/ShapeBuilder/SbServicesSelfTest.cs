using System;
using System.Collections.Generic;
using System.Linq;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Service fills on the quote (round 6, batch s1: Starburst; round 8: one flat price per piece, presence only), checked
    /// with canned face-page spots and canned services lists in the shape DeepCarve's services/for-line-item gives
    /// (docs\QuoteIntegration-2026-12-07.md sections 2 and 15; Starburst per piece 350, minimum 350 as set on 2026-12-08; ids
    /// made up). No call, no settings, no CorelDRAW. Run from SbQuoteSelfTest (tools\check-build.ps1).
    /// </summary>
    internal static class SbServicesSelfTest
    {
        static SbServices.Spot A(string part, string service) => new SbServices.Spot { Part = part, Service = service };

        static Dictionary<string, HashSet<string>> Has(params string[] parts)
            => parts.ToDictionary(p => p, p => new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Starburst" }, StringComparer.Ordinal);

        static JObject Services(params (int Id, string Name, string Type)[] rows)
            => new JObject
            {
                ["entries"] = new JArray(rows.Select(r => new JObject
                {
                    ["id"] = r.Id, ["name"] = r.Name, ["serviceNameId"] = r.Id + 1000, ["pricingType"] = r.Type, ["minimumCharge"] = r.Name.Trim() == "Starburst" ? 350 : (int?)null,
                    ["cells"] = new JArray(new JObject { ["id"] = r.Id + 3000, ["bracketId"] = null, ["price"] = r.Name.Trim() == "Starburst" ? 350 : 3 })
                }))
            };

        static JArray Lines(int n)
            => new JArray(Enumerable.Range(1, n).Select(i => new JObject { ["line_item_no"] = i, ["granite_total_price"] = -1, ["finishing"] = new JArray(), ["service"] = new JArray() }));

        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.GetType().Name + " " + ex.Message); } }
            bool Is(double v, double want) => Math.Abs(v - want) < 1e-9;

            Try("service fills: the table", () =>
            {
                Check(SbServices.ServiceFor(GraniteFinish.Starburst) == "Starburst", "the Starburst fill is DeepCarve's Starburst service");
                Check(SbServices.ServiceFor(GraniteFinish.Polish) == null && SbServices.ServiceFor(GraniteFinish.Pitched) == null && SbServices.ServiceFor(null) == null,
                      "other fills (Polished, Rock Pitch) and no fill are not services");
                Check(SbServices.Table.Count == 1, "only Starburst for now (owner answer 3)");
            });

            Try("service fills: Starburst gathered per piece (presence only, round 8)", () =>
            {
                // die front: two Starburst panels and a Starburst band; die back: one more panel; base front: a band (lettering is never
                // Starburst, owner 2026-12-09).
                // Round 8: no measuring, so each piece simply has Starburst or not, however many designs it holds
                var spots = new List<SbServices.Spot> { A("die", "Starburst"), A("die", "Starburst"), A("die", "starburst"), A("base", "Starburst") };
                var by = SbServices.ByPart(spots, new[] { "die", "base" }, out var lost);
                Check(by.Count == 2 && by["die"].Count == 1 && by["die"].Contains("Starburst") && by["base"].Contains("Starburst"), "die and base each have Starburst once, however many designs");
                Check(lost.Count == 0, "every face page belongs to a piece");
                // the face page of a piece this stone does not have (an old page): on a one-piece stone it is that piece's
                var one = SbServices.ByPart(new[] { A("old", "Starburst") }, new[] { "main" }, out var lostOne);
                Check(SbServices.Has(one, "main", "Starburst") && lostOne.Count == 0, "one piece: every Starburst face page is its own");
                var two = SbServices.ByPart(new[] { A("die", "Starburst"), A("gone", "Starburst") }, new[] { "die", "base" }, out var lostTwo);
                Check(SbServices.Has(two, "die", "Starburst") && !two.ContainsKey("base") && lostTwo.Contains("Starburst"), "two pieces: a page of neither is not placed, and said");
                Check(SbServices.ByPart(null, new[] { "die" }, out _).Count == 0 && SbServices.ByPart(new[] { A("die", " ") }, new[] { "die" }, out _).Count == 0,
                      "no Starburst: nothing");
            });

            Try("service fills: the service found by name", () =>
            {
                var list = Services((501, "Additional Character", "per_instance"), (502, " starburst ", "per_piece"));
                var items = Lines(1);
                var plan = SbServices.Put(items, new[] { "main" }, new[] { "Tablet" }, Has("main"), i => list, i => "72", SbQuote.CheckTotal);
                var row = (items[0]["service"] as JArray)?.OfType<JObject>().FirstOrDefault();
                Check(plan.Added.Count == 1 && row != null, "Starburst found by its name (case and spaces aside) and put on the line");
                Check(row != null && (long)row["fk_service_rate_group_id"] == 502 && (long)row["fk_service_rate_price_id"] == 3502, "the service's entry id and its one cell's id (no size bracket)");
                Check(row != null && Is((double)row["quantity"], 1) && Is((double)row["total_price"], -1) && (bool)row["is_price_adjustment"] == false, "quantity 1 (one per piece); total -1 for the price check");
                Check(SbQuote.SafeCheckBody(items), "a Starburst at -1 keeps the price check safe");
                Check(plan.Note == "Starburst is on the quote. ", "the note says the Starburst went on the quote: " + plan.Note);
                Check(plan.Note.IndexOf("sq ft", StringComparison.Ordinal) < 0, "no square feet in the words");
                var sigs = SbServices.Sigs(items, plan);
                Check(sigs.Count == 1 && (string)((JArray)sigs[0])[0] == "svc|starburst|1", "its signature (quantity 1) is kept with the quote link");
                // two pieces: only the piece with Starburst gets it, and the note names the piece
                var two = Lines(2);
                var p2 = SbServices.Put(two, new[] { "die", "base" }, new[] { "Die", "Base" }, Has("base"), i => list, i => null, -1);
                Check(((JArray)two[0]["service"]).Count == 0 && ((JArray)two[1]["service"]).Count == 1 && p2.Note == "Starburst on Base is on the quote. ", "two pieces: on the right line, named");
                // both pieces: one row each, quantity 1 each
                var both = Lines(2);
                var pb = SbServices.Put(both, new[] { "die", "base" }, new[] { "Die", "Base" }, Has("die", "base"), i => list, i => null, -1);
                Check(pb.Added.Count == 2 && both.All(l => ((JArray)l["service"]).Count == 1 && Is((double)l["service"][0]["quantity"], 1)), "two pieces with Starburst: one row each, quantity 1");
                // a service priced by the piece's own size is refused: not sent, said
                var sq = Lines(1);
                var p3 = SbServices.Put(sq, new[] { "main" }, null, Has("main"), i => Services((503, "Starburst", "square_foot")), i => null, -1);
                Check(((JArray)sq[0]["service"]).Count == 0 && p3.Note.StartsWith("DeepCarve's Starburst service is not priced per piece") && p3.Added.Count == 0,
                      "a square-foot Starburst service is not sent, and said");
                var each = Lines(1);
                var p4 = SbServices.Put(each, new[] { "main" }, null, Has("main"), i => Services((504, "Starburst", "per_instance")), i => null, -1);
                Check(((JArray)each[0]["service"]).Count == 0 && p4.Note.Contains("not priced per piece"), "a per-instance Starburst service is not sent either (only per piece)");
            });

            Try("service fills: no Starburst service", () =>
            {
                var items = Lines(1);
                var plan = SbServices.Put(items, new[] { "main" }, null, Has("main"), i => Services((501, "Additional Character", "per_instance")), i => null, -1);
                Check(((JArray)items[0]["service"]).Count == 0 && plan.Added.Count == 0, "no Starburst service: nothing is put on the quote");
                Check(plan.Note == "DeepCarve has no Starburst service yet, so the Starburst is not on the quote: add it on the quote in DeepCarve. ", "and the user is told plainly: " + plan.Note);
                Check(SbQuote.SafeCheckBody(items), "the quote still goes (without it)");
                var unread = Lines(1);
                var p2 = SbServices.Put(unread, new[] { "main" }, null, Has("main"), i => null, i => null, -1);
                Check(((JArray)unread[0]["service"]).Count == 0 && p2.Note.Contains("service list could not be read"), "a services list that could not be read: not sent, said");
                Check(SbServices.Put(Lines(1), new[] { "main" }, null, new Dictionary<string, HashSet<string>>(), i => throw new Exception("never asked"), i => null, -1).Note == "",
                      "no Starburst on the stone: nothing said, no list read");
                // PowerClip (rule kept from round 7): not counted; said only when the piece has no Starburst outside one
                var clip = Has("die", "base");
                var said = SbServices.Problems(clip, Has("die"), null, new[] { "die", "base" }, new[] { "Die", "Base" });
                Check(said == "The Starburst on Base is inside a PowerClip, so it is not on the quote: take it out of the PowerClip and press Request Quote again, or add it on the quote in DeepCarve. ",
                      "a Starburst only inside a PowerClip is not counted, and said for that piece only: " + said);
                Check(SbServices.Problems(Has("main"), Has("main"), null, new[] { "main" }) == "", "a piece with Starburst outside the PowerClip too: nothing said (one per piece anyway)");
                Check(SbServices.Problems(null, null, new[] { "Starburst" }).StartsWith("The Starburst on a face page that belongs to no piece of this stone is not on the quote"), "a page of no piece: said");
                var lostClip = SbServices.Problems(null, null, new string[0], null, null, new[] { "Starburst" });
                Check(lostClip.StartsWith("The Starburst inside a PowerClip on a face page that belongs to no piece of this stone is not on the quote"), "a PowerClip on a page of no piece: the PowerClip is named: " + lostClip);
                Check(SbServices.Problems(null, null, new[] { "Starburst" }, null, null, new[] { "Starburst" }).Split(new[] { "The Starburst" }, StringSplitOptions.None).Length == 2,
                      "a page of no piece with Starburst in and out of a PowerClip: said once");
            });

            Try("service fills: a Starburst face with no face pages", () =>
            {
                var none = new Dictionary<string, HashSet<string>>();
                var one = SbServices.Missing(new[] { "main" }, new[] { "Tablet" }, new List<IList<string>> { new List<string> { "Starburst" } }, none);
                Check(one.Count == 1 && one[0].StartsWith("The Starburst is looked for on the stone's face pages and none was found there") && one[0].Contains("press Update, then Request Quote again"),
                      "a Starburst face and no Starburst found (no face pages): said, never left off quietly");
                var two = SbServices.Missing(new[] { "die", "base" }, new[] { "Die", "Base" },
                    new List<IList<string>> { new List<string> { "Starburst" }, new List<string> { "Starburst" } }, Has("die"));
                Check(two.Count == 1 && two[0].StartsWith("The Starburst on Base"), "two pieces: only the piece with none found is named");
                Check(SbServices.Missing(new[] { "main" }, null, new List<IList<string>> { new List<string> { "Starburst" } }, none, Has("main")).Count == 0,
                      "Starburst only inside a PowerClip: said by Problems, not twice here");
                Check(SbServices.Missing(new[] { "main" }, null, new List<IList<string>> { new List<string>() }, none).Count == 0
                      && SbServices.Missing(new[] { "main" }, null, null, none).Count == 0, "no Starburst face (or an older page that sends none): nothing said");
            });

            Try("service fills: revisions", () =>
            {
                // the quote as DeepCarve gives it back: the add-on's Starburst (its signature kept) and a service added on the site
                var have = new JArray(new JObject
                {
                    ["finishing"] = new JArray(),
                    ["service"] = new JArray(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 1, ["total_price"] = 350 },
                                             new JObject { ["service_type_name"] = "Additional Character", ["quantity"] = 10, ["total_price"] = 30 })
                });
                var mine = new JArray { new JArray("svc|starburst|1") };   // (new JArray(JArray) would copy, not nest)
                var ex = SbSiteBook.SiteExtras(have, new JArray(new JArray()), mine);
                Check(ex.Count == 1 && ex[0].Words.StartsWith("Additional Character"), "the add-on's own Starburst is not asked about; the site's service is");
                Check(SbSiteBook.SiteExtras(have, new JArray(new JArray())).Count == 2, "a link with no service signatures: every service is asked about");
                // Keep: a Starburst added on the site is not added next to the one sent now
                var items = Lines(1);
                SbServices.Put(items, new[] { "main" }, null, Has("main"), i => Services((502, "Starburst", "per_piece")), i => null, -1);
                var all = SbSiteBook.SiteExtras(have, new JArray(new JArray()));
                Check(SbQuote.KeepExtras(items, all, out var same, out var sameSvc) && same == 0 && sameSvc == 1, "Keep leaves off the site's Starburst row");
                var rows = (JArray)items[0]["service"];
                Check(rows.Count == 2 && Is((double)rows[0]["quantity"], 1) && (string)rows[1]["service_type_name"] == "Additional Character" && Is((double)rows[1]["total_price"], -1),
                      "the add-on's Starburst (quantity 1) first, the kept site service after it at -1");
                Check(SbQuote.SafeCheckBody(items), "still a safe price check");
            });

            // round 8 (2026-12-08): Starburst is a flat $350 per piece; the services list and the 409 answer in the shape the
            // sites give them (section 15), with the 350 / 350 the owner set (OwnerAnswers 2026-12-08)
            Try("service fills: Starburst flat per piece, canned answers", () =>
            {
                var list = JObject.Parse(@"{ ""entries"": [ { ""id"": 901, ""name"": ""Starburst"", ""pricingType"": ""per_piece"", ""minimumCharge"": 350, ""supplierId"": 62,
                                            ""description"": ""Starburst anywhere in the design: one flat price per piece that has it (quantity 1)"",
                                            ""cells"": [ { ""id"": 3714, ""bracketId"": null, ""price"": 350 } ] } ] }");
                JArray Base() => new JArray(new JObject { ["line_item_no"] = 1, ["granite_length"] = 36, ["granite_width"] = 14, ["granite_height"] = 8,
                                                          ["granite_total_price"] = -1, ["finishing"] = new JArray(), ["service"] = new JArray() });
                JArray Answer(double total) => (JArray)JObject.Parse(@"{ ""code"": ""PRICING_CHANGED"", ""currentLines"": [ { ""lineRef"": 1, ""stoneTotal"": 1019.3, ""finishings"": [],
                                            ""services"": [ { ""ref"": 0, ""total"": " + total.ToString(System.Globalization.CultureInfo.InvariantCulture) + @" } ], ""adjustments"": [] } ] }")["currentLines"];

                var items = Base();
                var plan = SbServices.Put(items, new[] { "main" }, new[] { "Base" }, Has("main"), i => list, i => "b8", SbQuote.CheckTotal);
                var row = (items[0]["service"] as JArray)?.OfType<JObject>().FirstOrDefault();
                Check(row != null && (long)row["fk_service_rate_group_id"] == 901 && (long)row["fk_service_rate_price_id"] == 3714, "the Starburst row: entry 901, its one cell 3714 (no bracket)");
                Check(row != null && Is((double)row["quantity"], 1) && Is((double)row["total_price"], -1), "quantity 1, total -1 on the price check: no $350 worked out here");
                Check(SbQuote.SafeCheckBody(items), "the price check stays safe with the Starburst row");
                Check(plan.Note == "Starburst is on the quote. ", "before DeepCarve answers: on the quote, no price");
                SbServices.SayPrices(items, plan);
                Check(plan.Note == "Starburst is on the quote. ", "a row still at -1 gets no price in the note");
                Check(SbSiteBook.FillTotals(items, Answer(350)) && Is((double)items[0]["service"][0]["total_price"], 350) && Is((double)items[0]["granite_total_price"], 1019.3),
                      "the 409 answer fills the Starburst total (350.00) and the stone's");
                SbServices.SayPrices(items, plan);
                Check(plan.Note == "Starburst: $350.00 (DeepCarve's price). ", "after the 409: DeepCarve's price in the note: " + plan.Note);
                var shown = JArray.FromObject(SbServices.Rows(items, plan, true));
                Check(shown.Count == 1 && Is((double)shown[0]["total"], 350) && Is((double)shown[0]["quantity"], 1) && shown[0]["sqft"] == null && (int)shown[0]["line"] == 1,
                      "the page gets the row with DeepCarve's total, quantity 1, no square feet");
                Check(JArray.FromObject(SbServices.Rows(items, plan, false))[0]["total"].Type == JTokenType.Null, "saved without the check: no total for the page");

                // the add-on shows DeepCarve's number, whatever it is: a different answer is shown as given, never 350 from here
                var other = Base();
                var po = SbServices.Put(other, new[] { "main" }, null, Has("main"), i => list, i => null, -1);
                Check(SbSiteBook.FillTotals(other, Answer(375)), "another 409 total is read");
                SbServices.SayPrices(other, po);
                Check(po.Note == "Starburst: $375.00 (DeepCarve's price). ", "the price comes from DeepCarve's answer, never worked out: " + po.Note);

                // no Starburst service: no row, the granite line unchanged
                var none = Base();
                var pn = SbServices.Put(none, new[] { "main" }, null, Has("main"), i => JObject.Parse(@"{ ""entries"": [] }"), i => null, -1);
                Check(((JArray)none[0]["service"]).Count == 0 && Is((double)none[0]["granite_total_price"], -1) && ((JArray)none[0]["finishing"]).Count == 0 && pn.Note.StartsWith("DeepCarve has no Starburst service yet"),
                      "a missing Starburst entry: no row, the granite line unchanged, said");
                // square_foot: refused, granite line unchanged
                var sq = Base();
                var ps = SbServices.Put(sq, new[] { "main" }, null, Has("main"), i => JObject.Parse(@"{ ""entries"": [ { ""id"": 902, ""name"": ""Starburst"", ""pricingType"": ""square_foot"", ""cells"": [ { ""id"": 3715, ""bracketId"": null, ""price"": 350 } ] } ] }"), i => null, -1);
                Check(((JArray)sq[0]["service"]).Count == 0 && Is((double)sq[0]["granite_total_price"], -1) && ps.Note.StartsWith("DeepCarve's Starburst service is not priced per piece"),
                      "a square_foot Starburst: refused plainly, the granite line unchanged");

                // flat: read as "piece" by UnitOf, but only per_piece itself is sent (batch sb review)
                var flat = Base();
                var pf = SbServices.Put(flat, new[] { "main" }, null, Has("main"), i => JObject.Parse(@"{ ""entries"": [ { ""id"": 903, ""name"": ""Starburst"", ""pricingType"": ""flat"", ""cells"": [ { ""id"": 3716, ""bracketId"": null, ""price"": 350 } ] } ] }"), i => null, -1);
                Check(((JArray)flat[0]["service"]).Count == 0 && pf.Added.Count == 0 && pf.Note.StartsWith("DeepCarve's Starburst service is not priced per piece"), "a flat Starburst: refused plainly");

                // two pieces: the piece is named in the price sentence (owner's example: "Starburst on Die: $350.00 (DeepCarve's price).")
                JArray DieBase() => new JArray(
                    new JObject { ["line_item_no"] = 1, ["granite_length"] = 24, ["granite_width"] = 6, ["granite_height"] = 20, ["granite_total_price"] = -1, ["finishing"] = new JArray(), ["service"] = new JArray() },
                    new JObject { ["line_item_no"] = 2, ["granite_length"] = 36, ["granite_width"] = 14, ["granite_height"] = 8, ["granite_total_price"] = -1, ["finishing"] = new JArray(), ["service"] = new JArray() });
                var db = DieBase();
                var pd = SbServices.Put(db, new[] { "die", "base" }, new[] { "Die", "Base" }, Has("die"), i => list, i => null, SbQuote.CheckTotal);
                Check(pd.Note == "Starburst on Die is on the quote. ", "two pieces, before DeepCarve answers: " + pd.Note);
                ((JObject)db[0]["service"][0])["total_price"] = 350;
                SbServices.SayPrices(db, pd);
                Check(pd.Note == "Starburst on Die: $350.00 (DeepCarve's price). ", "two pieces, after the 409: " + pd.Note);
            });

            Try("service fills: the add-on's own Starburst is never asked about", () =>
            {
                // round 8: the add-on's own row is matched on name + quantity 1
                var mine1 = new JArray { new JArray("svc|starburst|1") };
                var none1 = new JArray { new JArray() };
                JArray Have1(params JObject[] svc) => new JArray(new JObject { ["finishing"] = new JArray(), ["service"] = new JArray(svc) });
                Check(SbSiteBook.SiteExtras(Have1(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 1, ["total_price"] = 350 }), none1, mine1).Count == 0,
                      "own Starburst at quantity 1: not asked about");
                Check(SbSiteBook.SiteExtras(Have1(new JObject { ["group_name"] = "Starburst", ["service_type_name"] = null, ["quantity"] = "1" }), none1, mine1).Count == 0,
                      "own Starburst read back with only group_name, quantity as text: not asked about");
                var changed = SbSiteBook.SiteExtras(Have1(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 2, ["total_price"] = 700 }), none1, mine1);
                Check(changed.Count == 1 && changed[0].Words == "Starburst x 2", "a Starburst whose quantity is not 1 (changed on the site): asked about (Keep / Replace)");
                var hand1 = SbSiteBook.SiteExtras(Have1(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 1 }, new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 1 }), none1, mine1);
                Check(hand1.Count == 1 && hand1[0].Kind == "service", "a second Starburst added by hand on the site: asked about");
                // Keep on the changed row: the add-on's own row counts as removed on the site; Keep leaves the add-on's off and keeps the site's
                var items1 = Lines(1);
                var plan1 = SbServices.Put(items1, new[] { "main" }, null, Has("main"), i => Services((502, "Starburst", "per_piece")), i => null, -1);
                var gone1 = SbSiteBook.SiteRemoved(Have1(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 2 }), none1, mine1, items1, new[] { 0 }, plan1.Count);
                Check(gone1.Count == 1 && gone1[0].Kind == "service", "own quantity-1 row not on the site any more: listed with the asks");

                // a link saved before round 8 holds a square-feet quantity: that row is still the add-on's own, whatever
                // quantity DeepCarve stored, so the next Request Quote replaces it with quantity 1 without asking
                var mine = new JArray { new JArray("svc|starburst|3.47") };
                var none = new JArray { new JArray() };
                JArray Have(params JObject[] svc) => new JArray(new JObject { ["finishing"] = new JArray(), ["service"] = new JArray(svc) });
                Check(SbSiteBook.SiteExtras(Have(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 3.47, ["total_price"] = 416.4 }), none, mine).Count == 0,
                      "old link, own Starburst of 3.47: not asked about (replaced with quantity 1)");
                Check(SbSiteBook.SiteExtras(Have(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 3, ["total_price"] = 360 }), none, mine).Count == 0,
                      "old link, own Starburst with another quantity stored: not asked about");
                Check(SbSiteBook.SiteExtras(Have(new JObject { ["group_name"] = "Starburst", ["service_type_name"] = null, ["quantity"] = 3.47 }), none, mine).Count == 0,
                      "own Starburst read back with only group_name: not asked about");
                var noSig = SbSiteBook.SiteExtras(Have(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 3.47 }), none, none);
                Check(noSig.Count == 1 && noSig[0].Words == "Starburst x 3.47", "without the signature: one \"Starburst x 3.47\" is asked about");
                var both = SbSiteBook.SiteExtras(Have(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 3.47 },
                                                      new JObject { ["service_type_name"] = "Additional Character", ["quantity"] = 10 }), none, mine);
                Check(both.Count == 1 && both[0].Words == "Additional Character x 10", "the signature plus a site Additional Character x 10: only that one is asked about");
                var two = SbSiteBook.SiteExtras(Have(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 3.47 }, new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 2 }), none, mine);
                Check(two.Count == 1 && two[0].Kind == "service", "a second Starburst added on the site is asked about");
                // the hand-added Starburst read back first: still that one is asked about, not the add-on's own 3.47 (batch sb review)
                var first = SbSiteBook.SiteExtras(Have(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 2 }, new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 3.47 }), none, mine);
                Check(first.Count == 1 && first[0].Words == "Starburst x 2", "a hand-added Starburst read back before the add-on's own: the hand-added one is asked about");
                var adj = SbSiteBook.SiteExtras(Have(new JObject { ["service_type_name"] = "Starburst", ["is_price_adjustment"] = true, ["price_adjustment_type"] = "Discount" }), none, mine);
                Check(adj.Count == 1 && adj[0].Kind == "adjustment", "a price adjustment is never the add-on's own");
                // the own row read back with another quantity is not "removed in DeepCarve"
                var items = new JArray(new JObject { ["finishing"] = new JArray(), ["service"] = new JArray(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 3.47, ["total_price"] = -1 }) });
                Check(SbSiteBook.SiteRemoved(Have(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 3 }), none, mine, items, new[] { 0 }, new[] { 1 }).Count == 0,
                      "own Starburst stored with another quantity: not listed as removed in DeepCarve");
                Check(SbSiteBook.SiteRemoved(Have(), none, mine, items, new[] { 0 }, new[] { 1 }).Count == 1, "own Starburst deleted on the site: listed as removed in DeepCarve");

                // round 7 review: a Starburst the user chose to leave off (Keep) is kept as "svc-off"; one added by hand later
                // is asked about, and the left-off one is still listed as removed (not put back quietly)
                var off = new JArray { new JArray(SbServices.OffSig("svc|starburst|3.47")) };
                Check((string)((JArray)off[0])[0] == "svc-off|starburst|3.47", "a left-off Starburst is kept as svc-off");
                var hand = SbSiteBook.SiteExtras(Have(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 2 }), none, off);
                Check(hand.Count == 1 && hand[0].Words == "Starburst x 2", "a Starburst added by hand after Keep is asked about");
                var stillOff = SbSiteBook.SiteRemoved(Have(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 2 }), none, off, items, new[] { 0 }, new[] { 1 });
                Check(stillOff.Count == 1 && stillOff[0].Kind == "service" && stillOff[0].Sig == "svc-off|starburst|3.47", "the left-off Starburst is still listed as removed in DeepCarve");
            });

            Try("service fills: a services list not read on a revision", () =>
            {
                var plan = new SbServices.Plan { Count = new[] { 0, 0 } };
                plan.NoList.Add(1);
                Check(SbServices.WouldDrop(plan, new JArray { new JArray(), new JArray("svc|starburst|3.47") }) == 1, "the add-on's Starburst on that line would come off: refused");
                Check(SbServices.WouldDrop(plan, new JArray { new JArray(), new JArray("svc-off|starburst|3.47") }) == -1, "only a left-off Starburst there: nothing would come off");
                Check(SbServices.WouldDrop(plan, new JArray { new JArray("svc|starburst|3.47"), new JArray() }) == -1, "the list read for the line with the Starburst: sent");
                Check(SbServices.WouldDrop(plan, null) == -1, "a new quote: never refused for this");
            });

            Try("service fills: a piece with no face page is not looked at (change request)", () =>
            {
                var ids = new List<string> { "die", "base" };
                var paged = SbServices.PagedParts(new[] { "die" }, ids);
                Check(paged.SetEquals(new[] { "die" }), "only the Die has a face page read");
                Check(SbServices.PagedParts(new[] { "" }, new List<string> { "main" }).Contains("main"), "a one-piece stone: its page counts for the piece");
                var args = JObject.Parse(@"{ parts: [ { id: 'die', name: 'Die', size: { length: 24, width: 6, height: 20 } }, { id: 'base', name: 'Base', size: { length: 36, width: 14, height: 8 } } ] }");
                var pieces = SbOrderChange.Pieces(args, "Die", new HashSet<string>(StringComparer.Ordinal), paged);
                Check(pieces[0].Starburst == false && pieces[1].Starburst == null, "the Die looked at with none (false); the Base with no face page not looked at (null)");
                var with = SbOrderChange.Pieces(args, "Die", new HashSet<string>(StringComparer.Ordinal) { "die" }, paged);
                Check(with[0].Starburst == true, "the Die with Starburst on a face page: true");
                var none = SbOrderChange.Pieces(args, "Die", new HashSet<string>(StringComparer.Ordinal), SbServices.PagedParts(new string[0], ids));
                Check(none.All(p => p.Starburst == null), "no face pages at all: no Starburst answer on any piece");
                // round 8 review: Starburst only inside a PowerClip is not "None" (not looked at), as Request Quote skips it
                var clip = SbOrderChange.Pieces(args, "Die", new HashSet<string>(StringComparer.Ordinal), paged, new HashSet<string>(StringComparer.Ordinal) { "die" });
                Check(clip[0].Starburst == null, "the Die with Starburst only inside a PowerClip: not looked at (null)");
            });

            return fails;
        }
    }
}
