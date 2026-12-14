using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Puts one shop library design (an emblem or a template) in the company's online design library (library-contract.md,
    /// 2026-12-13; the Library tab calls it when "Also put it in our online library" is ticked):
    ///   1. PUT api/library/addon/files with the .cdr, then with the preview .png (4 MB at most each);
    ///   2. the design's tags as the library's tag ids: a tag word that is a tag's id, name or one of its words in the kept
    ///      catalogue (singular or plural, "praying hands" = praying-hands) is that tag; any other word becomes a new tag of
    ///      the company (POST api/library/addon/items, section "tag");
    ///   3. POST api/library/addon/items { section: emblem | template, name, number, tags, audience, files: { cdr, preview } }.
    /// Audience is "org" (the company only) or "children" (its child accounts too, once those exist); never public. A design
    /// for this shop only (Monu-Cad) is never sent. Never throws.
    /// </summary>
    internal static class OnlineUpload
    {
        /// <summary>Tags on one item (the website's MAX_TAGS).</summary>
        internal const int MaxTags = 24;

        internal sealed class Result
        {
            public bool Ok;
            public string Message;
            /// <summary>The online item's id when Ok.</summary>
            public string Id;
        }

        internal static Task<OnlineUpload.Result> SendAsync(LibraryItem item, string cdrPath, string pngPath, string audience)
            => RunAsync(item, cdrPath, pngPath, audience);

        private static async Task<Result> RunAsync(LibraryItem item, string cdrPath, string pngPath, string audience)
        {
            try
            {
                OnlineClient.Identity(out var key, out var machine);
                if (key == null) return new Result { Message = OnlineClient.NotLinked };
                using (var http = OnlineClient.NewHttp())
                {
                    var client = new OnlineClient(http, key, machine);
                    return await SendAsync(client, item, cdrPath, pngPath, audience, DesignLibrarySync.Catalog?["tags"] as JArray, CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                Log.Write("library: online upload failed: " + ex.GetType().Name + ": " + ex.Message);
                return new Result { Message = "Could not put it in the online library: " + ex.Message };
            }
        }

        /// <summary>The upload with a given client and tag list (the self-test's made-up website). Never throws.</summary>
        internal static async Task<Result> SendAsync(OnlineClient client, LibraryItem item, string cdrPath, string pngPath, string audience, JArray tags, CancellationToken cancel)
        {
            Result Fail(string m) => new Result { Message = m };
            try
            {
                var problem = Check(item, cdrPath, pngPath, audience, out var cdr, out var png);
                if (problem != null) return Fail(problem);
                if (!client.HasIdentity) return Fail(OnlineClient.NotLinked);
                var word = LibraryItem.KindWord(item.Kind);

                var c = await client.PutFileAsync(cdr, "application/octet-stream", cancel).ConfigureAwait(false);
                var cdrId = OnlineClient.SafeId((string)c.Json?["file"]?["id"]);
                if (!c.Ok || cdrId == null) return Fail("The " + word + "'s CorelDRAW file was not taken: " + (c.Ok ? "no file id in the answer." : c.Message));
                var p = await client.PutFileAsync(png, PictureType(png), cancel).ConfigureAwait(false);
                var pngId = OnlineClient.SafeId((string)p.Json?["file"]?["id"]);
                if (!p.Ok || pngId == null) return Fail("The " + word + "'s preview picture was not taken: " + (p.Ok ? "no file id in the answer." : p.Message));

                var (ids, fresh) = MapTags(item.Tags, tags);
                var notAdded = new List<string>();
                foreach (var t in fresh)
                {
                    if (ids.Count >= MaxTags) { notAdded.Add(t); continue; }
                    var a = await client.PostJsonAsync("addon/items", NewTag(t), cancel).ConfigureAwait(false);
                    var id = OnlineClient.SafeId((string)a.Json?["item"]?["id"]);
                    if (a.Ok && id != null) { if (!ids.Contains(id)) ids.Add(id); }
                    else { notAdded.Add(t); Log.Write("library: new tag \"" + t + "\" not added online: " + (a.Message ?? "no id in the answer")); }
                }

                var body = Build(item, audience, ids, cdrId, pngId);
                var r = await client.PostJsonAsync("addon/items", body, cancel).ConfigureAwait(false);
                var itemId = OnlineClient.SafeId((string)r.Json?["item"]?["id"]);
                if (!r.Ok || itemId == null) return Fail("The " + word + " was not put in the online library: " + (r.Ok ? "no item id in the answer." : r.Message));
                var who = audience == "children" ? "your company and its child accounts" : "your company";
                var msg = "\"" + (string)body["name"] + "\" is in the online library for " + who + "."
                    + (notAdded.Count > 0 ? " These tags were not added: " + string.Join(", ", notAdded) + "." : "");
                Log.Write("library: " + word + " " + item.Number + " put in the online library (" + itemId + ", " + audience + ")");
                return new Result { Ok = true, Message = msg, Id = itemId };
            }
            catch (Exception ex)
            {
                Log.Write("library: online upload failed: " + ex.GetType().Name + ": " + ex.Message);
                return Fail("Could not put it in the online library: " + ex.Message);
            }
        }

        /// <summary>What stops the upload before anything is sent (null: nothing). Reads the two files.</summary>
        internal static string Check(LibraryItem item, string cdrPath, string pngPath, string audience, out byte[] cdr, out byte[] png)
        {
            cdr = png = null;
            if (item == null) return "No design to send.";
            if (item.ShopOnly || item.Sync?.Allowed == false) return "This design is for this shop only, so it is not put in the online library.";
            if (audience != "org" && audience != "children") return "Choose who sees it: your company, or your company and its child accounts.";
            if (string.IsNullOrWhiteSpace(item.Name) && string.IsNullOrWhiteSpace(item.Number)) return "Give the design a name first.";
            if (string.IsNullOrEmpty(cdrPath) || !File.Exists(cdrPath)) return "The design's CorelDRAW file was not found.";
            if (string.IsNullOrEmpty(pngPath) || !File.Exists(pngPath)) return "The design's preview picture was not found.";
            long cl = new FileInfo(cdrPath).Length, pl = new FileInfo(pngPath).Length;
            if (cl > OnlineClient.MaxFile) return OnlineClient.TooBig(cl);
            if (pl > OnlineClient.MaxFile) return "The preview picture is over 4 MB; the online library takes files up to 4 MB.";
            cdr = File.ReadAllBytes(cdrPath);
            png = File.ReadAllBytes(pngPath);
            if (!IsCdr(cdr)) return "The design's file is not a CorelDRAW file the online library takes.";
            if (PictureType(png) == null) return "The preview is not a PNG or JPEG picture.";
            return null;
        }

        /// <summary>The item's JSON for POST addon/items.</summary>
        internal static JObject Build(LibraryItem item, string audience, List<string> tagIds, string cdrId, string pngId)
        {
            var name = Clean(item.Name);
            if (name.Length == 0) name = Clean(item.Number);
            if (name.Length > 120) name = name.Substring(0, 120).Trim();
            var o = new JObject
            {
                ["section"] = item.Kind == LibraryItem.Emblem ? "emblem" : "template",
                ["name"] = name,
                ["tags"] = new JArray((tagIds ?? new List<string>()).Take(MaxTags).Cast<object>().ToArray()),
                ["audience"] = audience == "children" ? "children" : "org",
                ["files"] = new JObject { ["cdr"] = cdrId, ["preview"] = pngId },
            };
            var number = Clean(item.Number);
            if (number.Length > 40) number = number.Substring(0, 40).Trim();
            if (number.Length > 0) o["number"] = number;
            return o;
        }

        internal static JObject NewTag(string name) => new JObject
        {
            ["section"] = "tag", ["name"] = Clean(name), ["parents"] = new JArray(), ["words"] = new JArray(),
        };

        private static string Clean(string s) => System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\s+", " ").Trim();

        // ------------------------------------------------------------------ tags

        private static readonly HashSet<string> Stop = new HashSet<string> { "a", "an", "and", "the", "with", "of", "in", "on", "for", "to" };

        /// <summary>The contract's singular: ies->y, sses->ss, xes->x, ches->ch, shes->sh, else a trailing s dropped when the
        /// word is longer than 3 and does not end in ss, us or is.</summary>
        internal static string Singular(string w)
        {
            if (w.EndsWith("ies") && w.Length > 3) return w.Substring(0, w.Length - 3) + "y";
            if (w.EndsWith("sses")) return w.Substring(0, w.Length - 2);
            if (w.EndsWith("xes") || w.EndsWith("ches") || w.EndsWith("shes")) return w.Substring(0, w.Length - 2);
            if (w.Length > 3 && w.EndsWith("s") && !w.EndsWith("ss") && !w.EndsWith("us") && !w.EndsWith("is")) return w.Substring(0, w.Length - 1);
            return w;
        }

        /// <summary>A text as the words search compares: lower case, split on anything not a letter or digit, stop words
        /// dropped, each singular, joined by one space.</summary>
        internal static string Key(string s)
        {
            var words = new List<string>();
            var sb = new StringBuilder();
            void Flush() { if (sb.Length > 0) { var w = sb.ToString(); sb.Clear(); if (!Stop.Contains(w)) words.Add(Singular(w)); } }
            foreach (var ch in (s ?? "").ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(ch); else Flush();
            }
            Flush();
            return string.Join(" ", words);
        }

        /// <summary>
        /// The design's tag words as the catalogue's tag ids (in the design's order, each once) and the words no tag has
        /// (to add as the company's own tags). A word is a tag when it is the tag's id, then its name, then one of its words.
        /// </summary>
        internal static (List<string> Ids, List<string> New) MapTags(IEnumerable<string> words, JArray tags)
        {
            var list = (tags ?? new JArray()).OfType<JObject>().Where(t => OnlineClient.SafeId((string)t["id"]) != null).ToList();
            var ids = new List<string>();
            var fresh = new List<string>();
            var freshKeys = new HashSet<string>();
            foreach (var raw in words ?? Enumerable.Empty<string>())
            {
                var k = Key(raw);
                if (k.Length == 0) continue;
                var hit = list.FirstOrDefault(t => Key(((string)t["id"]).Replace('-', ' ')) == k)
                    ?? list.FirstOrDefault(t => Key((string)t["name"]) == k)
                    ?? list.FirstOrDefault(t => (t["words"] as JArray ?? new JArray()).Any(w => Key((string)w) == k));
                if (hit != null) { var id = (string)hit["id"]; if (!ids.Contains(id)) ids.Add(id); }
                else if (freshKeys.Add(k)) fresh.Add(Clean(raw));
            }
            return (ids, fresh);
        }

        // ------------------------------------------------------------------ file kinds

        /// <summary>A CorelDRAW file: RIFF....CDR (older) or a ZIP holding content/riffData.cdr or content/root.dat (X4 on).</summary>
        internal static bool IsCdr(byte[] b)
        {
            if (b == null || b.Length < 12) return false;
            if (b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'C' && b[9] == 'D' && b[10] == 'R') return true;
            if (!(b[0] == 0x50 && b[1] == 0x4B && b[2] == 0x03 && b[3] == 0x04)) return false;
            try
            {
                using (var ms = new MemoryStream(b))
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
                    return zip.Entries.Any(e => string.Equals(e.FullName, "content/riffData.cdr", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(e.FullName, "content/root.dat", StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }

        /// <summary>"image/png", "image/jpeg" or null.</summary>
        internal static string PictureType(byte[] b)
        {
            if (b == null || b.Length < 8) return null;
            if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "image/png";
            if (b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
            return null;
        }
    }
}
