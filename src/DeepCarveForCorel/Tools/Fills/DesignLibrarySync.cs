using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The design library from deepcarve.design (owner, 2026-12-13: "the granite library for our desktop tool needs to pull
    /// its information from the website and if they want to have their own colors added they can do it through the website,
    /// we also need to do the same thing with the paint colors and leaf options").
    ///
    /// Once per CorelDRAW start, in the background: GET https://download.deepcarve.design/api/library/catalog. An
    /// install that has a key sends it and its PC id (Policy\ILicensePolicy.LibraryIdentity) and gets DeepCarve's stock items plus its
    /// shop's own, without the ones the shop hid; any other install gets the stock items. The answer is kept in
    /// Documents\DeepCarve\Library\catalog.json and used offline until the next good answer.
    ///   Granites: each goes into Granite Fills\Fills\&lt;Name&gt; in the library's own format (Fill.settings, Thumbnail.png and
    ///             a .fil per finish: Polish, Frost (sawn), Steeled, Rough and Vertical (rock pitch, top piece sides),
    ///             Horizontal (rock pitch on a base), RockBack) with a library.json mark. A folder without that mark (the
    ///             shop's own granite, a Gemstone photo) is never touched and wins. A granite the website no longer lists
    ///             loses its marked folder.
    ///   Paints and leaf: <see cref="FillsPaints.All"/> is the website's list when one is kept (Black and White last, as
    ///             always), else the built-in list.
    ///   Fonts:    after an answer for the company only, each against its install count (DesignLibraryFiles.SyncFontsAsync);
    ///             they leave this PC 60 days after the last such answer (DesignLibraryFiles.ExpireFonts).
    /// </summary>
    internal static class DesignLibrarySync
    {
        public const string CatalogUrl = "https://download.deepcarve.design/api/library/catalog";
        public const string Mark = "library.json";
        private static int _started;
        private static JObject _catalog;
        private static bool _read;
        private static readonly object Gate = new object();

        /// <summary>Documents\DeepCarve\Design Library (made when first written): the kept catalogue, the art (Art\&lt;group&gt;)
        /// and the lists of what the sync put on this PC. Everything is in the user's own folders: no administrator needed.</summary>
        public static string Folder => FolderForTest ?? Path.Combine(ToolPaths.DefaultRoot, "Design Library");
        /// <summary>A temp folder instead (a check run outside CorelDRAW).</summary>
        internal static string FolderForTest;
        private static string CatalogFile => Path.Combine(Folder, "catalog.json");

        /// <summary>The kept catalogue (null when there is none or it does not read).</summary>
        public static JObject Catalog
        {
            get
            {
                lock (Gate)
                {
                    if (!_read)
                    {
                        _read = true;
                        try { if (File.Exists(CatalogFile)) _catalog = Valid(JObject.Parse(File.ReadAllText(CatalogFile, Encoding.UTF8))); }
                        catch (Exception ex) { Log.Write("library: kept catalogue unreadable: " + ex.Message); }
                    }
                    return _catalog;
                }
            }
        }

        private static JObject Valid(JObject c) => c != null && (string)c["format"] == "deepcarve-library-1" && c["paints"] is JArray && c["granites"] is JArray ? c : null;

        /// <summary>Starts the sync once per process, inside CorelDRAW only, a little after the start. Never throws.</summary>
        public static void EnsureStarted()
        {
            try
            {
                if (Interlocked.Exchange(ref _started, 1) == 1 || !InCorel()) return;
                if (!ToolSettings.Switch("library.sync", true)) { Log.Write("library: sync switched off"); return; }
                string root;
                try { root = FillsLibrary.OwnRoot; } catch (Exception ex) { Log.Write("library: granite folder not usable: " + ex.Message); return; }
                Policy.LicensePolicy.Current.LibraryIdentity(out var key, out var machine);
                var ui = System.Windows.Application.Current?.Dispatcher;
                var t = new Thread(() =>
                {
                    // the online library's cache expires even when the site is not reached (60 days unused or unverified)
                    try { OnlineLibrary.Sweep(DateTime.UtcNow); } catch (Exception ex) { Log.Write("online library: cache not tidied: " + ex.Message); }
                    try
                    {
                        Thread.Sleep(TimeSpan.FromSeconds(20));
                        // the license policy may have read its key by now
                        if (key == null) Policy.LicensePolicy.Current.LibraryIdentity(out key, out machine);
                        using (var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(60) })
                        {
                            var changed = RunAsync(http, CatalogUrl, key, machine, root, CancellationToken.None).GetAwaiter().GetResult();
                            if (changed && ui != null) ui.BeginInvoke(new Action(() => { try { FillsLibrary.All(true); } catch { } }));
                        }
                    }
                    catch (Exception ex) { Log.Write("library: sync failed: " + ex.GetType().Name + ": " + ex.Message); }
                    // the library's fonts leave this PC after 60 days without an answer for this company
                    DesignLibraryFiles.ExpireFonts(Folder, DateTime.UtcNow);
                }) { IsBackground = true, Name = "DeepCarve design library" };
                t.SetApartmentState(ApartmentState.STA);   // WPF imaging (thumbnails)
                t.Start();
            }
            catch (Exception ex) { Log.Write("library: sync not started: " + ex.Message); }
        }

        /// <summary>
        /// One sync: asks <paramref name="url"/>, keeps the answer, brings the granite folders under <paramref name="root"/>
        /// up to date. True when the granite list changed. Throws on a network or site failure (the kept list stays).
        /// </summary>
        internal static async Task<bool> RunAsync(HttpClient http, string url, string key, string machine, string root, CancellationToken cancel)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (key != null && machine != null) { req.Headers.Add("X-DC-Key", key); req.Headers.Add("X-DC-Machine", machine); }
            JObject c;
            using (var res = await http.SendAsync(req, cancel).ConfigureAwait(false))
            {
                var text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!res.IsSuccessStatusCode) throw new InvalidOperationException("the design library answered " + (int)res.StatusCode + " " + Short(text));
                c = Valid(JObject.Parse(text)) ?? throw new InvalidOperationException("not a design library catalogue");
            }
            var old = Catalog;
            Directory.CreateDirectory(Folder);
            var tmp = CatalogFile + ".tmp";
            File.WriteAllText(tmp, c.ToString(), new UTF8Encoding(false));
            if (File.Exists(CatalogFile)) File.Replace(tmp, CatalogFile, null); else File.Move(tmp, CatalogFile);
            lock (Gate) { _catalog = c; _read = true; }
            Log.Write("library: catalogue " + (string)c["version"] + (old != null && (string)old["version"] == (string)c["version"] ? " (same)" : "")
                + ", " + ((JArray)c["granites"]).Count + " granites, " + ((JArray)c["paints"]).Count + " paints, " + ((c["leaf"] as JArray)?.Count ?? 0) + " leaf"
                + (c["company"] is JObject co ? " for " + (string)co["name"] : " (stock)"));
            // the online library's cache (OnlineLibrary): a catalogue for this install's own company restarts its 60 days
            if (FolderForTest == null || OnlineLibrary.CacheDirForTest != null)
                OnlineLibrary.CatalogFetched(key != null && machine != null && c["company"] is JObject);
            var changed = await SyncGranitesAsync(http, (JArray)c["granites"], root, cancel).ConfigureAwait(false);
            // Art is not copied in bulk (owner, 2026-12-13): it comes one piece at a time onto the art board. Fonts install
            // against their install count, only after an answer for this company (its key and PC id).
            if (key != null && machine != null && c["company"] is JObject)
            {
                try { await DesignLibraryFiles.SyncFontsAsync(new OnlineClient(http, key, machine, OnlineClient.BaseOf(url)), c["fonts"] as JArray ?? new JArray(), Folder, cancel).ConfigureAwait(false); }
                catch (Exception ex) { Log.Write("library: fonts not brought up to date: " + ex.Message); }
            }
            return changed;
        }

        // website finish -> the library's file(s)
        private static readonly (string Finish, string[] Files)[] Pictures =
        {
            ("polished", new[] { "Polish.fil" }), ("sawn", new[] { "Frost.fil" }), ("steeled", new[] { "Steeled.fil" }),
            ("rock-v", new[] { "Rough.fil", "Vertical.fil" }), ("rock", new[] { "Horizontal.fil" }), ("rock-back", new[] { "RockBack.fil" }),
        };

        private static async Task<bool> SyncGranitesAsync(HttpClient http, JArray granites, string root, CancellationToken cancel)
        {
            Directory.CreateDirectory(root);
            bool changed = false;
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in granites.OfType<JObject>())
            {
                var id = (string)g["id"];
                var name = FillsLibrary.Clean((string)g["name"]);
                var folderName = FillsLibrary.FolderName(name);
                if (string.IsNullOrEmpty(id) || folderName.Length == 0) continue;
                var dir = Path.Combine(root, folderName);
                var mark = Path.Combine(dir, Mark);
                if (Directory.Exists(dir) && !File.Exists(mark)) continue;   // the shop's own granite (or a Gemstone photo) of that name wins
                keep.Add(dir);
                var sig = Hash(g.ToString(Newtonsoft.Json.Formatting.None));
                try
                {
                    if (File.Exists(mark) && (string)JObject.Parse(File.ReadAllText(mark))["hash"] == sig && File.Exists(Path.Combine(dir, "Polish.fil"))) continue;
                }
                catch { }
                try
                {
                    var pics = g["pictures"] as JObject ?? new JObject();
                    var polished = (string)pics["polished"];
                    if (!Https(polished)) continue;   // no picture to fill with
                    var stage = dir + ".part";
                    if (Directory.Exists(stage)) Directory.Delete(stage, true);
                    Directory.CreateDirectory(stage);
                    foreach (var (finish, files) in Pictures)
                    {
                        var u = (string)pics[finish];
                        if (!Https(u)) continue;
                        byte[] bytes;
                        try { bytes = await GetAsync(http, u, cancel).ConfigureAwait(false); }
                        catch (Exception ex) { Log.Write("library: " + name + " " + finish + " not fetched: " + ex.Message); if (finish == "polished") throw; continue; }
                        var jpeg = AsJpeg(bytes);
                        if (jpeg == null) { Log.Write("library: " + name + " " + finish + " is not a picture DeepCarve can use"); continue; }
                        foreach (var f in files) File.WriteAllBytes(Path.Combine(stage, f), jpeg);
                    }
                    var thumbUrl = (string)pics["thumb"];
                    var thumbBytes = Https(thumbUrl) && thumbUrl != polished ? await GetAsync(http, thumbUrl, cancel).ConfigureAwait(false) : File.ReadAllBytes(Path.Combine(stage, "Polish.fil"));
                    WriteThumb(thumbBytes, Path.Combine(stage, "Thumbnail.png"));
                    var size = (double?)g["tileIn"] ?? 24;
                    File.WriteAllText(Path.Combine(stage, "Fill.settings"), name + "|" + size.ToString("0.##", CultureInfo.InvariantCulture) + "|deepcarve library "
                        + ((string)g["source"] == "shop" ? "shop " : "") + ((string)g["family"] ?? "").ToLowerInvariant(), new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(stage, Mark), new JObject
                    {
                        ["source"] = "design library (download.deepcarve.design)", ["id"] = id, ["from"] = (string)g["source"], ["hash"] = sig, ["added"] = DateTime.Now.ToString("s"),
                    }.ToString(), new UTF8Encoding(false));
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                    Directory.Move(stage, dir);
                    changed = true;
                    Log.Write("library: granite " + name + " brought up to date");
                }
                catch (Exception ex) { Log.Write("library: granite " + name + " not brought up to date: " + ex.Message); }
            }
            // marked folders the website no longer lists (removed or hidden by the shop)
            foreach (var dir in Directory.GetDirectories(root))
            {
                if (keep.Contains(dir) || !File.Exists(Path.Combine(dir, Mark))) continue;
                try { Directory.Delete(dir, true); changed = true; Log.Write("library: granite " + Path.GetFileName(dir) + " removed (not in the library any more)"); }
                catch (Exception ex) { Log.Write("library: " + Path.GetFileName(dir) + " not removed: " + ex.Message); }
            }
            return changed;
        }

        internal static bool Https(string u) => Uri.TryCreate(u, UriKind.Absolute, out var x) && (x.Scheme == Uri.UriSchemeHttps
            || (x.Scheme == Uri.UriSchemeHttp && x.IsLoopback));   // http on this PC: the self-test's made-up site

        internal static async Task<byte[]> GetAsync(HttpClient http, string url, CancellationToken cancel)
        {
            using (var res = await http.GetAsync(url, cancel).ConfigureAwait(false))
            {
                if (!res.IsSuccessStatusCode) throw new InvalidOperationException("answered " + (int)res.StatusCode);
                var b = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                if (b.Length > 16 * 1024 * 1024) throw new InvalidOperationException("too big");
                return b;
            }
        }

        /// <summary>The picture as JPEG bytes (a JPEG as it is; PNG and others re-encoded). Null when it does not read.</summary>
        internal static byte[] AsJpeg(byte[] b)
        {
            if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return b;
            try
            {
                using (var ms = new MemoryStream(b))
                {
                    var frame = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                    var enc = new JpegBitmapEncoder { QualityLevel = 92 };
                    enc.Frames.Add(BitmapFrame.Create(frame));
                    using (var o = new MemoryStream()) { enc.Save(o); return o.ToArray(); }
                }
            }
            catch { return null; }
        }

        private static void WriteThumb(byte[] b, string path)
        {
            using (var ms = new MemoryStream(b))
            {
                var frame = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                double k = frame.PixelWidth > 0 ? 200.0 / frame.PixelWidth : 1;
                BitmapSource thumb = k < 1 ? new TransformedBitmap(frame, new ScaleTransform(k, k)) : frame;
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(thumb));
                using (var fs = File.Create(path)) enc.Save(fs);
            }
        }

        /// <summary>The paints and leaf of the kept catalogue, in the website's order with Black and White last; null when
        /// none is kept (the built-in list is used).</summary>
        internal static PaintColor[] Paints()
        {
            var c = Catalog;
            lock (Gate)
            {
                if (!ReferenceEquals(c, _paintsOf)) { _paints = Paints(c); _paintsOf = c; }
                return _paints;
            }
        }
        private static JObject _paintsOf;
        private static PaintColor[] _paints;

        internal static PaintColor[] Paints(JObject c)
        {
            if (c == null) return null;
            var list = new List<PaintColor>();
            var plain = new List<PaintColor>();
            foreach (var p in (c["paints"] as JArray ?? new JArray()).OfType<JObject>())
            {
                var name = FillsLibrary.Clean((string)p["name"]);
                var hex = Hex((string)p["hex"]);
                if (name.Length == 0 || hex == null) continue;
                var kind = (string)p["kind"];
                kind = kind == "Metallic" || kind == "Plain" ? kind : "Lithichrome";
                var pc = new PaintColor { Name = name, Kind = kind, Type = EngravingTypes.LithichromePaint, Hex = hex };
                (kind == "Plain" ? plain : list).Add(pc);
            }
            foreach (var l in (c["leaf"] as JArray ?? new JArray()).OfType<JObject>())
            {
                var name = FillsLibrary.Clean((string)l["name"]);
                var stops = (l["stops"] as JArray ?? new JArray()).OfType<JArray>()
                    .Select(s => Hex((string)s.ElementAtOrDefault(1)) is string h ? h + "@" + ((int?)s.ElementAtOrDefault(0) ?? 0).ToString(CultureInfo.InvariantCulture) : null)
                    .Where(s => s != null).ToArray();
                if (name.Length == 0 || stops.Length < 2) continue;
                var lower = name.ToLowerInvariant();
                list.Add(new PaintColor
                {
                    Name = name, Kind = "Leaf", Stops = stops, Hex = Hex((string)l["hex"]) ?? stops[stops.Length / 2].Split('@')[0],
                    Type = lower.Contains("silver") ? EngravingTypes.SilverLeaf : lower.Contains("copper") ? EngravingTypes.CopperLeaf : EngravingTypes.GoldLeaf,
                });
            }
            if (list.Count == 0) return null;
            return list.Concat(plain).ToArray();
        }

        private static string Hex(string s)
        {
            s = (s ?? "").Trim();
            return System.Text.RegularExpressions.Regex.IsMatch(s, "^#[0-9a-fA-F]{6}$") ? s.ToUpperInvariant() : null;
        }

        private static string Hash(string s)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").ToLowerInvariant();
        }

        private static string Short(string s) => s == null ? "" : s.Length > 120 ? s.Substring(0, 120) : s;

        private static bool InCorel()
        {
            try { using (var p = Process.GetCurrentProcess()) return string.Equals(p.ProcessName, "CorelDRW", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }
    }
}
