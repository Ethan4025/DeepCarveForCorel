using System;
using System.Collections.Generic;
using System.Linq;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Finishing on the quote (round 6, batch q2), checked with canned finish-rates lists in the shapes beta gave for each
    /// item type (docs\FinishingMatch-2026-12-07.md section 7: group names, units, finishes and allowed sides; the ids and
    /// prices here are made up). No call, no settings, no CorelDRAW. Run from SbQuoteSelfTest (tools\check-build.ps1).
    /// </summary>
    internal static class SbFinishingSelfTest
    {
        // beta's finish type ids: Polish 1, Rock Pitch 2, Sawn 5, Steeled 9, Dusted 177
        static readonly Dictionary<string, int> Ft = new Dictionary<string, int> { ["Dusted"] = 177, ["Polish"] = 1, ["Rock Pitch"] = 2, ["Sawn"] = 5, ["Steeled"] = 9 };
        static readonly string[] All5 = { "Dusted", "Polish", "Rock Pitch", "Sawn", "Steeled" };
        static int _id = 100;

        // one finishing group of a for-line-item answer; bracket null = cells with no size bracket (priced each)
        static JObject G(string name, string pricingType, string[] finishes, string[] sides, int itemType, string bracket)
        {
            var gid = ++_id;
            var cells = new JArray(finishes.Select(f => new JObject { ["id"] = ++_id, ["bracketId"] = bracket == null ? (JToken)JValue.CreateNull() : bracket, ["finishTypeId"] = Ft[f], ["price"] = 26 }));
            var it = new JObject { ["id"] = itemType, ["bounds"] = null, ["dimConfig"] = null };
            if (sides != null) it["allowedSides"] = new JArray(sides);
            return new JObject
            {
                ["id"] = gid, ["name"] = name, ["finishNameId"] = gid + 1000,
                ["finishTypes"] = new JArray(finishes.Select(f => new JObject { ["id"] = Ft[f], ["name"] = f })),
                ["rates"] = new JArray(new JObject { ["id"] = ++_id, ["pricingType"] = pricingType, ["minimumCharge"] = null, ["itemType"] = it, ["cells"] = cells })
            };
        }
        static JObject List(params JObject[] groups) => new JObject { ["entries"] = new JArray(groups) };

        static JObject Ask(string key, string kind, string finish, params (string K, JToken V)[] more)
        {
            var o = new JObject { ["key"] = key, ["kind"] = kind, ["finish"] = finish, ["label"] = key };
            foreach (var (k, v) in more) o[k] = v;
            return o;
        }
        static JObject Face(string face, string finish) => Ask("main." + face, "face", finish, ("face", face));
        static JObject Edge(string a, string b, string type, string size, string finish) => Ask("main.e_" + a + "~" + b, "edge", finish, ("faces", new JArray(a, b)), ("type", type), ("size", size));
        static JObject Add(string uid, string addition, string variant, string finish, int qty = 1) => Ask("main.a_" + uid, "addition", finish, ("addition", addition), ("variant", variant), ("qty", qty));
        static JObject Part(JObject shape, params JObject[] asks) => new JObject { ["finishing"] = new JArray(asks), ["shape"] = shape };

        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.GetType().Name + " " + ex.Message); } }
            bool Side(JToken e, params string[] on) => new[] { "top", "bottom", "left", "right", "front", "back" }.All(s => (bool)e[s] == on.Contains(s));
            JObject Entry(SbFinishing.Built b, string group) => b.Entries.OfType<JObject>().FirstOrDefault(e => (string)e["group_name"] == group);
            string Why(SbFinishing.Built b, string key) => b.NotSent.FirstOrDefault(x => x.Key == key).Why;

            Try("finishing: Tablet (beta's list)", () =>
            {
                var list = List(G("Face", "square_foot", All5, null, 13, "72"), G("Back", "square_foot", All5, null, 13, "72"),
                    G("Flat Top", "linear_foot", All5, new[] { "top" }, 13, "72"), G("Serp Top", "linear_foot", All5, new[] { "top" }, 13, "72"), G("Oval Top", "linear_foot", All5, new[] { "top" }, 13, "72"),
                    G("Straight Side", "linear_foot", All5, new[] { "left", "right" }, 13, "72"), G("Chamfers", "linear_foot", new[] { "Polish", "Steeled" }, null, 13, "72"),
                    G("Notch (up to 3\")", "per_instance", new[] { "Polish", "Sawn", "Steeled" }, null, 13, "72"), G("Spot Joint", "per_instance", new[] { "Sawn" }, null, 13, null));
                var shape = new JObject { ["top"] = "top:serp", ["topName"] = "Serp Top", ["left"] = "side:straight", ["right"] = "side:straight" };
                var part = Part(shape, Face("front", "steeled"), Face("back", "steeled"), Face("top", "polished"), Face("left", "polished"), Face("right", "polished"),
                    Face("bottom", "polished"), Face("wingL", "polished"), Edge("front", "top", "edge:margin", "2", "polished"),
                    Add("n1", "notch", "center", "polished", 2), Add("s1", "spotJoint", "corner", "sawn"), Add("c1", "nameChamfer", "CH-1", "polished"), Add("c2", "nameChamfer", "CH-2", "sawn"));
                var b = SbFinishing.Build(SbFinishing.Map("Tablet", part), list, "13", "72", -1);
                Check(b.Entries.Count == 7, "Tablet: Face, Back, Serp Top, Straight Side, Notch, Spot Joint, Chamfers (" + b.Entries.Count + ")");
                var face = Entry(b, "Face"); var back = Entry(b, "Back");
                Check(face != null && (string)face["type_name"] == "Steeled" && Side(face, "front") && (int)face["fk_finish_type_id"] == 9 && (double)face["total_price"] == -1,
                      "front = Face, Steeled, side front, total -1");
                Check(back != null && Side(back, "back"), "back = Back (its own group on a tablet), side back");
                var top = Entry(b, "Serp Top");
                Check(top != null && Side(top, "top") && (string)top["type_name"] == "Polish", "a serp top = Serp Top, side top, Polished sent as Polish");
                var ends = Entry(b, "Straight Side");
                Check(ends != null && Side(ends, "left", "right") && b.Keys[b.Entries.IndexOf(ends)].Count == 2, "both ends, same finish: one Straight Side line with left and right");
                var notch = Entry(b, "Notch (up to 3\")");
                Check(notch != null && (int)notch["quantity"] == 2 && Side(notch), "two notches: one Notch line, quantity 2, no sides");
                var spot = Entry(b, "Spot Joint");
                Check(spot != null && spot["fk_finish_rate_price_id"].Type == JTokenType.Integer, "Spot Joint: its price cell with no size bracket is used");
                Check(Entry(b, "Chamfers") != null && Side(Entry(b, "Chamfers"), "top"), "a name chamfer = Chamfers along the top");
                Check(Why(b, "main.a_c2")?.Contains("not offered in Sawn") == true, "a Sawn chamfer is not on the Chamfers list: Add in DeepCarve");
                Check(Why(b, "main.bottom") != null && Why(b, "main.wingL") != null, "bottom and wing face: not sent");
                // owner, 2026-12-09: "there are no 2" margins on a tablet": no charge, never sent, never held back as missing
                Check(Why(b, "main.e_front~top") == null && b.Quiet.Any(q => q.Key == "main.e_front~top" && q.Why == DeepCarve.Corel.Pricing.PricingMapDefaults.NoCharge)
                      && b.Placed.Any(p => p.W.Key == "main.e_front~top" && p.W.Free && p.Entry < 0), "a 2\" margin on a tablet: no charge, left off quietly (logged only)");
                var mline = SbQuote.FinishingLine(0, "Tablet", part, b);
                Check(mline.Contains("main.e_front~top - No charge"), "the log line says the tablet margin is no charge (" + mline + ")");
                Check(b.Entries.OfType<JObject>().All(e => e["sqft"] == null && e["linft"] == null && e["length"] == null && e["width"] == null && e["height"] == null
                      && e["fk_finish_service_name"] == null && e["fk_finish_service_type_name"] == null), "never feet or a size (DeepCarve works them out), and no unproven ids");

                // other tops and ends
                var gothic = SbFinishing.Build(SbFinishing.Map("Tablet", Part(new JObject { ["top"] = "top:gothic", ["topName"] = "Gothic Top" }, Face("top", "polished"))), list, "13", "72", -1);
                // owner, 2026-12-09: French Curve and Gothic tops are priced as a Half Serp top
                var gothicWant = SbFinishing.Map("Tablet", Part(new JObject { ["top"] = "top:gothic", ["topName"] = "Gothic Top" }, Face("top", "polished")));
                Check(gothicWant.Count == 1 && gothicWant[0].Groups.SequenceEqual(new[] { "Half Serp Top" }) && gothicWant[0].MatchedBy == SbFinishing.BuiltIn,
                      "a gothic top is Half Serp Top (owner, 2026-12-09), built in");
                Check(SbFinishing.TopGroups(new JObject { ["top"] = "top:french" }, null).SequenceEqual(new[] { "Half Serp Top" }), "a French Curve top is Half Serp Top (owner, 2026-12-09)");
                var taper = SbFinishing.Build(SbFinishing.Map("Tablet", Part(new JObject { ["left"] = "side:taperIn" }, Face("left", "polished"))), list, "13", "72", -1);
                // owner, 2026-12-09: Tapered Sides when DeepCarve has it, else a plain Straight Side with Factor 1.5 said in the note only
                var ts = Entry(taper, "Straight Side");
                Check(ts != null && Side(ts, "left") && taper.Placed.Count == 1 && taper.Placed[0].Factor == 1.5 && (double)ts["total_price"] == -1,
                      "a tapered end with no Tapered Sides group: Straight Side, factor 1.5 in the note only, the price never multiplied");
                var straightOnly = SbFinishing.Build(SbFinishing.Map("Tablet", Part(new JObject(), Face("left", "polished"))), list, "13", "72", -1);
                Check(straightOnly.Placed.Count == 1 && straightOnly.Placed[0].Factor == 1, "a straight end: no factor");
                var flat = SbFinishing.Build(SbFinishing.Map("Tablet", Part(new JObject(), Face("top", "sawn"))), list, "13", "72", -1);
                Check(Entry(flat, "Flat Top") != null, "no top shape given: Flat Top");
                var star = SbFinishing.Build(SbFinishing.Map("Tablet", Part(shape, Face("front", "starburst"))), list, "13", "72", -1);
                Check(star.Entries.Count == 0 && Why(star, "main.front") == null && star.NotSent.Count == 0, "Starburst is a service, never a finish: no entry and no Add in DeepCarve (round 7, batch sb)");
                var special = SbFinishing.Build(SbFinishing.Map("Tablet", Part(new JObject { ["outline"] = "special" }, Face("front", "steeled"), Face("top", "polished"))), list, "13", "72", -1);
                Check(Entry(special, "Face") != null && Why(special, "main.top") != null, "a special outline: front is Face, its top is Add in DeepCarve");
                var ridge = SbFinishing.TopGroups(new JObject { ["top"] = "custom:1", ["topName"] = "Ridge" }, null);
                Check(ridge.SequenceEqual(new[] { "Ridge", "Ridge Top" }) && SbFinishing.TopGroups(new JObject { ["top"] = "c2", ["topName"] = "Apex Top" }, null).SequenceEqual(new[] { "Apex Top" }),
                      "a shop's own top: its name, or its name plus Top, exactly");
                Check(SbFinishing.Map("Bench Legs", Part(shape, Face("front", "steeled")))[0].Why != null, "an item type with no match: Add in DeepCarve");
                Check(SbFinishing.FinishName("polished", "Polished") == "Polish" && SbFinishing.FinishName("shopHoned", "Honed") == "Honed" && SbFinishing.FinishName("starburst", "Starburst") == null,
                      "finish names: Polish; a shop's own by its name; Starburst none");
            });

            Try("finishing: Base (beta's list)", () =>
            {
                var list = List(G("Face", "square_foot", All5, null, 12, "75"), G("Straight Side", "linear_foot", All5, new[] { "front", "back", "left", "right" }, 12, "75"),
                    G("Bevel Front", "linear_foot", new[] { "Polish", "Rock Pitch" }, new[] { "front" }, 12, "75"), G("2\" Margins", "linear_foot", new[] { "Polish", "Sawn", "Steeled" }, new[] { "front", "back", "left", "right" }, 12, "75"));
                var part = Part(new JObject(), Face("top", "steeled"), Face("front", "polished"), Face("back", "polished"), Face("bottom", "polished"),
                    Edge("front", "top", "edge:margin", "2", "polished"), Edge("back", "top", "edge:margin", "2", "polished"), Edge("top", "left", "edge:margin", "2", "sawn"),
                    Edge("top", "right", "edge:margin", "3", "polished"), Edge("front", "left", "edge:margin", "2", "polished"),
                    Add("b1", "bevelFront", null, "polished"), Add("b2", "bevelFront", null, "sawn"));
                var b = SbFinishing.Build(SbFinishing.Map("Base", part), list, "12", "75", -1);
                Check(Entry(b, "Face") != null && Side(Entry(b, "Face"), "top"), "top = Face, side top");
                Check(Entry(b, "Straight Side") != null && Side(Entry(b, "Straight Side"), "front", "back"), "front and back, same finish: one Straight Side line");
                var margins = b.Entries.OfType<JObject>().Where(e => (string)e["group_name"] == "2\" Margins").ToList();
                Check(margins.Count == 2 && margins.Any(m => (string)m["type_name"] == "Polish" && Side(m, "front", "back")) && margins.Any(m => (string)m["type_name"] == "Sawn" && Side(m, "left")),
                      "2\" margins: Polish front + back on one line, Sawn left on its own");
                Check(Why(b, "main.e_top~right")?.Contains("2\"") == true && Why(b, "main.e_front~left") != null, "a 3\" margin, or an upright edge: Add in DeepCarve");
                Check(Entry(b, "Bevel Front") != null && Side(Entry(b, "Bevel Front"), "front") && Why(b, "main.a_b2") != null, "bevel front = Bevel Front, front; Sawn is not offered");
                Check(Why(b, "main.bottom") != null, "the bottom: not sent");
                // owner, 2026-12-09: "a base flat top is fine": Flat Top when DeepCarve has a Base Flat Top, Face otherwise (above)
                var flatList = List(G("Face", "square_foot", All5, null, 12, "75"), G("Flat Top", "linear_foot", All5, new[] { "top" }, 12, "75"));
                var ft = SbFinishing.Build(SbFinishing.Map("Base", Part(new JObject(), Face("top", "polished"))), flatList, "12", "75", -1);
                Check(Entry(ft, "Flat Top") != null && Side(Entry(ft, "Flat Top"), "top") && Entry(ft, "Face") == null, "a base's top is Flat Top (owner, 2026-12-09)");
                var bev = SbFinishing.Build(SbFinishing.Map("Bevel", Part(new JObject(), Face("top", "polished"))), List(G("Face", "square_foot", All5, null, 12, "75"), G("Flat Top", "linear_foot", All5, new[] { "top" }, 12, "75")), "12", "75", -1);
                Check(Entry(bev, "Face") != null && Entry(bev, "Flat Top") == null, "a bevel's top is still Face (only the base changed)");
            });

            // owner, 2026-12-08: quote Q-2189-26-0002 (a serp-top tablet with chamfers on a base) went with "2 lines, 0
            // finishing". The asks exactly as sbQuoteAsksOf makes them now: every face (standard ones marked), every edge
            Try("finishing: a tablet on a base, standard finishes (owner, 2026-12-08)", () =>
            {
                JObject Std(string key, string face, string finish) { var a = Ask(key, "face", finish, ("face", face)); a["standard"] = true; return a; }
                JObject Ed(string key, string a, string b, string type, string size, string finish) => Ask(key, "edge", finish, ("faces", new JArray(a, b)), ("type", type), ("size", size));
                var tabletList = List(G("Face", "square_foot", All5, null, 13, "72"), G("Back", "square_foot", All5, null, 13, "72"),
                    G("Serp Top", "linear_foot", All5, new[] { "top" }, 13, "72"), G("Straight Side", "linear_foot", All5, new[] { "left", "right" }, 13, "72"),
                    G("Chamfers", "linear_foot", new[] { "Polish", "Steeled" }, null, 13, "72"));
                var tablet = Part(new JObject { ["top"] = "top:serp", ["topName"] = "Serp Top", ["left"] = "side:straight", ["right"] = "side:straight" },
                    Std("main.front", "front", "polished"), Std("main.back", "back", "polished"), Std("main.top", "top", "rock"), Std("main.left", "left", "rock"),
                    Std("main.right", "right", "rock"), Std("main.bottom", "bottom", "sawn"),
                    Ed("main.e_front~top", "front", "top", "edge:bevel", "2", "polished"), Ed("main.e_front~left", "front", "left", "edge:bevel", "2", "polished"),
                    Ed("main.e_front~right", "front", "right", "edge:bevel", "2", "polished"));
                var wants = SbFinishing.Map("Tablet", tablet);
                Check(wants.Count(w => w.Standard) == 6, "the standard faces are marked standard");
                var t = SbFinishing.Build(wants, tabletList, "13", "72", -1);
                Check(Entry(t, "Face") != null && Side(Entry(t, "Face"), "front") && (string)Entry(t, "Face")["type_name"] == "Polish", "tablet: a standard polished front is on the quote (Face, Polish)");
                Check(Entry(t, "Back") != null && Entry(t, "Serp Top") != null && (string)Entry(t, "Serp Top")["type_name"] == "Rock Pitch", "tablet: back, and the serp top at rock pitch");
                Check(Entry(t, "Straight Side") != null && Side(Entry(t, "Straight Side"), "left", "right"), "tablet: both rock pitch ends on one Straight Side line");
                var ch = Entry(t, "Chamfers");
                Check(ch != null && Side(ch, "top", "left", "right") && t.Keys[t.Entries.IndexOf(ch)].Count == 3, "tablet: the three front chamfers are one Chamfers line along top, left and right");
                Check(t.NotSent.Count == 0, "tablet: nothing is Add in DeepCarve (" + string.Join("; ", t.NotSent.Select(x => x.Key + " " + x.Why)) + ")");
                Check(t.Quiet.Count == 1 && t.Quiet[0].Key == "main.bottom", "tablet: the standard sawn bottom (no DeepCarve group) is left off quietly");

                var baseList = List(G("Face", "square_foot", All5, null, 12, "75"), G("Straight Side", "linear_foot", All5, new[] { "front", "back", "left", "right" }, 12, "75"),
                    G("2\" Margins", "linear_foot", new[] { "Polish", "Sawn", "Steeled" }, new[] { "front", "back", "left", "right" }, 12, "75"));
                var bp = Part(new JObject { ["kind"] = "profile" }, Std("p2.top", "top", "polished"), Std("p2.front", "front", "rock"), Std("p2.back", "back", "rock"),
                    Std("p2.left", "left", "rock"), Std("p2.right", "right", "rock"), Std("p2.bottom", "bottom", "sawn"),
                    Ed("p2.e_front~top", "front", "top", "edge:margin", "2", "polished"));
                var b = SbFinishing.Build(SbFinishing.Map("Base", bp), baseList, "12", "75", -1);
                Check(Entry(b, "Face") != null && Side(Entry(b, "Face"), "top"), "base: its polished top is on the quote");
                Check(Entry(b, "Straight Side") != null && Side(Entry(b, "Straight Side"), "front", "back", "left", "right") && (string)Entry(b, "Straight Side")["type_name"] == "Rock Pitch",
                      "base: its rock pitch sides on one Straight Side line");
                Check(Entry(b, "2\" Margins") != null && Side(Entry(b, "2\" Margins"), "front"), "base: the polished front margin is 2\" Margins on the front");
                Check(b.NotSent.Count == 0 && b.Quiet.Count == 1, "base: nothing Add in DeepCarve, the bottom left off quietly");

                // a standard face DeepCarve has no group for is never an Add in DeepCarve row; a billed one still is
                var noBack = SbFinishing.Build(SbFinishing.Map("Tablet", Part(new JObject(), Std("main.back", "back", "polished"), Face("front", "polished"))), List(G("Face", "square_foot", All5, null, 13, "72")), "13", "72", -1);
                Check(noBack.NotSent.Count == 0 && noBack.Quiet.Count == 1 && noBack.Entries.Count == 1, "a standard face missing from DeepCarve's list is left off quietly");
                var noBackBilled = SbFinishing.Build(SbFinishing.Map("Tablet", Part(new JObject(), Face("back", "polished"))), List(G("Face", "square_foot", All5, null, 13, "72")), "13", "72", -1);
                Check(noBackBilled.NotSent.Count == 1, "a billed face missing from DeepCarve's list is still Add in DeepCarve");

                // the log line says what was asked and what was held back (Q-2189-26-0002 could not be traced)
                var line = SbQuote.FinishingLine(1, "Base", bp, b);
                Check(line.Contains("quote line 2 (Base)") && line.Contains("7 finishing asked (6 standard)") && line.Contains("3 put on") && line.Contains("0 held back") && line.Contains("p2.bottom"),
                      "the log line: " + line);
                var empty = SbQuote.FinishingLine(0, "Tablet", new JObject(), new SbFinishing.Built());
                Check(empty.Contains("0 finishing asked"), "nothing asked is said: " + empty);

                // review, 2026-12-08: a bad "standard" value is counted as not standard, never stops the quote
                var odd = Part(new JObject(), Face("front", "polished"));
                ((JArray)odd["finishing"])[0]["standard"] = "maybe";
                var oddLine = SbQuote.FinishingLine(0, "Tablet", odd, new SbFinishing.Built());
                Check(oddLine.Contains("1 finishing asked") && !oddLine.Contains("standard)"), "a bad standard value: " + oddLine);

                // review, 2026-12-08: a billed face and a standard face of the same group and finish are two DeepCarve lines
                // (the billed line shows only its own price), and the front/top and back/top chamfers are two top runs
                var mixed = SbFinishing.Build(SbFinishing.Map("Base", Part(new JObject { ["kind"] = "profile" }, Face("left", "rock"), Std("p2.right", "right", "rock"))), baseList, "12", "75", -1);
                var sides = mixed.Entries.OfType<JObject>().Where(e => (string)e["group_name"] == "Straight Side").ToList();
                Check(sides.Count == 2 && sides.Any(e => Side(e, "left")) && sides.Any(e => Side(e, "right")), "a billed and a standard Straight Side are two lines (" + sides.Count + ")");
                var both = SbFinishing.Build(SbFinishing.Map("Tablet", Part(new JObject(),
                    Ed("main.e_front~top", "front", "top", "edge:bevel", "2", "polished"), Ed("main.e_back~top", "back", "top", "edge:bevel", "2", "polished"),
                    Ed("main.e_front~left", "front", "left", "edge:bevel", "2", "polished"))), tabletList, "13", "72", -1);
                var chs = both.Entries.OfType<JObject>().Where(e => (string)e["group_name"] == "Chamfers").ToList();
                Check(chs.Count == 2 && chs.Count(e => (bool)e["top"]) == 2 && chs.Count(e => (bool)e["left"]) == 1, "front/top and back/top chamfers: two Chamfers lines along the top (" + chs.Count + ")");
            });

            Try("finishing: Bevel, Slant and Flush (beta's lists)", () =>
            {
                var bevel = List(G("Face", "square_foot", All5, null, 15, "86"), G("Straight Side", "linear_foot", All5, new[] { "front", "back", "left", "right" }, 15, "86"),
                    G("Oval Top", "linear_foot", All5, null, 15, "86"), G("Oval Bevel Tops", "linear_foot", All5, null, 15, "86"),
                    G("2\" Margins", "linear_foot", new[] { "Polish", "Sawn", "Steeled" }, new[] { "front", "back", "left", "right" }, 15, "86"), G("Dowel Hole", "per_instance", new[] { "Sawn" }, null, 15, null));
                var b = SbFinishing.Build(SbFinishing.Map("Bevel", Part(new JObject { ["top"] = "top:oval" }, Face("top", "steeled"), Face("left", "polished"), Add("d1", "dowel", null, "sawn", 3))), bevel, "15", "86", -1);
                Check(Entry(b, "Oval Top") != null && Entry(b, "Face") == null && Side(Entry(b, "Oval Top"), "top"), "a bevel with an oval top: Oval Top in place of Face (never both)");
                Check(Entry(b, "Dowel Hole") != null && (int)Entry(b, "Dowel Hole")["quantity"] == 3 && (string)Entry(b, "Dowel Hole")["type_name"] == "Sawn", "dowel holes: Dowel Hole, Sawn, quantity 3");
                Check(Entry(b, "Straight Side") != null && Side(Entry(b, "Straight Side"), "left"), "a bevel end: Straight Side, left");
                var plain = SbFinishing.Build(SbFinishing.Map("Bevel", Part(new JObject { ["top"] = "top:flat" }, Face("top", "steeled"))), bevel, "15", "86", -1);
                Check(Entry(plain, "Face") != null, "a plain bevel top: Face");

                var slant = List(G("Face", "square_foot", All5, null, 14, "103"), G("Back", "square_foot", All5, null, 14, "103"), G("Flat Top", "linear_foot", All5, new[] { "top" }, 14, "103"),
                    G("Front Nosing", "linear_foot", All5, new[] { "front" }, 14, "103"), G("Straight Sides", "per_piece", All5, null, 14, "103"),
                    G("2\" Margins", "linear_foot", new[] { "Polish", "Sawn", "Steeled" }, null, 14, "103"));
                var s = SbFinishing.Build(SbFinishing.Map("Slant", Part(new JObject(), Face("face", "steeled"), Face("back", "polished"), Face("frontNosing", "polished"), Face("topNosing", "polished"),
                    Face("left", "polished"), Face("right", "polished"), Edge("face", "left", "edge:margin", "2", "polished"), Edge("face", "frontNosing", "edge:margin", "2", "polished"))), slant, "14", "103", -1);
                Check(Entry(s, "Face") != null && Side(Entry(s, "Face"), "front") && Entry(s, "Back") != null, "slant face = Face (front); back = Back");
                Check(Entry(s, "Front Nosing") != null && Side(Entry(s, "Front Nosing"), "front") && Entry(s, "Flat Top") != null && Side(Entry(s, "Flat Top"), "top"), "front nosing = Front Nosing; top nosing = Flat Top");
                var sides = Entry(s, "Straight Sides");
                Check(sides != null && (int)sides["quantity"] == 1 && Side(sides, "left", "right") && s.Entries.OfType<JObject>().Count(e => (string)e["group_name"] == "Straight Sides") == 1,
                      "slant ends: one Straight Sides line (priced per piece)");
                Check(Entry(s, "2\" Margins") != null && Side(Entry(s, "2\" Margins"), "left") && Why(s, "main.e_face~frontNosing") != null,
                      "a 2\" margin on the slant face's end: left (no allowed sides listed: any side is taken); a nosing edge: Add in DeepCarve");

                var flush = List(G("Face", "square_foot", All5, null, 16, "f4"), G("Straight Side", "linear_foot", All5, null, 16, "f4"),
                    G("Pencil Round", "linear_foot", new[] { "Polish", "Sawn" }, new[] { "front" }, 16, "f4"), G("2\" Margins", "linear_foot", new[] { "Polish", "Sawn", "Steeled" }, null, 16, "f4"),
                    G("Dowel Hole", "per_instance", new[] { "Sawn" }, null, 16, null));
                var f = SbFinishing.Build(SbFinishing.Map("Flush", Part(new JObject(), Face("top", "steeled"), Edge("front", "top", "edge:pencil", "0.5", "polished"),
                    Edge("back", "top", "edge:pencil", "0.5", "polished"), Add("d", "dowel", null, "sawn"))), flush, "16", "f4", -1);
                Check(Entry(f, "Pencil Round") != null && Side(Entry(f, "Pencil Round"), "front"), "flush pencil round on the top front edge: Pencil Round, front");
                Check(Why(f, "main.e_back~top")?.Contains("does not offer Pencil Round on the back") == true, "a side DeepCarve does not allow: Request for Quote, said plainly");
                Check(Entry(f, "Dowel Hole") != null && Entry(f, "Face") != null, "flush: Face and Dowel Hole");
                var empty = SbFinishing.Build(SbFinishing.Map("Flush", Part(new JObject(), Face("top", "steeled"))), new JObject { ["entries"] = new JArray() }, "16", "f4", -1);
                Check(empty.Entries.Count == 0 && Why(empty, "main.top")?.Contains("DeepCarve has no Face") == true, "a group DeepCarve does not have: Add in DeepCarve");
            });

            Try("finishing: the price check and its answer", () =>
            {
                JObject Line(double total, params JObject[] fin) => new JObject { ["line_item_no"] = 1, ["granite_total_price"] = total, ["finishing"] = new JArray(fin), ["service"] = new JArray() };
                JObject F(string group, double total) => new JObject { ["group_name"] = group, ["type_name"] = "Polish", ["front"] = true, ["total_price"] = total, ["quantity"] = 1 };
                Check(SbQuote.SafeCheckBody(new JArray(Line(-1, F("Face", -1), F("Back", -1)))), "finishing at -1 on a -1 line: safe to send");
                Check(!SbQuote.SafeCheckBody(new JArray(Line(-1, F("Face", 0)))), "a $0 finishing (beta's 2\" margins) could match and save a quote: never sent");
                var adj = Line(-1); ((JArray)adj["service"]).Add(new JObject { ["is_price_adjustment"] = true, ["total_price"] = -25, ["adjusted_price"] = 25 });
                Check(SbQuote.SafeCheckBody(new JArray(adj)), "a price adjustment kept from the site keeps its own value");
                var svc = Line(-1); ((JArray)svc["service"]).Add(new JObject { ["total_price"] = 30 });
                Check(!SbQuote.SafeCheckBody(new JArray(svc)), "a service with a price on it: never the first call");

                // 409: finishings by ref (0-based), in another order
                var items = new JArray(Line(-1, F("Face", -1), F("Back", -1)));
                var ans = JArray.Parse("[ { lineRef: 1, stoneTotal: 2964.82, finishings: [ { ref: 1, total: 120.5 }, { ref: 0, total: 300 } ], services: [] } ]");
                Check(SbSiteBook.FillTotals(items, ans) && (double)items[0]["finishing"][0]["total_price"] == 300 && (double)items[0]["finishing"][1]["total_price"] == 120.5,
                      "finishing totals by ref, whatever order DeepCarve answers in");
                items = new JArray(Line(-1, F("Face", -1), F("Back", -1)));
                Check(SbSiteBook.FillTotals(items, JArray.Parse("[ { lineRef: 1, stoneTotal: 10, finishings: [ { ref: 1, total: 1 }, { ref: 2, total: 2 } ] } ]")) && (double)items[0]["finishing"][1]["total_price"] == 2,
                      "1-based refs read the same");
                items = new JArray(Line(-1, F("Face", -1), F("Back", -1)));
                Check(!SbSiteBook.FillTotals(items, JArray.Parse("[ { lineRef: 1, stoneTotal: 10, finishings: [ { ref: 0, total: 1 } ] } ]")) && (double)items[0]["granite_total_price"] == -1,
                      "a finishing with no answer: nothing is filled, nothing is sent");
                Check(!SbSiteBook.FillTotals(new JArray(Line(-1, F("Face", -1))), JArray.Parse("[ { lineRef: 1, stoneTotal: 10, finishings: [ { ref: 0 } ] } ]")), "a finishing answer with no total: not read");
                Check(!SbSiteBook.FillTotals(new JArray(Line(-1)), JArray.Parse("[ { lineRef: 1, stoneTotal: 10, finishings: [ { ref: 0, total: 5 } ] } ]")), "an answer for finishing never sent: not read");
                Check(SbSiteBook.ByRank(JArray.Parse("[ { total: 1 }, { total: 2 } ]"), 2)?[1] == 2 && SbSiteBook.ByRank(JArray.Parse("[ { ref: 0, total: 1 }, { ref: 0, total: 2 } ]"), 2) == null,
                      "no refs: in order; a ref given twice: not read");
                Check(SbQuote.FinishNote(2, 1).StartsWith("2 finishing lines are on the quote. 1 finishing line is not on the quote (it says Add in DeepCarve)") && SbQuote.FinishNote(0, 0) == SbQuote.NotSentYet,
                      "the note counts the finishing lines");
            });

            Try("finishing: revisions (Keep / Replace)", () =>
            {
                var mine = new JObject { ["group_name"] = "Face", ["type_name"] = "Steeled", ["front"] = 1, ["back"] = 0, ["top"] = false, ["quantity"] = "1", ["total_price"] = "300.00" };
                var sentEntry = new JObject { ["group_name"] = "Face", ["type_name"] = "Steeled", ["front"] = true, ["back"] = false, ["top"] = false, ["bottom"] = false, ["left"] = false, ["right"] = false, ["quantity"] = 1 };
                Check(SbFinishing.Sig(mine) == SbFinishing.Sig(sentEntry), "a finishing read back (1/0, text) has the same signature as the one sent");
                var site = new JObject { ["group_name"] = "Serp Top", ["type_name"] = "Polish", ["top"] = true, ["quantity"] = 1, ["total_price"] = 90 };
                var have = new JArray(new JObject { ["order_line_item_id"] = 7, ["finishing"] = new JArray(mine, site),
                    ["service"] = new JArray(new JObject { ["service_type_name"] = "Additional Character", ["quantity"] = 10, ["total_price"] = 30 },
                                             new JObject { ["is_price_adjustment"] = true, ["price_adjustment_type"] = "Discount", ["adjusted_price"] = 25 }) });
                var sent = new JArray(); sent.Add(new JArray(SbFinishing.Sig(sentEntry)));   // one list per line (as SentSigs keeps it)
                var extras = SbSiteBook.SiteExtras(have, sent);
                Check(extras.Count == 3 && extras[0].Words == "Serp Top, Polish (top)" && extras[1].Words == "Additional Character x 10" && extras[2].Words == "Discount",
                      "the site's rows are listed in plain words; the add-on's own Face line is not: " + string.Join(" | ", extras.Select(x => x.Words)));
                Check(SbSiteBook.SiteExtras(have, null).Count == 4, "a quote link with no record of what was sent: every row is asked about");
                Check(SbSiteBook.ExtrasSig(extras) == SbSiteBook.ExtrasSig(SbSiteBook.SiteExtras(have, sent)) && SbSiteBook.ExtrasSig(extras) != SbSiteBook.ExtrasSig(SbSiteBook.SiteExtras(have, null)),
                      "the answer is tied to the rows asked about");
                var own = (JObject)sentEntry.DeepClone(); own["total_price"] = -1;
                var items = new JArray(new JObject { ["granite_total_price"] = -1, ["finishing"] = new JArray(own), ["service"] = new JArray() });
                Check(SbQuote.KeepExtras(items, extras) && ((JArray)items[0]["finishing"]).Count == 2 && (double)items[0]["finishing"][1]["total_price"] == -1
                      && (double)items[0]["service"][0]["total_price"] == -1 && items[0]["service"][1]["total_price"] == null && (double)items[0]["service"][1]["adjusted_price"] == 25,
                      "Keep: the site's finishing and services go back at -1 (priced again); the discount keeps its value");
                Check(SbQuote.SafeCheckBody(items), "the kept rows still make a safe price check");
                // the add-on's own row read back in another form (sides as "1"/"0", another side on, quantity "1.00"): listed, but
                // Keep never adds it next to the same finishing sent now (it would be billed twice)
                var odd = new JObject { ["group_name"] = "face ", ["type_name"] = "STEELED", ["front"] = "1", ["back"] = "0", ["top"] = 1, ["quantity"] = "1.00", ["total_price"] = "300.00" };
                var have2 = new JArray(new JObject { ["order_line_item_id"] = 7, ["finishing"] = new JArray(odd, site.DeepClone()) });
                var ex3 = SbSiteBook.SiteExtras(have2, sent);
                var items2 = new JArray(new JObject { ["granite_total_price"] = -1, ["finishing"] = new JArray(own.DeepClone()), ["service"] = new JArray() });
                // round 6 review: the front sent now is never added twice, but the other side on it (top) is kept, on its own
                Check(ex3.Count == 2 && SbQuote.KeepExtras(items2, ex3, out var same, out _, out var otherSides, out _) && same == 0 && otherSides == 1
                      && ((JArray)items2[0]["finishing"]).Count == 3
                      && !(bool)items2[0]["finishing"][1]["front"] && (int)items2[0]["finishing"][1]["top"] == 1 && (double)items2[0]["finishing"][1]["total_price"] == -1
                      && (string)items2[0]["finishing"][2]["group_name"] == "Serp Top",
                      "Keep: a site row with the same group and finish as one sent now is kept for its other sides only; the other site row is kept");
                var apart = new JArray(new JObject { ["adjustments"] = new JArray(new JObject { ["name"] = "Discount" }) });
                var ex2 = SbSiteBook.SiteExtras(apart, null);
                Check(ex2.Count == 1 && !SbQuote.KeepExtras(new JArray(new JObject { ["granite_total_price"] = -1 }), ex2), "adjustments read in a list of their own cannot be kept from here");
            });

            Try("finishing: Keep after the round 6 review (own list, other sides, rows removed on the site)", () =>
            {
                JObject Fin(string g, string t, bool front, bool back, int q) => new JObject { ["group_name"] = g, ["type_name"] = t, ["front"] = front, ["back"] = back,
                    ["top"] = false, ["bottom"] = false, ["left"] = false, ["right"] = false, ["quantity"] = q, ["total_price"] = -1 };
                SbFinishing.Built Own(params JObject[] rows)
                {
                    var bb = new SbFinishing.Built();
                    foreach (var r in rows) { bb.Entries.Add(r); bb.Keys.Add(new List<string> { "key:" + (string)r["group_name"] }); }
                    return bb;
                }
                SbSiteBook.Extra X(JObject row) => new SbSiteBook.Extra { Line = 0, Kind = "finishing", Row = row, Words = (string)row["group_name"] };

                // 1. a kept site row never grows the builder's own list: the signatures and price lines are the add-on's rows only
                var b = Own(Fin("2\" Margins", "Polish", true, false, 1));
                var items = new JArray(new JObject { ["granite_total_price"] = -1 });
                SbQuote.PutFinishing((JObject)items[0], b);
                var oval = new JObject { ["group_name"] = "Oval Bevel Tops", ["type_name"] = "Polish", ["top"] = true, ["quantity"] = 1, ["total_price"] = 90 };
                Check(SbQuote.KeepExtras(items, new List<SbSiteBook.Extra> { X(oval) }) && ((JArray)items[0]["finishing"]).Count == 2 && b.Entries.Count == 1 && b.Keys.Count == 1,
                      "Keep adds the site row to the line, not to the builder's own list");
                var sigs = SbQuote.SentSigs(items, new List<SbFinishing.Built> { b });
                Check(((JArray)sigs[0]).Count == 1 && (string)sigs[0][0] == SbFinishing.Sig((JObject)b.Entries[0]), "only the add-on's own row is remembered as sent");
                items[0]["finishing"][0]["total_price"] = 93.6; items[0]["finishing"][1]["total_price"] = 90;
                var ft = SbQuote.FinishTotals(items, new List<SbFinishing.Built> { b });
                Check(ft.Count == 1 && (double)JObject.FromObject(ft[0])["total"] == 93.6, "the price lines read the add-on's row only (no error past its list)");

                // 2. same group and finish: the same only when its sides are among those sent and its number is no larger
                var items2 = new JArray(new JObject { ["granite_total_price"] = -1 });
                SbQuote.PutFinishing((JObject)items2[0], Own(Fin("2\" Margins", "Polish", true, false, 1)));
                var both = Fin("2\" Margins", "Polish", true, true, 1); both["total_price"] = 187.2;
                var front = Fin("2\" Margins", "Polish", true, false, 1); front["total_price"] = 93.6;
                var backOnly = Fin("2\" Margins", "Polish", false, true, 1); backOnly["total_price"] = 93.6;
                Check(SbQuote.KeepExtras(items2, new List<SbSiteBook.Extra> { X(both), X(front), X(backOnly) }, out var same, out _, out var other, out var larger)
                      && same == 1 && other == 1 && larger == 0 && ((JArray)items2[0]["finishing"]).Count == 3
                      && (bool)items2[0]["finishing"][1]["back"] && !(bool)items2[0]["finishing"][1]["front"] && (double)items2[0]["finishing"][1]["total_price"] == -1
                      && (bool)items2[0]["finishing"][2]["back"],
                      "a site row on the front and back is kept for the back only; one on the front is the same; one on the back is kept");
                var items3 = new JArray(new JObject { ["granite_total_price"] = -1 });
                SbQuote.PutFinishing((JObject)items3[0], Own(Fin("Shell Rock", "Rock Pitch", false, false, 1)));
                Check(SbQuote.KeepExtras(items3, new List<SbSiteBook.Extra> { X(Fin("Shell Rock", "Rock Pitch", false, false, 3)) }, out var same3, out _, out _, out var larger3)
                      && same3 == 0 && larger3 == 1 && ((JArray)items3[0]["finishing"]).Count == 2, "a larger number of the same finishing is kept as its own row, and said");

                // 3. rows this PC sent that were deleted on the site: found when this revision would put them back
                var face = Fin("Face", "Steeled", true, false, 1);
                var b4 = Own(face, Fin("Serp Top", "Polish", false, false, 1));
                var items4 = new JArray(new JObject { ["granite_total_price"] = -1 });
                SbQuote.PutFinishing((JObject)items4[0], b4);
                var star = new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 1, ["total_price"] = -1 };
                items4[0]["service"] = new JArray(star);
                var plan = new SbServices.Plan { Count = new[] { 1 } };
                plan.Added.Add((0, "Starburst", "Starburst is on the quote.")); plan.Said.Add("Starburst is on the quote.");
                // one list per line (new JArray(JArray) would copy the list, not nest it)
                var sent = new JArray { new JArray(SbFinishing.Sig(face), SbFinishing.Sig((JObject)b4.Entries[1])) };
                var sentSvc = new JArray { new JArray(SbServices.Sig(star)) };
                var have = new JArray(new JObject { ["finishing"] = new JArray(b4.Entries[1].DeepClone()), ["service"] = new JArray() });   // Face and Starburst deleted
                var gone = SbSiteBook.SiteRemoved(have, sent, sentSvc, items4, new[] { b4.Keys.Count }, plan.Count);
                Check(gone.Count == 2 && gone[0].Words == "Face, Steeled (front)" && gone[0].Row == 0 && gone[1].Kind == "service" && gone[1].Words == "Starburst",
                      "a finishing row and a service deleted on the site are found: " + string.Join(" | ", gone.Select(g => g.Words)));
                Check(SbSiteBook.SiteRemoved(have, null, null, items4, new[] { b4.Keys.Count }, plan.Count).Count == 0, "a link with no signatures finds none");
                Check(SbSiteBook.SiteRemoved(new JArray(new JObject { ["finishing"] = new JArray(face.DeepClone(), b4.Entries[1].DeepClone()), ["service"] = new JArray(star.DeepClone()) }),
                      sent, sentSvc, items4, new[] { b4.Keys.Count }, plan.Count).Count == 0, "nothing deleted: none found");
                var off = SbQuote.TakeOffGone(items4, new List<SbFinishing.Built> { b4 }, plan, gone, "Q-1");
                Check(off.Count == 1 && ((JArray)items4[0]["finishing"]).Count == 1 && (string)items4[0]["finishing"][0]["group_name"] == "Serp Top"
                      && b4.Keys.Count == 1 && b4.Entries.Count == 1 && ((JArray)items4[0]["service"]).Count == 0 && plan.Count[0] == 0 && plan.Added.Count == 0 && plan.Said.Count == 0,
                      "Keep takes the deleted rows off the line, the builder's list and the service plan");
                Check(SbQuote.SafeCheckBody(items4), "what is left still makes a safe price check");

                // round 7 review: two pieces with a Starburst each; the Base's row is taken off, so the Die's sentence
                // stays and gets the Die's price (by name alone, the Die's sentence went and the Base's got its price)
                var two = new JArray(new JObject { ["granite_total_price"] = -1 }, new JObject { ["granite_total_price"] = -1 });
                var sDie = new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 1, ["total_price"] = 350 };
                var sBase = new JObject { ["service_type_name"] = "Starburst", ["quantity"] = 1, ["total_price"] = 350 };
                two[0]["service"] = new JArray(sDie); two[1]["service"] = new JArray(sBase);
                var p2 = new SbServices.Plan { Count = new[] { 1, 1 } };
                var dieSaid = "Starburst on Die is on the quote.";
                var baseSaid = "Starburst on Base is on the quote.";
                p2.Added.Add((0, "Starburst", dieSaid)); p2.Said.Add(dieSaid);
                p2.Added.Add((1, "Starburst", baseSaid)); p2.Said.Add(baseSaid);
                SbServices.TakeOff(two, p2, 1, 0);
                SbServices.SayPrices(two, p2);
                Check(p2.Said.Count == 1 && p2.Said[0] == "Starburst on Die: $350.00 (DeepCarve's price).",
                      "the Base's Starburst taken off: the Die's sentence stays with the Die's price: " + string.Join(" | ", p2.Said));
            });

            Try("copied stones get their own id", () =>
            {
                // a two-part stone copied once on page 1 (the copy in front: lower ZOrder), and the same stone on a layout page
                var parts = new List<(int, int, string)> { (1, 10, "die"), (1, 9, "base"), (1, 2, "die"), (1, 1, "base"), (2, 5, "die"), (2, 4, "base") };
                var n = SbQuote.CopyNumbers(parts);
                Check(n.SequenceEqual(new[] { 0, 0, 1, 1, 0, 0 }), "the back-most parts keep the id; the copy's parts are copy 1; a layout page is the same stone: " + string.Join(",", n));
                var three = SbQuote.CopyNumbers(new List<(int, int, string)> { (1, 3, "die"), (1, 2, "die"), (1, 1, "die") });
                Check(three.SequenceEqual(new[] { 0, 1, 2 }) && SbQuote.CopyNumbers(null).Length == 0, "two copies: copies 1 and 2");
            });

            return fails;
        }
    }
}
