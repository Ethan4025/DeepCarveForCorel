using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DeepCarve.Corel.Models;
using DeepCarve.Corel.Proof3D;
using DeepCarve.Corel.Proofs;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The 3D Proof's rules without CorelDRAW (tools\check-build.ps1 runs it: 'Proof3DSelfTest' is in its list): which
    /// stones are shown (several stones, copies, face pages, end views, old Shapes-tab stones), where each goes in the stack,
    /// the refusals, the engine calls the add-on lets through, and the read-only shared folder listing (on a temp folder
    /// only, deleted after; the real shared folder is never read).
    /// </summary>
    internal static class Proof3DSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.Message); } }

            JObject Tag(string stone, string part, string itemType = "tablet", string name = null, bool builder = true, bool piece = true)
            {
                var o = new JObject { ["stone"] = stone, ["part"] = part };
                if (builder) o["builder"] = "sb";
                if (itemType != null) o["itemType"] = itemType;
                if (name != null) o["name"] = name;
                if (builder && piece) o["piece"] = new JObject { ["name"] = name ?? "", ["itemType"] = itemType, ["granite"] = "jet-black", ["dims"] = new JObject { ["length"] = 24 } };
                return o;
            }
            Proof3DStone.PartSeen P(int page, JObject tag, double x = 0, bool face = false) => new Proof3DStone.PartSeen { Page = page, Tag = tag, X = x, FacePage = face };

            Try("several stones", () =>
            {
                var r = Proof3DStone.Pick(new[]
                {
                    P(1, Tag("die1", "die", "tablet", "Serp Top"), 10),
                    P(1, Tag("base1", "base", "base", "Base"), 12),
                    P(1, Tag("bench1", "bench-top", "bench", "Bench"), 60),
                    P(1, Tag("die2", "die", "tablet", "Companion"), -5),
                });
                Check(r.Refusal == null, "several stones: no refusal");
                Check(r.Stones.Count == 4, "several stones: every stone is shown (got " + r.Stones.Count + ")");
                Check(string.Join(",", r.Stones.Select(s => s.Stone)) == "base1,die2,die1,bench1", "several stones: base row, then the top row left to right, then beside (got " + string.Join(",", r.Stones.Select(s => s.Stone)) + ")");
                Check(r.Stones[0].Tier == "base" && r.Stones[1].Tier == "top" && r.Stones[3].Tier == "beside", "several stones: tiers");
                Check(r.Stones.First(s => s.Stone == "die1").Name == "Serp Top", "several stones: the stone's name from its piece");
            });

            Try("one stone with parts", () =>
            {
                var r = Proof3DStone.Pick(new[]
                {
                    P(1, Tag("s1", "base", "tablet", "Set")), P(1, Tag("s1", "die", "tablet", "Set")),
                    P(1, Tag("s1", "end-view", "tablet", "Set end view"))
                });
                Check(r.Stones.Count == 1, "a die and base built as one stone is one stone");
                Check(r.Stones.Count == 1 && r.Stones[0].Tier == "beside" && !r.Stones[0].Roles.Contains("end-view"), "the end view is not a part; a set with its own base stands on the ground");
            });

            Try("copies, pages, previews", () =>
            {
                var preview = Tag("p1", "die"); preview["preview"] = true;
                var r = Proof3DStone.Pick(new[]
                {
                    P(1, Tag("s1", "die"), 5), P(1, Tag("s1", "die"), 40),         // copied on the same page (Ctrl+D)
                    P(2, Tag("s1", "die"), 0),                                     // and on another page
                    P(3, Tag("s9", "die"), 0, face: true),                         // a face page is never a stone
                    P(1, preview), P(1, null), P(1, new JObject { ["part"] = "die" })
                });
                Check(r.Stones.Count == 1 && r.Stones[0].Stone == "s1", "a copied stone is shown once; face pages, previews and parts without a stone are skipped");
            });

            Try("refusals", () =>
            {
                Check(Proof3DStone.Pick(new Proof3DStone.PartSeen[0]).Refusal == Proof3DStone.NoStone, "no stone: refused plainly");
                Check(Proof3DStone.Pick(null).Refusal == Proof3DStone.NoStone, "nothing read: refused plainly");
                var legacy = Proof3DStone.Pick(new[] { P(1, Tag("old1", "Die", null, null, builder: false)) });
                Check(legacy.Refusal == Proof3DStone.OnlyLegacy, "only an old Shapes-tab stone: refused with the old Shapes tab words");
                var bad = Proof3DStone.Pick(new[] { P(1, Tag("b1", "die", "tablet", null, builder: true, piece: false)) });
                Check(bad.Refusal == Proof3DStone.Unreadable, "a stone without its piece: refused as not readable");
                var mixed = Proof3DStone.Pick(new[] { P(1, Tag("old1", "Die", null, null, builder: false)), P(1, Tag("n1", "die")) });
                Check(mixed.Refusal == null && mixed.Stones.Count == 1 && mixed.Notes.Any(n => n.Contains("old Shapes tab")), "an old stone beside a new one: the new one shows, with a note");
                var many = Enumerable.Range(0, Proof3DStone.MaxStones + 3).Select(i => P(1, Tag("m" + i, "die"), i)).ToArray();
                var rm = Proof3DStone.Pick(many);
                Check(rm.Stones.Count == Proof3DStone.MaxStones && rm.LeftOut == 3 && rm.Notes.Count == 1, "more than " + Proof3DStone.MaxStones + " stones: the first are shown, with a note");
                Check(Proof3DStone.SaveRefusal(true, "0002-26-0052", 0) != null, "save refused with no stone");
                Check(Proof3DStone.SaveRefusal(true, null, 2) != null && Proof3DStone.SaveRefusal(true, " ", 2) != null, "save refused with no order");
                Check(Proof3DStone.SaveRefusal(false, "0002-26-0052", 2) != null, "save refused when signed out");
                Check(Proof3DStone.SaveRefusal(true, "0002-26-0052", 2) == null, "save allowed: signed in, order, stone");
            });

            Try("tiers", () =>
            {
                Check(Proof3DStone.Tier(new[] { "base" }) == "base" && Proof3DStone.Tier(new[] { "Base", "margin" }) == "base", "all base parts: base row");
                Check(Proof3DStone.Tier(new[] { "die" }) == "top" && Proof3DStone.Tier(new[] { "slant" }) == "top" && Proof3DStone.Tier(new[] { "custom" }) == "top", "die, slant, a shop shape: top row");
                Check(Proof3DStone.Tier(new[] { "die", "base" }) == "beside" && Proof3DStone.Tier(new[] { "ledger" }) == "beside", "a set with its own base, a ledger: beside");
                Check(Proof3DStone.Tier(null) == "top" && Proof3DStone.Tier(new[] { " ", null }) == "top", "no roles: top row");
            });

            Try("relay allow-list", () =>
            {
                foreach (var a in new[] { "store.list", "granites", "fills" }) Check(Proof3DHost.RelayAllowed(a), a + " is let through");
                foreach (var a in new[] { "insert", "store.set", "store.del", "sizes", "pricing", "quote.send", "quote.state", "quote.customers", "facesToPages", "linkFaces",
                    "facePages", "readSelection", "hello", "STORE.LIST", "", null, "store.list " })
                    Check(!Proof3DHost.RelayAllowed(a), (a ?? "null") + " is refused");
                try { Proof3DHost.Call("sb", new JObject { ["action"] = "insert", ["args"] = new JObject() }); fails.Add("sb insert was not refused"); }
                catch (ToolStop ex) { Check(ex.Message == Proof3DHost.OnlyShows, "sb insert is refused with the plain words"); }
                try { Proof3DHost.Call("insert", new JObject()); fails.Add("an unknown 3D Proof action was not refused"); }
                catch (ToolStop) { }
            });

            Try("read-only folder listing", () =>
            {
                var root = Path.Combine(Path.GetTempPath(), "deepcarve-p3-selftest-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var missing = JObject.FromObject(Proof3DHost.ListFolder(root, "types"));
                    Check(((JArray)missing["records"]).Count == 0 && !Directory.Exists(root), "a missing shared folder gives no records and is not made");
                    Directory.CreateDirectory(Path.Combine(root, "Lists"));
                    File.WriteAllText(Path.Combine(root, "Lists", "item-a.json"), "{\"name\":\"A\"}");
                    File.WriteAllText(Path.Combine(root, "Lists", "bad.json"), "{not json");
                    File.WriteAllText(Path.Combine(root, "Lists", "old.json.tmp"), "{}");
                    var o = JObject.FromObject(Proof3DHost.ListFolder(root, "defs"));
                    var recs = (JArray)o["records"];
                    Check(recs.Count == 1 && (string)recs[0]["id"] == "item-a" && (string)recs[0]["status"] == "approved", "records are read with their id and status");
                    Check(File.Exists(Path.Combine(root, "Lists", "old.json.tmp")) && !Directory.Exists(Path.Combine(root, "Shapes")), "nothing in the folder is deleted or made");
                    try { Proof3DHost.ListFolder(root, "books"); fails.Add("an unknown collection was listed"); } catch (ToolStop) { }
                }
                finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
            });

            Try("shared folder choice", () =>
            {
                var root = Path.Combine(Path.GetTempPath(), "deepcarve-p3-folder-" + Guid.NewGuid().ToString("N"));
                var def = Path.Combine(root, "Default");
                try
                {
                    Directory.CreateDirectory(Path.Combine(root, "Shared"));
                    Check(Proof3DHost.SharedFolder(null, def) == def && Proof3DHost.SharedFolder("  ", def) == def, "no folder set: the default");
                    Check(Proof3DHost.SharedFolder("\"" + Path.Combine(root, "Shared") + "\"", def) == Path.Combine(root, "Shared"), "the folder set is used when it is there");
                    Check(Proof3DHost.SharedFolder(Path.Combine(root, "New"), def) == Path.Combine(root, "New") && !Directory.Exists(Path.Combine(root, "New")), "a folder that could be made is used and not made");
                    Check(Proof3DHost.SharedFolder(Path.Combine(root, "No", "Such", "Place"), def) == def, "an unreachable folder: the default");
                    Check(Proof3DHost.SharedFolder("Shape Builder", def) == def, "a partial path: the default");
                    Check(!Directory.Exists(def), "the default folder is not made");
                }
                finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
            });

            Try("face pages", () =>
            {
                JObject M(string stone, string key, string label = null, double w = 24, double h = 30)
                    => new JObject { ["stone"] = stone, ["key"] = key, ["label"] = label, ["w"] = w, ["h"] = h };
                var list = Proof3DArt.NewestFaces(new (int, JObject)[]
                {
                    (2, M("s1", "p1.front", "Front")), (3, M("s1", "p1.back", "Back")), (4, M("s2", "p1.front", "Front")),
                    (5, M("s1", "p1.front", "Front", 24.5, 30)),      // a newer page of the same face wins
                    (6, M("", "p1.top")), (7, M("s1", "")), (8, null), (9, M("s9", "p1.top", "Top"))
                }, new[] { "s1", "s2" });
                Check(list.Count == 3, "one page per stone and face, other stones and pages without a stone or key left out (got " + list.Count + ")");
                var f = list.FirstOrDefault(x => x.Stone == "s1" && x.Key == "p1.front");
                Check(f != null && f.Page == 5 && Math.Abs(f.W - 24.5) < 1e-9 && f.Label == "Front", "the newest page of a face wins");
                Check(list.Any(x => x.Stone == "s2" && x.Key == "p1.front"), "the same face key of another stone is its own face");
                Check(Proof3DArt.NewestFaces(new[] { (1, new JObject { ["stone"] = "s1", ["key"] = "k" }) }, null)[0].Label == "k" && double.IsNaN(Proof3DArt.NewestFaces(new[] { (1, new JObject { ["stone"] = "s1", ["key"] = "k" }) }, null)[0].W), "no label: the key; no size: not known");
            });

            Try("face picture size and place", () =>
            {
                Check(Proof3DArt.ArtPpi(24, 30, 20, 10) == 68, "a 24 x 30 face: about 2048 pixels on its long side (68 per inch)");
                Check(Proof3DArt.ArtPpi(8, 4, 6, 3) == 150, "a small face: 150 pixels per inch at most");
                Check(Proof3DArt.ArtPpi(200, 30, 10, 10) == 24, "a very long face: never under 24 pixels per inch");
                Check(Proof3DArt.ArtPpi(24, 30, 400, 400) == 12 && Proof3DArt.ArtPpi(24, 30, 100, 20) == 40, "a design much bigger than its face is drawn smaller (4096 pixels at most, never under 12 per inch)");
                var r = Proof3DArt.ArtRect(10, 20, 12, 30, 6, 4);
                Check(r[0] == 2 && r[1] == 10 && r[2] == 6 && r[3] == 4, "the design's box is measured from the face outline's bottom left");
                var neg = Proof3DArt.ArtRect(10, 20, 9, 19, 30, 40);
                Check(neg[0] == -1 && neg[1] == -1, "a design reaching past the face keeps its place (the face cuts it off)");
                Check(Proof3DArt.Fits(24.01, 29.99, 24, 30) && !Proof3DArt.Fits(24.1, 30, 24, 30) && Proof3DArt.Fits(5, 5, double.NaN, double.NaN), "a face outline within 0.02 in of its face fits");
                bool Box(double[] b, double x, double y, double w, double h) => b != null && Math.Abs(b[0] - x) < 1e-9 && Math.Abs(b[1] - y) < 1e-9 && Math.Abs(b[2] - w) < 1e-9 && Math.Abs(b[3] - h) < 1e-9;
                Check(Box(Proof3DArt.FaceBox(new[] { new double[] { 10, 20, 34, 50 } }, 24, 30), 10, 20, 24, 30), "face box: one outline the face's size");
                Check(Box(Proof3DArt.FaceBox(new[] { new double[] { 10, 20, 34, 50 }, new double[] { 12, 22, 14, 24 } }, 24, 30), 10, 20, 24, 30), "face box: a cut inside the face");
                Check(Box(Proof3DArt.FaceBox(new[] { new double[] { 10, 20, 34, 50 }, new double[] { 33, 48, 36, 52 } }, 24, 30), 10, 20, 24, 30), "face box: a notch cut reaching past the face edge does not make the face too big");
                Check(Box(Proof3DArt.FaceBox(new[] { new double[] { 0, 0, 10, 5 }, new double[] { 11, 0, 15, 3 } }, 15, 5), 0, 0, 15, 5), "face box: a face of two pieces");
                Check(Proof3DArt.FaceBox(new[] { new double[] { 10, 20, 36, 52 } }, 24, 30) == null && Proof3DArt.FaceBox(new[] { new double[] { 10, 20, 36, 52 }, new double[] { 11, 21, 12, 22 } }, 24, 30) == null, "face box: a resized outline no longer fits, with or without a cut");
                Check(Proof3DArt.FaceBox(new[] { new double[] { 10, 20, 30, 45 }, new double[] { 12, 22, 14, 24 } }, 24, 30) == null && Proof3DArt.FaceBox(null, 24, 30) == null, "face box: a shrunk outline no longer fits; nothing read: no box");
            });

            Try("face picture header", () =>
            {
                var root = Path.Combine(Path.GetTempPath(), "deepcarve-p3-selftest-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(root);
                    var file = Path.Combine(root, "1.png");
                    var px = new byte[37 * 21 * 4];
                    var bmp = System.Windows.Media.Imaging.BitmapSource.Create(37, 21, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, 37 * 4);
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    using (var fs = File.Create(file)) enc.Save(fs);
                    var got = Proof3DArt.PngSize(file);
                    Check(got != null && got[0] == 37 && got[1] == 21, "a PNG's size is read from its header (got " + (got == null ? "none" : got[0] + "x" + got[1]) + ")");
                    File.WriteAllBytes(Path.Combine(root, "2.png"), new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
                    Check(Proof3DArt.PngSize(Path.Combine(root, "2.png")) == null && Proof3DArt.PngSize(new byte[3]) == null && Proof3DArt.PngSize(Path.Combine(root, "none.png")) == null, "a JPEG, a short file or a missing file is not a PNG");

                    // the /p3art/ addresses: only the newest export's token, only <n>.png, nothing outside the folder
                    const string tok = "0a1b2c3d";
                    Check(Proof3DArt.ArtFile(Proof3DArt.UrlPrefix + tok + "/1.png", root, tok) == Path.Combine(root, tok, "1.png"), "a face picture address gives its file");
                    Check(Proof3DArt.ArtFile(Proof3DArt.UrlPrefix + tok + "/12.png?x=1", root, tok) == Path.Combine(root, tok, "12.png"), "a query is ignored");
                    foreach (var bad in new[] { tok + "/../1.png", tok + "/..%2F1.png", "ffffffff/1.png", tok + "/a.png", tok + "/1.jpg", tok + "/1234.png", tok + "/1.png/x", tok, "", tok + "\\1.png" })
                        Check(Proof3DArt.ArtFile(Proof3DArt.UrlPrefix + bad, root, tok) == null, "refused: " + bad);
                    Check(Proof3DArt.ArtFile(DeepCarve.Corel.ShapeBuilder.SbGranites.FillsPrefix + tok + "/1.png", root, tok) == null && Proof3DArt.ArtFile(Proof3DArt.UrlPrefix + tok + "/1.png", root, null) == null
                          && Proof3DArt.ArtFile(Proof3DArt.UrlPrefix + "../x/1.png", root, "../x") == null, "other addresses, no export yet, a bad token: refused");
                    // the old address on the page's own (folder-mapped) host is not ours any more
                    Check(Proof3DArt.ArtFile("https://deepcarve.local/p3art/" + tok + "/1.png", root, tok) == null, "the old deepcarve.local address is refused");
                    Check(Proof3DArt.TokenOf(Proof3DArt.UrlPrefix + tok + "/1.png") == tok && Proof3DArt.TokenOf(Proof3DArt.UrlPrefix + "../1.png") == null
                          && Proof3DArt.TokenOf("https://deepcarve.local/p3art/" + tok + "/1.png") == null, "a picture address's folder token");
                }
                finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
            });

            // owner, 2026-12-09 ("the engraving does not show ... NO yellow note"): the pictures are served from a host that
            // is not the page's folder-mapped host, with CORS for the page; and a skipped face is always said
            Try("pictures from an unmapped host, with CORS", () =>
            {
                Check(Proof3DArt.ArtHost != "deepcarve.local" && Proof3DArt.ArtHost != DeepCarve.Corel.WebHost.LibraryHost,
                      "the pictures' host is not a folder-mapped host");
                Check(Proof3DArt.UrlPrefix.StartsWith("https://" + Proof3DArt.ArtHost + "/") && DeepCarve.Corel.ShapeBuilder.SbGranites.FillsPrefix.StartsWith("https://" + Proof3DArt.ArtHost + "/"),
                      "face pictures and granite pictures use that host");
                Check(Proof3DArt.ArtHeaders.Contains("Access-Control-Allow-Origin: https://deepcarve.local") && Proof3DArt.ArtHeaders.Contains("Content-Type: image/png"),
                      "face pictures are readable by the page (CORS)");
                Check(DeepCarve.Corel.ShapeBuilder.SbGranites.FillHeaders.Contains("Access-Control-Allow-Origin: https://deepcarve.local") && DeepCarve.Corel.ShapeBuilder.SbGranites.FillHeaders.Contains("image/jpeg"),
                      "granite pictures are readable by the page (CORS)");
                Check(!Proof3DArt.ArtHeaders.Contains("\n\n") && !Proof3DArt.ArtHeaders.EndsWith("\n"), "the headers are well formed");
            });

            Try("a skipped face is said", () =>
            {
                Check(Proof3DArt.SkipReason(false, -1, double.NaN, double.NaN) == "has no design", "a page with no design");
                Check(Proof3DArt.SkipReason(true, 0, double.NaN, double.NaN) == "has no design", "a design that is not read (no shapes)");
                Check(Proof3DArt.SkipReason(true, 3, 0, 2) == "design has no size" && Proof3DArt.SkipReason(true, 3, 2, 0.0005) == "design has no size", "a design with no size");
                Check(Proof3DArt.SkipReason(true, -1, double.NaN, double.NaN) == null && Proof3DArt.SkipReason(true, 2, 4, 1) == null, "a design with a size is made");
                Check(Proof3DArt.SkipNoteText("Front", "has no design") == "The Front page has no design on it."
                      && Proof3DArt.SkipNoteText("Back", "design has no size") == "The Back page has a design with no size.", "the skip notes");
            });

            Try("face art call", () =>
            {
                Check(Proof3DHost.DrawingChanged.Contains("Load Again"), "a changed drawing asks for Load Again");
                Check(Proof3DHost.ChangedSinceShown.Contains("Load Again"), "a stone changed since it was shown asks for Load Again");
            });

            Try("drawing mark covers the stone's tags", () =>
            {
                // the mark hashes each stone's tag text: a stone updated in CorelDRAW (same id, new granite) gives a new mark
                var a = Tag("s1", "die"); var b = Tag("s1", "die"); b["piece"]["granite"] = "bahama-blue";
                var ta = Proof3DStone.Pick(new[] { P(1, a) }).Stones[0].TagText;
                var tb = Proof3DStone.Pick(new[] { P(1, b) }).Stones[0].TagText;
                Check(ta.Length > 0 && ta != tb && Proof3DStone.Fnv(ta) != Proof3DStone.Fnv(tb), "a stone with a new granite has new tag text for the mark");
                Check(Proof3DStone.Fnv("x") == Proof3DStone.Fnv("x"), "the mark's hash is stable");
            });

            // ---------------------------------------------------------------- round 14 (owner, 2026-12-08)

            Try("assemblies stand as one ground item", () =>
            {
                // a die on a base built as ONE stone: its parts carry their piece roles, so it stands on the ground as a whole
                var die = Tag("a1", "tablet", "tablet", "Die"); die["pieceRole"] = "die"; die["primary"] = true; die["pieceId"] = "main";
                var bas = Tag("a1", "base", "base", "Base"); bas["pieceRole"] = "base"; bas["pieceId"] = "p2";
                var r = Proof3DStone.Pick(new[] { P(1, bas, 0), P(1, die, 0) });
                Check(r.Stones.Count == 1 && r.Stones[0].Tier == "base", "an assembly (die on base) is one ground item, not beside: " + (r.Stones.Count > 0 ? r.Stones[0].Tier : "none"));
                Check(r.Stones.Count == 1 && r.Stones[0].ItemType == "tablet", "the assembly's item type is its primary die's, never its base's");
                var sub = Tag("a2", "sub-base", "base", "Sub-base"); sub["pieceRole"] = "subbase";
                Check(Proof3DStone.Tier(new[] { "sub-base" }, new[] { "subbase" }) == "base" && Proof3DStone.Tier(new[] { "die", "base" }, new[] { "die", "base" }) == "base",
                      "a sub-base or base piece makes the stone a ground item");
                // a single stone (only the die piece role, or none) is tiered as before
                Check(Proof3DStone.Tier(new[] { "die" }, new[] { "die" }) == "top" && Proof3DStone.Tier(new[] { "die", "base" }, null) == "beside"
                      && Proof3DStone.Tier(new[] { "ledger" }, new string[0]) == "beside", "a single stone keeps its old tier");
            });

            Try("face marks and the picture cache", () =>
            {
                // each face page has its own mark: an edit on one face changes only that face's mark (and the drawing's)
                var front1 = Proof3DStone.FaceMarkOf("s1", "main.front", 3, "[12 6 1,2,3,4 t:SMITH]");
                var back1 = Proof3DStone.FaceMarkOf("s1", "main.back", 4, "[13 6 1,2,3,4 t:JOHN]");
                var front2 = Proof3DStone.FaceMarkOf("s1", "main.front", 3, "[12 6 1,2,3,4 t:SMYTH]");
                var back2 = Proof3DStone.FaceMarkOf("s1", "main.back", 4, "[13 6 1,2,3,4 t:JOHN]");
                Check(front1 != front2 && back1 == back2, "an edited front changes only the front's mark");
                var stones = new List<(string, string)> { ("s1", "{tags}") };
                var m1 = Proof3DStone.DrawingMarkOf("file|title|5", stones, new List<(string, string, string)> { ("s1", "main.front", front1), ("s1", "main.back", back1) });
                var m2 = Proof3DStone.DrawingMarkOf("file|title|5", stones, new List<(string, string, string)> { ("s1", "main.front", front2), ("s1", "main.back", back2) });
                var m1b = Proof3DStone.DrawingMarkOf("file|title|5", stones, new List<(string, string, string)> { ("s1", "main.front", front1), ("s1", "main.back", back1) });
                Check(m1 != m2 && m1 == m1b && Proof3DStone.DrawingMarkOf("file|title|5", stones, null) != m1, "the drawing mark follows the face marks; faces not read give another mark");
                Check(Proof3DStone.FaceMarkOf("s1", "p2.front", 3, "x") != Proof3DStone.FaceMarkOf("s1", "main.front", 3, "x"), "an assembly's pieces have faces of their own");
                // the cache: same face mark and pixel size reuses the picture
                var c = new Proof3DArt.Cached { Token = "0a1b2c3d", Name = "1.png", Pw = 300, Ph = 200 };
                Check(Proof3DArt.Reuse(c, 300, 200) && !Proof3DArt.Reuse(c, 301, 200) && !Proof3DArt.Reuse(null, 300, 200), "a cached picture is reused only at its own size");
                Check(Proof3DArt.ArtKey("s1", "main.front", front1) != Proof3DArt.ArtKey("s1", "main.front", front2), "an edited face gets a new picture");
                // pictures of every folder still in use are served; others are not
                var root = Path.Combine(Path.GetTempPath(), "p3-none");
                var live = new HashSet<string> { "0a1b2c3d", "11112222" };
                Check(Proof3DArt.ArtFileIn(Proof3DArt.UrlPrefix + "11112222/2.png", root, live) == Path.Combine(root, "11112222", "2.png")
                      && Proof3DArt.ArtFileIn(Proof3DArt.UrlPrefix + "33334444/2.png", root, live) == null
                      && Proof3DArt.ArtFileIn(Proof3DArt.UrlPrefix + "../x/2.png", root, new HashSet<string> { "../x" }) == null, "the cached pictures' folders are served, no other");
                // owner, 2026-12-08: the Shape Builder's own 3D view has its own pictures; a 3D Proof export never deletes them
                var keep = Proof3DArt.KeepOf("aaaa1111", new[] { new Proof3DArt.Cached { Token = "bbbb2222", Name = "1.png" }, new Proof3DArt.Cached { Token = null } });
                Check(keep.SetEquals(new[] { "aaaa1111", "bbbb2222" }), "an export keeps its own folder and its cached pictures' folders");
                var doomed = Proof3DArt.Doomed(new[] { "aaaa1111", "bbbb2222", "cccc3333", "dddd4444", "notatoken" }, keep, new[] { new HashSet<string> { "cccc3333" } });
                Check(doomed.Count == 1 && doomed[0] == "dddd4444", "a caller's clean leaves its own, the other caller's folders and names that are not folders of ours");
                Check(Proof3DArt.ForProof != Proof3DArt.ForBuilder, "the 3D Proof and the Shape Builder keep apart pictures");
                // the docker tells the page only when nothing is at work
                Check(Proof3DDocker.ChangeReady(false, false, false, false, false, true, true, false) == DeepCarve.Corel.ShapeBuilder.SbLinks.Live.Go
                      && Proof3DDocker.ChangeReady(false, true, false, false, false, true, true, false) == DeepCarve.Corel.ShapeBuilder.SbLinks.Live.Wait
                      && Proof3DDocker.ChangeReady(false, false, true, false, false, true, true, false) == DeepCarve.Corel.ShapeBuilder.SbLinks.Live.Wait
                      && Proof3DDocker.ChangeReady(true, false, false, false, false, true, true, false) == DeepCarve.Corel.ShapeBuilder.SbLinks.Live.Wait
                      && Proof3DDocker.ChangeReady(false, false, false, false, false, true, true, true) == DeepCarve.Corel.ShapeBuilder.SbLinks.Live.Wait
                      && Proof3DDocker.ChangeReady(false, false, false, true, false, true, true, false) == DeepCarve.Corel.ShapeBuilder.SbLinks.Live.Wait,
                      "changed: told when idle; waits while exporting, just after, busy, typing, mouse down");
                Check(Proof3DDocker.ChangeMs > ShapeBuilder.SbLinks.LiveMs && Proof3DDocker.ChangeMs <= 800, "changed waits longer than the face links, and not long (owner 2026-12-09)");
            });

            // ---------------------------------------------------------------- batch p3c: Save Picture and Make AR file

            Try("AR file checks", () =>
            {
                Check(Proof3DFiles.Crc32(Encoding.ASCII.GetBytes("123456789"), 0, 9) == 0xCBF43926u, "CRC32 of \"123456789\" is CBF43926");
                var good = SampleGlb(true, 0);
                Check(Proof3DFiles.CheckGlb(good) == null, "a good .glb passes (" + Proof3DFiles.CheckGlb(good) + ")");
                var wrongLength = (byte[])good.Clone(); wrongLength[8] ^= 4;
                var wrongMagic = (byte[])good.Clone(); wrongMagic[0] = 0;
                Check(Proof3DFiles.CheckGlb(wrongLength) != null && Proof3DFiles.CheckGlb(wrongMagic) != null, "a .glb with a wrong length or magic fails");
                Check(Proof3DFiles.CheckGlb(SampleGlb(false, 0)) != null, "a .glb whose POSITION has no min and max fails");
                Check(Proof3DFiles.CheckGlb(SampleGlb(true, 2)) != null, "a .glb whose JSON chunk is not 4-byte aligned fails");
                Check(Proof3DFiles.CheckGlb(new byte[5]) != null && Proof3DFiles.CheckGlb(null) != null, "a short file is not a .glb");

                var usda = Encoding.UTF8.GetBytes("#usda 1.0\n(\n    defaultPrim = \"Root\"\n    metersPerUnit = 1\n    upAxis = \"Y\"\n)\n");
                var pic = new byte[] { 1, 2, 3, 4, 5 };
                for (int n = 1; n < 40; n++)
                {
                    var z = SampleZip(new[] { ("proof.usda", usda), ("textures/" + new string('t', n) + ".png", pic) }, true, 0, false);
                    if (Proof3DFiles.CheckUsdz(z) != null) { Check(false, "a good .usdz passes (name length " + n + "): " + Proof3DFiles.CheckUsdz(z)); break; }
                }
                Check(Proof3DFiles.CheckUsdz(SampleZip(new[] { ("proof.usda", usda), ("textures/t0.png", pic) }, false, 0, false)) != null, "a .usdz whose data is not 64-byte aligned fails");
                Check(Proof3DFiles.CheckUsdz(SampleZip(new[] { ("proof.usda", usda), ("textures/t0.png", pic) }, true, 8, false)) != null, "a compressed .usdz entry fails");
                Check(Proof3DFiles.CheckUsdz(SampleZip(new[] { ("proof.usda", usda), ("textures/t0.png", pic) }, true, 0, true)) != null, "a .usdz with a wrong CRC fails");
                Check(Proof3DFiles.CheckUsdz(SampleZip(new[] { ("textures/t0.png", pic), ("proof.usda", usda) }, true, 0, false)) != null, "a .usdz whose first entry is not the .usda fails");
                Check(Proof3DFiles.CheckUsdz(SampleZip(new[] { ("proof.usda", Encoding.UTF8.GetBytes("#usda 1.0\n")) }, true, 0, false)) != null, "a .usdz with no meters or y up fails");
                Check(Proof3DFiles.IsPng(Proof3DFiles.PngSignature.Concat(new byte[40]).ToArray()) && !Proof3DFiles.IsPng(new byte[50]) && !Proof3DFiles.IsPng(null), "the picture must be a PNG");
            });

            Try("pieces of a file", () =>
            {
                string B(params byte[] b) => Convert.ToBase64String(b);
                var c = new Proof3DFiles.Chunks(10);
                Check(c.Add("abc1", 0, 2, B(1, 2, 3)) == null && c.Add("abc1", 1, 2, B(4)) == null, "pieces in order are taken");
                var all = c.Take("abc1");
                Check(all != null && all.SequenceEqual(new byte[] { 1, 2, 3, 4 }) && c.Count == 0, "the whole file, in order, taken out once");
                Check(c.Take("abc1") == null, "a file is taken only once");
                Check(c.Add("abc2", 0, 3, B(1)) == null && c.Add("abc2", 2, 3, B(3)) != null && c.Take("abc2") == null, "a piece out of order throws the file away");
                c.Add("abc3", 0, 2, B(1));
                Check(c.Take("abc3") == null, "a file with a missing piece is not given");
                Check(c.Add("abc4", 0, 2, B(1)) == null && c.Add("abc4", 1, 3, B(2)) != null, "a changed count throws the file away");
                Check(c.Add("abc5", 0, 2, B(new byte[8])) == null && c.Add("abc5", 1, 2, B(new byte[8])) != null && c.Take("abc5") == null, "a file over the limit is refused");
                Check(c.Add("ABC", 0, 1, B(1)) != null && c.Add("../x", 0, 1, B(1)) != null && c.Add(null, 0, 1, B(1)) != null && c.Add("abc6", 0, 1, "%%") != null, "a bad name or bad data is refused");
                Check(c.Add("abc7", 1, 2, B(1)) != null, "a file cannot start with its second piece");
                c.Add("abc8", 0, 2, B(9)); c.Add("abc8", 0, 1, B(7));
                var again = c.Take("abc8");
                Check(again != null && again.Length == 1 && again[0] == 7, "a file sent again from its first piece starts over");
                for (int i = 0; i < 6; i++) c.Add("many" + i, 0, 2, B(1));
                Check(c.Count <= 4, "at most 4 files are held at once");
            });

            Try("AR file names and folders", () =>
            {
                var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Func<string, bool> exists = have.Contains;
                var dir = @"C:\Orders\0002-26-0052\proofs\3D";
                var exts = new[] { ".usdz", ".glb" };
                Check(Proof3DFiles.FreeStem(dir, "0002-26-0052 3D", exts, exists) == "0002-26-0052 3D", "the first AR files have the plain name");
                have.Add(Path.Combine(dir, "0002-26-0052 3D.usdz"));
                Check(Proof3DFiles.FreeStem(dir, "0002-26-0052 3D", exts, exists) == "0002-26-0052 3D (2)", "the next ones are numbered (2)");
                have.Add(Path.Combine(dir, "0002-26-0052 3D (2).glb"));
                Check(Proof3DFiles.FreeStem(dir, "0002-26-0052 3D", exts, exists) == "0002-26-0052 3D (3)", "a name taken by either file is skipped: the .usdz and .glb share a number");
                var root = @"C:\Orders";
                Check(Proof3DFiles.ArFolder(root, "0002-26-0052") == @"C:\Orders\0002-26-0052\proofs\3D", "the order's proofs\\3D folder");
                Check(Proof3DFiles.Inside(root, Proof3DFiles.ArFolder(root, @"..\..\Windows")) && Proof3DFiles.Inside(root, Proof3DFiles.ArFolder(root, "a/b")), "an odd order number still stays inside the orders folder");
                Check(!Proof3DFiles.Inside(root, @"C:\Orders2\x") && !Proof3DFiles.Inside(root, @"C:\Orders\..\x") && !Proof3DFiles.Inside(root, root) && !Proof3DFiles.Inside(null, @"C:\x"), "beside, above or the folder itself is not inside");
            });

            Try("AR files written", () =>
            {
                var tmp = Path.Combine(Path.GetTempPath(), "deepcarve-p3-selftest-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var dir = Path.Combine(tmp, "0002-26-0052", "proofs", "3D");
                    var f = Proof3DFiles.WriteNew(dir, "a 3D.glb", new byte[] { 1, 2, 3 });
                    Check(File.Exists(f) && File.ReadAllBytes(f).Length == 3, "an AR file is written (the folder made)");
                    bool refused = false;
                    try { Proof3DFiles.WriteNew(dir, "a 3D.glb", new byte[] { 9 }); } catch (IOException) { refused = true; }
                    Check(refused && File.ReadAllBytes(f)[0] == 1, "an AR file is never replaced");
                    refused = false;
                    try { Proof3DFiles.WriteNew(dir, @"..\x.glb", new byte[] { 9 }); } catch (InvalidOperationException) { refused = true; }
                    Check(refused && !File.Exists(Path.Combine(tmp, "0002-26-0052", "proofs", "x.glb")), "an AR file is never written outside its folder");
                    var pair = Proof3DFiles.WritePair(dir, "b 3D", new byte[] { 4 }, new byte[] { 5 });
                    Check(File.Exists(pair.Usdz) && File.Exists(pair.Glb) && Path.GetFileName(pair.Usdz) == "b 3D.usdz" && Path.GetFileName(pair.Glb) == "b 3D.glb", "the AR pair is written");
                    refused = false;
                    try { Proof3DFiles.WritePair(dir, "a 3D", new byte[] { 6 }, new byte[] { 7 }); } catch (IOException) { refused = true; }
                    Check(refused && !File.Exists(Path.Combine(dir, "a 3D.usdz")) && File.ReadAllBytes(f)[0] == 1, "when the .glb cannot be written, the .usdz just written is taken back (never half a pair) and the old file stays");
                    refused = false;
                    try { Proof3DFiles.WritePair(dir, "b 3D", new byte[] { 8 }, new byte[] { 9 }); } catch (IOException) { refused = true; }
                    Check(refused && File.ReadAllBytes(pair.Usdz)[0] == 4 && File.ReadAllBytes(pair.Glb)[0] == 5, "a pair whose .usdz name is taken: nothing is replaced or deleted");
                    Check(Directory.GetFiles(dir, "*.part").Length == 0, "no .part file is left");
                }
                finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
            });

            Try("picture proof", () =>
            {
                Check(Proof3DFiles.NextVersion(new Dictionary<string, int> { ["0002-26-0052"] = 2 }, "0002-26-0052", 3) == 4, "a new proof version: one more than DeepCarve's");
                Check(Proof3DFiles.NextVersion(new Dictionary<string, int> { ["0002-26-0052"] = 5 }, "0002-26-0052", 0) == 6, "a new proof version: one more than the last saved here");
                Check(Proof3DFiles.NextVersion(new Dictionary<string, int> { ["other"] = 5 }, "0002-26-0052", 0) == 1 && Proof3DFiles.NextVersion(null, "x", 0) == 1, "the first proof is v1");
                var o = new OrderSummary { OrderId = "0002-26-0052", Items = new List<LineItem> { new LineItem { ItemNumber = 2 }, new LineItem { ItemNumber = 1 }, new LineItem { ItemNumber = 2 }, new LineItem { ItemNumber = 0 } } };
                Check(string.Join(",", Proof3DFiles.PictureItems(o)) == "1,2" && Proof3DFiles.PictureItems(null).Count == 0, "the picture is for every piece of the order");
                Check(Proof3DStone.SaveRefusal(true, "0002-26-0052", 0) != null && Proof3DStone.SaveRefusal(true, null, 2) != null
                      && Proof3DStone.SaveRefusal(false, "0002-26-0052", 2) != null && Proof3DStone.SaveRefusal(true, "0002-26-0052", 2) == null, "Save Picture is refused with no stone, no order or signed out");
                Check(Proof3DHost.IsAsync("savePicture") && Proof3DHost.IsAsync("saveAr") && !Proof3DHost.IsAsync("chunk") && !Proof3DHost.IsAsync("readStone"), "Save Picture and Make AR file (Add to approval) wait for DeepCarve");
                // owner, 2026-12-15: the 3D model goes into the order's approval (3D Model, else Design Proof), said plainly
                Check(Proof3DApproval.Slots.Length == 2 && Proof3DApproval.Slots[0] == "3D Model" && Proof3DApproval.Slots[1] == DeepCarve.Corel.Connection.OrderDocuments.DesignProof, "approval: 3D Model first, then Design Proof");
                Check(DeepCarve.Corel.Connection.OrderDocuments.MimeOf("a.glb") == "model/gltf-binary", "approval: a .glb goes up as model/gltf-binary");
                { var w = Proof3DApproval.Words(DeepCarve.Corel.Connection.ProofUploadResult.Fail("refused", "DeepCarve refused the file (403)."), "Design Proof");
                  Check(!w.Ok && w.Message == "The 3D model was not added to the order's approval in DeepCarve: DeepCarve refused the file (403). It is saved on this PC.", "approval: a refusal is said: " + w.Message); }
                Check(Proof3DApproval.Words(null, null).Reason == "notSignedIn", "approval: signed out is said");

                // the save and upload steps with stand-ins (no proofs.json, no DeepCarve): the same order as Make proof
                var said = new List<string>();
                var rec = new ProofRecord { ProofId = "p1", OrderId = "0002-26-0052", Version = 4, FilePath = @"C:\x\0002-26-0052-v4.png" };
                var r = Proof3DFiles.SavePictureAsync(new Proof3DFiles.PictureSteps
                {
                    Save = () => { said.Add("save"); return rec; },
                    ProofSubmitted = id => said.Add("timer " + id),
                    Record = p => { said.Add("record"); return System.Threading.Tasks.Task.FromResult(o); },
                    Remember = x => said.Add("remember"),
                    Upload = p => { said.Add("upload " + p.ProofId); return System.Threading.Tasks.Task.FromResult(new ProofUploadOutcome { Proof = p, Ok = false, Message = "DeepCarve could not be reached." }); }
                }).GetAwaiter().GetResult();
                Check(string.Join("|", said) == "save|timer 0002-26-0052|record|remember|upload p1", "save, order time, record, upload, in that order (got " + string.Join("|", said) + ")");
                Check(r.Proof == rec && r.Upload != null && !r.Upload.Ok, "a failed upload leaves the proof saved");
                var words = Proof3DFiles.SavedWords(rec, r.Upload);
                Check(words.Contains("proof v4") && words.Contains("0002-26-0052-v4.png") && words.Contains("Not uploaded") && words.Contains("DeepCarve Orders"), "a picture not uploaded says so and where to upload it: " + words);
                Check(Proof3DFiles.SavedWords(rec, new ProofUploadOutcome { Ok = true }).Contains("Uploaded to DeepCarve (Design Proof)"), "an uploaded picture says so");

                said.Clear();
                var sample = new ProofRecord { ProofId = "p2", OrderId = "S-1", Sample = true };
                var nr = Proof3DFiles.SavePictureAsync(new Proof3DFiles.PictureSteps
                {
                    Save = () => sample,
                    ProofSubmitted = id => said.Add("timer"),
                    Record = p => throw new InvalidOperationException("no"),
                    Remember = x => said.Add("remember"),
                    Upload = p => { said.Add("upload"); return System.Threading.Tasks.Task.FromResult(new ProofUploadOutcome { Proof = p }); }
                }).GetAwaiter().GetResult();
                Check(said.Count == 0, "a sample order's proof is not timed, and a record that fails stops before the upload, as Make proof does (got " + string.Join("|", said) + ")");
                Check(nr.Proof == sample && nr.Upload != null && !nr.Upload.Ok && nr.Upload.Message == Proof3DFiles.NotRecorded
                      && Proof3DFiles.SavedWords(sample, nr.Upload).Contains("not be recorded"), "a proof not recorded stays saved and says why it was not uploaded");
            });

            // owner, 2026-12-08: the Shape Builder's Export 3D (its file name and message)
            Try("shape builder export 3d", () => fails.AddRange(DeepCarve.Corel.ShapeBuilder.SbExport3D.SelfTest()));
            Try("exact 3d", () => fails.AddRange(Exact3D.SelfTest()));
            // owner, 2026-12-10: the order's 3D folder (names, versions, order folder or Save window, the listing's kind, the record)
            Try("order 3d", () => fails.AddRange(Order3D.SelfTest()));

            // owner, 2026-12-09 ("sink the text into or the panels (based on the type) into the model"): the cut class of each
            // shape from its tags (Proof3DCarve.Classify), the depth table and its clamps, the mask's ids and grays, the cache
            Try("3d carving", () =>
            {
                string C(Proof3DCarve.Facts f) { var r = Proof3DCarve.Classify(f); return r == null ? "hidden" : r.Value.Cls + (r.Value.Metal ? "+metal" : ""); }
                Proof3DCarve.Facts F(string engrave = null, string look = null, string panel = null, string type = null, int ringK = -1, string paint = null,
                    string finish = null, string fill = null, bool text = false, bool bitmap = false)
                    => new Proof3DCarve.Facts { Engrave = engrave, Look = look, Panel = panel, PanelType = type, RingK = ringK, Paint = paint, Finish = finish, FillFinish = fill, IsText = text, IsBitmap = bitmap };
                Check(C(F("V sunk")) == "vcut" && C(F("Sandblast sunk")) == "vcut" && C(F(" sandblast SUNK ")) == "vcut" && C(F("V-tooled")) == "vcut", "carve: V sunk, the old Sandblast sunk and V-tooled are V-cut");
                Check(C(F("U sunk")) == "ucut" && C(F("Skin cut")) == "skin" && C(F("Double outline")) == "line", "carve: U sunk, skin cut, double outline");
                Check(C(F("Sunk panel")) == "sunkpanel" && C(F("Framed panel")) == "sunkpanel" && C(F("Double sinkage")) == "double", "carve: sunk and framed panels, double sinkage");
                Check(C(F("Round raised")) == "raisedR" && C(F("Square raised")) == "raisedS" && C(F("Raised panel")) == "raisedS" && C(F("Shape carving")) == "shape", "carve: raised and shape carving");
                Check(C(F("Bas-relief")) == "relief" && C(F(look: "Bas-relief")) == "relief" && C(F(look: "High relief")) == "highrelief" && C(F(look: "Laser etching", text: true)) == "surface",
                      "carve: reliefs and etched looks (a look wins over the lettering inside it)");
                Check(C(F("Frosted")) == "surface" && C(F("Frost edge")) == "surface" && C(F("Dusted letter in polish")) == "surface" && C(F("Outline dusted")) == "surface",
                      "carve: dusted (and the old Frost names) is the face's colour only");
                Check(C(F("Polish letter in panel")) == "polish" && C(F("Polished inlaid")) == "polish", "carve: polish letters stay at the face");
                Check(C(F(panel: "panel", type: "sunk")) == "sunkpanel" && C(F(panel: "panel", type: "frost")) == "surface" && C(F(panel: "panel", type: "double")) == "surface",
                      "carve: a Panels sunk panel is sunk, a frost panel is frost");
                Check(C(F(panel: "ring", ringK: 100)) == "line" && C(F(panel: "ring", ringK: 10)) == "surface" && C(F(panel: "outline", type: "single")) == "line"
                      && C(F(panel: "outline", type: "sunk")) == "sunkpanel", "carve: a panel's hard lines are cut, its frost bands are not");
                Check(C(F(panel: PanelsBuilder.Shadow)) == "hidden" && C(F("Sunk panel", panel: PanelsBuilder.Shadow)) == "hidden", "carve: a sunk panel's drawn shadow is left off (the real occlusion replaces it)");
                Check(C(F(text: true)) == "vcut" && C(F(fill: "Lettering")) == "vcut" && C(F(fill: "Frost")) == "surface" && C(F(fill: "Polish")) == "polish" && C(F()) == "surface"
                      && C(F(bitmap: true)) == "surface" && C(F(finish: "Rock pitch edge")) == "surface", "carve: shapes with no type: text and the lettering gray are V-cut, the rest the face");
                Check(C(F("V sunk", paint: "Gold leaf")) == "vcut+metal" && C(F(paint: "Silver leaf")) == "vcut+metal" && C(F(paint: "Lithichrome paint")) == "vcut"
                      && C(F("Gold leaf")) == "vcut+metal", "carve: paint is in a cut; leaf is metal (leaf shine 2026-12-15: a Gold leaf engraving type with no paint tag too)");
                // the depth table: one row per class, every profile known to the page, defaults as assumed
                var names = Proof3DCarve.Defaults.Select(c => c.Name).ToList();
                Check(names.Distinct().Count() == names.Count && new[] { "vcut", "ucut", "skin", "line", "sunkpanel", "double", "surface", "polish", "raisedR", "raisedS", "shape", "relief", "highrelief" }.All(names.Contains),
                      "carve: one depth table row per class");
                var profiles = new[] { "v", "line", "u", "skin", "flat", "floor", "double", "keep", "roundRaised", "squareRaised", "shape", "dome" };
                Check(Proof3DCarve.Defaults.All(c => profiles.Contains(c.Profile)), "carve: every profile is one the page knows (p3-carve.js)");
                Check(Proof3DCarve.ClassOf("vcut").Depth == 0.125 && Proof3DCarve.ClassOf("skin").Depth == 0.0625 && Proof3DCarve.ClassOf("sunkpanel").Depth == 0.25
                      && Proof3DCarve.ClassOf("surface").Depth == 0 && !Proof3DCarve.ClassOf("surface").Setting, "carve: lettering 1/8, skin 1/16, sunk panel 1/4, frost on the face");
                Check(Proof3DCarve.Clamp(-1, 0.1) == 0 && Proof3DCarve.Clamp(5, 0.1) == 1 && Proof3DCarve.Clamp(double.NaN, 0.1) == 0.1 && Proof3DCarve.Clamp(0.2, 0.1) == 0.2,
                      "carve: a depth setting is kept within 0 and 1 in");
                var defs = Proof3DCarve.Settings().ToList();
                Check(defs.Count == 1 + Proof3DCarve.Defaults.Count(c => c.Setting) && defs.All(s => s.Key.StartsWith("proof3d.carve-") && s.Section == "proofs" && s.Max == 1 && s.Min == 0),
                      "carve: the on/off and every depth are settings on the Proofs tab");
                // the mask's ids: one per class (and leaf), at most 15, the gray id * 17
                var ids = new Proof3DCarve.Ids();
                Check(ids.Of("vcut", false) == 1 && ids.Of("sunkpanel", false) == 2 && ids.Of("vcut", false) == 1 && ids.Of("vcut", true) == 3, "carve: each class gets one id, its leaf variant another");
                var page = ids.ForPage(n => 0.1).Select(JObject.FromObject).ToList();
                Check(page.Count == 3 && (int)page[2]["id"] == 3 && (string)page[2]["profile"] == "v" && (bool)page[2]["metal"] && (double)page[0]["depth"] == 0.1, "carve: the classes as the page reads them");
                var many = new Proof3DCarve.Ids();
                foreach (var n in names) many.Of(n, false);
                foreach (var n in names) many.Of(n, true);
                Check(many.List.Count == Proof3DCarve.MaxId && many.Of("highrelief", true) == many.Of("highrelief", false), "carve: past 15 ids a leaf variant shares its plain class");
                Check(Proof3DCarve.Gray(1) == 17 && Proof3DCarve.Gray(15) == 255 && Proof3DCarve.Gray(0) == 0, "carve: the mask grays");
                // review 2026-12-09: leaf variants met first never take the last ids: every class still gets one of its own, never 0
                var leafFirst = new Proof3DCarve.Ids();
                foreach (var n in names) leafFirst.Of(n, true);
                var plainIds = names.Select(n => leafFirst.Of(n, false)).ToList();
                Check(plainIds.All(i => i >= 1 && i <= Proof3DCarve.MaxId) && leafFirst.List.Count <= Proof3DCarve.MaxId
                      && names.All(n => leafFirst.List[leafFirst.Of(n, false) - 1].Cls == n), "carve: with the leaf variants met first every class still has an id of its own, never 0");
                // review 2026-12-09: an effect's own group is never a shape of the mask
                Check(Proof3DCarve.IsEffectGroup(global::Corel.Interop.VGCore.cdrShapeType.cdrContourGroupShape) && Proof3DCarve.IsEffectGroup(global::Corel.Interop.VGCore.cdrShapeType.cdrDropShadowGroupShape)
                      && Proof3DCarve.IsEffectGroup(global::Corel.Interop.VGCore.cdrShapeType.cdrBlendGroupShape) && Proof3DCarve.IsEffectGroup(global::Corel.Interop.VGCore.cdrShapeType.cdrExtrudeGroupShape)
                      && !Proof3DCarve.IsEffectGroup(global::Corel.Interop.VGCore.cdrShapeType.cdrGroupShape) && !Proof3DCarve.IsEffectGroup(global::Corel.Interop.VGCore.cdrShapeType.cdrTextShape), "carve: effect groups are known");
                // review 2026-12-09: the carving settings are in the drawing's mark (off, or a depth changed, draws again)
                Func<string, double> d0 = n => Proof3DCarve.ClassOf(n).Depth;
                Func<string, double> d1 = n => n == "vcut" ? 0.2 : Proof3DCarve.ClassOf(n).Depth;
                var stonesM = new List<(string, string)> { ("s1", "t") };
                var facesM = new List<(string, string, string)> { ("s1", "main.front", "f1") };
                string Mk(string carve) => Proof3DStone.DrawingMarkOf("file|title|5|" + carve, stonesM, facesM);
                Check(Proof3DCarve.SettingsMarkOf(true, d0) == Proof3DCarve.SettingsMarkOf(true, d0) && Mk(Proof3DCarve.SettingsMarkOf(true, d0)) != Mk(Proof3DCarve.SettingsMarkOf(false, d0))
                      && Mk(Proof3DCarve.SettingsMarkOf(true, d0)) != Mk(Proof3DCarve.SettingsMarkOf(true, d1)), "carve: turning the carving off or changing a depth changes the drawing's mark");
                // the mask is served beside its picture; nothing else is
                var root = Path.Combine(Path.GetTempPath(), "p3-none");
                Check(Proof3DArt.ArtFile(Proof3DArt.UrlPrefix + "0a1b2c3d/2.mask.png", root, "0a1b2c3d") == Path.Combine(root, "0a1b2c3d", "2.mask.png")
                      && Proof3DArt.ArtFile(Proof3DArt.UrlPrefix + "0a1b2c3d/2.mask.jpg", root, "0a1b2c3d") == null
                      && Proof3DArt.ArtFile(Proof3DArt.UrlPrefix + "0a1b2c3d/mask.png", root, "0a1b2c3d") == null, "carve: the mask address is served, no other name");
                // the cache is keyed by the face's mark: same face size, a place known, carving the same
                var c = new Proof3DArt.Cached { Token = "0a1b2c3d", Name = "1.png", Pw = 300, Ph = 200, Ow = 34.62, Oh = 23.21, Rect = new[] { 1.0, 2, 3, 4 }, Carve = true };
                c.Mask = "1.mask.png"; c.Classes = new Proof3DCarve.Ids(); c.Classes.Of("vcut", false);
                var flatC = new Proof3DArt.Cached { Token = "0a1b2c3d", Name = "1.png", Pw = 300, Ph = 200, Ow = 34.62, Oh = 23.21, Rect = new[] { 1.0, 2, 3, 4 }, Carve = true };
                var offC = new Proof3DArt.Cached { Token = "0a1b2c3d", Name = "1.png", Pw = 300, Ph = 200, Ow = 34.62, Oh = 23.21, Rect = new[] { 1.0, 2, 3, 4 }, Carve = false };
                Check(!Proof3DArt.Reuse(flatC, 34.62, 23.21, true) && Proof3DArt.Reuse(offC, 34.62, 23.21, false), "carve: a picture whose mask failed is made again (its note said again); a flat one made with carving off is kept");
                Check(Proof3DArt.Reuse(c, 34.62, 23.21, true) && Proof3DArt.Reuse(c, 34.63, 23.2, true) && !Proof3DArt.Reuse(c, 34.62, 23.21, false) && !Proof3DArt.Reuse(c, 35, 23.21, true)
                      && !Proof3DArt.Reuse(new Proof3DArt.Cached { Token = "0a1b2c3d", Name = "1.png", Ow = 34.62, Oh = 23.21, Carve = true }, 34.62, 23.21, true),
                      "carve: a cached picture is reused for the same face size and carving, never without its place");
                // the place measured in the temporary copy: the design's box less the outline copy's corner (any frame)
                var r1 = Proof3DArt.ArtRect(10, 20, 12.5, 23, 5, 4);
                var r2 = Proof3DArt.ArtRect(-100, 50, -97.5, 53, 5, 4);
                Check(r1.SequenceEqual(r2) && r1.SequenceEqual(new[] { 2.5, 3, 5, 4 }), "carve: the design's place on the face is the same in the copy's frame");
                Check(Proof3DArt.SkipReason(true, 9, 0, 0) == "design has no size" && Proof3DArt.SkipReason(true, 9, 5, 4) == null && Proof3DArt.SkipReason(false, -1, double.NaN, double.NaN) == "has no design",
                      "carve: the skip reasons are as before");
                Check(Proof3DCarve.AssumptionText(n => Proof3DCarve.ClassOf(n).Depth).Contains("vcut 0.125 in") && Proof3DCarve.AssumptionText(n => Proof3DCarve.ClassOf(n).Depth).Contains("surface face"), "carve: the assumed depths are said in words");
            });

            return fails;
        }

        // a one-triangle .glb (minMax: POSITION has min and max; jsonPad: extra bytes that break the 4-byte alignment)
        private static byte[] SampleGlb(bool minMax, int jsonPad)
        {
            var acc = "{\"bufferView\":0,\"componentType\":5126,\"count\":3,\"type\":\"VEC3\"" + (minMax ? ",\"min\":[0,0,0],\"max\":[1,1,0]" : "") + "}";
            var json = "{\"asset\":{\"version\":\"2.0\"},\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0}}]}],\"accessors\":[" + acc +
                       "],\"bufferViews\":[{\"buffer\":0,\"byteOffset\":0,\"byteLength\":36}],\"buffers\":[{\"byteLength\":36}]}";
            var j = Encoding.UTF8.GetBytes(json).ToList();
            while (j.Count % 4 != 0) j.Add(0x20);
            for (int i = 0; i < jsonPad; i++) j.Add(0x20);
            var bin = new byte[36];
            var o = new List<byte>();
            void U(uint v) => o.AddRange(BitConverter.GetBytes(v));
            int total = 12 + 8 + j.Count + 8 + bin.Length;
            U(0x46546C67); U(2); U((uint)total);
            U((uint)j.Count); U(0x4E4F534A); o.AddRange(j);
            U((uint)bin.Length); U(0x004E4942); o.AddRange(bin);
            return o.ToArray();
        }

        // a stored zip as the page writes a .usdz (align: data at multiples of 64; method: 0 stored, 8 says compressed; badCrc)
        private static byte[] SampleZip((string Name, byte[] Data)[] entries, bool align, int method, bool badCrc)
        {
            var o = new List<byte>();
            var cd = new List<byte>();
            void U16(List<byte> l, int v) { l.Add((byte)v); l.Add((byte)(v >> 8)); }
            void U32(List<byte> l, uint v) => l.AddRange(BitConverter.GetBytes(v));
            foreach (var (name, data) in entries)
            {
                var nb = Encoding.UTF8.GetBytes(name);
                int at = o.Count, pad = align ? (64 - (at + 30 + nb.Length) % 64) % 64 : 0;
                if (pad > 0 && pad < 4) pad += 64;
                if (!align && (at + 30 + nb.Length) % 64 == 0) pad = 4;
                uint crc = Proof3DFiles.Crc32(data, 0, data.Length) ^ (badCrc ? 1u : 0u);
                U32(o, 0x04034b50); U16(o, 10); U16(o, 0); U16(o, method); U16(o, 0); U16(o, 33);
                U32(o, crc); U32(o, (uint)data.Length); U32(o, (uint)data.Length); U16(o, nb.Length); U16(o, pad);
                o.AddRange(nb);
                if (pad > 0) { U16(o, 0x1986); U16(o, pad - 4); o.AddRange(new byte[pad - 4]); }
                o.AddRange(data);
                U32(cd, 0x02014b50); U16(cd, 20); U16(cd, 10); U16(cd, 0); U16(cd, method); U16(cd, 0); U16(cd, 33);
                U32(cd, crc); U32(cd, (uint)data.Length); U32(cd, (uint)data.Length); U16(cd, nb.Length); U16(cd, 0); U16(cd, 0);
                U16(cd, 0); U16(cd, 0); U32(cd, 0); U32(cd, (uint)at); cd.AddRange(nb);
            }
            int cdAt = o.Count;
            o.AddRange(cd);
            U32(o, 0x06054b50); U16(o, 0); U16(o, 0); U16(o, entries.Length); U16(o, entries.Length);
            U32(o, (uint)cd.Count); U32(o, (uint)cdAt); U16(o, 0);
            return o.ToArray();
        }
    }
}
