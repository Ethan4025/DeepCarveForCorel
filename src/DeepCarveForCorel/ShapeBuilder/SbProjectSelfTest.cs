using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Shape Builder project kept in the drawing (SbProject, owner 2026-12-09), checked without CorelDRAW
    /// (tools\check-build.ps1 runs it: 'SbProjectSelfTest' is in its list): packing and unpacking (compressed, chunk edges at
    /// exactly 30,000 and 30,001 characters, a bad checksum, the 4 MB cap), which side wins (Undo, a stone no longer drawn,
    /// quote links: newer wins both ways, a tie goes to the file, the loser is kept), the whitelist (no customer's personal
    /// data) and grouping the part tags of a drawing. Reads no settings, no files, never calls DeepCarve.
    /// </summary>
    internal static class SbProjectSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.GetType().Name + " " + ex.Message); } }
            string Round(SbProject.Packed p, out string why) => SbProject.Unpack(p.Header, i => i < p.Chunks.Count ? p.Chunks[i] : null, out why);

            Try("pack and unpack", () =>
            {
                var small = new JObject { ["v"] = 1, ["stones"] = new JArray() }.ToString(Formatting.None);
                var p = SbProject.Pack(small);
                Check(p != null && (string)p.Header["enc"] == "json" && p.Chunks.Count == 1, "a small project is kept as plain JSON in one part");
                Check(Round(p, out _) == small, "a small project does not come back the same");
                // a large one (over 16 KB) is compressed, and still comes back the same
                var rnd = new Random(7);
                var sb = new StringBuilder();
                for (int i = 0; i < 60000; i++) sb.Append((char)('a' + rnd.Next(26)));
                var big = new JObject { ["v"] = 1, ["blob"] = sb.ToString() }.ToString(Formatting.None);
                var pb = SbProject.Pack(big);
                Check(pb != null && (string)pb.Header["enc"] == "gz64", "a project over 16 KB is not compressed");
                Check(pb != null && pb.Chunks.All(c => c.Length <= SbProject.ChunkChars), "a part is longer than 30,000 characters");
                Check(pb != null && Round(pb, out _) == big, "a compressed project does not come back the same");
                // the chunk edges, uncompressed
                var at30000 = new string('x', SbProject.ChunkChars);
                var p0 = SbProject.Pack(at30000, false);
                Check(p0.Chunks.Count == 1 && p0.Chunks[0].Length == 30000, "exactly 30,000 characters is not one part");
                Check(Round(p0, out _) == at30000, "30,000 characters do not come back the same");
                var at30001 = at30000 + "y";
                var p1 = SbProject.Pack(at30001, false);
                Check(p1.Chunks.Count == 2 && p1.Chunks[1] == "y", "30,001 characters are not two parts (the second of one character)");
                Check(Round(p1, out _) == at30001, "30,001 characters do not come back the same");
                // a part missing, a part from an older write, a wrong checksum: never read as the project
                Check(SbProject.Unpack(p1.Header, i => i == 0 ? p1.Chunks[0] : null, out var why1) == null && why1.Contains("missing"), "a missing part is not refused");
                Check(SbProject.Unpack(p1.Header, i => i == 0 ? p1.Chunks[0] : "z", out _) == null, "a stale part is not refused");
                var badSha = (JObject)p1.Header.DeepClone(); badSha["sha256"] = new string('0', 64);
                Check(SbProject.Unpack(badSha, i => p1.Chunks[i], out var why2) == null && why2.Contains("checksum"), "a bad checksum is not refused");
                Check(SbProject.Unpack(null, i => null, out _) == null, "no header is read as a project");
                var v2 = (JObject)p.Header.DeepClone(); v2["v"] = 2;
                Check(SbProject.Unpack(v2, i => p.Chunks[i], out _) == null, "an unknown version is read");
            });

            Try("the 4 MB cap", () =>
            {
                var huge = new string('q', SbProject.MaxPacked + 1);
                Check(SbProject.Pack(huge, false) == null, "a project over 4 MB is packed");
                var proj = new JObject { ["v"] = 1, ["stones"] = new JArray(new JObject { ["stone"] = "s1", ["name"] = "Smith", ["rev"] = 3, ["piece"] = new JObject { ["big"] = "x" }, ["types"] = new JArray(1) }), ["conflicts"] = new JArray(new JObject { ["stone"] = "s1", ["what"] = "design" }) };
                var h = SbProject.Heads(proj);
                var s = (JObject)((JArray)h["stones"])[0];
                Check(s["piece"] == null && s["types"] == null && (bool?)s["headOnly"] == true && (string)s["name"] == "Smith" && (long?)s["rev"] == 3, "the cut project does not keep only each stone's head");
                Check(h["conflicts"] == null, "the cut project keeps its conflicts");
                // a stone no longer drawn keeps its design (no part tag holds it any more)
                var gone = new JObject { ["v"] = 1, ["stones"] = new JArray(new JObject { ["stone"] = "s2", ["notDrawn"] = true, ["piece"] = new JObject { ["big"] = "y" } }) };
                var hg = (JObject)((JArray)SbProject.Heads(gone)["stones"])[0];
                Check(hg["piece"] != null && hg["headOnly"] == null, "the cut project drops the design of a stone no longer drawn");
                // the cut project compares equal to itself once read back (Save does not write it again each time)
                Check(SbProject.Content(SbProject.Heads(proj)) == SbProject.Content(SbProject.Clean(SbProject.Heads(proj))), "the cut project does not compare equal read back");
            });

            Try("two chunk sets and the shop", () =>
            {
                Check(SbProject.ChunkKey(0, 3) == SbProject.HeaderKey + ".3" && SbProject.ChunkKey(1, 3) == SbProject.HeaderKey + ".b3", "the chunk sets' keys are not apart");
                Check(SbProject.SetOf(null) == 0 && SbProject.SetOf(new JObject()) == 0 && SbProject.SetOf(new JObject { ["set"] = 1 }) == 1, "the header's chunk set is not read");
                // a write that stops after some chunks of the new set: the old header still reads its whole old set
                var oldP = SbProject.Pack(new string('a', 40000), false); oldP.Header["set"] = 0;
                var newP = SbProject.Pack(new string('b', 70000), false);
                var store = new Dictionary<string, string>();
                for (int i = 0; i < oldP.Chunks.Count; i++) store[SbProject.ChunkKey(0, i)] = oldP.Chunks[i];
                store[SbProject.ChunkKey(1, 0)] = newP.Chunks[0];   // stopped here
                var back = SbProject.Unpack(oldP.Header, i => store.TryGetValue(SbProject.ChunkKey(SbProject.SetOf(oldP.Header), i), out var c) ? c : null, out var why);
                Check(back == new string('a', 40000), "a write stopped half way spoils the last good project: " + why);
                Check(SbProject.SameShop(new JObject { ["shop"] = "abc" }, "abc") && !SbProject.SameShop(new JObject { ["shop"] = "abc" }, "xyz")
                    && !SbProject.SameShop(new JObject(), "abc") && !SbProject.SameShop(new JObject { ["shop"] = "abc" }, null) && !SbProject.SameShop(null, "abc"),
                    "the file's quote links would be copied for another shop");
                Check(SbProject.Clean(new JObject { ["shop"] = "abc", ["stones"] = new JArray() })["shop"]?.ToString() == "abc", "the shop mark is not kept");
            });

            Try("a time read with date parsing keeps its precision", () =>
            {
                // tools.json is read with date parsing (ToolSettings): the time must stay a full UTC time, never "12/09/2026 09:31:00"
                var parsed = JObject.Parse(@"{ ""quote"":""Q-1"", ""version"":2, ""at"":""2026-12-09T09:31:00.1234567Z"" }");
                Check(parsed["at"].Type == JTokenType.Date, "the check needs a Date token");
                var at = SbProject.Str(parsed, "at");
                Check(at == "2026-12-09T09:31:00.1234567Z", "the time lost its precision: " + at);
                var a = JObject.Parse(@"{ ""at"":""2026-12-09T09:31:00.100Z"" }"); var b = JObject.Parse(@"{ ""at"":""2026-12-09T09:31:00.900Z"" }");
                Check(SbProject.When(SbProject.Str(b, "at")) > SbProject.When(SbProject.Str(a, "at")), "two edits in the same second tie");
                // the merge: this PC's later edit in the same second wins over the file's
                var file = new JObject { ["v"] = 1, ["stones"] = new JArray(new JObject { ["stone"] = "A", ["rev"] = 1, ["piece"] = new JObject { ["n"] = 1 },
                    ["quote"] = new JObject { ["quote"] = "Q-1", ["version"] = 1, ["at"] = "2026-12-09T09:31:00.100Z" } }) };
                var local = JObject.Parse(@"{ ""quote"":""Q-1"", ""version"":2, ""at"":""2026-12-09T09:31:00.900Z"" }");
                var m = SbProject.Merge(file, new List<SbProject.TagStone>(), k => local);
                var q = ((JArray)m.Project["stones"])[0]["quote"];
                Check((long?)q?["version"] == 2 && (string)q["at"] == "2026-12-09T09:31:00.9000000Z", "this PC's newer quote in the same second lost: " + q?.ToString(Formatting.None));
            });

            Try("the whitelist keeps no personal data", () =>
            {
                var dirty = JObject.Parse(@"{ ""v"":1, ""rev"":4, ""email"":""a@b.c"", ""client_name"":""Pat"", ""stones"":[ { ""stone"":""s1"", ""name"":""Tablet"", ""phone"":""555"",
                    ""address"":""1 Road"", ""piece"":{""name"":""Tablet""}, ""quote"":{""quote"":""Q-1"",""version"":2,""client_email"":""x@y.z"",""client_name"":""Pat"",""at"":""2026-12-09T09:00:00Z""},
                    ""customerLinkId"":{""org"":""o1"",""contact"":""c1"",""name"":""Pat"",""email"":""p@q.r""}, ""orderLinkId"":""1234"", ""faces"":[{""key"":""front"",""pageName"":""Front"",""fileName"":""C:\\x""}] } ] }");
                var c = SbProject.Clean(dirty).ToString(Formatting.None);
                foreach (var bad in new[] { "a@b.c", "Pat", "555", "1 Road", "x@y.z", "p@q.r", "client_", "email", "phone", "address", "fileName" })
                    Check(!c.Contains(bad), "the project keeps \"" + bad + "\"");
                foreach (var good in new[] { "\"quote\":\"Q-1\"", "\"org\":\"o1\"", "\"contact\":\"c1\"", "\"orderLinkId\":\"1234\"", "\"key\":\"front\"", "\"rev\":4" })
                    Check(c.Contains(good), "the project lost " + good);
            });

            Try("grouping the drawing's part tags", () =>
            {
                string Tag(string stone, string part, bool primary, string pieceName, long rev, string at, string builder = "sb", string view = null)
                {
                    var o = new JObject { ["stone"] = stone, ["part"] = part, ["builder"] = builder, ["name"] = part, ["piece"] = new JObject { ["name"] = pieceName }, ["types"] = new JArray() };
                    if (primary) o["primary"] = true;
                    if (rev > 0) o["rev"] = rev;
                    if (at != null) o["at"] = at;
                    if (view != null) o["view"] = view;
                    return o.ToString(Formatting.None);
                }
                var tags = new List<(string, string)>
                {
                    ("Page 1", Tag("A", "die", false, "Other", 2, "2026-12-09T09:00:00Z")),
                    ("Page 1", Tag("A", "base", true, "Smith", 3, "2026-12-09T10:00:00Z")),
                    ("Page 1", Tag("A", "end-view", false, "Ignored", 1, null, view: "end")),
                    ("Page 2", Tag("B", "die", false, "Jones", 0, null)),
                    ("Page 2", Tag("B", "base", false, "Jones", 0, null)),
                    ("Page 2", Tag("B", "vase", false, "Odd", 0, null)),
                    ("Page 2", Tag("C", "die", false, "Old", 0, null, builder: null)),
                    ("Page 2", "not json")
                };
                var g = SbProject.GroupTags(tags);
                Check(g.Count == 2 && g[0].Stone == "A" && g[1].Stone == "B", "the stones are not A and B: " + string.Join(",", g.Select(x => x.Stone)));
                var a = g.FirstOrDefault(x => x.Stone == "A");
                Check(a != null && (string)a.Piece?["name"] == "Smith", "stone A does not take its primary part's design");
                Check(a != null && a.Rev == 3 && a.At == "2026-12-09T10:00:00Z", "stone A's rev/at are not the newest of its parts");
                Check(a != null && a.Parts.Count == 2, "stone A's end view is counted as a part");
                var b = g.FirstOrDefault(x => x.Stone == "B");
                Check(b != null && (string)b.Piece?["name"] == "Jones" && b.Name == "Jones", "stone B does not take the design most parts carry");
            });

            Try("which side wins", () =>
            {
                SbProject.TagStone Drawn(string id, string name, long rev, string at)
                    => new SbProject.TagStone { Stone = id, Name = name, Rev = rev, At = at, Piece = new JObject { ["name"] = name, ["rev"] = rev }, Types = new JArray() };
                JObject FileWith(params JObject[] stones) => new JObject { ["v"] = 1, ["rev"] = 7, ["stones"] = new JArray(stones) };
                JObject FileStone(string id, string name, long rev, string at, JObject quote = null)
                {
                    var o = new JObject { ["stone"] = id, ["name"] = name, ["rev"] = rev, ["at"] = at, ["piece"] = new JObject { ["name"] = name, ["rev"] = rev }, ["types"] = new JArray() };
                    if (quote != null) o["quote"] = quote;
                    return o;
                }
                JObject Q(string no, int v, string at) => new JObject { ["quote"] = no, ["version"] = v, ["at"] = at };
                JObject StoneOf(SbProject.Merged m, string id) => ((JArray)m.Project["stones"]).OfType<JObject>().FirstOrDefault(x => (string)x["stone"] == id);

                // the same: nothing changes, nothing is noted
                var same = SbProject.Merge(FileWith(FileStone("A", "Smith", 5, "2026-12-09T09:00:00Z")), new[] { Drawn("A", "Smith", 5, "2026-12-09T09:00:00Z") }, k => null);
                Check(!same.Changed || same.Notes.Count == 0, "the same stone is noted");
                Check(same.Notes.Count == 0 && StoneOf(same, "A") != null && (long)StoneOf(same, "A")["rev"] == 5, "the same stone is not kept as it is");

                // Undo: the drawing has rev 5, the file rev 7 with another design: the drawing wins, the file's is kept
                var undo = SbProject.Merge(FileWith(FileStone("A", "Smith", 7, "2026-12-09T09:31:00Z")), new[] { Drawn("A", "Smith", 5, "2026-12-09T09:00:00Z") }, k => null);
                var ua = StoneOf(undo, "A");
                Check(ua != null && (long)ua["rev"] == 5 && (long?)ua["piece"]?["rev"] == 5, "after Undo the drawing's design does not win");
                Check(undo.Project["conflicts"] is JArray uc && uc.Count == 1 && (long?)uc[0]["rev"] == 7 && (long?)uc[0]["piece"]?["rev"] == 7, "after Undo the file's design is not kept in conflicts");
                Check(undo.Notes.Any(n => n.Contains("probably Undo")), "after Undo the page is not told");
                Check(undo.Log.Any(l => l.Contains("rev 5") && l.Contains("rev 7")), "the Undo decision is not logged with both revs");

                // a normal update (the drawing is newer): taken, no conflict
                var upd = SbProject.Merge(FileWith(FileStone("A", "Smith", 4, "2026-12-09T09:00:00Z")), new[] { Drawn("A", "Smith", 5, "2026-12-09T09:10:00Z") }, k => null);
                Check((long)StoneOf(upd, "A")["rev"] == 5 && upd.Project["conflicts"] == null && upd.Notes.Count == 0, "a newer drawing makes a conflict");

                // a file that kept only the stone's head (over the size cap): the drawing's design is taken, no conflict
                var headOnly = FileStone("A", "Smith", 5, "x"); headOnly.Remove("piece");
                var ho = SbProject.Merge(FileWith(headOnly), new[] { Drawn("A", "Smith", 5, "x") }, k => null);
                Check(StoneOf(ho, "A")?["piece"] != null && ho.Project["conflicts"] == null && ho.Notes.Count == 0, "a head-only stone does not take the drawing's design quietly");

                // a stone in the file not drawn any more: kept, marked, said
                var gone = SbProject.Merge(FileWith(FileStone("A", "Smith", 4, "2026-12-09T09:00:00Z"), FileStone("B", "Jones", 6, "2026-12-09T09:20:00Z")), new[] { Drawn("A", "Smith", 4, "2026-12-09T09:00:00Z") }, k => null);
                var gb = StoneOf(gone, "B");
                Check(gb != null && (bool?)gb["notDrawn"] == true && gb["piece"] != null, "a stone no longer drawn is dropped or loses its design");
                Check(gone.Notes.Any(n => n == "Jones is no longer drawn. Redraw it or remove it from the list."), "a stone no longer drawn is not said");

                // drawn but not in the file (an old drawing, a copied stone): added
                var added = SbProject.Merge(null, new[] { Drawn("C", "Lee", 0, null) }, k => null);
                Check(StoneOf(added, "C") != null && added.Changed, "a drawn stone is not added");

                // quotes: newer at wins, both ways; a tie goes to the file; the loser is kept
                var fileNewer = SbProject.Merge(FileWith(FileStone("A", "Smith", 5, "x", Q("Q-9", 3, "2026-12-09T10:00:00Z"))), new[] { Drawn("A", "Smith", 5, "x") },
                    k => k == SbQuote.StoneKeyOf("A") ? Q("Q-9", 2, "2026-12-09T09:00:00Z") : null);
                Check((long?)StoneOf(fileNewer, "A")["quote"]?["version"] == 3, "the file's newer quote does not win");
                Check(fileNewer.LocalPut.Any(x => x.Key == SbQuote.StoneKeyOf("A") && (long?)x.Quote["version"] == 3), "the file's newer quote is not put on this PC");
                Check(fileNewer.LocalOlder.Any(x => x.Key == SbQuote.StoneKeyOf("A") + ".older" && (long?)x.Quote["version"] == 2), "this PC's older quote is not kept under .older");

                var localNewer = SbProject.Merge(FileWith(FileStone("A", "Smith", 5, "x", Q("Q-9", 2, "2026-12-09T09:00:00Z"))), new[] { Drawn("A", "Smith", 5, "x") },
                    k => Q("Q-9", 4, "2026-12-09T11:00:00Z"));
                Check((long?)StoneOf(localNewer, "A")["quote"]?["version"] == 4 && localNewer.Changed, "this PC's newer quote does not win");
                Check(localNewer.Project["conflicts"] is JArray lc && lc.Any(c => (string)c["what"] == "quote" && (long?)c["quote"]?["version"] == 2), "the file's older quote is not kept in conflicts");
                Check(localNewer.LocalPut.Count == 0, "this PC's newer quote is overwritten");

                var tie = SbProject.Merge(FileWith(FileStone("A", "Smith", 5, "x", Q("Q-9", 5, "2026-12-09T09:00:00Z"))), new[] { Drawn("A", "Smith", 5, "x") },
                    k => Q("Q-8", 1, "2026-12-09T09:00:00Z"));
                Check((string)StoneOf(tie, "A")["quote"]?["quote"] == "Q-9", "a tie does not go to the file");

                var newPc = SbProject.Merge(FileWith(FileStone("A", "Smith", 5, "x", Q("Q-9", 2, "2026-12-09T09:00:00Z"))), new[] { Drawn("A", "Smith", 5, "x") }, k => null);
                Check(newPc.LocalPut.Any(x => (string)x.Quote["quote"] == "Q-9"), "on a new PC the file's quote is not remembered (a second quote would be made)");

                var onlyLocal = SbProject.Merge(FileWith(FileStone("A", "Smith", 5, "x")), new[] { Drawn("A", "Smith", 5, "x") }, k => Q("Q-7", 1, "2026-12-09T09:00:00Z"));
                Check((string)StoneOf(onlyLocal, "A")["quote"]?["quote"] == "Q-7" && onlyLocal.Changed, "this PC's quote is not taken into the file");

                // conflicts are capped at the last 5
                var many = FileWith(FileStone("A", "Smith", 9, "x"));
                many["conflicts"] = new JArray(Enumerable.Range(1, 6).Select(i => (JToken)new JObject { ["stone"] = "A", ["rev"] = i, ["what"] = "design" }));
                var capped = SbProject.Merge(many, new[] { Drawn("A", "Smith", 2, "x") }, k => null);
                Check(capped.Project["conflicts"] is JArray cc && cc.Count == SbProject.KeepConflicts && (long?)cc.Last["rev"] == 9, "conflicts are not capped at the last 5 (newest last)");

                // the page's list: newest first, with the design
                var page = SbProject.ForPage("doc1", "Drawing", "file", false, null, gone.Project);
                var ps = (JArray)page["stones"];
                Check(ps.Count == 2 && (string)ps[0]["stone"] == "B" && (bool)ps[0]["notDrawn"] && ps[1]["piece"] != null, "the page's list is not newest first with its designs");
                Check(SbProject.Content(gone.Project) == SbProject.Content(SbProject.Clean(gone.Project)), "the same project does not compare equal");
            });
            return fails;
        }
    }
}
