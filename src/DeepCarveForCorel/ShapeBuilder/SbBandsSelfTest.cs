using System;
using System.Collections.Generic;
using System.Linq;
using DeepCarve.Corel.Pricing;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Sunk bands on the quote (owner, 2026-12-14, docs\BandBuilder-Plan.md owner answer 6: "By length, and a check box if it
    /// is shape carved"; SbBands), checked with made-up band pieces and a fake services list in the shape of DeepCarve's
    /// services/for-line-item ("Sunk Band" and "Sunk Band, Shape Carved" by the linear foot; ids and prices made up): the
    /// running length of a straight band, a band along the top, a part-way wrapped band and a full ring (counted once), the
    /// Shape carved box picking the other service, a pasted copy counted as its own band, and the Pricing docker's rows. No
    /// call, no settings, no CorelDRAW, nothing sent to DeepCarve. Run from SbQuoteSelfTest.
    /// </summary>
    internal static class SbBandsSelfTest
    {
        static JObject Services(string bandType = "linear_foot")
            => new JObject
            {
                ["entries"] = new JArray(
                    new JObject { ["id"] = 301, ["name"] = "Sunk Band", ["pricingType"] = bandType, ["cells"] = new JArray(new JObject { ["id"] = 3301, ["bracketId"] = null, ["price"] = 0 }) },
                    new JObject { ["id"] = 302, ["name"] = "Sunk Band, Shape Carved", ["pricingType"] = "linear_foot", ["cells"] = new JArray(new JObject { ["id"] = 3302, ["bracketId"] = null, ["price"] = 0 }) })
            };

        static JArray Lines(int n)
            => new JArray(Enumerable.Range(1, n).Select(i => new JObject { ["line_item_no"] = i, ["granite_total_price"] = -1, ["finishing"] = new JArray(), ["service"] = new JArray() }));

        static SbBands.Piece P(string face, string id, string role, double length, bool carved = false, string part = "main", double box = 0)
            => new SbBands.Piece { Part = part, Face = face, Id = id, Role = role, Length = length, ShapeCarved = carved, BoxWidth = box };

        // a wrapped band's piece: the whole run, its own share of it and how many pieces the band has
        static SbBands.Piece W(string face, string id, string role, double length, double own, int of, double box = 0)
            => new SbBands.Piece { Part = "p1", Face = face, Id = id, Role = role, Length = length, Wrapped = true, PieceLength = own, Of = of, BoxWidth = box };

        static ShapesLine Rect(double w, double h) => new ShapesLine(new[] { (0.0, 0.0), (w, 0.0), (w, h), (0.0, h) }, true);

        static BandRing.Input Tablet(string end)
        {
            var inp = new BandRing.Input { EndKey = end };
            foreach (var (key, w) in new[] { ("p1.front", 36.0), ("p1.right", 8.0), ("p1.back", 36.0), ("p1.left", 8.0) })
                inp.Faces.Add(new BandRing.Face { Key = key, W = w, H = 30, Outline = Rect(w, 30) });
            return inp;
        }

        static BandRecord Wrapped(double front, double back, bool all, bool straight)
            => new BandRecord
            {
                Id = "w1", Place = straight ? "straight" : "top", Y = 6, Offset = 1, Height = 2, Part = "end",
                Wrap = new BandRecord.WrapRef { EndKey = "p1.right", Front = front, Back = back, All = all }
            };

        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add("bands on the quote: " + what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add("bands on the quote: " + what + ": " + ex.GetType().Name + " " + ex.Message); } }
            bool Near(double v, double want, double eps = 1e-6) => Math.Abs(v - want) <= eps;
            var cfg = new SbArt.Config();

            Try("running length", () =>
            {
                // a straight band across a 36 wide die: 36 in, edge to edge
                var straight = BandModel.StripFor(new BandRecord { Id = "s", Place = "straight", Y = 6, Height = 2 }, Rect(36, 30));
                Check(straight.Refusal == null && Near(straight.Length, 36, 1e-6), "a straight band across 36 in is 36 in long (" + straight.Length + ")");
                // along a gable top (24 at the sides, 30 at the peak): longer than the die is wide, about the two slopes
                var gable = new ShapesLine(new[] { (0.0, 0.0), (36.0, 0.0), (36.0, 24.0), (18.0, 30.0), (0.0, 24.0) }, true);
                var top = BandModel.StripFor(new BandRecord { Id = "t", Place = "top", Offset = 1, Height = 2 }, gable);
                double slopes = 2 * Math.Sqrt(18 * 18 + 6 * 6);
                Check(top.Refusal == null && top.Length > 36.5 && top.Length < slopes + 0.01, "a band along a gable top runs along the slopes (" + top.Length + " of " + slopes + ")");
                // part way: 10 on to the front, across the 8 in end, 3 on to the back: 21 in, straight or along a flat top
                var part = BandRing.Lay(Tablet("p1.right"), Wrapped(10, 3, false, true), null, null);
                Check(part.Refusal == null && Near(part.Length, 21, 1e-6), "a part-way wrapped band is 10 + 8 + 3 = 21 in (" + part.Refusal + " " + part.Length + ")");
                var partTop = BandRing.Lay(Tablet("p1.right"), Wrapped(10, 3, false, false), null, null);
                Check(partTop.Refusal == null && Near(partTop.Length, 21, 1e-3), "a part-way band along a flat top is 21 in too (" + partTop.Length + ")");
                // a full ring round a 36 x 8 tablet: 88 in, once
                var ring = BandRing.Lay(Tablet("p1.right"), Wrapped(0, 0, true, true), null, null);
                Check(ring.Refusal == null && Near(ring.Length, 88, 1e-6) && ring.Parts.Count == 4, "a full ring round 36 x 8 is 88 in on 4 faces (" + ring.Length + ")");
                // each piece's own share of the run (a copy of only some pieces is priced by these)
                Check(ring.Parts.Select(x => x.Length).OrderBy(x => x).Zip(new[] { 8.0, 8, 36, 36 }, (a, b) => Near(a, b, 1e-6)).All(x => x),
                      "a full ring's pieces are 8, 36, 8 and 36 in (" + string.Join(", ", ring.Parts.Select(x => x.Length)) + ")");
                Check(Near(part.Parts.Sum(x => x.Length), 21, 1e-6) && part.Parts.Any(x => x.Part.Role == "end" && Near(x.Length, 8, 1e-6)),
                      "a part-way band's pieces add up to its 21 in, the end piece 8 in (" + string.Join(", ", part.Parts.Select(x => x.Part.Role + " " + x.Length)) + ")");
                var rec = new BandRecord { Id = "x", Height = 2, PieceLength = 8, Pieces = 4 };
                var back = BandRecord.Parse(rec.ToJson());
                Check(Near(back.PieceLength, 8) && back.Pieces == 4 && BandRecord.Parse("{\"id\":\"x\",\"height\":2,\"pieceLength\":-1,\"pieces\":-2}") is BandRecord bad && bad.PieceLength == 0 && bad.Pieces == 0,
                      "a piece's own length and the band's piece count are kept in the record, and read as none below 0");
                // a wavy middle: PathLength of y = 0 over 0..10 is 10; of a 3-4-5 slope is 5
                Check(Near(BandGeometry.PathLength(null, 0, 10), 10) && Near(BandGeometry.PathLength(t => 0.75 * t, 0, 4), 5, 1e-9), "path length: level and a 3-4-5 slope");
            });

            Try("one band per band", () =>
            {
                // the full ring's four pieces (one per face page, the same record and length): one band of 88 in, 7.33 ft
                var ring = SbBands.Bands(new[] { P("p1.right", "r", "end", 88), P("p1.back", "r", "back", 88), P("p1.left", "r", "far end", 88), P("p1.front", "r", "front", 88) });
                Check(ring.Count == 1 && Near(ring[0].Length, 88) && Near(ring[0].Feet, 7.33) && ring[0].Pieces == 4, "a full ring's four pieces are one band, 88 in = 7.33 ft, counted once");
                // two bands on one face, and a pasted copy that still shares the first one's id: three bands
                var pasted = SbBands.Bands(new[] { P("main.front", "a", "main", 36), P("main.front", "b", "main", 30), P("main.front", "a", "main", 36) });
                Check(pasted.Count == 3 && pasted.Count(b => b.Id == "a") == 2, "a pasted copy sharing its band's id is its own band");
                // a part-way band and a copy of its end piece pasted on the same end page: the band (21) and the copy, at
                // the end piece's own 8 in, not the whole run (band review, 2026-12-14)
                var partCopy = SbBands.Bands(new[] { W("p1.front", "w", "front", 21, 10, 3), W("p1.right", "w", "end", 21, 8, 3), W("p1.back", "w", "back", 21, 3, 3), W("p1.right", "w", "end", 21, 8, 3) });
                Check(partCopy.Count == 2 && partCopy[0].Pieces == 3 && Near(partCopy[0].Length, 21) && !partCopy[0].Partial
                      && partCopy[1].Pieces == 1 && Near(partCopy[1].Length, 8) && partCopy[1].Partial,
                      "a wrapped band's three pieces are one band (21 in); a pasted copy of its end piece is another at its own 8 in");
                // a full ring (88 in) with a copy of its front piece pasted on the front page: 88 + 36, not 88 + 88
                var ringCopy = SbBands.Bands(new[] { W("p1.right", "r", "end", 88, 8, 4), W("p1.front", "r", "front", 88, 36, 4), W("p1.left", "r", "far end", 88, 8, 4),
                                                     W("p1.back", "r", "back", 88, 36, 4), W("p1.front", "r", "front", 88, 36, 4) });
                Check(ringCopy.Count == 2 && Near(ringCopy[0].Length, 88) && Near(ringCopy[1].Length, 36) && ringCopy[1].Partial && ringCopy[1].Of == 4,
                      "a pasted copy of a full ring's front piece is its own 36 in, not the whole 88 in ring");
                Check(SbBands.PriceLine(ringCopy[1], cfg).Contains("only part of a wrapped band (1 of its 4 face pieces)"), "the note says the copy is only part of a wrapped band (" + SbBands.PriceLine(ringCopy[1], cfg) + ")");
                // the band drawn again took a new id: the copy left with the old id alone is its own 36 in
                var left = SbBands.Bands(new[] { W("p1.right", "n", "end", 88, 8, 4), W("p1.front", "n", "front", 88, 36, 4), W("p1.left", "n", "far end", 88, 8, 4),
                                                 W("p1.back", "n", "back", 88, 36, 4), W("p1.front", "r", "front", 88, 36, 4) });
                Check(left.Count == 2 && Near(left.First(b => b.Id == "n").Length, 88) && Near(left.First(b => b.Id == "r").Length, 36),
                      "the copy left with the old id after the band took a new one is its own 36 in");
                // a copy of every piece of the band (each face page's piece pasted): a whole second band at the whole run
                var whole = SbBands.Bands(new[] { W("p1.front", "w", "front", 21, 10, 3), W("p1.right", "w", "end", 21, 8, 3), W("p1.back", "w", "back", 21, 3, 3),
                                                  W("p1.front", "w", "front", 21, 10, 3), W("p1.right", "w", "end", 21, 8, 3), W("p1.back", "w", "back", 21, 3, 3) });
                Check(whole.Count == 2 && whole.All(b => Near(b.Length, 21) && !b.Partial), "a copy of every piece of a wrapped band is a whole second band");
                // pieces drawn before the piece lengths were kept: a second copy is measured from its box
                var oldCopy = SbBands.Bands(new[] { W("p1.right", "o", "end", 21, 0, 0, box: 8.5), W("p1.front", "o", "front", 21, 0, 0), W("p1.right", "o", "end", 21, 0, 0, box: 8.5) });
                Check(oldCopy.Count == 2 && Near(oldCopy[0].Length, 21) && Near(oldCopy[1].Length, 8.5) && oldCopy[1].Partial, "an older wrapped copy is measured from its box (8.5 in)");
                // the same id on two pieces of the stone: two bands
                Check(SbBands.Bands(new[] { P("main.front", "a", "main", 36, part: "main"), P("base.front", "a", "main", 40, part: "base") }).Count == 2, "the same id on two pieces of the stone is two bands");
                // a band drawn before its length was kept: its strips' box widths, and it says so
                var old = SbBands.Bands(new[] { P("p1.front", "o", "front", 0, box: 4), P("p1.right", "o", "end", 0, box: 8) });
                Check(old.Count == 1 && Near(old[0].Length, 12) && old[0].Estimated, "an old band is measured from its boxes (12 in)");
                Check(SbBands.PriceLine(old[0], cfg).Contains("measured from its box"), "an old band's note line says it was measured from its box");
                Check(SbBands.Bands(null).Count == 0 && SbBands.Bands(new SbBands.Piece[] { null }).Count == 0, "no pieces: no bands");
            });

            Try("on the quote", () =>
            {
                // one plain band (36 in) and one shape carved band (30 in) on a single piece: two rows, each on its own service
                var items = Lines(1);
                var plan = new SbServices.Plan { Count = new int[1] };
                var pieces = new[] { P("main.front", "a", "main", 36), P("main.front", "b", "main", 30, carved: true) };
                SbBands.Put(items, new[] { "main" }, new[] { "Tablet" }, pieces, i => Services(), i => null, -1, plan, cfg);
                var rows = (JArray)items[0]["service"];
                Check(rows.Count == 2 && plan.Count[0] == 2, "two bands: two service rows (" + rows.Count + ")");
                if (rows.Count == 2)
                {
                    Check((string)rows[0]["service_type_name"] == "Sunk Band" && Near((double)rows[0]["quantity"], 3), "a plain band: Sunk Band at 3 linear ft");
                    Check((string)rows[1]["service_type_name"] == "Sunk Band, Shape Carved" && Near((double)rows[1]["quantity"], 2.5), "Shape carved picks the other service: Sunk Band, Shape Carved at 2.5 linear ft");
                    Check((double)rows[0]["total_price"] == -1, "the price check's -1 (DeepCarve prices it)");
                }
                Check(plan.Shop.Any(s => s.Text == "Sunk band: 3.00 linear ft (DeepCarve prices it)") && plan.Shop.Any(s => s.Text.StartsWith("Sunk band, shape carved: 2.50 linear ft", StringComparison.Ordinal)),
                      "the note says each band, shape carved said (" + string.Join(" | ", plan.Shop.Select(s => s.Text)) + ")");
                Check(plan.Added.Count == 2, "both rows are the add-on's own (revisions)");

                // the shop's rate is said in the note
                var priced = cfg.Copy(); priced.BandRate = 40; priced.BandShapeRate = 65;
                Check(SbBands.PriceLine(new SbBands.Band { Length = 75 }, priced) == "Sunk band: 6.25 linear ft x $40 = $250.00", "the shop rate in the note (" + SbBands.PriceLine(new SbBands.Band { Length = 75 }, priced) + ")");
                Check(SbBands.PriceLine(new SbBands.Band { Length = 24, ShapeCarved = true, Pieces = 3 }, priced) == "Sunk band, shape carved: 2.00 linear ft x $65 = $130.00, round 3 faces", "a shape carved wrapped band's note line");

                // the full ring's four pieces: one row at 7.33 ft
                var ringItems = Lines(1);
                var ringPlan = new SbServices.Plan { Count = new int[1] };
                SbBands.Put(ringItems, new[] { "p1" }, null, new[] { P("p1.right", "r", "end", 88, part: "p1"), P("p1.front", "r", "front", 88, part: "p1"), P("p1.left", "r", "far end", 88, part: "p1"), P("p1.back", "r", "back", 88, part: "p1") },
                            i => Services(), i => null, -1, ringPlan, cfg);
                var ringRows = (JArray)ringItems[0]["service"];
                Check(ringRows.Count == 1 && Near((double)ringRows[0]["quantity"], 7.33), "a full ring is one row of 7.33 linear ft");

                // band review, 2026-12-14: two plain bands on one line are two "Sunk Band" rows; each sentence and page row
                // gets its own row's price and quantity, and taking the second off takes its own sentence
                var pair = Lines(1); var pairPlan = new SbServices.Plan { Count = new int[1] };
                SbBands.Put(pair, new[] { "main" }, null, new[] { P("main.front", "a", "main", 72), P("main.front", "b", "main", 36) }, i => Services(), i => null, -1, pairPlan, cfg);
                var pairRows = (JArray)pair[0]["service"];
                Check(pairRows.Count == 2 && pairPlan.Added.Count == 2, "two plain bands: two Sunk Band rows (" + pairRows.Count + ")");
                if (pairRows.Count == 2)
                {
                    pairRows[0]["total_price"] = 240; pairRows[1]["total_price"] = 120;
                    var page = SbServices.Rows(pair, pairPlan, true).Select(JObject.FromObject).ToList();
                    Check(page.Count == 2 && Near((double)page[0]["quantity"], 6) && Near((double)page[0]["total"], 240) && Near((double)page[1]["quantity"], 3) && Near((double)page[1]["total"], 120),
                          "the page shows each band's own row: 6 ft $240 and 3 ft $120 (" + string.Join(" | ", page.Select(x => x.ToString(Newtonsoft.Json.Formatting.None))) + ")");
                    var copy = new SbServices.Plan { Count = (int[])pairPlan.Count.Clone() };
                    copy.Added.AddRange(pairPlan.Added); copy.Said.AddRange(pairPlan.Said);
                    SbServices.SayPrices(pair, copy);
                    Check(copy.Said.Contains("Sunk Band (6.00 linear ft of sunk band): $240.00 (DeepCarve's price).") && copy.Said.Contains("Sunk Band (3.00 linear ft of sunk band): $120.00 (DeepCarve's price)."),
                          "each band's sentence gets its own row's price (" + string.Join(" | ", copy.Said) + ")");
                    // the 3 ft row deleted on the site and Keep picked: the 3 ft sentence goes, the 6 ft one stays
                    SbServices.TakeOff(pair, pairPlan, 0, 1);
                    Check(pairPlan.Added.Count == 1 && pairPlan.Said.Any(s => s.Contains("6.00 linear ft")) && !pairPlan.Said.Any(s => s.Contains("3.00 linear ft")),
                          "taking off the second Sunk Band row takes its own sentence (" + string.Join(" | ", pairPlan.Said) + ")");
                }

                // DeepCarve prices it another way, has no such service, or it is Not sent: no row, said
                var each = Lines(1); var eachPlan = new SbServices.Plan { Count = new int[1] };
                SbBands.Put(each, new[] { "main" }, null, new[] { P("main.front", "a", "main", 36) }, i => Services("per_instance"), i => null, -1, eachPlan, cfg);
                Check(((JArray)each[0]["service"]).Count == 0 && eachPlan.Said.Any(s => s.Contains("not priced by the linear foot")), "a band service not by the linear foot is not sent");
                var none = Lines(1); var nonePlan = new SbServices.Plan { Count = new int[1] };
                SbBands.Put(none, new[] { "main" }, null, new[] { P("main.front", "a", "main", 36) }, i => new JObject { ["entries"] = new JArray() }, i => null, -1, nonePlan, cfg);
                Check(((JArray)none[0]["service"]).Count == 0 && nonePlan.Said.Any(s => s.Contains("DeepCarve has no Sunk Band service yet")), "no Sunk Band on DeepCarve: said");
                var off = cfg.Copy(); off.BandShape = "";
                var offItems = Lines(1); var offPlan = new SbServices.Plan { Count = new int[1] };
                SbBands.Put(offItems, new[] { "main" }, null, new[] { P("main.front", "b", "main", 30, carved: true) }, i => Services(), i => null, -1, offPlan, off);
                Check(((JArray)offItems[0]["service"]).Count == 0 && offPlan.Said.Any(s => s.Contains("Not sent")), "a shape carved band set to Not sent: said, not sent");
                var noList = Lines(1); var noListPlan = new SbServices.Plan { Count = new int[1] };
                SbBands.Put(noList, new[] { "main" }, null, new[] { P("main.front", "a", "main", 36) }, i => null, i => null, -1, noListPlan, cfg);
                Check(noListPlan.NoList.Contains(0) && ((JArray)noList[0]["service"]).Count == 0, "no services list: nothing sent, said");

                // two pieces: each band on its own piece's line
                var two = Lines(2); var twoPlan = new SbServices.Plan { Count = new int[2] };
                SbBands.Put(two, new[] { "main", "base" }, new[] { "Tablet", "Base" }, new[] { P("base.front", "a", "main", 48, part: "base") }, i => Services(), i => null, -1, twoPlan, cfg);
                Check(((JArray)two[0]["service"]).Count == 0 && ((JArray)two[1]["service"]).Count == 1 && twoPlan.Said.Any(s => s.Contains(" on Base")), "a band on the base goes on the base's line");
                Check(SbBands.Any(new[] { P("base.front", "a", "main", 48, part: "base") }, "base", new[] { "main", "base" }) && !SbBands.Any(null, "main", new[] { "main" }), "which pieces have a band");
            });

            Try("the record and the Pricing docker", () =>
            {
                var r = BandRecord.Parse("{\"id\":\"x\",\"height\":2}");
                Check(r != null && !r.ShapeCarved && r.Length == 0, "Shape carved is off by default, no length");
                var carved = new BandRecord { Id = "x", Height = 2, ShapeCarved = true, Length = 37.5 };
                var back = BandRecord.Parse(carved.ToJson());
                Check(back.ShapeCarved && Near(back.Length, 37.5), "Shape carved and the length are kept in the record");
                Check(Near(BandRecord.Parse("{\"id\":\"x\",\"height\":2,\"length\":-3}").Length, 0), "a length below 0 reads as none");
                var fromWindow = BandPreview.RecordFrom(new JObject { ["place"] = "top", ["height"] = 2, ["shapeCarved"] = true });
                Check(fromWindow.ShapeCarved && (bool)BandPreview.SettingsOf(fromWindow)["shapeCarved"], "the window's Shape carved box goes into the record and back");
                Check(!BandPreview.RecordFrom(new JObject { ["place"] = "top", ["height"] = 2 }).ShapeCarved, "a new band is not shape carved");

                var rows = PricingMapDefaults.Services(cfg);
                Check(rows.Any(x => x.Key == "band" && x.BuiltIn == "Sunk Band" && x.Name.Contains("linear feet"))
                      && rows.Any(x => x.Key == "band-shape" && x.BuiltIn == "Sunk Band, Shape Carved" && x.Name.Contains("linear feet")), "the Pricing docker lists the two band services, by the linear foot");
                var map = new PricingMap();
                map.Rows.Add(new PricingMap.Row { Tab = "services", Key = "band", DcName = "Frosted Band" });
                map.Rows.Add(new PricingMap.Row { Tab = "services", Key = "band-shape", NotSent = true });
                var applied = map.Apply(cfg);
                Check(applied.Band == "Frosted Band" && applied.BandShape == "" && cfg.Band == "Sunk Band", "the shop's band matches are used (a copy), Not sent empties the name");
                Check(PricingHost.ShopInfo("band", cfg).Contains("linear foot") && PricingHost.ShopInfo("band-shape", priced(cfg)).Contains("$65"), "the docker says how a band is priced and the shop rate");
            });
            return fails;
        }

        static SbArt.Config priced(SbArt.Config c) { var o = c.Copy(); o.BandShapeRate = 65; return o; }
    }
}
