using System;
using System.Collections.Generic;
using DeepCarve.Corel.Proof3D;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Add to Display (owner, 2026-12-12): the pure parts of Proof3D\DisplayLibrary.cs, run by tools\check-build.ps1. No
    /// CorelDRAW, no network, no key file: the key check, the Virtual Display's address, where the .glb may go, the name,
    /// the size in meters, the small picture, the refusal words and the library entry.
    /// </summary>
    internal static class DisplayLibrarySelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            void Try(string what, Action a) { try { a(); } catch (Exception ex) { fails.Add(what + ": " + ex.Message); } }

            // the same checks in every build (owner, 2026-12-15: the same features in every build apart from licensing)
            Check(DisplayLibrary.LiveUrl == "https://display.deepcarve.design", "the live Virtual Display in every build");
            // a made-up key of the right shape (never a real one)
            const string key = "dcd_" + "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNO_-";
            Try("key", () =>
            {
                Check(key.Length == 47, "key: the test key is 47 characters");
                Check(DisplayLibrary.CleanKey(key) == key, "key: a key is taken as it is");
                Check(DisplayLibrary.CleanKey("  \"" + key + "\"\r\n") == key, "key: spaces, quotes and a line break round it are taken off");
                Check(DisplayLibrary.CleanKey("Bearer " + key) == key, "key: a Bearer in front is taken off");
                Check(DisplayLibrary.CleanKey(key.Substring(0, 30) + "\r\n" + key.Substring(30)) == key, "key: a key broken over two lines is joined");
                Check(DisplayLibrary.CleanKey(key.Substring(0, 46)) == null, "key: a key cut short is refused");
                Check(DisplayLibrary.CleanKey("dcx_" + key.Substring(4)) == null, "key: another start is refused");
                Check(DisplayLibrary.CleanKey(key.Substring(0, 46) + "!") == null, "key: another character is refused");
                Check(DisplayLibrary.CleanKey(null) == null && DisplayLibrary.CleanKey("") == null, "key: nothing is refused");
                Check(DisplayLibrary.Hint(key) == "dcd_abcdefgh…" && !DisplayLibrary.Hint(key).Contains("ijkl"), "key: only its start is shown");
            });
            Try("address", () =>
            {
                Check(DisplayLibrary.BaseUrl(null) == DisplayLibrary.LiveUrl && DisplayLibrary.BaseUrl("  ") == DisplayLibrary.LiveUrl, "address: the live site by default");
                Check(DisplayLibrary.BaseUrl("http://localhost:5182/") == "http://localhost:5182", "address: http on this PC for testing");
                Check(DisplayLibrary.BaseUrl("http://127.0.0.1:5182") == "http://127.0.0.1:5182", "address: 127.0.0.1 for testing");
                Check(DisplayLibrary.BaseUrl("http://example.com") == DisplayLibrary.LiveUrl, "address: plain http elsewhere is refused");
                Check(DisplayLibrary.BaseUrl("https://preview.example.com") == "https://preview.example.com", "address: https elsewhere is taken");
                // put together at run time: the host scan (tools\check-hosts.ps1, source and compiled) would read the user name as a host
                var https = "https://";
                Check(DisplayLibrary.BaseUrl(https + "user:pw@example.com") == DisplayLibrary.LiveUrl && DisplayLibrary.BaseUrl("https://x.example.com/?a=1") == DisplayLibrary.LiveUrl, "address: no user or query");
                Check(DisplayLibrary.BaseUrl("not an address") == DisplayLibrary.LiveUrl, "address: nonsense gives the live site");
            });
            Try("upload target", () =>
            {
                var live = DisplayLibrary.LiveUrl;
                Check(DisplayLibrary.UploadTarget(live, "https://vercel.com/api/blob/?pathname=shops%2Fx%2Fm.glb") != null, "upload: Vercel Blob is taken");
                Check(DisplayLibrary.UploadTarget(live, "https://abc.public.blob.vercel-storage.com/x.glb") != null, "upload: the Blob store is taken");
                Check(DisplayLibrary.UploadTarget(live, "http://vercel.com/api/blob/") == null, "upload: plain http to Blob is refused");
                Check(DisplayLibrary.UploadTarget(live, "https://evil.example.com/x") == null, "upload: another site is refused");
                Check(DisplayLibrary.UploadTarget(live, "https://vercel.com.evil.example/x") == null, "upload: a look-alike is refused");
                var dev = DisplayLibrary.UploadTarget("http://localhost:5182", "/api/library/uploads");
                Check(dev != null && dev.ToString() == "http://localhost:5182/api/library/uploads", "upload: the dev server's own address");
                Check(DisplayLibrary.UploadTarget(live, "/api/library/uploads")?.Host == "display.deepcarve.design", "upload: a path is on the Display");
                Check(DisplayLibrary.UploadTarget(live, "") == null && DisplayLibrary.UploadTarget(live, null) == null, "upload: no address is refused");
                Check(DisplayLibrary.SameOrigin(new Uri(live + "/api"), new Uri(live + "/x")) && !DisplayLibrary.SameOrigin(new Uri(live), new Uri("https://vercel.com/")), "upload: same site");
            });
            Try("name and size", () =>
            {
                Check(DisplayLibrary.SafeName("  Smith \r\n Upright ") == "Smith Upright", "name: one line");
                Check(DisplayLibrary.SafeName("") == "Monument" && DisplayLibrary.SafeName(null) == "Monument", "name: Monument when blank");
                Check(DisplayLibrary.SafeName(new string('a', 150)).Length == 100, "name: at most 100 characters");
                Check(DisplayLibrary.SizeProblem(0.9144, 0.762, 0.2032) == null, "size: a 36 x 30 x 8 in monument in meters is taken");
                Check(DisplayLibrary.SizeProblem(19.5, 20, 0.01) == null, "size: 0.01 to 20 m is taken");
                Check(DisplayLibrary.SizeProblem(0.005, 1, 1) != null && DisplayLibrary.SizeProblem(1, 21, 1) != null && DisplayLibrary.SizeProblem(1, 1, double.NaN) != null, "size: too small, too big, unread");
            });
            Try("thumb", () =>
            {
                var png = "data:image/png;base64," + Convert.ToBase64String(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0 });
                var jpg = "data:image/jpeg;base64," + Convert.ToBase64String(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0 });
                Check(DisplayLibrary.Thumb(png) == png && DisplayLibrary.Thumb(jpg) == jpg, "thumb: a PNG and a JPEG are sent");
                Check(DisplayLibrary.Thumb("data:image/png;base64," + Convert.ToBase64String(new byte[] { 0xFF, 0xD8, 0xFF, 0 })) == null, "thumb: a JPEG called PNG is not");
                Check(DisplayLibrary.Thumb("data:image/png;base64," + Convert.ToBase64String(new byte[DisplayLibrary.MaxThumbBytes + 1])) == null, "thumb: over 300 KB is not sent");
                Check(DisplayLibrary.Thumb("data:image/gif;base64,R0lG") == null && DisplayLibrary.Thumb(null) == null, "thumb: other kinds are not sent");
            });
            Try("refusals", () =>
            {
                Check(DisplayLibrary.ErrorText(401, "{\"error\":\"bad_token\",\"message\":\"This key does not work any more.\"}") == DisplayLibrary.KeyRefused, "refusal: a bad key points to Settings");
                Check(DisplayLibrary.ErrorText(409, "{\"error\":\"too_many\",\"message\":\"Your library can hold up to 500 monuments.\"}") == "Your library can hold up to 500 monuments.", "refusal: the Display's own words");
                Check(DisplayLibrary.ErrorText(400, "{\"error\":{\"code\":\"forbidden\",\"message\":\"Blob says no.\"}}") == "Blob says no.", "refusal: the file store's words");
                Check(DisplayLibrary.ErrorText(502, "<html>") .Contains("had a problem"), "refusal: a server problem");
                Check(DisplayLibrary.ErrorText(429, "") .Contains("wait"), "refusal: too many");
                Check(DisplayLibrary.ErrorCode("{\"error\":\"bad_thumb\",\"message\":\"x\"}") == "bad_thumb", "error code: the Display's flat code");
                Check(DisplayLibrary.ErrorCode("{\"error\":{\"code\":\"store_error\",\"message\":\"x\"}}") == "store_error", "error code: the file store's nested code");
                Check(DisplayLibrary.ErrorCode("<html>") == null && DisplayLibrary.ErrorCode("[1]") == null
                      && DisplayLibrary.ErrorCode("") == null && DisplayLibrary.ErrorCode(null) == null, "error code: not JSON");

                // the finishing details and the design packet (deepcarve-showroom docs\CorelDRAW-Library-API.md 3a)
                var det = JArray.Parse("[{\"title\":\"Die\",\"lines\":[{\"label\":\"Size\",\"value\":\"3-0 x 0-8 x 2-4\"}]}]");
                Check(DisplayLibrary.Details(det) != null && DisplayLibrary.Details(null) == null && DisplayLibrary.Details(new JArray()) == null
                      && DisplayLibrary.Details(new JObject()) == null && DisplayLibrary.Details(JArray.Parse("[1]")) == null, "details: the Display's shape only");
                var tooMany = new JArray(); for (int i = 0; i < 21; i++) tooMany.Add(new JObject { ["title"] = "G" + i });
                var tooBig = new JArray(new JObject { ["title"] = "Die", ["lines"] = new JArray(new JObject { ["label"] = "x", ["value"] = new string('a', 33 * 1024) }) });
                Check(DisplayLibrary.Details(tooMany) == null && DisplayLibrary.Details(tooBig) == null, "details: over 20 groups or 32 KB is left off");
                JToken deep = new JObject(); for (int i = 0; i < 20; i++) deep = new JObject { ["a"] = deep };
                Check(DisplayLibrary.Packet(JObject.Parse("{\"version\":1,\"pieces\":[{\"w\":36}]}")) != null && DisplayLibrary.Packet(new JObject()) == null
                      && DisplayLibrary.Packet(new JArray(1)) == null && DisplayLibrary.Packet(deep) == null
                      && DisplayLibrary.Packet(new JObject { ["x"] = new string('a', 65 * 1024) }) == null, "packet: an object, 64 KB and 16 deep at most");
                var body = DisplayLibrary.EntryBody("A", "https://x.example.com/y.glb", 1, 1, 0.2, true, true, null, det, new JObject { ["version"] = 1 });
                Check(body["details"] is JArray && (int)body["packet"]["version"] == 1
                      && DisplayLibrary.EntryBody("A", "u", 1, 1, 1, true, true, null)["details"] == null, "entry: details and packet go only when there are some");
                // the Display pick (owner, 2026-12-14)
                Check(DisplayLibrary.DisplayId(" 3f2a9c1e-0b7d-4c2e-9a51-6d0e8f4b2a10 ") == "3f2a9c1e-0b7d-4c2e-9a51-6d0e8f4b2a10" && DisplayLibrary.DisplayId("a/b") == null
                      && DisplayLibrary.DisplayId("") == null && DisplayLibrary.DisplayId(new string('a', 65)) == null, "display: ids as the Display gives them");
                var ds = DisplayLibrary.DisplaysOf(JObject.Parse("{\"displays\":[{\"id\":\"d1\",\"name\":\" Front yard \",\"published\":true},{\"id\":\"bad id\",\"name\":\"x\"},{\"id\":\"d2\"},7]}"));
                Check(ds.Count == 2 && (string)ds[0]["name"] == "Front yard" && (bool)ds[0]["published"] && (string)ds[1]["name"] == "Display" && !(bool)ds[1]["published"]
                      && DisplayLibrary.DisplaysOf(null).Count == 0, "display: the list cleaned");
                Check(DisplayLibrary.SentWords("Smith", "Front yard").Contains("for \"Front yard\". Open that display's Edit yard")
                      && DisplayLibrary.SentWords("Smith", null) == "\"Smith\" was sent to your Virtual Display library. Open Edit yard and pick Add monument > From my library to place it.",
                      "display: the words say which display");
                Check((string)DisplayLibrary.EntryBody("A", "u", 1, 1, 1, true, true, null, null, null, "d1")["displayId"] == "d1"
                      && DisplayLibrary.EntryBody("A", "u", 1, 1, 1, true, true, null, null, null, "bad id")["displayId"] == null
                      && DisplayLibrary.EntryBody("A", "u", 1, 1, 1, true, true, null)["displayId"] == null, "entry: the display goes only when one is picked");

                var was = ShapeBuilder.PaintCount.Source;
                try
                {
                    ShapeBuilder.PaintCount.Source = k => k == "s|main"
                        ? new List<ShapeBuilder.PaintUse> { new ShapeBuilder.PaintUse { Paint = " White ", SquareInches = 42.04 }, new ShapeBuilder.PaintUse { Paint = "Gold", SquareInches = 0 } }
                        : k == "s|bad" ? throw new InvalidOperationException("x") : (List<ShapeBuilder.PaintUse>)null;
                    var pt = DisplayLibrary.Paint(JObject.Parse("{\"keys\":[\"s|main\",\"s|p2\",\"s|bad\",7]}"));
                    Check(pt.Count == 1 && (string)pt["s|main"][0]["paint"] == "White" && (double)pt["s|main"][0]["sqIn"] == 42.0
                          && ((JArray)pt["s|main"]).Count == 1, "paint: each piece's paint, none and failures left out");
                    ShapeBuilder.PaintCount.Source = null;
                    Check(DisplayLibrary.Paint(JObject.Parse("{\"keys\":[\"s|main\"]}")).Count == 0, "paint: no paint count gives none");
                }
                finally { ShapeBuilder.PaintCount.Source = was; }
            });
            Try("entry", () =>
            {
                var o = DisplayLibrary.EntryBody(" Smith ", "https://x.public.blob.vercel-storage.com/shops/a/m.glb", 0.91444, 0.762, 0.2032, false, true, null);
                Check((string)o["name"] == "Smith" && (double)o["size"]["w"] == 0.9144 && (double)o["size"]["d"] == 0.2032, "entry: name and size in meters");
                Check((bool)o["withText"] == false && (bool)o["withDesign"] == true && o["thumb"] == null, "entry: the two answers, no picture");
                Check(!o.ToString().Contains("dcd_"), "entry: no key in the body");
            });
            return fails;
        }
    }
}
