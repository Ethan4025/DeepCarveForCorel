using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Checks of the online library without CorelDRAW or the website (tools\check-build.ps1 runs <see cref="SelfTest"/>):
    /// the catalogue's emblems and templates read (sections missing, odd entries), the list answer (search, folders, not
    /// linked), the CorelDRAW file sniff, the refusal words, the item address, and the encrypted cache (round trip, another
    /// key, a changed design, 60 days unused, 60 days unverified, stray files). Works in a new folder under the system's
    /// temporary folder and removes it; never %LOCALAPPDATA%\DeepCarve\Library Cache. Fetches nothing.
    /// </summary>
    public static class OnlineLibrarySelfTest
    {
        private const string Catalog = @"{
          ""format"": ""deepcarve-library-1"", ""paints"": [], ""granites"": [],
          ""tags"": [
            { ""id"": ""religious"", ""name"": ""Religious"", ""parents"": [], ""words"": [] },
            { ""id"": ""crosses"", ""name"": ""Crosses"", ""parents"": [""religious""], ""words"": [""cross"", ""crucifix""] },
            { ""id"": ""flowers"", ""name"": ""Flowers"", ""parents"": [], ""words"": [""floral""] },
            { ""id"": ""roses"", ""name"": ""Roses"", ""parents"": [""flowers""], ""words"": [""rose""] }
          ],
          ""emblems"": [
            { ""id"": ""e1"", ""name"": ""Cross with roses"", ""number"": ""R-1"", ""tags"": [""crosses"", ""roses""], ""preview"": ""https://example.invalid/p/e1.png"", ""updated"": ""2026-12-13T10:00:00Z"" },
            { ""id"": ""e2"", ""name"": ""Rose"", ""tags"": [""roses""], ""files"": { ""preview"": ""https://example.invalid/p/e2.png"" }, ""version"": 3 },
            { ""id"": ""e3"", ""name"": """", ""number"": ""N-3"", ""tags"": [], ""preview"": ""http://example.invalid/not-https.png"" },
            { ""id"": ""e1"", ""name"": ""same id again"" },
            { ""id"": ""e4"", ""name"": ""No file"", ""hasCdr"": false, ""tags"": [""roses""] },
            { ""name"": ""no id"" },
            ""not an object""
          ]
        }";

        public static List<string> SelfTest()
        {
            var bad = new List<string>();
            void Check(bool ok, string what) { if (!ok) bad.Add(what); }
            try { Entries(Check); } catch (Exception ex) { bad.Add("entries: " + ex.Message); }
            try { Listing(Check); } catch (Exception ex) { bad.Add("list: " + ex.Message); }
            try { Files(Check); } catch (Exception ex) { bad.Add("files: " + ex.Message); }
            var dir = Path.Combine(Path.GetTempPath(), "deepcarve-online-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var was = OnlineLibrary.CacheDirForTest;
            OnlineLibrary.CacheDirForTest = dir;
            try { Cache(dir, Check); } catch (Exception ex) { bad.Add("cache: " + ex.Message); }
            finally
            {
                OnlineLibrary.CacheDirForTest = was;
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
            return bad;
        }

        private static void Entries(Action<bool, string> Check)
        {
            var c = JObject.Parse(Catalog);
            var e = OnlineLibrary.Entries(c, LibraryItem.Emblem);
            Check(e.Count == 3 && e[0].Id == "e1" && e[1].Id == "e2" && e[2].Id == "e3", "entries: three read, the repeated id and the one with no id left out (got " + e.Count + ")");
            Check(e[0].Preview == "https://example.invalid/p/e1.png" && e[1].Preview == "https://example.invalid/p/e2.png" && e[2].Preview == null,
                  "entries: https previews (also files.preview), plain http left out");
            Check(e[2].Name == "N-3" && e[1].Version == 3 && e[0].Version == 1, "entries: name from the number when it has none; version");
            Check(!string.IsNullOrEmpty(e[0].Stamp) && e[1].Stamp == "3", "entries: the stamp a cached copy is checked against");
            Check(e[0].Tags.SequenceEqual(new[] { "crosses", "roses" }) && e[0].Kind == LibraryItem.Emblem, "entries: tags and kind");
            Check(OnlineLibrary.Entries(c, LibraryItem.Monument).Count == 0, "entries: no templates section (the site has not added it)");
            Check(OnlineLibrary.Entries(null, LibraryItem.Emblem).Count == 0, "entries: no catalogue");
            Check(OnlineLibrary.Section(LibraryItem.Emblem) == "emblems" && OnlineLibrary.Section(LibraryItem.Monument) == "templates", "entries: section names");
            var it = OnlineLibrary.AsItem(e[0]);
            Check(it.Kind == LibraryItem.Emblem && it.Number == "R-1" && it.Name == "Cross with roses" && it.Source == "online", "entries: details to place with");
            Check(OnlineLibrary.AsItem(e[1]).Number == "Rose", "entries: no number: the name tags the placed shapes");
        }

        private static void Listing(Action<bool, string> Check)
        {
            var c = JObject.Parse(Catalog);
            var off = JObject.FromObject(OnlineLibrary.ListFrom(c, false, LibraryItem.Emblem, "", ""));
            Check(!(bool)off["linked"] && (string)off["message"] == OnlineLibrary.NotLinkedWords && ((JArray)off["items"]).Count == 0,
                  "list: not linked shows the words and nothing else");
            var none = JObject.FromObject(OnlineLibrary.ListFrom(null, true, LibraryItem.Emblem, "", ""));
            Check((bool)none["linked"] && !(bool)none["read"], "list: no catalogue kept yet");
            var all = JObject.FromObject(OnlineLibrary.ListFrom(c, true, LibraryItem.Emblem, "", ""));
            Check((int)all["total"] == 3 && ((JArray)all["items"]).Count == 3, "list: all three");
            var folders = string.Join(" ", ((JArray)all["folders"]).Select(f => (string)f["path"] + ":" + (int)f["count"]));
            Check(folders == "flowers:2 flowers/roses:2 religious:1 religious/crosses:1", "list: folders from the tags (got " + folders + ")");
            var q = JObject.FromObject(OnlineLibrary.ListFrom(c, true, LibraryItem.Emblem, "floral crucifix", ""));
            Check(string.Join(",", ((JArray)q["items"]).Select(x => (string)x["id"])) == "e1", "list: floral crucifix finds the cross with roses");
            var f2 = JObject.FromObject(OnlineLibrary.ListFrom(c, true, LibraryItem.Emblem, "", "flowers/roses"));
            Check(string.Join(",", ((JArray)f2["items"]).Select(x => (string)x["id"])) == "e1,e2" && (string)f2["folder"] == "flowers/roses", "list: a folder");
            var f3 = JObject.FromObject(OnlineLibrary.ListFrom(c, true, LibraryItem.Emblem, "", "no/such"));
            Check(((JArray)f3["items"]).Count == 3 && (string)f3["folder"] == "", "list: an unknown folder shows all");
            Check(((JArray)all["items"])[0]["tags"].Select(t => (string)t).SequenceEqual(new[] { "Crosses", "Roses" }), "list: tag names on the cards");
            var t = JObject.FromObject(OnlineLibrary.ListFrom(c, true, LibraryItem.Monument, "", ""));
            Check((int)t["total"] == 0 && ((string)t["message"] ?? "").Contains("No templates"), "list: no templates yet");
        }

        private static void Files(Action<bool, string> Check)
        {
            var riff = Encoding.ASCII.GetBytes("RIFF\x10\0\0\0CDRxvrsn....");
            Check(OnlineLibrary.LooksLikeCdr(riff), "sniff: RIFF CDR");
            Check(OnlineLibrary.LooksLikeCdr(Zip("content/root.dat")) && OnlineLibrary.LooksLikeCdr(Zip("content/riffData.cdr")), "sniff: CorelDRAW X4+ zip");
            Check(!OnlineLibrary.LooksLikeCdr(Zip("word/document.xml")), "sniff: another zip");
            Check(!OnlineLibrary.LooksLikeCdr(Encoding.ASCII.GetBytes("<html>error page</html>")) && !OnlineLibrary.LooksLikeCdr(null), "sniff: not a design");
            Check(OnlineLibrary.Refused(429, "hour", 3600).Contains("60 designs") && OnlineLibrary.Refused(429, "hour", 3600).Contains("about 1 hour")
                  && OnlineLibrary.Refused(429, "day", 86400).Contains("300 designs") && OnlineLibrary.Refused(429, "day", 86400).Contains("about 1 day")
                  && OnlineLibrary.Refused(429, null, 300).Contains("about 5 minutes"), "429 words: which limit and when to try again (got " + OnlineLibrary.Refused(429, "hour", 3600) + ")");
            Check(OnlineLibrary.Refused(429).Contains("60 an hour") &&OnlineLibrary.Refused(403).Contains(OnlineLibrary.NotLinkedWords)
                  && OnlineLibrary.Refused(404).Contains("not in your online library"), "refusal words");
            var u = OnlineLibrary.ItemUri("a b/c");
            Check(u.Scheme == "https" && u.Host == new Uri(DesignLibrarySync.CatalogUrl).Host && u.AbsolutePath == "/api/library/addon/items/a%20b%2Fc/cdr",
                  "item address on the catalogue's site (got " + u.AbsoluteUri + ")");
        }

        private static byte[] Zip(string entry)
        {
            using (var ms = new MemoryStream())
            {
                using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                using (var w = new StreamWriter(z.CreateEntry(entry).Open())) w.Write("x");
                return ms.ToArray();
            }
        }

        private static void Cache(string dir, Action<bool, string> Check)
        {
            var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
            var design = Encoding.ASCII.GetBytes("RIFF\x10\0\0\0CDR the design bytes");
            OnlineLibrary.Keep("e1", design, "key-1", "s1", now);
            var list = JObject.Parse(File.ReadAllText(Path.Combine(dir, "cache.json")));
            var file = Path.Combine(dir, (string)list["e1"]["file"]);
            Check(list["e1"]["lastUsed"] != null && File.Exists(file), "cache: cache.json lists the design and when it was used");
            var onDisk = File.ReadAllBytes(file);
            Check(!Encoding.ASCII.GetString(onDisk).Contains("the design bytes") && onDisk.Length > design.Length, "cache: encrypted at rest");
            Check(File.Exists(Path.Combine(dir, "verified.json")), "cache: the 60-day clock starts with the first design kept");
            var back = OnlineLibrary.Take("e1", "key-1", "s1", now.AddDays(1));
            Check(back != null && back.SequenceEqual(design), "cache: decrypts with the same key");
            Check(OnlineLibrary.Take("e1", "key-1", "s2", now) == null, "cache: a design the site changed is not taken from the cache");
            OnlineLibrary.Keep("e1", design, "key-1", "s1", now);
            Check(OnlineLibrary.Take("e1", "another-key", "s1", now) == null, "cache: another key does not decrypt");
            Check(OnlineLibrary.Take("e1", "key-1", "s1", now) == null, "cache: and the copy is dropped");
            Check(OnlineLibrary.Take("e1", "key-1", null, now) == null, "cache: nothing kept, nothing taken");

            // 60 days unused
            OnlineLibrary.Keep("old", design, "key-1", null, now.AddDays(-61));
            OnlineLibrary.Keep("new", design, "key-1", null, now.AddDays(-59));
            OnlineLibrary.CatalogFetchedAt(true, now);
            File.WriteAllBytes(Path.Combine(dir, "stray.bin"), new byte[] { 1 });
            Directory.CreateDirectory(OnlineLibrary.PlaceDir);
            File.WriteAllBytes(Path.Combine(OnlineLibrary.PlaceDir, "left.cdr"), design);
            OnlineLibrary.Sweep(now);
            list = JObject.Parse(File.ReadAllText(Path.Combine(dir, "cache.json")));
            Check(list["old"] == null && list["new"] != null, "cache: a design not used for 60 days is deleted, a newer one kept");
            Check(Directory.GetFiles(dir, "*.bin").Length == 1, "cache: the old file and a stray file are deleted");
            Check(Directory.GetFiles(OnlineLibrary.PlaceDir).Length == 0, "cache: temporary designs left from placing are deleted");
            Check(OnlineLibrary.Take("new", "key-1", null, now) != null, "cache: the kept one still decrypts");

            // 60 days without a recognised catalogue
            OnlineLibrary.CatalogFetchedAt(false, now.AddDays(30));
            Check(Directory.GetFiles(dir, "*.bin").Length == 1, "cache: a stock catalogue does not wipe it before 60 days");
            OnlineLibrary.Sweep(now.AddDays(61));
            Check(Directory.GetFiles(dir, "*.bin").Length == 0 && !File.Exists(Path.Combine(dir, "cache.json")), "cache: everything deleted after 60 days unverified");
            OnlineLibrary.Keep("again", design, "key-1", null, now.AddDays(62));
            OnlineLibrary.CatalogFetchedAt(true, now.AddDays(62));
            OnlineLibrary.Sweep(now.AddDays(100));
            Check(Directory.GetFiles(dir, "*.bin").Length == 1, "cache: a recognised catalogue starts the 60 days again");
            OnlineLibrary.Sweep(now.AddDays(123));
            Check(Directory.GetFiles(dir, "*.bin").Length == 0, "cache: then gone 60 days after it");
        }
    }
}
