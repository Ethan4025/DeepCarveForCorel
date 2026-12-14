using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Checks of the online design library's add-in calls (library-contract.md, 2026-12-13) against a made-up website (no
    /// network): the upload's requests and item JSON, the tag words as tag ids, the no-identity answer, and the font install
    /// count (already on the PC / installed / no installs left / freed / dropped / 60 days without an answer). Fonts go to a
    /// temp folder and a test registry key (never the real Fonts key; nothing is loaded into Windows); both are removed
    /// afterwards. Run by tools\check-build.ps1.
    /// </summary>
    internal static class DesignLibrarySelfTest
    {
        private const string Key = "selftest-not-a-real-key";
        private const string Machine = "selftest-machine";
        private const string Site = "https://download.deepcarve.design/api/library/";

        internal static List<string> SelfTest()
        {
            var bad = new List<string>();
            void Check(bool ok, string what) { if (!ok) bad.Add(what); }
            try { Requests(Check); } catch (Exception ex) { bad.Add("requests: " + ex.Message); }
            try { Tags(Check); } catch (Exception ex) { bad.Add("tags: " + ex.Message); }
            try { Upload(Check).GetAwaiter().GetResult(); } catch (Exception ex) { bad.Add("upload: " + ex.Message); }
            try { Seats(Check).GetAwaiter().GetResult(); } catch (Exception ex) { bad.Add("font installs: " + ex.Message); }
            return bad;
        }

        // ------------------------------------------------------------------ the made-up website

        private sealed class Asked
        {
            public string Method, Path, Key, Machine, Type, Text;
            public byte[] Body;
            public override string ToString() => Method + " " + Path;
        }

        private sealed class FakeSite : HttpMessageHandler
        {
            public readonly List<Asked> Log = new List<Asked>();
            public Func<Asked, HttpResponseMessage> Answer;
            public bool Offline;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken cancel)
            {
                var a = new Asked
                {
                    Method = req.Method.Method, Path = req.RequestUri.AbsolutePath,
                    Key = req.Headers.TryGetValues("X-DC-Key", out var k) ? k.FirstOrDefault() : null,
                    Machine = req.Headers.TryGetValues("X-DC-Machine", out var m) ? m.FirstOrDefault() : null,
                };
                if (req.RequestUri.Host != "download.deepcarve.design") a.Path = "WRONG HOST " + req.RequestUri.Host;
                if (req.Content != null)
                {
                    a.Body = await req.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    a.Type = req.Content.Headers.ContentType?.MediaType;
                    a.Text = Encoding.UTF8.GetString(a.Body);
                }
                lock (Log) Log.Add(a);
                if (Offline) throw new HttpRequestException("offline");
                return Answer(a);
            }
        }

        private static HttpResponseMessage Json(HttpStatusCode code, JObject o)
            => new HttpResponseMessage(code) { Content = new StringContent(o.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json") };
        private static HttpResponseMessage Bytes(byte[] b)
            => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(b) };

        // ------------------------------------------------------------------ requests

        private static void Requests(Action<bool, string> check)
        {
            var it = new LibraryItem { Kind = LibraryItem.Emblem, Number = "  E-101 ", Name = " Cross  with roses ", Tags = { "roses" } };
            var o = OnlineUpload.Build(it, "org", new List<string> { "roses", "crosses" }, "c1", "p1");
            check((string)o["section"] == "emblem", "an emblem goes as section emblem");
            check((string)o["name"] == "Cross with roses", "the name is cleaned");
            check((string)o["number"] == "E-101", "the number is sent");
            check((string)o["audience"] == "org", "audience org");
            check(string.Join(",", o["tags"].Select(t => (string)t)) == "roses,crosses", "tag ids sent in order");
            check((string)o["files"]["cdr"] == "c1" && (string)o["files"]["preview"] == "p1", "file ids under files.cdr / files.preview");
            check(o["public"] == null, "nothing says public");

            var tpl = new LibraryItem { Kind = LibraryItem.Monument, Number = new string('9', 50), Name = "" };
            var t2 = OnlineUpload.Build(tpl, "children", null, "c", "p");
            check((string)t2["section"] == "template", "a monument goes as section template");
            check((string)t2["audience"] == "children", "audience children");
            check(((string)t2["number"]).Length == 40, "the number is at most 40 characters");
            check((string)t2["name"] == new string('9', 40) || (string)t2["name"] == new string('9', 50), "no name: the number is the name");
            var none = OnlineUpload.Build(new LibraryItem { Kind = LibraryItem.Emblem, Name = "x" }, "org", null, "c", "p");
            check(none["number"] == null, "no number: none sent");

            // files and checks before anything is sent
            var dir = TempDir();
            try
            {
                var cdr = Path.Combine(dir, "a.cdr"); var png = Path.Combine(dir, "a.png");
                File.WriteAllBytes(cdr, RiffCdr());
                File.WriteAllBytes(png, Png());
                var item = new LibraryItem { Kind = LibraryItem.Emblem, Number = "E1", Name = "Rose" };
                check(OnlineUpload.Check(item, cdr, png, "org", out _, out _) == null, "a good design passes the checks");
                check(OnlineUpload.Check(item, cdr, png, "public", out _, out _) != null, "audience public is refused");
                check(OnlineUpload.Check(item, cdr, png, null, out _, out _) != null, "no audience is refused");
                var shop = new LibraryItem { Kind = LibraryItem.Emblem, Number = "M1", Name = "Monu-Cad", ShopOnly = true };
                check((OnlineUpload.Check(shop, cdr, png, "org", out _, out _) ?? "").Contains("this shop only"), "a shop-only design is never sent");
                check(OnlineUpload.Check(item, Path.Combine(dir, "none.cdr"), png, "org", out _, out _) != null, "a missing file is said");
                var big = Path.Combine(dir, "big.cdr");
                using (var fs = File.Create(big)) { fs.Write(RiffCdr(), 0, 12); fs.SetLength(OnlineClient.MaxFile + 1); }
                check((OnlineUpload.Check(item, big, png, "org", out _, out _) ?? "").Contains("up to 4 MB"), "over 4 MB: a clear message");
                File.WriteAllBytes(Path.Combine(dir, "not.cdr"), Encoding.ASCII.GetBytes("this is not a CorelDRAW file"));
                check(OnlineUpload.Check(item, Path.Combine(dir, "not.cdr"), png, "org", out _, out _) != null, "a file that is not CorelDRAW is refused");
                check(OnlineUpload.Check(item, cdr, cdr, "org", out _, out _) != null, "a preview that is not PNG or JPEG is refused");
            }
            finally { TryDeleteDir(dir); }

            check(OnlineUpload.IsCdr(RiffCdr()), "RIFF....CDR is CorelDRAW");
            check(OnlineUpload.IsCdr(ZipCdr("content/riffData.cdr")) && OnlineUpload.IsCdr(ZipCdr("content/root.dat")), "an X4+ zip is CorelDRAW");
            check(!OnlineUpload.IsCdr(ZipCdr("word/document.xml")), "another zip is not");
            check(OnlineUpload.PictureType(Png()) == "image/png" && OnlineUpload.PictureType(new byte[] { 0xFF, 0xD8, 0xFF, 0, 0, 0, 0, 0 }) == "image/jpeg", "picture kinds");
            check(OnlineClient.SafeId("f-abc_1") != null && OnlineClient.SafeId("../x") == null && OnlineClient.SafeId("a/b") == null && OnlineClient.SafeId("") == null, "ids in paths");
            check(OnlineClient.BaseOf(DesignLibrarySync.CatalogUrl) == Site, "the API base from the catalogue address");
            check(!OnlineClient.NotLinked.ToLowerInvariant().Contains("key"), "the not-linked words name no key");
            check(OnlineKey.Make("2243", "aaa.bbb.ccc") == "online 2243 aaa.bbb.ccc" && OnlineKey.Stable("online 2243 aaa.bbb.ccc") == "online 2243"
                && OnlineKey.Stable("ABCD-EFGH") == "ABCD-EFGH" && !OnlineKey.Is("ABCD-EFGH")
                && OnlineKey.WithOwnKey("2243", "aaa.bbb.ccc", "ABCD-EFGH") == "online 2243 aaa.bbb.ccc ABCD-EFGH" && OnlineKey.WithOwnKey("2243", "a.b.c", null) == "online 2243 a.b.c"
                && OnlineKey.Stable("online 2243 aaa.bbb.ccc ABCD-EFGH") == "online 2243", "a deepcarve.online key locks the cache by its organization, not its token");
            check(DesignLibraryFiles.NotGranted(403, "not_installed") && DesignLibraryFiles.NotGranted(404, "not_found"), "freed / gone fonts are seen");
            check(!DesignLibraryFiles.NotGranted(403, "bad_key") && !DesignLibraryFiles.NotGranted(404, "no_file") && !DesignLibraryFiles.NotGranted(500, null)
                && !DesignLibraryFiles.NotGranted(0, null), "a refused key, a missing file or no answer keeps the fonts");
        }

        // ------------------------------------------------------------------ tags

        private static JArray Taxonomy() => JArray.Parse(@"[
            { id: 'religious', name: 'Religious', parents: [], words: ['faith', 'christian'] },
            { id: 'crosses', name: 'Crosses', parents: ['religious'], words: ['cross', 'crucifix'] },
            { id: 'praying-hands', name: 'Praying hands', parents: ['religious'], words: ['prayer'] },
            { id: 'flowers', name: 'Flowers', parents: [], words: ['flower', 'floral'] },
            { id: 'roses', name: 'Roses', parents: ['flowers'], words: ['rose'] },
            { id: 'lilies', name: 'Lilies', parents: ['flowers'], words: ['lily'] },
            { id: 'shop-sunsets', name: 'Sunsets', parents: [], words: [] } ]");

        private static void Tags(Action<bool, string> check)
        {
            check(OnlineUpload.Singular("lilies") == "lily" && OnlineUpload.Singular("crosses") == "cross" && OnlineUpload.Singular("boxes") == "box"
                && OnlineUpload.Singular("churches") == "church" && OnlineUpload.Singular("roses") == "rose" && OnlineUpload.Singular("bus") == "bus"
                && OnlineUpload.Singular("iris") == "iris" && OnlineUpload.Singular("glass") == "glass" && OnlineUpload.Singular("dogs") == "dog"
                && OnlineUpload.Singular("gas") == "gas", "singular words");
            check(OnlineUpload.Key("Cross with Roses") == "cross rose", "a tag's words (stop words dropped)");
            var (ids, fresh) = OnlineUpload.MapTags(new[] { "Roses", "cross", "Praying Hands", "crucifix", "lily", "floral", "Sunset", "sunsets", "Anchor", " anchors ", "", "ROSE" }, Taxonomy());
            check(string.Join(",", ids) == "roses,crosses,praying-hands,lilies,flowers,shop-sunsets", "words as tag ids: " + string.Join(",", ids));
            check(string.Join("|", fresh) == "Anchor", "the other words become new tags, each once: " + string.Join("|", fresh));
            var (none, all) = OnlineUpload.MapTags(new[] { "Roses" }, null);
            check(none.Count == 0 && all.SequenceEqual(new[] { "Roses" }), "no kept catalogue: every word is new");
            var t = OnlineUpload.NewTag("  Anchor ");
            check((string)t["section"] == "tag" && (string)t["name"] == "Anchor" && t["parents"] is JArray && t["words"] is JArray, "a new tag's JSON");
        }

        // ------------------------------------------------------------------ upload

        private static async Task Upload(Action<bool, string> check)
        {
            var dir = TempDir();
            var site = new FakeSite();
            int n = 0;
            site.Answer = a =>
            {
                if (a.Method == "PUT" && a.Path == "/api/library/addon/files") return Json(HttpStatusCode.OK, new JObject { ["file"] = new JObject { ["id"] = (++n).ToString("x32"), ["type"] = a.Type } });
                if (a.Method == "POST" && a.Path == "/api/library/addon/items")
                {
                    var o = JObject.Parse(a.Text);
                    if ((string)o["section"] == "tag") return Json(HttpStatusCode.OK, new JObject { ["item"] = new JObject { ["id"] = "t-" + ((string)o["name"]).ToLowerInvariant() } });
                    return Json(HttpStatusCode.OK, new JObject { ["item"] = new JObject { ["id"] = "e-0123456789" } });
                }
                return Json(HttpStatusCode.NotFound, new JObject { ["error"] = "not_found" });
            };
            try
            {
                var cdr = Path.Combine(dir, "E1.cdr"); var png = Path.Combine(dir, "E1.png");
                File.WriteAllBytes(cdr, ZipCdr("content/riffData.cdr"));
                File.WriteAllBytes(png, Png());
                var item = new LibraryItem { Kind = LibraryItem.Emblem, Number = "E1", Name = "Cross with roses", Tags = { "Roses", "cross", "Anchor" } };
                using (var http = new HttpClient(site, false))
                {
                    // no identity: nothing is asked of the website
                    var r0 = await OnlineUpload.SendAsync(new OnlineClient(http, null, null), item, cdr, png, "org", Taxonomy(), CancellationToken.None);
                    check(!r0.Ok && r0.Message == OnlineClient.NotLinked && site.Log.Count == 0, "no identity: \"available once your company is linked\", no request");
                    var a0 = await new OnlineClient(http, "", Machine).PostJsonAsync("addon/items", new JObject(), CancellationToken.None);
                    check(a0.NoIdentity && !a0.Ok && site.Log.Count == 0, "a key without a PC id is no identity");

                    var r = await OnlineUpload.SendAsync(new OnlineClient(http, Key, Machine), item, cdr, png, "children", Taxonomy(), CancellationToken.None);
                    check(r.Ok && r.Id == "e-0123456789", "the upload succeeds with the item's id: " + r.Message);
                    check(string.Join(" ; ", site.Log) == "PUT /api/library/addon/files ; PUT /api/library/addon/files ; POST /api/library/addon/items ; POST /api/library/addon/items",
                        "the requests in order: " + string.Join(" ; ", site.Log));
                    check(site.Log.All(a => a.Key == Key && a.Machine == Machine), "every request carries X-DC-Key and X-DC-Machine");
                    check(site.Log.Count == 4 && site.Log[0].Body.SequenceEqual(File.ReadAllBytes(cdr)) && site.Log[1].Body.SequenceEqual(Png()), "the cdr then the png, raw");
                    check(site.Log.Count == 4 && site.Log[1].Type == "image/png", "the png is sent as image/png");
                    var tag = site.Log.Count == 4 ? JObject.Parse(site.Log[2].Text) : new JObject();
                    check((string)tag["section"] == "tag" && (string)tag["name"] == "Anchor", "the new word goes as the company's own tag");
                    var body = site.Log.Count == 4 ? JObject.Parse(site.Log[3].Text) : new JObject();
                    check((string)body["section"] == "emblem" && (string)body["name"] == "Cross with roses" && (string)body["number"] == "E1"
                        && (string)body["audience"] == "children", "the item's fields: " + body.ToString(Newtonsoft.Json.Formatting.None));
                    check(string.Join(",", (body["tags"] as JArray ?? new JArray()).Select(x => (string)x)) == "roses,crosses,t-anchor", "the item's tags");
                    check((string)body["files"]?["cdr"] == 1.ToString("x32") && (string)body["files"]?["preview"] == 2.ToString("x32"), "the item's files are the uploaded ids");

                    // the website refuses the file
                    site.Log.Clear();
                    site.Answer = a => Json(HttpStatusCode.RequestEntityTooLarge, new JObject { ["error"] = "too_big" });
                    var r2 = await OnlineUpload.SendAsync(new OnlineClient(http, Key, Machine), item, cdr, png, "org", Taxonomy(), CancellationToken.None);
                    check(!r2.Ok && r2.Message.Contains("4 MB") && site.Log.Count == 1, "413 from the website: a clear message, nothing more sent");
                    // the download limit (429 with limit and retryAfter)
                    site.Answer = a => Json((HttpStatusCode)429, new JObject { ["error"] = "slow_down", ["limit"] = "hour", ["retryAfter"] = 3600 });
                    var lim = await new OnlineClient(http, Key, Machine).GetFileAsync("addon/items/e-0123456789/cdr", CancellationToken.None);
                    check(!lim.Ok && lim.Message.Contains("this hour") && lim.Message.Contains("1 hour"), "429: the limit and when to try again: " + lim.Message);
                    // offline
                    site.Offline = true;
                    var r3 = await OnlineUpload.SendAsync(new OnlineClient(http, Key, Machine), item, cdr, png, "org", Taxonomy(), CancellationToken.None);
                    check(!r3.Ok && r3.Message.Contains("Could not reach"), "offline: said, never thrown");
                }
                // the contract's entry, through the test hooks
                OnlineClient.HandlerForTest = site;
                OnlineClient.IdentityForTest = Tuple.Create("", "");
                site.Offline = false; site.Log.Clear();
                var r4 = await OnlineUpload.SendAsync(item, cdr, png, "org");
                check(!r4.Ok && r4.Message == OnlineClient.NotLinked && site.Log.Count == 0, "SendAsync without an identity");
            }
            finally
            {
                OnlineClient.HandlerForTest = null;
                OnlineClient.IdentityForTest = null;
                TryDeleteDir(dir);
            }
        }

        // ------------------------------------------------------------------ font installs

        private static async Task Seats(Action<bool, string> check)
        {
            var dir = TempDir();
            var fontsDir = Path.Combine(dir, "Fonts");
            var testKey = @"Software\DeepCarve\SelfTest\Fonts-" + Guid.NewGuid().ToString("N");
            var said = new List<string>();
            var oldSay = DesignLibraryFiles.Say;
            DesignLibraryFiles.FontsDirForTest = fontsDir;
            DesignLibraryFiles.FontsKeyForTest = testKey;
            DesignLibraryFiles.FamiliesForTest = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Windows Has It" };
            DesignLibraryFiles.Say = s => { lock (said) said.Add(s); };
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(testKey)) k.SetValue("User Has It (TrueType)", @"C:\nowhere\userhasit.ttf");
                var site = new FakeSite();
                var granted = new HashSet<string>();
                var files = new Dictionary<string, byte[]> { ["f-new"] = Ttf(1), ["f-full"] = Ttf(2), ["f-win"] = Ttf(3), ["f-user"] = Ttf(4), ["f-drop"] = Ttf(5) };
                site.Answer = a =>
                {
                    var p = a.Path.Replace("/api/library/addon/fonts/", "");
                    if (a.Method == "POST" && p.EndsWith("/install"))
                    {
                        var id = p.Substring(0, p.Length - 8);
                        if (id == "f-full") return Json(HttpStatusCode.Conflict, new JObject { ["error"] = "no_seats", ["used"] = 3, ["seats"] = 3 });
                        granted.Add(id);
                        return Json(HttpStatusCode.OK, new JObject { ["ok"] = true, ["used"] = 1, ["seats"] = 5 });
                    }
                    if (a.Method == "POST" && p.EndsWith("/uninstall")) { granted.Remove(p.Substring(0, p.Length - 10)); return Json(HttpStatusCode.OK, new JObject { ["ok"] = true }); }
                    if (a.Method == "POST" && p.EndsWith("/present")) return Json(HttpStatusCode.OK, new JObject { ["ok"] = true });
                    if (a.Method == "GET" && files.ContainsKey(p)) return granted.Contains(p) ? Bytes(files[p]) : Json(HttpStatusCode.Forbidden, new JObject { ["error"] = "not_installed" });
                    return Json(HttpStatusCode.NotFound, new JObject { ["error"] = "not_found" });
                };
                JArray Fonts(params string[] which) => new JArray(which.Select(id => new JObject
                {
                    ["id"] = id, ["fullName"] = id == "f-win" ? "Windows Has It" : id == "f-user" ? "User Has It" : "Library " + id, ["seats"] = 5, ["used"] = 0,
                }));
                string Asked() => string.Join(" ; ", site.Log);
                using (var http = new HttpClient(site, false))
                {
                    var client = new OnlineClient(http, Key, Machine);

                    // 1. the first sync
                    await DesignLibraryFiles.SyncFontsAsync(client, Fonts("f-win", "f-user", "f-new", "f-full", "f-drop"), dir, CancellationToken.None);
                    check(Asked() == "POST /api/library/addon/fonts/f-win/present ; POST /api/library/addon/fonts/f-user/present ; POST /api/library/addon/fonts/f-new/install ; GET /api/library/addon/fonts/f-new ; POST /api/library/addon/fonts/f-full/install ; POST /api/library/addon/fonts/f-drop/install ; GET /api/library/addon/fonts/f-drop",
                        "first sync: present / install / no seats: " + Asked());
                    check(site.Log.Where(a => a.Method == "POST").All(a => (string)JObject.Parse(a.Text)["machine"] == Environment.MachineName), "install, present and uninstall name this computer");
                    check(site.Log.All(a => a.Key == Key && a.Machine == Machine), "font calls carry X-DC-Key and X-DC-Machine");
                    var installed = Directory.Exists(fontsDir) ? Directory.GetFiles(fontsDir) : new string[0];
                    check(installed.Length == 2, "two fonts installed (the new one and the one to drop): " + installed.Length);
                    using (var k = Registry.CurrentUser.OpenSubKey(testKey))
                        check(k.GetValueNames().Contains("Library f-new (TrueType)") && installed.Contains((string)k.GetValue("Library f-new (TrueType)")), "the installed font is registered (test key)");
                    check(said.Any(s => s.Contains("Library f-full not installed") && s.Contains("installs are in use") && s.Contains("3")), "no seats: said in the log");
                    check(!installed.Any(f => f.Contains("f-full")), "no seats: not installed");

                    // 2. again: nothing new asked but the files of the installed ones (no second present, no second install)
                    site.Log.Clear(); said.Clear();
                    await DesignLibraryFiles.SyncFontsAsync(client, Fonts("f-win", "f-user", "f-new", "f-full", "f-drop"), dir, CancellationToken.None);
                    check(Asked() == "GET /api/library/addon/fonts/f-new ; POST /api/library/addon/fonts/f-full/install ; GET /api/library/addon/fonts/f-drop",
                        "second sync asks only for the installed files (and the font without seats again): " + Asked());
                    check(Directory.GetFiles(fontsDir).Length == 2, "second sync changes nothing");

                    // 3. the library changes f-new's file and drops f-drop; the company freed nothing yet
                    files["f-new"] = Ttf(9);
                    site.Log.Clear(); said.Clear();
                    await DesignLibraryFiles.SyncFontsAsync(client, Fonts("f-win", "f-user", "f-new", "f-full"), dir, CancellationToken.None);
                    check(Asked().Contains("POST /api/library/addon/fonts/f-drop/uninstall"), "a dropped font gives its install back: " + Asked());
                    var left = Directory.GetFiles(fontsDir);
                    check(left.Length == 1 && File.ReadAllBytes(left[0]).SequenceEqual(Ttf(9)), "the changed font has its new file, the dropped one is gone");
                    using (var k = Registry.CurrentUser.OpenSubKey(testKey))
                        check(!k.GetValueNames().Any(v => v.Contains("f-drop")) && k.GetValueNames().Contains("User Has It (TrueType)"), "the dropped font's registry value goes, the user's own font stays");

                    // 4. the company frees this PC's install of f-new on the website
                    granted.Remove("f-new");
                    site.Log.Clear(); said.Clear();
                    await DesignLibraryFiles.SyncFontsAsync(client, Fonts("f-win", "f-user", "f-new", "f-full"), dir, CancellationToken.None);
                    check(Directory.GetFiles(fontsDir).Length == 0, "a freed font is uninstalled");
                    check(Asked().Contains("POST /api/library/addon/fonts/f-new/uninstall"), "a freed font POSTs uninstall");
                    site.Log.Clear();
                    await DesignLibraryFiles.SyncFontsAsync(client, Fonts("f-win", "f-user", "f-new", "f-full"), dir, CancellationToken.None);
                    check(!Asked().Contains("f-new"), "a freed font is not asked for again: " + Asked());

                    // 5. 60 days without an answer for the company
                    granted.Clear(); site.Log.Clear();
                    await DesignLibraryFiles.SyncFontsAsync(client, Fonts("f-drop"), dir, CancellationToken.None);
                    check(Directory.GetFiles(fontsDir).Length == 1, "installed again for the expiry check");
                    DesignLibraryFiles.ExpireFonts(dir, DateTime.UtcNow.AddDays(59));
                    check(Directory.GetFiles(fontsDir).Length == 1, "59 days: kept");
                    DesignLibraryFiles.ExpireFonts(dir, DateTime.UtcNow.AddDays(61));
                    check(Directory.GetFiles(fontsDir).Length == 0, "61 days: the library's fonts are removed");
                    using (var k = Registry.CurrentUser.OpenSubKey(testKey))
                        check(k.GetValueNames().SequenceEqual(new[] { "User Has It (TrueType)" }), "61 days: only the user's own font is left registered");
                    check(said.Any(s => s.Contains("60 days")), "the removal is said");

                    // 6. no identity: nothing asked, nothing installed
                    site.Log.Clear();
                    await DesignLibraryFiles.SyncFontsAsync(new OnlineClient(http, null, null), Fonts("f-new"), dir, CancellationToken.None);
                    check(site.Log.Count == 0 && Directory.GetFiles(fontsDir).Length == 0, "no identity: no font calls, nothing installed");
                }
            }
            finally
            {
                DesignLibraryFiles.Say = oldSay;
                DesignLibraryFiles.FontsDirForTest = null;
                DesignLibraryFiles.FontsKeyForTest = null;
                DesignLibraryFiles.FamiliesForTest = null;
                try { Registry.CurrentUser.DeleteSubKeyTree(testKey, false); } catch { }
                try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\DeepCarve\SelfTest", true)) if (k != null && k.SubKeyCount == 0 && k.ValueCount == 0) { k.Close(); Registry.CurrentUser.DeleteSubKey(@"Software\DeepCarve\SelfTest", false); } } catch { }
                TryDeleteDir(dir);
            }
        }

        // ------------------------------------------------------------------ helpers

        private static string TempDir()
        {
            var d = Path.Combine(Path.GetTempPath(), "deepcarve-libtest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }
        private static void TryDeleteDir(string d) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { } }

        private static byte[] RiffCdr() => new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F', 4, 0, 0, 0, (byte)'C', (byte)'D', (byte)'R', (byte)'X', 0, 0, 0, 0 };
        private static byte[] Png() => new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };
        private static byte[] Ttf(byte n) => new byte[] { 0, 1, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, n, n, n, n };

        private static byte[] ZipCdr(string entry)
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                using (var s = zip.CreateEntry(entry).Open()) s.Write(new byte[] { 1, 2, 3 }, 0, 3);
                return ms.ToArray();
            }
        }
    }
}
