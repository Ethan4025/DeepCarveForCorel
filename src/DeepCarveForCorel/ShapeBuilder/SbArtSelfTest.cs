using System;
using System.Collections.Generic;
using System.Linq;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Sandblast designs and etchings on the quote (round 11, owner answer 5; SbArt), checked with fake face-page marks and a
    /// fake services list in the shape of DeepCarve's services/for-line-item (names and pricing types as read from the
    /// services price menu on 2026-12-08, scratchpad r11-prices.md; ids and prices made up). No call, no settings, no
    /// CorelDRAW. Run from SbQuoteSelfTest (tools\check-build.ps1).
    /// </summary>
    internal static class SbArtSelfTest
    {
        static SbArt.Mark M(string part, string face, string kind, double w, double h) => new SbArt.Mark { Part = part, Face = face, Kind = kind, W = w, H = h };

        static JObject Services(params (int Id, string Name, string Type)[] rows)
            => new JObject
            {
                ["entries"] = new JArray(rows.Select(r => new JObject
                {
                    ["id"] = r.Id, ["name"] = r.Name, ["pricingType"] = r.Type,
                    ["cells"] = new JArray(new JObject { ["id"] = r.Id + 3000, ["bracketId"] = null, ["price"] = 5 })
                }))
            };

        static JArray Lines(int n)
            => new JArray(Enumerable.Range(1, n).Select(i => new JObject { ["line_item_no"] = i, ["granite_total_price"] = -1, ["finishing"] = new JArray(), ["service"] = new JArray() }));

        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add("sandblast and etching: " + what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add("sandblast and etching: " + what + ": " + ex.GetType().Name + " " + ex.Message); } }
            bool Is(double v, double want) => Math.Abs(v - want) < 1e-9;
            var cfg = new SbArt.Config();
            // owner, 2026-12-09: a corner etching is priced as Custom Corner etching (SbBlast); Corner Artwork gets the count only
            // when Custom Corner etching is set to Not sent (an empty name), as here
            var notSent = new SbArt.Config { CustomCorner = "" };

            Try("defaults and faces", () =>
            {
                Check(cfg.Corner == "Laser Etching - Corner Artwork" && cfg.SceneSmall == "Laser Etching - Full Scene (30\" or Less)" && cfg.SceneLarge == "Laser Etching - Full Scene (32\" or More)"
                      && cfg.Custom == "Laser Etching - Custom Scene", "the etching services are DeepCarve's names from the services price menu");
                Check(SbArt.IsFront("Tablet", "front") && SbArt.IsFront("Tablet", "wingL") && SbArt.IsFront("Slant", "face") && SbArt.IsFront("Bevel", "top") && SbArt.IsFront("Flush", "top"),
                      "the front of a tablet, a slant's face and a flat marker's top are the front");
                Check(!SbArt.IsFront("Tablet", "back") && !SbArt.IsFront("Tablet", "top") && !SbArt.IsFront("Base", "top") && !SbArt.IsFront("Slant", "back") && !SbArt.IsFront("Tablet", ""),
                      "a tablet's back and top, a base's top and an unknown face are not the front");
                // owner, 2026-12-08: the face Shape Builder imported first is the primary face; older pages use the rule above
                Check(SbArt.Front(new SbArt.Mark { Face = "back", Primary = true }, "Tablet") && !SbArt.Front(new SbArt.Mark { Face = "front", Primary = false }, "Tablet")
                      && SbArt.Front(new SbArt.Mark { Face = "front" }, "Tablet") && !SbArt.Front(new SbArt.Mark { Face = "back" }, "Tablet") && !SbArt.Front(null, "Tablet"),
                      "the primary mark decides the front; no mark: the older rule");
                var pr = SbFaces.Primaries(new List<(string, string)> { ("die", "die.front"), ("die", "die.back"), (null, "base.top"), (null, "base.front"), ("cap", "cap.top") }, new HashSet<string> { "cap" });
                Check(pr[0] && !pr[1] && pr[2] && !pr[3] && !pr.ContainsKey(4), "the first face of each new piece is primary; a piece with pages is left as it was");
                Check(SbFaces.PieceOf(null, "main.back") == "main" && SbFaces.PieceOf(" die ", "x.y") == "die" && SbFaces.PieceOf(null, "#3") == "", "the piece of a face");
                // owner, 2026-12-08: page names keep the face readable ("Tablet Front/ 3.09x18.29" was the round 15 name)
                string PN(string label, string name, string part, string pieceName, string piece, double w, double h)
                {
                    var n = SbFaces.PageName(label, name, part, pieceName, piece, w, h);
                    Check(n.Length <= SbFaces.MaxPageName, "page name \"" + n + "\" is too long");
                    return n;
                }
                Check(PN("Tablet, Front/Right End Edge, Polished", "Front/Right End Edge", "", "", "", 3.09, 18.29) == "Front/Right E 3.09x18.29", "a single stone's edge page is named as before");
                Check(PN("Tablet, Tablet, Front/Right End Edge, Polished", "Front/Right End Edge", "Tablet", "Tablet", "main", 3.09, 18.29) == "Front/Right E 3.09x18.29", "the root piece of an assembly gets no piece name");
                Check(PN("Tablet, Tablet, Front, Polished", "Front", "Tablet", "Tablet", "main", 38.52, 23.21) == "Front 38.52x23.21", "the root piece's front is just Front");
                Check(PN("Base, Base, Top, Polished", "Top", "Base", "Base", "p2", 47.88, 13.88) == "Base Top 47.88x13.88", "an added piece says its short name");
                var be = PN("Base, Base, Front/Top Edge, Polished", "Front/Top Edge", "Base", "Base", "p2", 48, 2.06);
                Check(be.StartsWith("Base Front/Top", StringComparison.Ordinal) && be.EndsWith(" 48x2.06", StringComparison.Ordinal), "an added piece's edge keeps its piece and the face (" + be + ")");
                Check(PN("Tablet, Tablet, Left Wing, Front, Polished", "Front", "Tablet, Left Wing", "Tablet", "main", 10, 20) == "Left Wing Front 10x20", "a wing of the root piece keeps the wing's name");
                Check(PN("Tablet, Left Wing, Front, Polished · no engraving", null, null, null, null, 10, 20) == "Left Wing Front 10x20", "an older payload is named from its label");
                Check(PN("Tablet, Front, Polished", "Front", "", "", "", 38.5, 23.21) == "Front 38.5x23.21", "a single stone's front");
                Check(SbArt.FaceOf(JObject.Parse(@"{ ""key"": ""main.back"" }")) == "back" && SbArt.FaceOf(JObject.Parse(@"{ ""key"": ""#3"" }")) == "", "the face is the page key after its dot");
            });

            Try("what a piece needs", () =>
            {
                var marks = new List<SbArt.Mark>
                {
                    // owner, 2026-12-09: sandblast designs are measured by SbBlast (square feet), never a row from here
                    M("main", "front", SbArt.Sandblast, 10, 10),
                    M("main", "back", SbArt.Sandblast, 6, 4),
                    M("main", "front", SbArt.Corner, 4, 4), M("main", "front", SbArt.Corner, 4, 4),
                    M("main", "back", SbArt.Scene, 30, 12),          // small (30 <= 31)
                    M("main", "back", SbArt.Scene, 12, 36),          // large (36 > 31)
                    M("main", "front", SbArt.Custom, 5, 5.5)         // 27.5 sq in
                };
                var dflt = SbArt.Needs(marks, "Tablet", cfg, out _);
                Check(dflt.Count == 3 && !dflt.Any(n => n.Service == cfg.Corner), "owner, 2026-12-09: corner etchings go on Custom Corner etching (SbBlast), no Corner Artwork row (" + dflt.Count + ")");
                var needs = SbArt.Needs(marks, "Tablet", notSent, out var unknown);
                Check(unknown.Count == 0, "every face known");
                Check(needs.Count == 4, "four rows: corner, small scene, large scene, custom (" + needs.Count + ")");
                Check(!needs.Any(n => n.Service == cfg.Sandblast), "no sandblast row from the marks (owner, 2026-12-09: SbBlast)");
                Check(needs.Any(n => n.Service == cfg.Corner && Is(n.Qty, 2)), "two corner etchings: quantity 2");
                Check(needs.Any(n => n.Service == cfg.SceneSmall && Is(n.Qty, 1)) && needs.Any(n => n.Service == cfg.SceneLarge && Is(n.Qty, 1)), "one small and one large premade scene");
                Check(needs.Any(n => n.Service == cfg.Custom && Is(n.Qty, 1) && n.Words == "1 custom etching, 27.5 sq in"), "custom etching: one scene, its 27.5 sq in in the words (round 11 review)");
                var two = SbArt.Needs(new[] { M("main", "front", SbArt.Custom, 10, 12), M("main", "back", SbArt.Custom, 2, 2) }, "Tablet", cfg, out _);
                Check(two.Count == 1 && Is(two[0].Qty, 2) && two[0].Words == "2 custom etchings, 124 sq in", "two custom etchings: quantity 2, never 124 (" + (two.Count > 0 ? two[0].Qty + ", " + two[0].Words : "none") + ")");
                var blastOnly = SbArt.Needs(new[] { M("main", "face", SbArt.Sandblast, 20, 10), M("main", "", SbArt.Sandblast, 2, 2) }, "Slant", cfg, out var unk2);
                Check(blastOnly.Count == 0 && unk2.Count == 0, "sandblast designs only: nothing from here, nothing said (SbBlast measures them)");
                Check(cfg.Sandblast == "Sandblast" && Is(cfg.SandblastRate, 151) && Is(cfg.SandblastMin, 280) && cfg.CustomCorner == "Custom Corner etching" && Is(cfg.CustomCornerPrice, 350),
                      "owner, 2026-12-09: the Sandblast square-foot service, $151, minimum $280; Custom Corner etching $350");
                Check(SbArt.Config.MigratedCorner("Laser Etching - Custom Corner") == "Custom Corner etching" && SbArt.Config.MigratedCorner(" custom corner ") == "Custom Corner etching"
                      && SbArt.Config.MigratedCorner("Shop Etch") == "Shop Etch", "a Custom Corner saved under an old name reads Custom Corner etching (owner, 2026-12-09)");
                Check(SbArt.Config.CustomCornerNames("Custom Corner etching").SequenceEqual(new[] { "Custom Corner etching", "Laser Etching - Custom Corner", "Custom Corner" })
                      && SbArt.Config.CustomCornerNames("Shop Etch").SequenceEqual(new[] { "Shop Etch" }) && !SbArt.Config.CustomCornerNames("").Any(),
                      "Custom Corner etching is also looked for under DeepCarve's old names; a shop's own name only as it is");
                var same = new SbArt.Config { SceneSmall = cfg.Corner, CustomCorner = "" };
                var merged = SbArt.Needs(new[] { M("main", "front", SbArt.Corner, 1, 1), M("main", "front", SbArt.Scene, 10, 10) }, "Tablet", same, out _);
                Check(merged.Count == 1 && Is(merged[0].Qty, 2), "two kinds on the same service add up");
            });

            Try("put on the quote", () =>
            {
                var list = Services((1, "Starburst", "per_piece"), (146, "Laser Etching - Corner Artwork", "per_instance"), (149, "Laser Etching - Full Scene (30\" or Less)", "per_piece"),
                                    (150, "Laser Etching - Full Scene (32\" or More)", "per_piece"), (148, "Laser Etching - Custom Scene", "per_instance"), (97, "Sandblast", "square_foot"));
                var items = Lines(2);
                var ids = new List<string> { "die", "base" };
                var names = new List<string> { "Die", "Base" };
                // a Starburst on the die first (round 8), then the art after it
                var have = new Dictionary<string, HashSet<string>> { ["die"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Starburst" } };
                var plan = SbServices.Put(items, ids, names, have, i => list, i => null, -1);
                var marks = new List<SbArt.Mark>
                {
                    M("die", "front", SbArt.Corner, 4, 4), M("die", "front", SbArt.Corner, 4, 4), M("die", "back", SbArt.Scene, 20, 10),
                    M("die", "back", SbArt.Sandblast, 5, 4), M("base", "front", SbArt.Custom, 3, 3), M("other", "back", SbArt.Corner, 2, 2)
                };
                SbArt.Put(items, ids, names, "Tablet", marks, i => list, i => null, -1, plan, notSent);
                var die = (JArray)items[0]["service"];
                Check(plan.Count[0] == 3 && die.Count == 3, "die: Starburst, corner and scene rows (" + die.Count + ")");
                Check((string)die[0]["service_type_name"] == "Starburst", "the Starburst row stays first");
                Check((string)die[1]["service_type_name"] == "Laser Etching - Corner Artwork" && Is((double)die[1]["quantity"], 2) && Is((double)die[1]["total_price"], -1)
                      && (long)die[1]["fk_service_rate_group_id"] == 146 && (long)die[1]["fk_service_rate_price_id"] == 3146, "corner etching: DeepCarve's ids, quantity 2, total -1");
                Check((string)die[2]["service_type_name"] == "Laser Etching - Full Scene (30\" or Less)" && Is((double)die[2]["quantity"], 1), "a 20 in scene is the small one");
                Check(!plan.Said.Any(s => s.IndexOf("sandblast", StringComparison.OrdinalIgnoreCase) >= 0 && !s.Contains("belongs to no piece")), "no sandblast words from SbArt any more (SbBlast)");
                var bas = (JArray)items[1]["service"];
                Check(plan.Count[1] == 1 && (string)bas[0]["service_type_name"] == "Laser Etching - Custom Scene" && Is((double)bas[0]["quantity"], 1), "base: one custom etching (quantity 1, not its 9 sq in)");
                Check(plan.Said.Any(s => s == "Laser Etching - Custom Scene (1 custom etching, 9 sq in) on Base is on the quote."), "the custom etching's square inches are in the note (" + string.Join(" | ", plan.Said) + ")");
                Check(plan.Said.Any(s => s.Contains("belongs to no piece of this stone")), "a mark on another piece's page is said");
                Check(SbQuote.SafeCheckBody(items), "the body is still a safe price check (every total -1)");
                var sigs = SbServices.Sigs(items, plan);
                Check(((JArray)sigs[0]).Count == 3 && (string)((JArray)sigs[0])[1] == "svc|laser etching - corner artwork|2", "the corner row's signature keeps its quantity");
                var rows = SbServices.Rows(items, plan, false).Select(JObject.FromObject).ToList();
                Check(rows.Any(r => (string)r["service"] == "Laser Etching - Custom Scene" && Is((double)r["quantity"], 1)), "the page gets the custom etching's count as its quantity");
                // DeepCarve's 409 answer: the note gives its price
                die[1]["total_price"] = 600;
                SbServices.SayPrices(items, plan);
                Check(plan.Said.Any(s => s == "Laser Etching - Corner Artwork (2 corner etchings) on Die: $600.00 (DeepCarve's price)."), "the corner etching's price in the note (" + string.Join(" | ", plan.Said) + ")");
                // own rows read back on a revision
                var mine = ((JArray)sigs[0]).Select(x => (string)x).ToList();
                var own = SbServices.OwnRows(mine, die.OfType<JObject>().ToList());
                Check(own.Count == 3, "all three rows are the add-on's own on the next revision");
            });

            Try("refused and unread", () =>
            {
                var items = Lines(1);
                var plan = new SbServices.Plan { Count = new int[1] };
                var sq = new SbArt.Config { Corner = "Sandblast", CustomCorner = "" };   // a square-foot service: never by count
                SbArt.Put(items, new[] { "main" }, new[] { "Tablet" }, "Tablet", new[] { M("main", "front", SbArt.Corner, 2, 2) },
                          i => Services((97, "Sandblast", "square_foot")), i => null, -1, plan, sq);
                Check(plan.Count[0] == 0 && ((JArray)items[0]["service"]).Count == 0 && plan.Said.Any(s => s.Contains("not priced by count")), "a square-foot service is refused");
                var p2 = new SbServices.Plan { Count = new int[1] };
                SbArt.Put(Lines(1), new[] { "main" }, null, "Tablet", new[] { M("main", "front", SbArt.Corner, 2, 2) }, i => null, i => null, -1, p2, notSent);
                Check(p2.NoList.Contains(0) && p2.Said.Any(s => s.Contains("could not be read")), "no services list: nothing sent, said");
                var p3 = new SbServices.Plan { Count = new int[1] };
                SbArt.Put(Lines(1), new[] { "main" }, null, "Tablet", new[] { M("main", "front", SbArt.Sandblast, 20, 20) }, i => { throw new InvalidOperationException("never read"); }, i => null, -1, p3, cfg);
                Check(p3.Said.Count == 0 && p3.NoList.Count == 0, "a sandblast design only: no list read, nothing said here (" + string.Join(" | ", p3.Said) + ")");
                Check(SbArt.Any(new[] { M("x", "back", SbArt.Corner, 1, 1) }, "main", new[] { "main" }) && !SbArt.Any(new[] { M("x", "back", SbArt.Corner, 1, 1) }, "die", new[] { "die", "base" }),
                      "a mark on an unknown page: the only piece's, else none");
                var un = SbArt.Unmarked(new[] { M("die", "front", null, 4, 4), M("die", "back", null, 4, 4) }, new[] { "die", "base" }, new[] { "Die", "Base" });
                Check(un.Count == 1 && un[0].StartsWith("2 etched panels on Die have no kind for the quote"), "unmarked etched panels are said (" + string.Join(" | ", un) + ")");
            });

            Try("round 11 review: counted once, quantities and skipped marks", () =>
            {
                Check(!SbArt.CountsOne(SbArt.Corner, 5) && !SbArt.CountsOne(SbArt.Scene, 2), "five loose shapes marked as one corner etching (or two as a scene): refused, group first");
                Check(SbArt.CountsOne(SbArt.Corner, 1) && SbArt.CountsOne(SbArt.Sandblast, 5) && SbArt.CountsOne(SbArt.Custom, 1) && SbArt.CountsOne(null, 4),
                      "one shape, or sandblast (measured), or taking the mark off: allowed");
                Check(!SbArt.CountsOne(SbArt.Custom, 3), "three loose shapes as one custom etching: refused (counted per shape since the round 11 review)");
                // a quantity changed on the site is not taken for the add-on's own row (asked about), whatever the quantity sent
                JObject Row(string name, double q) => new JObject { ["service_type_name"] = name, ["quantity"] = q, ["is_price_adjustment"] = false };
                var corner = "Laser Etching - Corner Artwork";
                Check(!SbServices.TakeOwn(new List<string> { "svc|laser etching - corner artwork|3" }, Row(corner, 4)), "3 corner etchings sent, 4 on the site: the site's (asked about)");
                Check(SbServices.TakeOwn(new List<string> { "svc|laser etching - corner artwork|3" }, Row(corner, 3)), "3 sent, 3 on the site: the add-on's own");
                Check(!SbServices.TakeOwn(new List<string> { "svc|laser etching - custom scene|24" }, Row("Laser Etching - Custom Scene", 30)), "24 sq in sent, 30 on the site: the site's");
                Check(SbServices.TakeOwn(new List<string> { "svc|starburst|3.47" }, Row("Starburst", 1)), "an old Starburst square-feet signature: still the add-on's by name");
                Check(!SbServices.TakeOwn(new List<string> { "svc|starburst|1" }, Row("Starburst", 2)), "Starburst at quantity 1: round 8 rule kept");
                // Keep: a site row of the same count service is the same only when no larger
                JArray Line(params JObject[] svc) => new JArray(new JObject { ["line_item_no"] = 1, ["finishing"] = new JArray(), ["service"] = new JArray(svc) });
                SbSiteBook.Extra X(JObject r) => new SbSiteBook.Extra { Line = 0, Kind = "service", Row = r, Words = (string)r["service_type_name"] };
                var it1 = Line(Row(corner, 2));
                Check(SbQuote.KeepExtras(it1, new List<SbSiteBook.Extra> { X(Row(corner, 1)) }, out _, out var s1, out _, out _, out var l1) && s1 == 1 && l1 == 0
                      && ((JArray)it1[0]["service"]).Count == 1, "Keep: 1 corner etching on the site, 2 sent: the same, left off");
                var it2 = Line(Row(corner, 2));
                Check(SbQuote.KeepExtras(it2, new List<SbSiteBook.Extra> { X(Row(corner, 3)) }, out _, out var s2, out _, out _, out var l2) && s2 == 0 && l2 == 1
                      && ((JArray)it2[0]["service"]).Count == 2 && Is((double)it2[0]["service"][1]["total_price"], -1), "Keep: 3 on the site, 2 sent: kept as its own row and said");
                var it3 = Line(Row("Starburst", 1));
                Check(SbQuote.KeepExtras(it3, new List<SbSiteBook.Extra> { X(Row("Starburst", 2)) }, out _, out var s3, out _, out _, out var l3) && s3 == 1 && l3 == 0,
                      "Keep: a Starburst on the site is the same service whatever its number (round 6 rule kept)");
                // inside a PowerClip or hidden: said, never sent
                var skipped = new List<SbArt.Mark> { new SbArt.Mark { Part = "die", Face = "front", Kind = SbArt.Corner, Why = "clip" },
                                                     new SbArt.Mark { Part = "die", Face = "back", Kind = null, Why = "clip" },
                                                     new SbArt.Mark { Part = "base", Face = "front", Kind = SbArt.Custom, Why = "hidden" } };
                var sk = SbArt.Skipped(skipped, new[] { "die", "base" }, new[] { "Die", "Base" });
                Check(sk.Count == 2 && sk.Any(s => s.StartsWith("2 sandblast designs or etchings on Die are inside a PowerClip")) && sk.Any(s => s.StartsWith("A sandblast design or etching on Base is hidden")),
                      "marks inside a PowerClip and hidden marks are said (" + string.Join(" | ", sk) + ")");
                Check(SbArt.Unmarked(new[] { M("main", "front", null, 1, 1) }, new[] { "main" }, null)[0].Contains("Mark for the quote (Panels > Special panels)"), "the note names the full menu path");
            });

            Try("Etched and Sandblast Design finishing", () =>
            {
                var rates = JObject.Parse(@"{ ""entries"": [
                    { ""id"": 364, ""name"": ""Etched"", ""finishTypes"": [ { ""id"": 7, ""name"": ""Polish"" } ],
                      ""rates"": [ { ""id"": 360, ""pricingType"": ""per_instance"", ""itemType"": { ""id"": 13 }, ""cells"": [ { ""id"": 17093, ""bracketId"": null, ""finishTypeId"": 7, ""price"": 0 } ] } ] } ] }");
                var marks = new[] { M("main", "front", SbArt.Corner, 4, 4), M("main", "front", SbArt.Sandblast, 4, 4) };
                var wants = SbArt.MarkerWants(marks, "main", new[] { "main" }, rates, cfg);
                Check(wants.Count == 1 && wants[0].Groups[0] == "Etched" && wants[0].Finish == "Polish", "Etched only: this list has no Sandblast Design (as on beta)");
                var b = SbFinishing.Build(wants, rates, "13", null, -1);
                Check(b.Entries.Count == 1 && (string)b.Entries[0]["group_name"] == "Etched" && (string)b.Entries[0]["type_name"] == "Polish" && (int)b.Entries[0]["quantity"] == 1 && Is((double)b.Entries[0]["total_price"], -1),
                      "the Etched entry: Polish, quantity 1, total -1");
                Check(SbArt.MarkerWants(marks, "main", new[] { "main" }, rates, new SbArt.Config { Markers = false }).Count == 0, "switched off in Settings: none");
                Check(SbArt.MarkerWants(new[] { M("main", "front", SbArt.Sandblast, 4, 4) }, "main", new[] { "main" }, rates, cfg).Count == 0, "sandblast only, no Sandblast Design on the list: none");
                Check(SbArt.IsMarkerKey(SbArt.EtchedKey) && SbArt.IsMarkerKey(SbArt.SandblastKeyMark) && !SbArt.IsMarkerKey("main.front"), "marker keys are told apart");
            });
            // review, owner 2026-12-08: a face page resized with its design unchanged gives a new mark (the builder's 3D view
            // makes new pictures instead of keeping ones that no longer fit the face)
            Try("builder 3D face marks carry the face size", () =>
            {
                Check(SbHost.FaceSized("m1", 18.25, 30) != SbHost.FaceSized("m1", 18.25, 32) && SbHost.FaceSized("m1", 18.25, 30) == SbHost.FaceSized("m1", 18.25, 30),
                      "a resized face changes the mark; the same size keeps it");
            });
            return fails;
        }
    }
}
