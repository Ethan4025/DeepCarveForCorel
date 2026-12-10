using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Pricing;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Pricing docker's code checked without CorelDRAW and without DeepCarve (tools\check-build.ps1 runs it:
    /// 'PricingSelfTest' is in its list; docs\Pricing-Docker-Plan.md E5): the weekly copy (a fake client serving
    /// PricingFixtures, in a temporary folder, never the real one), the shop's table (PricingMap, a temporary file), the
    /// finishing lookup fix of 2026-12-09 (E3.2) and the quote's details note (a fake poster: never DeepCarve).
    /// </summary>
    internal static class PricingSelfTest
    {
        const string Api = "https://api.example.test/v1";

        /// <summary>Serves the fixtures by path; counts the calls; can answer one status for every path.</summary>
        sealed class Fake : PricingSync.Client
        {
            public List<string> Asked = new List<string>();
            public int? Always;
            /// <summary>Adds a "Flat Top" finishing group (a copy of the Face group) to every finish-rates answer.</summary>
            public bool FlatTop;
            public override Task<PricingSync.Answer> GetAsync(string path, CancellationToken ct)
            {
                Asked.Add(path);
                if (Always != null) return Task.FromResult(new PricingSync.Answer { Status = Always.Value, Body = "{}" });
                string body = null;
                if (path == "/api/item-types") body = PricingFixtures.ItemTypes;
                else if (path.StartsWith("/api/pricing/price-matrix", StringComparison.Ordinal)) body = PricingFixtures.PriceMatrix;
                else if (path == "/api/pricing/stones/for-line-item")
                {
                    // a person's details in an answer are never written to disk (scrubbed at any depth)
                    var o = JObject.Parse(PricingFixtures.Stones);
                    o["email"] = "someone@example.test";
                    ((JObject)o["entries"][0])["created_by"] = "someone";
                    ((JObject)o["entries"][0])["meta"] = new JObject { ["Phone"] = "PHONE-555-0199", ["kept"] = 1 };
                    body = o.ToString();
                }
                else if (path.StartsWith("/api/pricing/finish-rates/for-line-item", StringComparison.Ordinal))
                {
                    body = PricingFixtures.FinishRates;
                    if (FlatTop)
                    {
                        var o = JObject.Parse(body);
                        var flat = (JObject)((JArray)o["entries"]).OfType<JObject>().First(e => (string)e["name"] == "Face").DeepClone();
                        flat["id"] = 599; flat["name"] = "Flat Top";
                        ((JArray)o["entries"]).Add(flat);
                        body = o.ToString();
                    }
                }
                else if (path.StartsWith("/api/pricing/services/for-line-item", StringComparison.Ordinal)) body = PricingFixtures.Services;
                else if (path.StartsWith("/api/pricing/adjustment-types", StringComparison.Ordinal)) body = PricingFixtures.AdjustmentTypes;
                return Task.FromResult(body == null ? new PricingSync.Answer { Status = 404, Body = "{}" } : new PricingSync.Answer { Status = 200, Body = body });
            }
        }

        /// <summary>Answers 200 with no item types (review, 2026-12-09: a shape that cannot be read).</summary>
        sealed class EmptyTypes : PricingSync.Client
        {
            public override Task<PricingSync.Answer> GetAsync(string path, CancellationToken ct)
                => Task.FromResult(new PricingSync.Answer { Status = 200, Body = path == "/api/item-types" ? "{\"unexpected\":true}" : "{}" });
        }

        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.GetType().Name + " " + ex.Message); } }

            var temp = Path.Combine(Path.GetTempPath(), "deepcarve-pricing-selftest-" + Guid.NewGuid().ToString("N"));
            int pause = PricingSync.PauseMs;
            bool wasTesting = QuoteNote.SelfTesting; var wasPoster = QuoteNote.Poster; var wasEnabled = QuoteNote.Enabled;
            int notesBefore = SbQuote.NotesCalls;
            PricingSync.PauseMs = 0;
            QuoteNote.SelfTesting = true;
            try
            {
                Directory.CreateDirectory(temp);
                var root = Path.Combine(temp, "pricing");

                // ------------------------------------------------------------ the weekly copy (E1)
                Try("sync", () =>
                {
                    var t0 = new DateTime(2026, 12, 9, 21, 40, 0, DateTimeKind.Utc);
                    Check(PricingSync.Due(null, t0) && PricingSync.Due(t0.AddDays(-7), t0) && !PricingSync.Due(t0.AddDays(-6.9), t0), "a copy is due with none, or at 7 days old");
                    Check(PricingSync.IsAllowed("/api/pricing/finish-rates/for-line-item?stoneId=3002&itemTypeId=16") && !PricingSync.IsAllowed("/api/quoting")
                          && !PricingSync.IsAllowed("/api/pricing/stones/for-line-item/../../quoting"), "only the fixed list of addresses may be read");
                    Check(PricingSync.Words(PricingSync.Status(root, Api)) == "No copy yet: sign in to DeepCarve.", "no copy yet: the words");

                    var fake = new Fake();
                    var problem = PricingSync.RunAsync(fake, root, CancellationToken.None, Api, t0).GetAwaiter().GetResult();
                    Check(problem == null, "a sync with the fixtures makes a copy (" + problem + ")");
                    Check(fake.Asked.All(PricingSync.IsAllowed), "every call is on the fixed list");
                    var copy = PricingCopy.Load(root, Api);
                    Check(copy != null, "the copy loads");
                    Check(PricingCopy.Load(root, "https://api.other.test/v1") == null, "a copy made for another DeepCarve address is not loaded");
                    var m = copy?.Manifest;
                    Check(m != null && (int)m["schema"] == 1 && (bool)m["complete"] && (string)m["apiBase"] == Api && m["files"]?["stones.json"] != null, "the manifest says schema 1, complete, apiBase and its files");
                    var gaps = (m?["gaps"] as JArray)?.Select(x => (string)x).ToList() ?? new List<string>();
                    Check(gaps.Contains("/api/pricing/config") && gaps.Any(g => g.Contains("dimension-brackets")), "a 404 on config and dimension brackets is a gap; the copy is still complete");
                    var stonesText = File.ReadAllText(Path.Combine(copy?.Folder ?? temp, "stones.json"));
                    Check(!stonesText.Contains("someone") && !stonesText.Contains("PHONE-555") && stonesText.Contains("kept"), "emails, created_by and phone numbers are dropped before writing, at any depth");
                    Check(fake.Asked.Count(p => p.StartsWith("/api/pricing/finish-rates", StringComparison.Ordinal)) == 1, "finish rates: one stone per supplier and item type");
                    Check(copy?.FinishRates("5", "16") != null && copy.FinishGroupNames("16").Contains("Straight Side") && !copy.FinishGroupNames("14").Contains("2\" Margins"),
                          "finish rates kept per supplier and item type; only groups with a rate for the type are offered");
                    var s = PricingSync.Status(root, Api);
                    Check(s.LastGoodUtc != null && s.LastProblem == null && PricingSync.Words(s).StartsWith("Prices copied from DeepCarve ", StringComparison.Ordinal)
                          && PricingSync.Words(s).Contains("Next copy after"), "after a copy: \"Prices copied from DeepCarve ... Next copy after ..., at sign-in.\"");

                    // a failed run keeps the copy and says why
                    var good = copy?.Folder;
                    var bad = new Fake { Always = 401 };
                    var p2 = PricingSync.RunAsync(bad, root, CancellationToken.None, Api, t0.AddDays(8)).GetAwaiter().GetResult();
                    Check(p2 != null && bad.Asked.Count == 1, "a 401 stops the run at once");
                    Check(PricingCopy.Load(root, Api)?.Folder == good, "a failed run leaves the current copy");
                    Check(!Directory.GetDirectories(root, "*.partial").Any(), "no unfinished folder is left");
                    var s2 = PricingSync.Status(root, Api);
                    Check(s2.LastProblem != null && PricingSync.Words(s2).StartsWith("Last copy failed (", StringComparison.Ordinal) && PricingSync.Words(s2).Contains("Using the copy from"),
                          "after a failed try: \"Last copy failed (...). Using the copy from ...\"");
                    Check(PricingSync.RunAsync(new Fake { Always = 500 }, root, CancellationToken.None, Api, t0.AddDays(9)).GetAwaiter().GetResult() != null, "a 5xx stops the run");
                    // review, 2026-12-09: a failed try holds the copy at sign-in back for 12 hours (Sync now still runs)
                    var failed = new PricingSync.State { LastGoodUtc = t0, LastTryUtc = t0.AddDays(9), LastProblem = "no connection" };
                    Check(!PricingSync.DueAtSignIn(failed, t0.AddDays(9).AddHours(2)) && PricingSync.DueAtSignIn(failed, t0.AddDays(9).AddHours(13))
                          && PricingSync.DueAtSignIn(new PricingSync.State { LastGoodUtc = t0 }, t0.AddDays(8)) && !PricingSync.DueAtSignIn(new PricingSync.State { LastGoodUtc = t0 }, t0.AddDays(6)),
                          "at sign-in: due at 7 days, but not within 12 hours of a failed try");
                    // review, 2026-12-09: an answer that reads as empty never replaces a good copy
                    var emptyRoot = Path.Combine(temp, "pricing-empty");
                    var hollow = new EmptyTypes();
                    var p3 = PricingSync.RunAsync(hollow, emptyRoot, CancellationToken.None, Api, t0).GetAwaiter().GetResult();
                    Check(p3 != null && PricingCopy.Load(emptyRoot, Api) == null, "no item types read: no copy is made (" + p3 + ")");
                    var keptRoot = PricingCopy.Load(root, Api)?.Folder;
                    var p4 = PricingSync.RunAsync(new EmptyTypes(), root, CancellationToken.None, Api, t0.AddDays(9.5)).GetAwaiter().GetResult();
                    Check(p4 != null && PricingCopy.Load(root, Api)?.Folder == keptRoot, "an empty answer leaves the current copy");
                    Check(PricingCopy.FinishedUtcOf(root, Api) == PricingCopy.Load(root, Api)?.FinishedUtc && PricingCopy.FinishedUtcOf(emptyRoot, Api) == null, "the copy's time from the manifest alone");

                    // the newest two copies stay
                    PricingSync.RunAsync(new Fake(), root, CancellationToken.None, Api, t0.AddDays(10)).GetAwaiter().GetResult();
                    PricingSync.RunAsync(new Fake(), root, CancellationToken.None, Api, t0.AddDays(11)).GetAwaiter().GetResult();
                    var copies = Directory.GetDirectories(root).Select(Path.GetFileName).Where(n => !n.EndsWith(".partial", StringComparison.Ordinal)).ToList();
                    Check(copies.Count == 2 && copies.Contains("20261220-214000"), "the newest two copies are kept");
                });

                // ------------------------------------------------------------ the shop's table (E2.5, E3.1)
                Try("map", () =>
                {
                    var shape = new JObject { ["top"] = "top:serp", ["left"] = "side:taperIn" };
                    var part = new JObject
                    {
                        ["shape"] = shape,
                        ["finishing"] = new JArray(
                            new JObject { ["key"] = "t", ["kind"] = "face", ["face"] = "top", ["finish"] = "polished" },
                            new JObject { ["key"] = "l", ["kind"] = "face", ["face"] = "left", ["finish"] = "polished" },
                            new JObject { ["key"] = "f", ["kind"] = "face", ["face"] = "front", ["finish"] = "steeled" })
                    };
                    string Sig(List<SbFinishing.Want> ws) => string.Join("|", ws.Select(w => w.Key + ":" + string.Join(",", w.Groups) + ":" + string.Join(",", w.Sides) + ":" + w.Finish + ":" + w.Why + ":" + w.Factor));
                    var none = SbFinishing.Map("Tablet", part);
                    var path = Path.Combine(temp, "pricing-map.json");
                    var empty = PricingMap.Load(path);
                    Check(empty.Rows.Count == 0 && Sig(SbFinishing.Map("Tablet", part, empty)) == Sig(none), "an empty table gives exactly the built-in answer");
                    Check(none.All(w => w.MatchedBy == SbFinishing.BuiltIn), "built in, when the shop has no row");

                    var map = PricingMap.Load(path);
                    map.Set(new PricingMap.Row { Tab = "finishes", ItemType = "Tablet", Key = "top:serp", Name = "Top: Serp Top", DcName = "Serp Top Special", DcId = "77" });
                    map.Set(new PricingMap.Row { Tab = "finishes", ItemType = "Tablet", Key = "face:front", Name = "Front face", NotSent = true });
                    map.Set(new PricingMap.Row { Tab = "finishes", ItemType = "", Key = "finish:steeled", Name = "Finish: Steeled", DcName = "Steeled" });
                    var since = map.Save(new DateTime(2026, 12, 9, 22, 0, 0, DateTimeKind.Utc));
                    var back = PricingMap.Load(path);
                    Check(back.Rows.Count == 3 && back.Since == since, "the table is saved and read back");
                    var ws = SbFinishing.Map("Tablet", part, back);
                    var top = ws.First(w => w.Key == "t"); var front = ws.First(w => w.Key == "f"); var left = ws.First(w => w.Key == "l");
                    Check(top.Groups.SequenceEqual(new[] { "Serp Top Special" }) && top.Sides.SequenceEqual(new[] { "top" }) && top.MatchedBy == SbFinishing.ShopTable, "a confirmed row wins, on its side");
                    Check(front.Why == PricingMap.NotSentWhy, "a row set to Not sent says so: \"" + PricingMap.NotSentWhy + "\"");
                    Check(left.MatchedBy == SbFinishing.BuiltIn && left.Factor == 1.5 && left.Groups.SequenceEqual(PricingMapDefaults.EndGroups), "a row the shop has not set keeps the built-in rule (a tapered end: x 1.5)");
                    // review, 2026-12-09: a tapered end the shop matched itself keeps the 1.5 (said only if the group is Straight Side)
                    var endMap = new PricingMap();
                    endMap.Set(new PricingMap.Row { Tab = "finishes", ItemType = "Tablet", Key = "end:taperIn", Name = "Left end", DcName = "Straight Side" });
                    var endW = SbFinishing.Map("Tablet", part, endMap).First(w => w.Key == "l");
                    Check(endW.MatchedBy == SbFinishing.ShopTable && endW.Factor == 1.5 && endW.Groups.SequenceEqual(new[] { "Straight Side" }), "a tapered end matched by the shop to Straight Side keeps x 1.5");

                    // another PC saved in between: refused in plain words
                    var other = PricingMap.Load(path);
                    other.Set(new PricingMap.Row { Tab = "services", Key = "starburst", Name = "Starburst", DcName = "Starburst" });
                    other.Save(new DateTime(2026, 12, 9, 22, 5, 0, DateTimeKind.Utc));
                    string refused = null;
                    try { back.Save(new DateTime(2026, 12, 9, 22, 6, 0, DateTimeKind.Utc)); } catch (ToolStop ex) { refused = ex.Message; }
                    Check(refused == PricingMap.ChangedElsewhere, "a save over another PC's newer save is refused");

                    // DeepCarve renamed a group: the row follows it by id and is flagged
                    var rb = PricingMap.Load(path);
                    rb.Rebind(r => r.DcId == "77" ? "Serp Top Deluxe" : null, r => null);
                    var moved = rb.Rows.First(r => r.Key == "top:serp");
                    Check(moved.DcName == "Serp Top Deluxe" && moved.Flag == PricingMap.Renamed, "a renamed DeepCarve group is followed by id: \"DeepCarve renamed this\"");
                    var rb2 = PricingMap.Load(path);
                    rb2.Rebind(r => null, r => r.DcName == "Serp Top Special" ? "78" : null);
                    Check(rb2.Rows.First(r => r.Key == "top:serp").DcId == "78" && rb2.Rows.First(r => r.Key == "top:serp").Flag == PricingMap.Renamed, "a re-made group is followed by name");

                    // the defaults of 2026-12-09
                    Check(PricingMapDefaults.TopGroups(new JObject { ["top"] = "top:french" }, null).SequenceEqual(new[] { "Half Serp Top" })
                          && PricingMapDefaults.TopGroups(new JObject { ["top"] = "top:gothic" }, null).SequenceEqual(new[] { "Half Serp Top" }), "French Curve and Gothic tops are Half Serp Top");
                    var cat = PricingMapDefaults.Catalogue("Tablet");
                    Check(cat.Select(c => c.Key).Distinct().Count() == cat.Count && cat.Any(c => c.Key == "top:french") && cat.Any(c => c.Key == "end:taperIn"), "the Tablet rows: every key once");
                    foreach (var t in PricingMapDefaults.ItemTypes)
                        foreach (var c in PricingMapDefaults.Catalogue(t))
                        {
                            var r = PricingMapDefaults.RowOf(t, c.Ask, c.Shape);
                            if (r.Key != c.Key) fails.Add("the row of " + t + " " + c.Name + " is " + r.Key + ", the docker lists " + c.Key);
                        }

                    // owner, 2026-12-10: the builder's borders are DeepCarve's Scalloped Border and Shell Rock Border (on the front),
                    // as the Bevel Front edge is DeepCarve's Bevel Front; the scalloped border's margin is part of the border there (third
                    // review: it was a second Scalloped Border entry), and a band on both faces is billed on both
                    JObject Bd(string group, string part) => new JObject { ["kind"] = "border", ["type"] = "border:" + group.Substring(2), ["group"] = group, ["part"] = part, ["faces"] = new JArray("front") };
                    var sc = PricingMapDefaults.BuiltIn("Tablet", Bd("b_scallop", "border"), new JObject());
                    var mg = PricingMapDefaults.BuiltIn("Tablet", Bd("b_scallop", "margin"), new JObject());
                    var sh = PricingMapDefaults.BuiltIn("Tablet", Bd("b_shell", "border"), new JObject());
                    Check(sc.Why == null && sc.Groups.SequenceEqual(new[] { "Scalloped Border" }) && sc.Side == "front", "a scalloped border is DeepCarve's Scalloped Border, front (" + (sc.Why ?? string.Join("|", sc.Groups)) + ")");
                    Check(mg.Why == PricingMapDefaults.WithBorder && mg.Groups.Count == 0, "a scalloped border's margin is not a Scalloped Border of its own (" + (mg.Why ?? string.Join("|", mg.Groups)) + ")");
                    Check(sh.Why == null && sh.Groups.SequenceEqual(new[] { "Shell Rock Border" }) && sh.Side == "front", "a shell rock border is DeepCarve's Shell Rock Border, front (" + (sh.Why ?? string.Join("|", sh.Groups)) + ")");
                    var own = PricingMapDefaults.BuiltIn("Tablet", new JObject { ["kind"] = "border", ["type"] = "c:mine", ["group"] = "" }, new JObject());
                    Check(own.Why != null && own.Groups.Count == 0, "a border with no group has no DeepCarve group");
                    Check(PricingMapDefaults.RowOf("Tablet", Bd("b_scallop", "border"), new JObject()).Key == "border:scallop"
                          && PricingMapDefaults.RowOf("Tablet", Bd("b_scallop", "margin"), new JObject()).Key == "border:scallop:margin"
                          && PricingMapDefaults.RowOf("Tablet", Bd("b_shell", "border"), new JObject()).Key == "border:shell"
                          && PricingMapDefaults.RowOf("Tablet", Bd("b_shell", "border"), new JObject()).Side == "front", "the border rows are border:scallop, border:scallop:margin, border:shell, on the front");
                    Check(new[] { "border:scallop", "border:scallop:margin", "border:shell" }.All(k => cat.Any(c => c.Key == k && c.Kind == "border")), "the Tablet rows have the borders");
                    // through SbFinishing.Map with no shop row: the border on the quote, its margin left off quietly (never Add in
                    // DeepCarve), and a Shell Rock band on the front and the back on both sides of its entry
                    var bw = SbFinishing.Map("Tablet", new JObject { ["finishing"] = new JArray(
                        new JObject { ["key"] = "main.border", ["kind"] = "border", ["type"] = "border:scallop", ["group"] = "b_scallop", ["part"] = "border", ["faces"] = new JArray("front"), ["finish"] = "polished", ["finishName"] = "Polished" },
                        new JObject { ["key"] = "main.b_front", ["kind"] = "border", ["type"] = "border:scallop", ["group"] = "b_scallop", ["part"] = "margin", ["faces"] = new JArray("front"), ["finish"] = "steeled", ["finishName"] = "Steeled" },
                        new JObject { ["key"] = "main.border", ["kind"] = "border", ["type"] = "border:shell", ["group"] = "b_shell", ["part"] = "border", ["faces"] = new JArray("front", "back"), ["finish"] = "rock", ["finishName"] = "Rock Pitch" }), ["shape"] = new JObject() });
                    Check(bw.Count == 3 && bw[0].Why == null && bw[0].Groups.SequenceEqual(new[] { "Scalloped Border" }) && bw[0].Sides.SequenceEqual(new[] { "front" }) && bw[0].RowKey == "border:scallop"
                          && bw[1].Free && bw[1].Why == PricingMapDefaults.WithBorder && bw[1].RowKey == "border:scallop:margin"
                          && bw[2].Why == null && bw[2].Groups.SequenceEqual(new[] { "Shell Rock Border" }) && bw[2].Sides.SequenceEqual(new[] { "front", "back" }),
                          "SbFinishing.Map: a scalloped border's margin is billed again, or a band on both faces only on the front (" + string.Join(" | ", bw.Select(w => w.RowKey + " " + (w.Why ?? string.Join(",", w.Groups) + " " + string.Join(",", w.Sides)))) + ")");
                    // owner, 2026-12-10: an edge that runs part of its side, and a segment of a profile in another finish (its own
                    // key, "main.e_front~top#2"), are asked for under the edge's own group, as the whole edge is
                    JObject Ed(string key, string finish, JObject more)
                    {
                        var o = new JObject { ["key"] = key, ["kind"] = "edge", ["faces"] = new JArray("front", "top"), ["type"] = "edge:ogee", ["group"] = "e_og", ["size"] = "2", ["finish"] = finish, ["finishName"] = finish, ["label"] = "Front / Top Edge" };
                        if (more != null) foreach (var p in more.Properties()) o[p.Name] = p.Value;
                        return o;
                    }
                    // third review: an entry has no length, so a part run is held back with its stretch (DeepCarve would bill the whole
                    // side), and a segment in another finish is held back when its edge is already billed (the edge once)
                    JObject Bv(JObject o) { o["type"] = "edge:bevel"; o["group"] = "e_bevel"; o["size"] = "1"; return o; } // a Bevel: DeepCarve's Chamfers on a tablet
                    var ew = SbFinishing.Map("Tablet", new JObject { ["finishing"] = new JArray(
                        Ed("main.e_front~top", "polished", Bv(new JObject { ["share"] = 0.5 })),
                        Ed("main.e_front~top#2", "steeled", Bv(new JObject { ["segment"] = 2, ["share"] = 0.5 })),
                        Ed("main.e_front~left", "polished", Bv(new JObject { ["run"] = new JObject { ["from"] = 6, ["to"] = 24, ["out"] = 0 } }))), ["shape"] = new JObject() });
                    Check(ew.Count == 3 && ew[0].Why == null && ew[0].Groups.Count > 0 && ew[1].Why != null && ew[1].Why.Contains("Segment 2") && !ew[1].Free
                          && ew[2].Why != null && ew[2].Why.Contains("6\" to 24\"") && ew[2].RowKey == ew[0].RowKey
                          && PricingMapDefaults.RowOf("Tablet", Ed("main.e_front~top#2", "steeled", null), new JObject()).Key == PricingMapDefaults.RowOf("Tablet", Ed("main.e_front~top", "polished", null), new JObject()).Key,
                          "SbFinishing.Map: a part run or a second finish on an edge is billed as the whole edge (" + string.Join(" | ", ew.Select(w => w.RowKey + " " + (w.Why ?? string.Join(",", w.Groups)))) + ")");
                    // a profile all in other finishes: its first segment stands for the edge, the others are held back
                    var ew2 = SbFinishing.Map("Tablet", new JObject { ["finishing"] = new JArray(
                        Ed("main.e_front~top#1", "sawn", Bv(new JObject { ["segment"] = 1, ["share"] = 0.5 })),
                        Ed("main.e_front~top#2", "steeled", Bv(new JObject { ["segment"] = 2, ["share"] = 0.5 }))), ["shape"] = new JObject() });
                    Check(ew2.Count == 2 && ew2[0].Why == null && ew2[1].Why != null, "SbFinishing.Map: an edge all in other finishes is billed once");
                });

                // ------------------------------------------------------------ the finishing lookup fix (E3.2)
                Try("finishing lookup", () =>
                {
                    var rates = JObject.Parse(PricingFixtures.FinishRates);
                    SbFinishing.Want W(string group, string finish, params string[] sides)
                    {
                        var w = new SbFinishing.Want { Key = group + finish, Finish = finish };
                        w.Groups.Add(group); w.Sides.AddRange(sides);
                        return w;
                    }
                    string GroupOf(SbFinishing.Built b) => b.Entries.Count == 1 ? (string)b.Entries[0]["fk_finish_rate_group_id"] : null;
                    var a = SbFinishing.Build(new List<SbFinishing.Want> { W("Straight Side", "Polish", "front") }, rates, "16", "101", -1, "Base");
                    Check(GroupOf(a) == "502" && (string)a.Entries[0]["fk_finish_rate_price_id"] == "12", "Base 16, Straight Side, Polish, 4\": entry 502 (the first same-name entry has no Base rate)");
                    var b2 = SbFinishing.Build(new List<SbFinishing.Want> { W("2\" Margins", "Polish", "front") }, rates, "16", "101", -1, "Base");
                    Check(GroupOf(b2) == "503", "Base 2\" Margins: entry 503");
                    var rock = SbFinishing.Build(new List<SbFinishing.Want> { W("Straight Side", "Rock Pitch", "front") }, rates, "16", "101", -1, "Base");
                    Check(GroupOf(rock) == "502" && (string)rock.Entries[0]["fk_finish_rate_price_id"] == "13", "a $0 price cell (Rock Pitch) is a match");
                    var only501 = new JObject { ["entries"] = new JArray(rates["entries"][0].DeepClone()) };
                    var no = SbFinishing.Build(new List<SbFinishing.Want> { W("Straight Side", "Polish", "front") }, only501, "16", "101", -1, "Base");
                    Check(no.Entries.Count == 0 && no.NotSent.Count == 1 && no.NotSent[0].Why.StartsWith("DeepCarve has no Base rate for Straight Side at this granite's supplier", StringComparison.Ordinal),
                          "no Base rate: \"DeepCarve has no Base rate for Straight Side at this granite's supplier\" (" + (no.NotSent.FirstOrDefault().Why ?? "") + ")");
                    var dusted = SbFinishing.Build(new List<SbFinishing.Want> { W("Straight Side", "Polish", "front") }, rates, "16", "105", -1, "Base");
                    Check(dusted.Entries.Count == 0 && dusted.NotSent.Count == 1 && dusted.NotSent[0].Why.Contains("no DeepCarve price in this size"), "no cell for the size bracket (and more than one other) is not a match");
                    var cell = SbSiteBook.Finish(rates, "Straight Side", "Rock Pitch", "16", "101");
                    Check(cell != null && cell.GroupId == "502" && cell.CellId == "13", "SbSiteBook.Finish follows the same order: entry 502, the $0 cell");
                });

                // ------------------------------------------------------------ the quote's details note (E4)
                Try("note", () =>
                {
                    var rates = JObject.Parse(PricingFixtures.FinishRates);
                    var args = new JObject
                    {
                        ["stone"] = "stone-1", ["name"] = "Smith",
                        ["parts"] = new JArray(new JObject { ["id"] = "main", ["name"] = "Base", ["itemType"] = new JObject { ["name"] = "Base" }, ["granite"] = new JObject { ["name"] = "Barre Grey" } }),
                        ["customer"] = new JObject { ["org"] = "Funeral Home Name", ["contact"] = "Contact Name" }
                    };
                    var line = SbSiteBook.Line(1, "Base", "16", new SbSiteBook.StoneCell { Name = "Barre Grey", SupplierName = "Example Supplier", SupplierId = "5", StoneId = "3002", CellId = "9001", BracketId = "101", Price = 71 }, 36, 14, 6, -1);
                    var want = new SbFinishing.Want { Key = "main.e_front~top", Label = "Front margin", Finish = "Polish" };
                    want.Groups.Add("2\" Margins"); want.Sides.Add("front");
                    var face = new SbFinishing.Want { Key = "main.top", Label = "Top", Finish = "Polish" };
                    face.Groups.Add("Face"); face.Sides.Add("top");
                    var held = new SbFinishing.Want { Key = "main.bottom", Label = "Bottom", Finish = "Sawn", Why = "A bottom has no DeepCarve finishing group: add it on the quote in DeepCarve." };
                    var built = SbFinishing.Build(new List<SbFinishing.Want> { want, face, held }, rates, "16", "101", -1, "Base");
                    line["finishing"] = built.Entries;
                    line["service"] = new JArray(new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 1, ["total_price"] = -1 });
                    var items = new JArray(line);
                    PaintCount.Source = null;
                    var x = new QuoteNote.Inputs { Args = args, Items = items, Built = new List<SbFinishing.Built> { built }, Svc = new SbServices.Plan(), CopyUtc = new DateTime(2026, 12, 9, 21, 40, 0, DateTimeKind.Utc) };
                    var text = QuoteNote.Build(x);
                    JObject pkg0(string t) => JObject.Parse(t.Substring(t.IndexOf(QuoteNote.PackageLine, StringComparison.Ordinal) + QuoteNote.PackageLine.Length).Trim());
                    Check(text.StartsWith(QuoteNote.Header, StringComparison.Ordinal) && text.Contains(QuoteNote.PackageLine), "the note starts with its header and has the package");
                    Check(text.Contains("Base (ours), Base (DeepCarve)") && text.Contains("36 x 14 x 6") && text.Contains("Barre Grey, Example Supplier") && text.Contains("stone id 3002") && text.Contains("price key 6inchprice") && text.Contains("3.5 sq ft"),
                          "each piece: item types, size, granite and supplier, stone id, price key, area");
                    Check(text.Contains("Finish: 2\" Margins, Polish, linear ft: front 3.00 ft") && text.Contains("Finish: Face, Polish, top, 3.50 sq ft (the granite area)") && text.Contains("Not on the quote: Bottom: A bottom") && text.Contains("Service: Starburst, qty 1"),
                          "the finishes with qty and unit against hand sums (front 36 in = 3.00 ft; 36 x 14 / 144 = 3.50 sq ft), those held back with their reason, the services");
                    Check((string)pkg0(text)["pieces"][0]["priceKey"] == "6inchprice" && (double)pkg0(text)["pieces"][0]["finishes"][0]["qty"] == 3.0 && (double)pkg0(text)["pieces"][0]["finishes"][1]["qty"] == 3.5,
                          "the package has the formulas price key and the worked-out quantities");
                    Check(QuoteNote.PriceKey("Bevel", 24, 10, 8) == "10inchprice" && QuoteNote.PriceKey("Slant", 24, 10, 16) == "6inchprice" && QuoteNote.PriceKey("Slant", 24, 12, 18) == "12inchprice"
                          && QuoteNote.PriceKey("Tablet", 24, 6, 20) == "6inchprice" && QuoteNote.PriceKey("Base", 36, 14, 7) == null, "price keys: Bevel and uprights by width, Slant by size, none for an odd size");
                    Check(QuoteNote.SideFeet("Tablet", "left", 24, 6, 20) == 1.67 && QuoteNote.SideFeet("Tablet", "top", 24, 6, 20) == 2.0 && QuoteNote.SideFeet("Base", "right", 36, 14, 6) == 1.17,
                          "linear feet per side: Tablet left = H, top = L; Base right = W");
                    Check(!text.Contains("Funeral Home Name") && !text.Contains("Contact Name") && !text.Contains("$") && !text.Contains("total_price") && !text.Contains("71"), "no customer details and no prices of ours");
                    Check(!text.Contains("Paint:") && !text.Contains("\"paint\""), "no paint section while the paint count is not there");
                    var pkg = JObject.Parse(text.Substring(text.IndexOf(QuoteNote.PackageLine, StringComparison.Ordinal) + QuoteNote.PackageLine.Length).Trim());
                    Check((int)pkg["v"] == 1 && (string)pkg["pieces"][0]["stoneId"] == "3002", "the package is compact JSON, v1");

                    // the tapered end's factor
                    var taper = new SbFinishing.Want { Key = "main.left", Label = "Left end", Finish = "Polish", Factor = 1.5 };
                    taper.Groups.AddRange(PricingMapDefaults.EndGroups); taper.Sides.Add("left");
                    // a straight right end on the same Straight Side entry is never said to be x 1.5 (review, 2026-12-09)
                    var straight = new SbFinishing.Want { Key = "main.right", Label = "Right end", Finish = "Polish" };
                    straight.Groups.Add("Straight Side"); straight.Sides.Add("right");
                    var tb = SbFinishing.Build(new List<SbFinishing.Want> { taper, straight }, rates, "16", "101", -1, "Base");
                    var tline = (JObject)line.DeepClone(); tline["finishing"] = tb.Entries; tline["service"] = new JArray();
                    var ttext = QuoteNote.Build(new QuoteNote.Inputs { Args = args, Items = new JArray(tline), Built = new List<SbFinishing.Built> { tb } });
                    Check(ttext.Contains("left 1.17 ft x 1.5 Straight Side (owner rule), right 1.17 ft;") && !ttext.Contains("right 1.17 ft x 1.5") && tb.Entries.Count == 1 && (double)tb.Entries[0]["total_price"] == -1, "a tapered end sent as Straight Side: \"x 1.5 Straight Side (owner rule)\", the price never multiplied");

                    // a revision (Keep): a row removed in DeepCarve is taken off, the note follows the rows that are left, and rows
                    // kept from DeepCarve are not listed as the add-on's (review, 2026-12-09)
                    var rb2 = SbFinishing.Build(new List<SbFinishing.Want> { want, face }, rates, "16", "101", -1, "Base");
                    var rline = (JObject)line.DeepClone(); rline["finishing"] = new JArray(rb2.Entries.Select(e => e.DeepClone())); rline["service"] = new JArray();
                    var ritems = new JArray(rline);
                    var gone = new List<SbSiteBook.Gone> { new SbSiteBook.Gone { Kind = "finishing", Line = 0, Row = 0 } };
                    SbQuote.TakeOffGone(ritems, new List<SbFinishing.Built> { rb2 }, new SbServices.Plan(), gone, "Q-TEST");
                    ((JArray)rline["finishing"]).Add(new JObject { ["group_name"] = "Site Extra", ["type_name"] = "Polish", ["quantity"] = 1, ["front"] = true });
                    var rtext = QuoteNote.Build(new QuoteNote.Inputs { Args = args, Items = ritems, Built = new List<SbFinishing.Built> { rb2 } });
                    Check(rtext.Contains("Finish: Face, Polish, top, 3.50 sq ft") && !rtext.Contains("Finish: 2\" Margins") && rtext.Contains("Not on the quote: Front margin: Removed on quote Q-TEST")
                          && !rtext.Contains("Site Extra"), "a revision: the note follows the rows left, says the removed one, and leaves DeepCarve's own rows out");

                    // paint, when the paint job's count is there
                    PaintCount.Source = key => key == PaintCount.Key("stone-1", "main") ? new List<PaintUse> { new PaintUse { Paint = "Black", SquareInches = 12.5 } } : null;
                    try { Check(QuoteNote.Build(x).Contains("Paint: Black, 12.5 sq in"), "paint: name and square inches"); }
                    finally { PaintCount.Source = null; }

                    // at most 16,000 characters: the package goes first, then the words are cut
                    var many = new JArray(); var manyBuilt = new List<SbFinishing.Built>();
                    for (int i = 0; i < 400; i++) { many.Add(line.DeepClone()); manyBuilt.Add(built); }
                    var big = QuoteNote.Build(new QuoteNote.Inputs { Args = args, Items = many, Built = manyBuilt });
                    Check(big.Length <= QuoteNote.MaxChars && big.EndsWith(QuoteNote.Shortened, StringComparison.Ordinal) && !big.Contains(QuoteNote.PackageLine), "a long note: the package dropped, then cut with (shortened)");

                    // sending: only through the poster; a failure never fails the quote
                    string askedPath = null; JObject askedBody = null; int posts = 0;
                    QuoteNote.Enabled = () => true;
                    QuoteNote.Poster = (p, b) => { posts++; askedPath = p; askedBody = b; return Task.FromResult(new SbQuote.Answer { Status = 201 }); };
                    var ok = QuoteNote.SendAsync("Q-TEST", 2, x, true).GetAwaiter().GetResult();
                    Check(ok == null && posts == 1 && askedPath == "/api/quoting/Q-TEST/notes" && (int)askedBody["version"] == 2 && ((string)askedBody["text"]).StartsWith(QuoteNote.Header, StringComparison.Ordinal),
                          "the note is POSTed to /api/quoting/{quoteNo}/notes with { text, version }");
                    QuoteNote.Poster = (p, b) => Task.FromResult(new SbQuote.Answer { Status = 500 });
                    Check(QuoteNote.SendAsync("Q-1", 2, x, true).GetAwaiter().GetResult() == "The quote was made, but its details note could not be added (500).", "a failed note: the page says so, the quote stands");
                    QuoteNote.Poster = (p, b) => throw new ToolStop("no");
                    Check(QuoteNote.SendAsync("Q-1", 2, x, true).GetAwaiter().GetResult()?.Contains("could not be added") == true, "a note that throws never fails the quote");
                    QuoteNote.Enabled = () => false;
                    askedPath = null;
                    QuoteNote.Poster = (p, b) => { askedPath = p; return Task.FromResult(new SbQuote.Answer { Status = 201 }); };
                    Check(QuoteNote.SendAsync("Q-1", 2, x, true).GetAwaiter().GetResult() == null && askedPath == null, "off in Settings: nothing is sent");
                });

                // ------------------------------------------------------------ the docker's calls (E2)
                Try("docker calls", () =>
                {
                    var root = Path.Combine(temp, "pricing");
                    var env = new PricingHost.Env { CopyRoot = root, MapPath = Path.Combine(temp, "host-map.json"), ApiBase = Api, Client = () => new Fake() };
                    var list = JObject.FromObject(PricingHost.Call("list", new JObject { ["tab"] = "finishes" }, env));
                    var rows = (list["rows"] as JArray).OfType<JObject>().ToList();
                    int Rank(JObject r) => (string)r["state"] == "unmatched" ? 0 : (string)r["state"] == "builtin" ? 1 : 2;
                    Check(rows.Count > 0 && rows.Zip(rows.Skip(1), (p, q) => Rank(p) <= Rank(q)).All(z => z), "unmatched rows first, then built in, then confirmed");
                    var baseTop = rows.FirstOrDefault(r => (string)r["itemType"] == "Base" && (string)r["key"] == "face:top");
                    Check(baseTop != null && (string)baseTop["state"] == "builtin" && (string)baseTop["dcName"] == "Face", "Base top: built in, Face (this copy has no Base Flat Top; owner, 2026-12-09: Flat Top first)");
                    // owner, 2026-12-09: a 2" margin on a Tablet is no charge, never a missing DeepCarve rate
                    var tabMargin = rows.FirstOrDefault(r => (string)r["itemType"] == "Tablet" && (string)r["key"] == "edge:margin:2");
                    Check(tabMargin != null && (string)tabMargin["state"] == "builtin" && (string)tabMargin["dcName"] == "No charge (not sent)" && tabMargin["noRate"] == null
                          && (string)tabMargin["info"] == PricingMapDefaults.NoCharge, "Tablet 2\" margin: no charge, not sent, no missing rate");
                    var opts = JObject.FromObject(PricingHost.Call("options", new JObject { ["tab"] = "finishes", ["itemType"] = "Base" }, env));
                    var names = (opts["names"] as JArray).Select(n => (string)n["name"]).ToList();
                    Check(names.Contains("Straight Side") && names.Contains("2\" Margins") && names.Contains("Face") && (string)opts["notSent"] == PricingHost.NotSentChoice, "the drop-down: DeepCarve's groups with a Base rate, and Not sent");
                    var tabletOpts = JObject.FromObject(PricingHost.Call("options", new JObject { ["tab"] = "finishes", ["itemType"] = "Tablet" }, env));
                    Check(!(tabletOpts["names"] as JArray).Any(n => (string)n["name"] == "2\" Margins"), "no group without a rate for the item type is offered");
                    string refused = null;
                    try { PricingHost.Call("setMatch", new JObject { ["tab"] = "finishes", ["itemType"] = "Tablet", ["key"] = "face:front", ["dcName"] = "2\" Margins" }, env); } catch (ToolStop ex) { refused = ex.Message; }
                    Check(refused == "DeepCarve has no Tablet rate for 2\" Margins.", "a name DeepCarve does not offer for the type is refused");
                    var set = JObject.FromObject(PricingHost.Call("setMatch", new JObject { ["tab"] = "finishes", ["itemType"] = "Base", ["key"] = "face:top", ["name"] = "Top", ["dcName"] = "straight side" }, env));
                    var after = (JObject.FromObject(PricingHost.Call("list", new JObject { ["tab"] = "finishes" }, env))["rows"] as JArray).OfType<JObject>()
                                .First(r => (string)r["itemType"] == "Base" && (string)r["key"] == "face:top");
                    Check((string)after["state"] == "confirmed" && (string)after["dcName"] == "Straight Side", "a set row is confirmed with DeepCarve's own spelling");
                    refused = null;
                    try { PricingHost.Call("clearMatch", new JObject { ["tab"] = "finishes", ["itemType"] = "Base", ["key"] = "face:top", ["since"] = "an old one" }, env); } catch (ToolStop ex) { refused = ex.Message; }
                    Check(refused == PricingMap.ChangedElsewhere, "a change from an old list is refused");
                    var cleared = JObject.FromObject(PricingHost.Call("clearMatch", new JObject { ["tab"] = "finishes", ["itemType"] = "Base", ["key"] = "face:top", ["since"] = (string)set["since"] }, env));
                    Check((bool)cleared["cleared"], "a row is cleared back to the built-in rule");
                    // review: with a Base Flat Top in DeepCarve's copy, the Pricing window's own pick for a Base top is Flat Top
                    var flatEnv = new PricingHost.Env { CopyRoot = Path.Combine(temp, "pricing-flat"), MapPath = Path.Combine(temp, "host-map-flat.json"), ApiBase = Api, Client = () => new Fake { FlatTop = true } };
                    var flatSync = PricingSync.RunAsync(new Fake { FlatTop = true }, flatEnv.CopyRoot, CancellationToken.None, Api, new DateTime(2026, 12, 9, 22, 0, 0, DateTimeKind.Utc)).GetAwaiter().GetResult();
                    Check(flatSync == null, "a copy with a Base Flat Top (" + flatSync + ")");
                    var flatRows = (JObject.FromObject(PricingHost.Call("list", new JObject { ["tab"] = "finishes" }, flatEnv))["rows"] as JArray).OfType<JObject>().ToList();
                    var flatTop = flatRows.FirstOrDefault(r => (string)r["itemType"] == "Base" && (string)r["key"] == "face:top");
                    Check(flatTop != null && (string)flatTop["state"] == "builtin" && (string)flatTop["dcName"] == "Flat Top", "Base top: built in, Flat Top when DeepCarve has a Base rate for it (" + (string)flatTop?["dcName"] + ")");
                    var colours = (JObject.FromObject(PricingHost.Call("list", new JObject { ["tab"] = "colours", ["granites"] = new JArray(new JObject { ["id"] = "barre-grey", ["name"] = "Barre Grey" }, new JObject { ["id"] = "x-blue", ["name"] = "Nowhere Blue" }) }, env))["rows"] as JArray).OfType<JObject>().ToList();
                    Check(colours.Count == 2 && (string)colours[0]["key"] == "x-blue" && (string)colours[0]["state"] == "unmatched" && (string)colours[1]["dcSupplierName"] == "Example Supplier", "colours: a granite DeepCarve does not have comes first, in red");
                });
            }
            finally
            {
                PricingSync.PauseMs = pause;
                QuoteNote.SelfTesting = wasTesting; QuoteNote.Poster = wasPoster; QuoteNote.Enabled = wasEnabled;
                if (SbQuote.NotesCalls != notesBefore) fails.Add("a self-test reached DeepCarve's quote notes");
                try { Directory.Delete(temp, true); } catch { }
            }
            return fails;
        }
    }
}
