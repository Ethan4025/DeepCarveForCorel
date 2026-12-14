using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The online library's emblems and templates in the Library tab (library-contract.md; owner, 2026-12-13: "We host all
    /// of the art on the website. Bringing art over from the website moves it to temporary storage; after 60 days of
    /// inactivity or failure to verify a license, the emblems and fonts are deleted. There is no mass way for an organization
    /// to download art: one at a time, by moving it into an active art board.").
    ///   List:   the kept catalogue's <c>emblems</c>, <c>templates</c> and <c>tags</c> (<see cref="DesignLibrarySync.Catalog"/>;
    ///           each may be missing: then there is nothing to show), searched and filed in folders by <see cref="TagSearch"/>.
    ///           The catalogue has preview URLs only, never a .cdr URL.
    ///   Place:  ONE item, when the person clicks Place: GET /api/library/addon/items/&lt;id&gt;/cdr with the install's key and PC
    ///           id (<see cref="Policy.ILicensePolicy.LibraryIdentity"/>), kept encrypted (DPAPI, this Windows user, entropy
    ///           the SHA-256 of the key) in %LOCALAPPDATA%\DeepCarve\Library Cache with cache.json { id: { lastUsed, file } };
    ///           to place it, it is decrypted to a temporary file, brought in as Place from library brings a shop design
    ///           (<see cref="LibraryPlace"/>), and the temporary file is deleted. Nothing is ever fetched ahead or in bulk.
    ///   Expiry: an entry not used for 60 days is deleted; everything is deleted when the catalogue has not been fetched
    ///           with a recognised key for 60 days (verified.json keeps when it last was).
    /// An install with no key (no company linked yet) shows the words <see cref="NotLinkedWords"/> and fetches nothing.
    /// </summary>
    internal static class OnlineLibrary
    {
        internal const int KeepDays = 60;
        /// <summary>Largest .cdr taken from the site (the site takes 4 MB; some room for a stock file).</summary>
        internal const int MaxBytes = 8 * 1024 * 1024;
        internal const string NotLinkedWords = "The online library is available once your company is linked.";
        private const string ItemPath = "/api/library/addon/items/";

        /// <summary>A temp folder instead of %LOCALAPPDATA%\DeepCarve\Library Cache (the check run).</summary>
        internal static string CacheDirForTest;
        /// <summary>The site's root instead of the catalogue's (a check run against a made-up site on this PC).</summary>
        internal static string SiteForTest;

        internal static string CacheDir => CacheDirForTest ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarve", "Library Cache");
        private static string CacheFile => Path.Combine(CacheDir, "cache.json");
        private static string VerifiedFile => Path.Combine(CacheDir, "verified.json");
        /// <summary>Where a design is decrypted for the moment of placing it (emptied again at the next start).</summary>
        internal static string PlaceDir => Path.Combine(CacheDirForTest ?? Path.GetTempPath(), "DeepCarve Library Place");

        private static readonly object Gate = new object();
        private static int _fetching;
        private static HttpClient _http;

        // ------------------------------------------------------------------ who this install is

        /// <summary>The key and PC id the online library knows this install by; false when no company is linked.</summary>
        internal static bool Linked(out string key, out string machine)
        {
            key = null; machine = null;
            try
            {
                return Policy.LicensePolicy.Current.LibraryIdentity(out key, out machine) && !string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(machine);
            }
            catch (Exception ex) { Log.Write("online library: identity not read: " + ex.Message); return false; }
        }

        internal static bool Linked() => Linked(out _, out _);

        // ------------------------------------------------------------------ the catalogue's emblems and templates

        /// <summary>One emblem or template of the catalogue (metadata and preview only).</summary>
        internal sealed class Entry
        {
            public string Id, Kind, Name, Number, Preview, Audience, Stamp;
            public List<string> Tags = new List<string>();
            public double Width, Height;
            public int Version = 1;
        }

        /// <summary>The catalogue's section for a Library tab kind: "emblems" or "templates".</summary>
        internal static string Section(string kind) => kind == LibraryItem.Emblem ? "emblems" : "templates";

        /// <summary>The emblems or templates of <paramref name="catalog"/> (none when it or the section is missing).</summary>
        internal static List<Entry> Entries(JObject catalog, string kind)
        {
            kind = kind == LibraryItem.Emblem ? LibraryItem.Emblem : LibraryItem.Monument;
            var list = new List<Entry>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var o in (catalog?[Section(kind)] as JArray ?? new JArray()).OfType<JObject>())
            {
                var id = Str(o["id"]);
                if (id.Length == 0 || id.Length > 100 || !seen.Add(id)) continue;
                // the site marks an item with no CorelDRAW file hasCdr: false (it leaves those out too): nothing to place
                if (o["hasCdr"]?.Type == JTokenType.Boolean && !(bool)o["hasCdr"]) continue;
                var preview = Str(o["preview"]);
                if (preview.Length == 0 && o["files"] is JObject files && files["preview"]?.Type == JTokenType.String) preview = Str(files["preview"]);
                var e = new Entry
                {
                    Id = id, Kind = kind, Name = Str(o["name"]), Number = Str(o["number"]),
                    Preview = DesignLibrarySync.Https(preview) ? preview : null,
                    Audience = Str(o["audience"]),
                    Tags = (o["tags"] as JArray ?? new JArray()).Where(t => t.Type == JTokenType.String).Select(t => ((string)t).Trim()).Where(t => t.Length > 0).Distinct().ToList(),
                    Width = Num(o["width"]), Height = Num(o["height"]),
                    // a changed design must not come from an old cached copy: whatever the site says changes with it
                    Stamp = Str(o["updated"]) is var u && u.Length > 0 ? u : Str(o["version"]),
                };
                if (o["version"] != null && int.TryParse(Str(o["version"]), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v > 0) e.Version = v;
                if (e.Name.Length == 0) e.Name = e.Number.Length > 0 ? e.Number : "Untitled";
                list.Add(e);
            }
            return list;
        }

        internal static TagSet Tags(JObject catalog) => TagSet.From(catalog?["tags"] as JArray);

        /// <summary>
        /// The Library tab's online list: { linked, read, message, folders[{path, name, depth, count}], items[...], total }.
        /// Folders count every item of the kind; items are those in <paramref name="folder"/> ("" all) that match
        /// <paramref name="query"/>, ranked.
        /// </summary>
        internal static object List(string kind, string query, string folder)
        {
            bool linked = Linked();
            return ListFrom(linked ? DesignLibrarySync.Catalog : null, linked, kind, query, folder);
        }

        internal static object ListFrom(JObject catalog, bool linked, string kind, string query, string folder)
        {
            if (!linked)
                return new { linked = false, read = false, message = NotLinkedWords, folders = new object[0], items = new object[0], total = 0 };
            if (catalog == null)
                return new { linked = true, read = false, message = "The online library has not been read on this PC yet. It is read a little after CorelDRAW starts.",
                             folders = new object[0], items = new object[0], total = 0 };
            var tags = Tags(catalog);
            var all = Entries(catalog, kind);
            var folders = TagSearch.Folders(tags, all.Select(e => (IEnumerable<string>)e.Tags), hideEmpty: true);
            if (!string.IsNullOrEmpty(folder) && !folders.Any(f => f.Path == folder)) folder = "";
            var inFolder = all.Where(e => TagSearch.InFolder(folder, e.Tags, tags));
            var found = TagSearch.Search(inFolder, query, e => e.Name, e => e.Tags, tags);
            return new
            {
                linked = true, read = true, folder = folder ?? "",
                message = all.Count == 0 ? "No " + (kind == LibraryItem.Emblem ? "emblems" : "templates") + " in your online library yet." : null,
                folders = folders.Select(f => new { path = f.Path, name = f.Name, depth = f.Depth, count = f.Count }).ToList(),
                items = found.Select(e => new
                {
                    id = e.Id, kind = e.Kind, name = e.Name, number = e.Number, preview = e.Preview, width = e.Width, height = e.Height,
                    tags = e.Tags.Select(t => tags[t]?.Name ?? t).ToList(),
                }).ToList(),
                total = all.Count,
            };
        }

        /// <summary>The listed item <paramref name="id"/> of the kind, or null (the page can only name listed items).</summary>
        internal static Entry Find(string kind, string id) =>
            string.IsNullOrEmpty(id) ? null : Entries(DesignLibrarySync.Catalog, kind).FirstOrDefault(e => e.Id == id);

        /// <summary>The details Place from library tags the placed shapes with (no shop library file behind them).</summary>
        internal static LibraryItem AsItem(Entry e) => new LibraryItem
        {
            Kind = e.Kind, Number = e.Number.Length > 0 ? e.Number : e.Name, Name = e.Name, Folder = "Online library",
            Tags = e.Tags.ToList(), Width = e.Width, Height = e.Height, Version = e.Version, Source = "online",
        };

        // ------------------------------------------------------------------ one design, on demand

        /// <summary>
        /// The design of <paramref name="e"/> as a temporary .cdr to place: from the cache when it is there and current,
        /// else fetched (ONE file) and kept encrypted. The caller deletes the file (<see cref="DropTemp"/>). Throws
        /// <see cref="ToolStop"/> with plain words when it can't.
        /// </summary>
        internal static async Task<string> TakeAsync(Entry e, string key, string machine, CancellationToken cancel)
        {
            if (Interlocked.Exchange(ref _fetching, 1) == 1) throw new ToolStop("A design is already coming from the online library. Wait for it, then try again.");
            try
            {
                try { Sweep(DateTime.UtcNow); } catch (Exception ex) { Log.Write("online library: cache not tidied: " + ex.Message); }
                var bytes = Take(e.Id, key, e.Stamp, DateTime.UtcNow);
                if (bytes == null)
                {
                    bytes = await FetchAsync(e.Id, key, machine, cancel).ConfigureAwait(false);
                    try { Keep(e.Id, bytes, key, e.Stamp, DateTime.UtcNow); }
                    catch (Exception ex) { Log.Write("online library: " + e.Id + " not kept in the cache: " + ex.Message); }
                    Log.Write("online library: fetched " + e.Kind + " " + e.Id + " (" + bytes.Length + " bytes)");
                }
                else Log.Write("online library: " + e.Kind + " " + e.Id + " from the cache");
                Directory.CreateDirectory(PlaceDir);
                var path = Path.Combine(PlaceDir, Guid.NewGuid().ToString("N") + ".cdr");
                File.WriteAllBytes(path, bytes);
                return path;
            }
            finally { Interlocked.Exchange(ref _fetching, 0); }
        }

        /// <summary>Deletes a temporary design (a file CorelDRAW still holds goes at the next start).</summary>
        internal static void DropTemp(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) { Log.Write("online library: temporary design not deleted yet (" + ex.Message + ")"); }
        }

        /// <summary>The address of one item's .cdr on the site the catalogue comes from.</summary>
        internal static Uri ItemUri(string id) =>
            new Uri(new Uri(SiteForTest ?? DesignLibrarySync.CatalogUrl), ItemPath + Uri.EscapeDataString(id) + "/cdr");

        private static HttpClient Http
        {
            get
            {
                lock (Gate)
                {
                    // no automatic redirects: the file comes from the catalogue's own site only
                    return _http ?? (_http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(60) });
                }
            }
        }

        /// <summary>GET of one item's .cdr; its bytes, checked to be a CorelDRAW file. Throws ToolStop with the words.</summary>
        internal static async Task<byte[]> FetchAsync(string id, string key, string machine, CancellationToken cancel)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, ItemUri(id));
            req.Headers.Add("X-DC-Key", key);
            req.Headers.Add("X-DC-Machine", machine);
            HttpResponseMessage res;
            try { res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false); }
            catch (Exception ex) when (!(ex is OperationCanceledException) || !cancel.IsCancellationRequested)
            {
                Log.Write("online library: " + id + " not fetched: " + ex.GetType().Name + ": " + ex.Message);
                throw new ToolStop("The online library could not be reached. Check the internet connection and try again.");
            }
            using (res)
            {
                if (res.StatusCode != HttpStatusCode.OK)
                {
                    string said = null, limit = null;
                    double? retry = null;
                    try
                    {
                        var body = JObject.Parse(await res.Content.ReadAsStringAsync().ConfigureAwait(false));
                        said = Str(body["error"]);
                        limit = Str(body["limit"]);
                        if (body["retryAfter"]?.Type == JTokenType.Integer || body["retryAfter"]?.Type == JTokenType.Float) retry = (double)body["retryAfter"];
                    }
                    catch { }
                    if (retry == null && res.Headers.RetryAfter?.Delta != null) retry = res.Headers.RetryAfter.Delta.Value.TotalSeconds;
                    Log.Write("online library: " + id + " answered " + (int)res.StatusCode + (string.IsNullOrEmpty(said) ? "" : " " + said)
                        + (string.IsNullOrEmpty(limit) ? "" : " (limit " + limit + ")"));
                    throw new ToolStop(Refused((int)res.StatusCode, limit, retry));
                }
                if (res.Content.Headers.ContentLength > MaxBytes) throw new ToolStop("This design is too big to bring in from the online library.");
                byte[] bytes;
                using (var s = await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[81920];
                    int n;
                    while ((n = await s.ReadAsync(buf, 0, buf.Length, cancel).ConfigureAwait(false)) > 0)
                    {
                        ms.Write(buf, 0, n);
                        if (ms.Length > MaxBytes) throw new ToolStop("This design is too big to bring in from the online library.");
                    }
                    bytes = ms.ToArray();
                }
                if (!LooksLikeCdr(bytes))
                {
                    Log.Write("online library: " + id + " is not a CorelDRAW file (" + bytes.Length + " bytes)");
                    throw new ToolStop("The online library sent something that is not a CorelDRAW design. Try again later.");
                }
                return bytes;
            }
        }

        /// <summary>The words for a refused fetch.</summary>
        internal static string Refused(int status, string limit = null, double? retryAfterSeconds = null)
        {
            switch (status)
            {
                case 401:
                case 403: return "The online library did not recognise this PC. " + NotLinkedWords;
                case 404: return "This design is not in your online library any more. Refresh the list.";
                case 429:
                {
                    // the site's limit per company: 60 designs an hour and 300 a day ({ limit: "hour" | "day", retryAfter: seconds })
                    var what = limit == "day" ? "Your company has brought in 300 designs from the online library today, the most for one day."
                             : limit == "hour" ? "Your company has brought in 60 designs from the online library in the last hour, the most for one hour."
                             : "Your company has brought in many designs from the online library in a short time (at most 60 an hour and 300 a day).";
                    return what + " " + (retryAfterSeconds > 0 ? "Try again in " + Wait(retryAfterSeconds.Value) + "." : "Try again later.");
                }
                default: return "The online library could not send this design (it answered " + status + "). Try again later.";
            }
        }

        /// <summary>A wait in plain words: "about 5 minutes", "about 2 hours", "about 1 day".</summary>
        internal static string Wait(double seconds)
        {
            var m = Math.Max(1, (int)Math.Ceiling(seconds / 60));
            if (m < 60) return "about " + m + (m == 1 ? " minute" : " minutes");
            var h = (int)Math.Round(m / 60.0);
            if (h < 24) return "about " + h + (h == 1 ? " hour" : " hours");
            var d = (int)Math.Round(h / 24.0);
            return "about " + d + (d == 1 ? " day" : " days");
        }

        /// <summary>A CorelDRAW file: RIFF....CDR (old) or a ZIP holding content/riffData.cdr or content/root.dat (X4 and later).</summary>
        internal static bool LooksLikeCdr(byte[] b)
        {
            if (b == null || b.Length < 12) return false;
            if (b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'C' && b[9] == 'D' && b[10] == 'R') return true;
            if (b[0] != 'P' || b[1] != 'K' || b[2] != 3 || b[3] != 4) return false;
            try
            {
                using (var ms = new MemoryStream(b))
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
                    return zip.Entries.Any(x => string.Equals(x.FullName, "content/riffData.cdr", StringComparison.OrdinalIgnoreCase)
                                             || string.Equals(x.FullName, "content/root.dat", StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ the encrypted cache

        private static byte[] Entropy(string key)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(Encoding.UTF8.GetBytes(OnlineKey.Stable(key) ?? ""));
        }

        private static string FileName(string id)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(id))).Replace("-", "").Substring(0, 32).ToLowerInvariant() + ".bin";
        }

        /// <summary>Keeps one design encrypted for this Windows user and this key, used now.</summary>
        internal static void Keep(string id, byte[] cdr, string key, string stamp, DateTime nowUtc)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(CacheDir);
                var file = FileName(id);
                var data = ProtectedData.Protect(cdr, Entropy(key), DataProtectionScope.CurrentUser);
                var tmp = Path.Combine(CacheDir, file + ".tmp");
                File.WriteAllBytes(tmp, data);
                var dest = Path.Combine(CacheDir, file);
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);
                var list = ReadList();
                var entry = new JObject { ["lastUsed"] = Stamp(nowUtc), ["file"] = file };
                if (!string.IsNullOrEmpty(stamp)) entry["stamp"] = stamp;
                list[id] = entry;
                WriteList(list);
                // the clock of "no recognised catalogue for 60 days" starts with the first design kept
                if (ReadVerified() == null) MarkVerified(nowUtc);
            }
        }

        /// <summary>
        /// The kept design <paramref name="id"/> decrypted (and marked used now), or null when there is none, it is from
        /// before the site changed it, or it does not decrypt with this key (then it is dropped).
        /// </summary>
        internal static byte[] Take(string id, string key, string stamp, DateTime nowUtc)
        {
            lock (Gate)
            {
                var list = ReadList();
                if (!(list[id] is JObject entry)) return null;
                var path = Path.Combine(CacheDir, Path.GetFileName(Str(entry["file"])));
                bool current = string.IsNullOrEmpty(stamp) || Str(entry["stamp"]) == stamp;
                byte[] bytes = null;
                if (current && File.Exists(path))
                {
                    try { bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy(key), DataProtectionScope.CurrentUser); }
                    catch (Exception ex) { Log.Write("online library: kept " + id + " does not decrypt (" + ex.GetType().Name + "): dropped"); }
                }
                if (bytes == null)
                {
                    try { if (File.Exists(path)) File.Delete(path); } catch { }
                    list.Remove(id);
                    WriteList(list);
                    return null;
                }
                entry["lastUsed"] = Stamp(nowUtc);
                WriteList(list);
                return bytes;
            }
        }

        /// <summary>The catalogue was fetched; <paramref name="recognised"/> when the site knew this install's key (it
        /// answered with its company's library). Then the 60-day clock starts again. Never throws.</summary>
        internal static void CatalogFetched(bool recognised) => CatalogFetchedAt(recognised, DateTime.UtcNow);

        internal static void CatalogFetchedAt(bool recognised, DateTime nowUtc)
        {
            try
            {
                if (recognised) lock (Gate) MarkVerified(nowUtc);
                Sweep(nowUtc);
            }
            catch (Exception ex) { Log.Write("online library: cache not tidied: " + ex.Message); }
        }

        /// <summary>
        /// The expiry: everything goes when the catalogue has not been fetched with a recognised key for 60 days; else
        /// each design not used for 60 days, and files cache.json does not list; and temporary designs left from placing.
        /// </summary>
        internal static void Sweep(DateTime nowUtc)
        {
            lock (Gate)
            {
                try
                {
                    if (Directory.Exists(PlaceDir))
                        foreach (var f in Directory.GetFiles(PlaceDir)) { try { File.Delete(f); } catch { } }
                }
                catch { }
                if (!Directory.Exists(CacheDir)) return;
                var verified = ReadVerified();
                var list = ReadList();
                if (verified == null && list.Count > 0) { MarkVerified(nowUtc); verified = nowUtc; }
                if (verified != null && nowUtc - verified.Value > TimeSpan.FromDays(KeepDays))
                {
                    int n = 0;
                    foreach (var f in Directory.GetFiles(CacheDir))
                    {
                        if (string.Equals(f, VerifiedFile, StringComparison.OrdinalIgnoreCase)) continue;
                        try { File.Delete(f); n++; } catch (Exception ex) { Log.Write("online library: " + Path.GetFileName(f) + " not deleted: " + ex.Message); }
                    }
                    if (n > 0) Log.Write("online library: no recognised catalogue for " + KeepDays + " days: the cache was deleted (" + n + " files)");
                    return;
                }
                bool changed = false;
                foreach (var p in list.Properties().ToList())
                {
                    var used = When((p.Value as JObject)?["lastUsed"]);
                    if (used != null && nowUtc - used.Value <= TimeSpan.FromDays(KeepDays)) continue;
                    var path = Path.Combine(CacheDir, Path.GetFileName(Str((p.Value as JObject)?["file"])));
                    try { if (File.Exists(path)) File.Delete(path); } catch (Exception ex) { Log.Write("online library: " + p.Name + " not deleted: " + ex.Message); continue; }
                    p.Remove();
                    changed = true;
                    Log.Write("online library: " + p.Name + " not used for " + KeepDays + " days: deleted from the cache");
                }
                if (changed) WriteList(list);
                var listed = new HashSet<string>(list.Properties().Select(p => Path.GetFileName(Str((p.Value as JObject)?["file"]))), StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.GetFiles(CacheDir))
                {
                    var name = Path.GetFileName(f);
                    if ((name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) && !listed.Contains(name))
                        try { File.Delete(f); } catch { }
                }
            }
        }

        private static JObject ReadList()
        {
            try { if (File.Exists(CacheFile)) return JObject.Parse(File.ReadAllText(CacheFile, Encoding.UTF8)); }
            catch (Exception ex) { Log.Write("online library: cache.json unreadable, started again: " + ex.Message); }
            return new JObject();
        }

        private static void WriteList(JObject list)
        {
            Directory.CreateDirectory(CacheDir);
            var tmp = CacheFile + ".tmp";
            File.WriteAllText(tmp, list.ToString(), new UTF8Encoding(false));
            if (File.Exists(CacheFile)) File.Replace(tmp, CacheFile, null); else File.Move(tmp, CacheFile);
        }

        private static DateTime? ReadVerified()
        {
            try { if (File.Exists(VerifiedFile)) return When(JObject.Parse(File.ReadAllText(VerifiedFile, Encoding.UTF8))["lastGoodFetch"]); }
            catch { }
            return null;
        }

        private static void MarkVerified(DateTime nowUtc)
        {
            Directory.CreateDirectory(CacheDir);
            File.WriteAllText(VerifiedFile, new JObject { ["lastGoodFetch"] = Stamp(nowUtc) }.ToString(), new UTF8Encoding(false));
        }

        private static string Stamp(DateTime utc) => utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

        private static DateTime? When(JToken t)
        {
            var s = t?.Type == JTokenType.Date ? ((DateTime)t).ToUniversalTime().ToString("o", CultureInfo.InvariantCulture) : Str(t);
            return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : (DateTime?)null;
        }

        private static string Str(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null || t.Type == JTokenType.Object || t.Type == JTokenType.Array) return "";
            try { return t.Type == JTokenType.Date ? ((DateTime)t).ToUniversalTime().ToString("o", CultureInfo.InvariantCulture) : ((string)t ?? "").Trim(); }
            catch { return ""; }
        }

        private static double Num(JToken t)
        {
            try { return t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) ? (double)t : 0; } catch { return 0; }
        }
    }
}
