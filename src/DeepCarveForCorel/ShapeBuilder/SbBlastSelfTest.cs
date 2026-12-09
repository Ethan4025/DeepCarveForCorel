using System;
using System.Collections.Generic;
using System.Linq;
using DeepCarve.Corel.Pricing;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Sandblast by the square foot and the Custom Corner etching on the quote (owner, 2026-12-09; SbBlast), checked with fake
    /// face-page items and a fake services list in the shape of DeepCarve's services/for-line-item (names and pricing types
    /// as on the services price menu: "Sandblast" square foot, "Laser Etching - Custom Corner" per instance, the old name the
    /// add-on's "Custom Corner etching" still finds, owner 2026-12-09; ids and prices made up). No call, no settings, no CorelDRAW, nothing sent to DeepCarve. Run from SbQuoteSelfTest.
    /// </summary>
    internal static class SbBlastSelfTest
    {
        static SbBlast.Item I(string part, string face, string kind, double x, double y, double w, double h)
            => new SbBlast.Item { Part = part, Face = face, Kind = kind, X = x, Y = y, W = w, H = h };

        static SbArt.Mark M(string part, string face, string kind) => new SbArt.Mark { Part = part, Face = face, Kind = kind, W = 4, H = 4 };

        static JObject Services(string sandblastType = "square_foot", string cornerType = "per_instance")
            => new JObject
            {
                ["entries"] = new JArray(
                    new JObject { ["id"] = 97, ["name"] = "Sandblast", ["pricingType"] = sandblastType, ["cells"] = new JArray(new JObject { ["id"] = 3097, ["bracketId"] = null, ["price"] = 0 }) },
                    new JObject { ["id"] = 147, ["name"] = "Laser Etching - Custom Corner", ["pricingType"] = cornerType, ["cells"] = new JArray(new JObject { ["id"] = 3147, ["bracketId"] = null, ["price"] = 0 }) },
                    new JObject { ["id"] = 146, ["name"] = "Laser Etching - Corner Artwork", ["pricingType"] = "per_instance", ["cells"] = new JArray(new JObject { ["id"] = 3146, ["bracketId"] = null, ["price"] = 300 }) })
            };

        static JArray Lines(int n)
            => new JArray(Enumerable.Range(1, n).Select(i => new JObject { ["line_item_no"] = i, ["granite_total_price"] = -1, ["finishing"] = new JArray(), ["service"] = new JArray() }));

        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add("sandblast by the square foot: " + what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add("sandblast by the square foot: " + what + ": " + ex.GetType().Name + " " + ex.Message); } }
            bool Is(double v, double want) => Math.Abs(v - want) < 1e-9;
            var cfg = new SbArt.Config();
            Func<int, JToken> never = i => { throw new InvalidOperationException("the services list is not read for this"); };

            Try("measuring", () =>
            {
                var fam = SbBlast.Measure(new[] { I("main", "front", SbBlast.Family, 0, 20, 30, 4) });
                Check(fam.FamilyOnly && fam.Letters == 1 && Is(fam.SqIn, 120), "the family name alone is family only");
                // a family panel holding only the family name is still the family name
                var famPanel = SbBlast.Measure(new[] { I("main", "front", SbBlast.Panel, 0, 18, 34, 8), I("main", "front", SbBlast.Family, 2, 20, 30, 4) });
                Check(famPanel.FamilyOnly && famPanel.Panels == 1 && famPanel.Letters == 0 && Is(famPanel.SqIn, 272), "a panel holding only the family name: family only, its area the panel's (" + famPanel.SqIn + ")");
                var withNames = SbBlast.Measure(new[] { I("main", "front", SbBlast.Family, 0, 20, 30, 4), I("main", "front", SbBlast.Lettering, 5, 5, 20, 3) });
                Check(!withNames.FamilyOnly && withNames.Letters == 2 && Is(withNames.SqIn, 180), "a family name and names: not family only, 180 sq in");
                // a panel holding names: the names are not counted again; a larger panel covers a smaller one on the same face
                var panel = SbBlast.Measure(new[] { I("main", "front", SbBlast.Panel, 0, 0, 36, 18), I("main", "front", SbBlast.Panel, 2, 2, 10, 5), I("main", "front", SbBlast.Lettering, 4, 4, 20, 3),
                                                   I("main", "back", SbBlast.Lettering, 4, 4, 20, 3) });
                Check(panel.Panels == 1 && panel.Letters == 1 && Is(panel.SqIn, 648 + 60), "lettering inside a panel and a panel inside a panel count once; the back's lettering counts (" + panel.SqIn + ")");
                Check(!SbBlast.Measure(new SbBlast.Item[0]).Any && !SbBlast.Measure(null).FamilyOnly, "nothing: nothing to measure");
                Check(Is(SbBlast.Measure(new[] { I("main", "front", SbBlast.Design, 0, 0, 12, 12) }).SqFt, 1), "144 sq in is 1 sq ft");
            });

            Try("the shop's price lines", () =>
            {
                Check(SbBlast.PriceLine(1.5, cfg) == "Sandblast: 1.50 sq ft x $151 = $280.00 (minimum $280)", "under the minimum: $280 (" + SbBlast.PriceLine(1.5, cfg) + ")");
                Check(SbBlast.PriceLine(5.5, cfg) == "Sandblast: 5.50 sq ft x $151 = $830.50 (minimum $280)", "over the minimum: 5.50 x 151 (" + SbBlast.PriceLine(5.5, cfg) + ")");
                Check(Is(SbBlast.ShopPrice(1.85, cfg), 280) && Is(SbBlast.ShopPrice(1.86, cfg), 280.86), "the minimum is $280 up to 1.85 sq ft");
                Check(SbBlast.CornerLine(cfg) == "Custom Corner etching: $350", "the Custom Corner etching line (owner, 2026-12-09: the name)");
                var shop = new SbArt.Config { SandblastRate = 160, SandblastMin = 300, CustomCornerPrice = 375.5 };
                Check(SbBlast.PriceLine(1, shop) == "Sandblast: 1.00 sq ft x $160 = $300.00 (minimum $300)" && SbBlast.CornerLine(shop) == "Custom Corner etching: $375.5",
                      "the numbers come from the settings (one place)");
            });

            Try("a family-name-only piece", () =>
            {
                var items = Lines(1);
                var plan = new SbServices.Plan { Count = new int[1] };
                var blast = new[] { I("main", "front", SbBlast.Family, 0, 20, 30, 4) };
                Check(!SbBlast.WantsList(blast, null, null, "main", new[] { "main" }), "no services list wanted");
                SbBlast.Put(items, new[] { "main" }, null, blast, null, null, never, i => null, -1, plan, cfg);
                Check(((JArray)items[0]["service"]).Count == 0 && plan.Count[0] == 0 && plan.Added.Count == 0, "no Sandblast row: the family name's price, as today");
                Check(plan.Shop.Count == 1 && plan.Shop[0].Text.StartsWith("Sandblast: family name only", StringComparison.Ordinal), "the note says family name only");
            });

            Try("a design under the minimum", () =>
            {
                var items = Lines(1);
                var plan = new SbServices.Plan { Count = new int[1] };
                // 120 (family) + 60 (names) + 36 (design) = 216 sq in = 1.50 sq ft
                var blast = new[] { I("main", "front", SbBlast.Family, 0, 20, 30, 4), I("main", "front", SbBlast.Lettering, 5, 5, 20, 3), I("main", "front", SbBlast.Design, 30, 0, 6, 6) };
                Check(SbBlast.WantsList(blast, null, null, "main", new[] { "main" }), "the services list is wanted");
                SbBlast.Put(items, new[] { "main" }, null, blast, null, null, i => Services(), i => null, -1, plan, cfg);
                var rows = (JArray)items[0]["service"];
                Check(rows.Count == 1 && (string)rows[0]["service_type_name"] == "Sandblast" && Is((double)rows[0]["quantity"], 1.5) && Is((double)rows[0]["total_price"], -1)
                      && (long)rows[0]["fk_service_rate_group_id"] == 97 && (long)rows[0]["fk_service_rate_price_id"] == 3097, "Sandblast at 1.50 sq ft, total -1 (DeepCarve prices it)");
                Check(plan.Shop.Any(s => s.Text == "Sandblast: 1.50 sq ft x $151 = $280.00 (minimum $280)"), "the note line with the minimum (" + string.Join(" | ", plan.Shop.Select(s => s.Text)) + ")");
                Check(plan.Shop.Any(s => s.Text.StartsWith("Sandblast measured: 2 lettering, 1 design; 216 sq in", StringComparison.Ordinal)), "what was measured is in the note");
                Check(plan.Said.Contains("Sandblast (1.50 sq ft of sandblast) is on the quote."), "said on the page (" + string.Join(" | ", plan.Said) + ")");
                Check(SbQuote.SafeCheckBody(items), "still a safe price check (every total -1)");
                Check((string)((JArray)SbServices.Sigs(items, plan)[0])[0] == "svc|sandblast|1.5", "its signature keeps the square feet");
                // DeepCarve's 409 answer: its own price wins (even $0 until the owner sets the rate there)
                rows[0]["total_price"] = 0;
                SbServices.SayPrices(items, plan);
                Check(plan.Said.Contains("Sandblast (1.50 sq ft of sandblast): $0.00 (DeepCarve's price)."), "DeepCarve's price is said, never changed");
            });

            Try("designs over the minimum, two pieces, and an etched piece", () =>
            {
                var items = Lines(2);
                var ids = new[] { "die", "base" };
                var names = new[] { "Die", "Base" };
                // Starburst first (round 8), then the etchings (SbArt), then these
                var have = new Dictionary<string, HashSet<string>> { ["die"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Starburst" } };
                var list = Services();
                ((JArray)list["entries"]).Add(new JObject { ["id"] = 1, ["name"] = "Starburst", ["pricingType"] = "per_piece", ["cells"] = new JArray(new JObject { ["id"] = 3001, ["bracketId"] = null, ["price"] = 350 }) });
                var plan = SbServices.Put(items, ids, names, have, i => list, i => null, -1);
                // two corner etchings and a custom etching (Custom Scene is not on this fake list: said, not sent)
                var art = new[] { M("die", "front", SbArt.Corner), M("die", "back", SbArt.Corner), M("die", "back", SbArt.Custom) };
                SbArt.Put(items, ids, names, "Tablet", art, i => list, i => null, -1, plan, cfg);
                // die: a panel 36 x 18 holding names (648), a design on the back 12 x 12 (144): 792 sq in = 5.50 sq ft
                var blast = new[] { I("die", "front", SbBlast.Panel, 0, 0, 36, 18), I("die", "front", SbBlast.Lettering, 4, 4, 20, 3), I("die", "back", SbBlast.Design, 0, 0, 12, 12),
                                    I("base", "front", SbBlast.Family, 0, 0, 40, 5) };
                var unmarked = new[] { new SbArt.Mark { Part = "base", Face = "top", W = 8, H = 10 } };   // an etched portrait panel
                SbBlast.Put(items, ids, names, blast, art, unmarked, i => list, i => null, -1, plan, cfg);
                var die = (JArray)items[0]["service"];
                // owner, 2026-12-09: the corner etchings are on Custom Corner etching (found here under DeepCarve's old name), not Corner Artwork
                Check(die.Count == 3 && (string)die[0]["service_type_name"] == "Starburst"
                      && (string)die[1]["service_type_name"] == "Sandblast" && Is((double)die[1]["quantity"], 5.5)
                      && (string)die[2]["service_type_name"] == "Laser Etching - Custom Corner" && Is((double)die[2]["quantity"], 1)
                      && !die.Any(r => (string)r["service_type_name"] == "Laser Etching - Corner Artwork"), "die: Starburst, Sandblast 5.50 sq ft, Custom Corner etching once, no Corner Artwork (" + die.Count + ")");
                Check(plan.Shop.Any(s => s.Line == 0 && s.Text == "Sandblast: 5.50 sq ft x $151 = $830.50 (minimum $280)"), "the die's note line over the minimum");
                Check(plan.Shop.Count(s => s.Line == 0 && s.Text == "Custom Corner etching: $350") == 1, "one Custom Corner etching line for the die (three etchings)");
                var bas = (JArray)items[1]["service"];
                Check(bas.Count == 1 && (string)bas[0]["service_type_name"] == "Laser Etching - Custom Corner", "base: family name only (no Sandblast), its etched panel gets the Custom Corner etching");
                Check(plan.Shop.Any(s => s.Line == 1 && s.Text.StartsWith("Sandblast: family name only", StringComparison.Ordinal)) && plan.Shop.Any(s => s.Line == 1 && s.Text == "Custom Corner etching: $350"),
                      "the base's note lines");
                Check(plan.Said.Contains("Custom Corner etching (etching in the design, 2 corner etchings) on Die is on the quote."), "the die's words keep the number of corner etchings");
                Check(plan.Said.Contains("Sandblast on Die: 5.50 sq ft x $151 = $830.50 (minimum $280).") && plan.Said.Contains("Custom Corner etching on Base: $350.")
                      && plan.Said.Contains("Custom Corner etching (etching in the design) on Base is on the quote."), "the page names the piece and says Custom Corner etching (" + string.Join(" | ", plan.Said) + ")");
                // the quote note: under each piece, and the shop's sentences not repeated below
                var args = new JObject { ["parts"] = new JArray(new JObject { ["name"] = "Die" }, new JObject { ["name"] = "Base" }) };
                var note = QuoteNote.Build(new QuoteNote.Inputs { Args = args, Items = items, Svc = plan });
                int p1 = note.IndexOf("Piece 1: Die", StringComparison.Ordinal), p2 = note.IndexOf("Piece 2: Base", StringComparison.Ordinal);
                int line = note.IndexOf("  Sandblast: 5.50 sq ft x $151 = $830.50 (minimum $280)", StringComparison.Ordinal);
                Check(p1 >= 0 && p2 > p1 && line > p1 && line < p2, "the quote note has the sandblast line under the die");
                Check(note.IndexOf("  Custom Corner etching: $350", p2, StringComparison.Ordinal) > p2, "the quote note has the Custom Corner etching line under the base");
                Check(note.Split('\n').Count(l => l.Contains("family name only") && !l.StartsWith("{", StringComparison.Ordinal)) == 1, "the family name line is in the note's words once (the package line aside)");
                Check(note.Contains("\"shop\":["), "the package carries the shop lines");
            });

            Try("refused, not sent and unread", () =>
            {
                var blast = new[] { I("main", "front", SbBlast.Design, 0, 0, 12, 24) };
                var p1 = new SbServices.Plan { Count = new int[1] };
                var i1 = Lines(1);
                SbBlast.Put(i1, new[] { "main" }, null, blast, null, null, i => Services("per_piece"), i => null, -1, p1, cfg);
                Check(((JArray)i1[0]["service"]).Count == 0 && p1.Said.Any(s => s.Contains("not priced by the square foot")) && p1.Shop.Any(s => s.Text.StartsWith("Sandblast: 2.00 sq ft", StringComparison.Ordinal)),
                      "a Sandblast service not by the square foot: not sent, said, the note line kept");
                var p2 = new SbServices.Plan { Count = new int[1] };
                SbBlast.Put(Lines(1), new[] { "main" }, null, blast, new[] { M("main", "front", SbArt.Custom) }, null, i => null, i => null, -1, p2, cfg);
                Check(p2.NoList.Contains(0) && p2.Said.Count(s => s.Contains("could not be read")) == 2, "no services list: neither row sent, both said");
                var p3 = new SbServices.Plan { Count = new int[1] };
                var off = cfg.Copy(); off.Sandblast = "";
                SbBlast.Put(Lines(1), new[] { "main" }, null, blast, null, null, never, i => null, -1, p3, off);
                Check(p3.Said.Any(s => s.Contains("set to Not sent in the Pricing docker")) && p3.Shop.Any(s => s.Text.StartsWith("Sandblast: 2.00 sq ft x $151", StringComparison.Ordinal)), "Not sent in the Pricing docker: said, the list never read");
                var p4 = new SbServices.Plan { Count = new int[1] };
                SbBlast.Put(Lines(1), new[] { "main" }, null, null, new[] { M("main", "front", SbArt.Scene) }, null, i => Services(cornerType: "square_foot"), i => null, -1, p4, cfg);
                Check(p4.Said.Any(s => s.Contains("not priced by count")) && p4.Added.Count == 0, "a Custom Corner not by count: refused");
                // review: a corner etching refused on Custom Corner etching still goes on Corner Artwork, with its count
                var p4b = new SbServices.Plan { Count = new int[1] };
                var i4b = Lines(1);
                SbBlast.Put(i4b, new[] { "main" }, null, null, new[] { M("main", "front", SbArt.Corner), M("main", "back", SbArt.Corner) }, null, i => Services(cornerType: "square_foot"), i => null, -1, p4b, cfg);
                var r4b = (JArray)i4b[0]["service"];
                Check(r4b.Count == 1 && (string)r4b[0]["service_type_name"] == "Laser Etching - Corner Artwork" && Is((double)r4b[0]["quantity"], 2)
                      && p4b.Said.Any(s => s.Contains("not priced by count")) && p4b.Said.Contains("So the 2 corner etchings go on Laser Etching - Corner Artwork instead."),
                      "Custom Corner refused: the 2 corner etchings go on Corner Artwork (" + string.Join(" | ", p4b.Said) + ")");
                var p4c = new SbServices.Plan { Count = new int[1] };
                var i4c = Lines(1);
                var noCustom = Services(); ((JArray)noCustom["entries"]).RemoveAt(1);
                SbBlast.Put(i4c, new[] { "main" }, null, null, new[] { M("main", "front", SbArt.Corner) }, null, i => noCustom, i => null, -1, p4c, cfg);
                var r4c = (JArray)i4c[0]["service"];
                Check(r4c.Count == 1 && (string)r4c[0]["service_type_name"] == "Laser Etching - Corner Artwork" && Is((double)r4c[0]["quantity"], 1)
                      && p4c.Said.Contains("Laser Etching - Corner Artwork (1 corner etching) is on the quote."), "no Custom Corner on DeepCarve: the corner etching goes on Corner Artwork");
                var p4d = new SbServices.Plan { Count = new int[1] };
                var i4d = Lines(1);
                SbBlast.Put(i4d, new[] { "main" }, null, null, new[] { M("main", "front", SbArt.Scene) }, null, i => noCustom, i => null, -1, p4d, cfg);
                Check(((JArray)i4d[0]["service"]).Count == 0 && !p4d.Said.Any(s => s.Contains("instead")), "no Custom Corner and no corner etching: nothing on Corner Artwork");
                var p5 = new SbServices.Plan { Count = new int[2] };
                SbBlast.Put(Lines(2), new[] { "die", "base" }, null, new[] { I("other", "front", SbBlast.Lettering, 0, 0, 10, 2) }, null, null, never, i => null, -1, p5, cfg);
                Check(p5.Said.Any(s => s.Contains("belongs to no piece")) && p5.Shop.Count == 0, "lettering on a page of no piece: said, not measured");
                Check(!SbBlast.Etched(new[] { M("main", "front", SbArt.Sandblast) }, null, "main", new[] { "main" }), "a sandblast design is not an etching");
            });

            Try("review: a typed family name, a family panel, an etching in a panel", () =>
            {
                // a family name typed with no tag: guessed (here by a fake guess) and then family only
                var typed = I("main", "front", SbBlast.Lettering, 0, 20, 30, 4); typed.Untagged = true;
                var tagged = I("main", "back", SbBlast.Lettering, 0, 0, 20, 3);
                var asked = new List<int>();
                SbBlast.Relabel(new[] { typed, tagged }, g => { asked.Add(g.Count); return new HashSet<SbBlast.Item>(g); });
                Check(typed.Kind == SbBlast.Family && tagged.Kind == SbBlast.Lettering && asked.Count == 1 && asked[0] == 1,
                      "an untagged text guessed as the family name becomes it; a tagged one keeps its tag; only pages with untagged text are guessed");
                Check(SbBlast.Measure(new[] { typed }).FamilyOnly, "the typed family name alone is family only (no Sandblast row)");
                var names = I("main", "front", SbBlast.Lettering, 0, 5, 20, 3); names.Untagged = true;
                var fam = I("main", "front", SbBlast.Lettering, 0, 20, 30, 4); fam.Untagged = true;
                SbBlast.Relabel(new[] { names, fam }, g => new HashSet<SbBlast.Item> { fam });
                Check(fam.Kind == SbBlast.Family && names.Kind == SbBlast.Lettering && !SbBlast.Measure(new[] { names, fam }).FamilyOnly, "a family name over names: not family only");
                // a family panel (PanelUnit kind "family") holding untagged lettering: the family name
                var fp = I("main", "front", SbBlast.Panel, 0, 18, 34, 8); fp.FamilyPanel = true;
                var inFp = I("main", "front", SbBlast.Lettering, 2, 20, 30, 4); inFp.Untagged = true;
                Check(SbBlast.Measure(new[] { fp, inFp }).FamilyOnly, "a family panel is the family name");
                Check(!SbBlast.Measure(new[] { fp, I("main", "front", SbBlast.Design, 4, 19, 4, 4) }).FamilyOnly, "a family panel with a design in it is more than the family name");
                // an etching inside a frost panel: its box is taken out of the panel's area
                var cut = SbBlast.Measure(new[] { I("main", "front", SbBlast.Panel, 0, 0, 36, 18), I("main", "front", SbBlast.Etch, 2, 2, 8, 10), I("main", "back", SbBlast.Etch, 2, 2, 8, 10) });
                Check(Is(cut.SqIn, 568) && Is(cut.EtchSqIn, 80) && cut.Panels == 1, "a panel 648 sq in less an 80 sq in etching inside it (" + cut.SqIn + ")");
                Check(SbBlast.MeasuredLine(cut).Contains("80 sq in of etching inside panels left out"), "the note says the etching was left out");
                Check(!SbBlast.Measure(new[] { I("main", "front", SbBlast.Etch, 0, 0, 8, 10) }).Any, "an etching alone is not sandblast");
            });

            Try("owner, 2026-12-09: Custom Corner etching replaces Corner Artwork for a corner etching", () =>
            {
                var plan = new SbServices.Plan { Count = new int[1] };
                var items = Lines(1);
                var art = new[] { M("main", "front", SbArt.Corner), M("main", "back", SbArt.Corner) };
                SbArt.Put(items, new[] { "main" }, null, "Tablet", art, i => Services(), i => null, -1, plan, cfg);
                SbBlast.Put(items, new[] { "main" }, null, null, art, null, i => Services(), i => null, -1, plan, cfg);
                var rows = (JArray)items[0]["service"];
                Check(rows.Count == 1 && (string)rows[0]["service_type_name"] == "Laser Etching - Custom Corner" && Is((double)rows[0]["quantity"], 1)
                      && plan.Shop.Count == 1 && plan.Shop[0].Text == "Custom Corner etching: $350",
                      "two corner etchings: Custom Corner etching once (DeepCarve's old name found), no Corner Artwork (" + rows.Count + ")");
                Check(SbBlast.GetsCustomCorner(art, null, "main", new[] { "main" }, cfg, out var only) && !only, "a corner etching gets the Custom Corner etching");
                Check(SbBlast.GetsCustomCorner(new[] { M("main", "front", SbArt.Scene) }, null, "main", new[] { "main" }, cfg, out _), "a premade scene gets the Custom Corner etching");
                // DeepCarve's service already renamed, or named only "Custom Corner": found by the add-on's name, or the old one
                JObject One(string name) => new JObject { ["entries"] = new JArray(new JObject { ["id"] = 147, ["name"] = name, ["pricingType"] = "per_instance", ["cells"] = new JArray(new JObject { ["id"] = 3147, ["bracketId"] = null, ["price"] = 350 }) }) };
                foreach (var dc in new[] { "Custom Corner etching", "Custom Corner" })
                {
                    var pn = new SbServices.Plan { Count = new int[1] };
                    var it = Lines(1);
                    SbBlast.Put(it, new[] { "main" }, null, null, art, null, i => One(dc), i => null, -1, pn, cfg);
                    Check(((JArray)it[0]["service"]).Count == 1 && (string)it[0]["service"][0]["service_type_name"] == dc, "DeepCarve's service called " + dc + " is found");
                }
                // Custom Corner etching set to Not sent in the Pricing docker: the corner etchings go on Corner Artwork, and it is said
                var off = cfg.Copy(); off.CustomCorner = "";
                var p2 = new SbServices.Plan { Count = new int[1] };
                var i2 = Lines(1);
                SbArt.Put(i2, new[] { "main" }, null, "Tablet", art, i => Services(), i => null, -1, p2, off);
                SbBlast.Put(i2, new[] { "main" }, null, null, art, null, i => Services(), i => null, -1, p2, off);
                var r2 = (JArray)i2[0]["service"];
                Check(r2.Count == 1 && (string)r2[0]["service_type_name"] == "Laser Etching - Corner Artwork" && Is((double)r2[0]["quantity"], 2) && p2.Shop.Count == 0,
                      "Custom Corner etching Not sent: Corner Artwork x 2 (" + r2.Count + ")");
                Check(p2.Said.Contains("Custom Corner etching is set to Not sent in the Pricing docker, so the corner etching is on Laser Etching - Corner Artwork."), "and it is said (" + string.Join(" | ", p2.Said) + ")");
            });

            Try("review: round 11's sandblast settings", () =>
            {
                Check(SbArt.Config.Migrated("Sandblast - Additional Face") == "Sandblast" && SbArt.Config.Migrated(" sandblast - additional face ") == "Sandblast"
                      && SbArt.Config.Migrated("Sandblast Deep") == "Sandblast Deep", "the placeholder service in Settings becomes Sandblast; a shop's own name stays");
                Check(PricingMap.OldSandblast(new PricingMap.Row { Tab = "services", Key = "sandblast", Name = "Sandblast design on other faces", NotSent = true })
                      && PricingMap.OldSandblast(new PricingMap.Row { Tab = "services", Key = "sandblast", Name = "Sandblast (square feet)", DcName = "Sandblast - Additional Face" })
                      && !PricingMap.OldSandblast(new PricingMap.Row { Tab = "services", Key = "sandblast", Name = "Sandblast (square feet)", NotSent = true })
                      && !PricingMap.OldSandblast(new PricingMap.Row { Tab = "services", Key = "starburst", Name = "Sandblast design on other faces", DcName = "Starburst" }),
                      "round 11's sandblast match (its label or the placeholder) is left out; a new one stays");
            });

            Try("the Pricing docker and the shop's matches", () =>
            {
                var svc = PricingMapDefaults.Services(cfg);
                Check(svc.Any(s => s.Key == "sandblast" && s.BuiltIn == "Sandblast") && svc.Any(s => s.Key == "etch-custom-corner" && s.BuiltIn == "Custom Corner etching"), "the Services tab has Sandblast and the Custom Corner etching");
                var info = PricingHost.ShopInfo("sandblast", cfg);
                Check(info != null && info.Contains("$151 a square foot, minimum $280") && info.Contains("read only"), "the sandblast row shows the shop's rate, read only (" + info + ")");
                Check((PricingHost.ShopInfo("etch-custom-corner", cfg) ?? "").Contains("$350") && PricingHost.ShopInfo("starburst", cfg) == null, "the Custom Corner row shows $350; others nothing");
                var map = new PricingMap();
                map.Set(new PricingMap.Row { Tab = "services", Key = "sandblast", NotSent = true });
                map.Set(new PricingMap.Row { Tab = "services", Key = "etch-custom-corner", Name = "x", DcName = "Laser Etching - Custom Scene" });
                var applied = map.Apply(cfg);
                Check(applied.Sandblast == "" && applied.CustomCorner == "Laser Etching - Custom Scene" && Is(applied.SandblastRate, 151) && Is(applied.CustomCornerPrice, 350) && cfg.Sandblast == "Sandblast",
                      "the shop's matches are put in a copy; the prices stay");
            });
            return fails;
        }
    }
}
