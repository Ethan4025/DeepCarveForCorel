using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// Add to Display (owner, 2026-12-12: "a button of 'Add to Display' in the design tool in corel, and when clicked it will
    /// ask if we want to include text or not, the design or not. and then it will move the file into the display library,
    /// where it can be placed later"). The 3D Proof page makes the .glb (the same writer as Make AR file: meters, y up, the
    /// front towards +z, on the ground) with or without the lettering and the design; this sends it to the shop's library
    /// on the Virtual Display (display.deepcarve.design), unplaced. The shop places it later in Edit yard > Add monument >
    /// From my library.
    ///
    /// Sign-in (owner decision 2026-12-12): a SHOP KEY ("dcd_" + 43 characters) the shop makes in its Virtual Display account
    /// and pastes once into DeepCarve Settings > Virtual Display. It is kept encrypted for this Windows user (DPAPI) in
    /// %LOCALAPPDATA%\DeepCarveForCorel, never in the shop's shared settings, never written to the log, and sent only to
    /// the Virtual Display itself (never to the file store).
    ///
    /// The Virtual Display's library API (deepcarve-showroom, server\handlers.js), every call with "Authorization: Bearer
    /// &lt;key&gt;":
    ///   POST /api/library/upload-ticket {name} -> {uploadUrl, method, headers, maxBytes}: where to send the .glb bytes.
    ///        Live: a PUT straight to Vercel Blob with the ticket's own headers (its own short-lived authorization), which
    ///        answers {url}. Local dev: a POST of the raw bytes to /api/library/uploads (with the key), answering {url}.
    ///   POST /api/library {name, url, size: {w, h, d} (meters), withText, withDesign, thumb (data: PNG/JPEG, 300 KB or
    ///        less), details (the finishing details the shop reads with every quote request, 32 KB or less), packet (the
    ///        add-on's design package, kept for later, never shown, 64 KB or less)} -> 201 {item}. Owner, 2026-12-12: "send
    ///        everything that is not standard"; the page makes both (ui\proof3d\p3-display.js), this only checks their size.
    ///   A refusal answers {error: code, message} (the Display's own words, shown as they are).
    /// The pure parts (key check, addresses, sizes, refusal words) are checked by Tools\DisplayLibrarySelfTest.
    /// </summary>
    internal static class DisplayLibrary
    {
#if DEEPCARVE_PINNED_HOSTS
        // a build pinned to its own hosts (src\Directory.Build.props, tools\check-hosts.ps1) has no
        // Virtual Display: Add to Display says it is part of the full DeepCarve and sends nothing
        public const bool On = false;
        public const string LiveUrl = "";
#else
        public const bool On = true;
        public const string LiveUrl = "https://display.deepcarve.design";
#endif
        public const string OffWords = "Add to Display is part of the full DeepCarve, with a Virtual Display account.";
        /// <summary>For testing against the Virtual Display's local dev server only (https anywhere, or http on this PC).</summary>
        public const string UrlVariable = "DEEPCARVE_DISPLAY_URL";
        public const long MaxGlbBytes = 40L * 1024 * 1024;
        public const int MaxThumbBytes = 300 * 1024;
        public const int MaxDetailsBytes = 32 * 1024, MaxPacketBytes = 64 * 1024, MaxPacketDepth = 16;
        public const string ExtrasLeft = " The Virtual Display did not take its finishing details, so it was sent without them.";
        public const double SizeMin = 0.01, SizeMax = 20;   // meters, as the Display checks

        /// <summary>Where a shop makes a key (the Display's dashboard, 2026-12-12).</summary>
        public const string WhereKeys = "your Virtual Display account (My details > DeepCarve for CorelDRAW > Make a key)";
        public const string NoKey = "Add to Display needs your Virtual Display key. Make one in " + WhereKeys
            + ", then paste it in DeepCarve Settings > Virtual Display.";
        public const string BadKeyWords = "That is not a Virtual Display key. It starts with dcd_ and is 47 characters long: copy "
            + "the whole key from " + WhereKeys + ".";
        public const string KeyRefused = "The Virtual Display did not accept your key (it may have been removed). Make a new key in "
            + WhereKeys + " and paste it in DeepCarve Settings > Virtual Display.";
        public const string Offline = "The Virtual Display could not be reached. Check the internet connection, then try again.";

        private static readonly Regex KeyRe = new Regex(@"^dcd_[A-Za-z0-9_-]{43}$", RegexOptions.CultureInvariant);
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DeepCarve.VirtualDisplay.ShopKey.v1");
        private static bool _sending;

        // ------------------------------------------------------------------ pure (DisplayLibrarySelfTest)

        /// <summary>The key as pasted (spaces, line breaks, quotes, a "Bearer " in front taken off), or null when it is not a key.</summary>
        internal static string CleanKey(string typed)
        {
            var s = Regex.Replace(typed ?? "", @"\s+", " ").Trim().Trim('"', '\'', '`').Trim();
            if (s.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) s = s.Substring(7).Trim();
            s = s.Replace(" ", "");
            return KeyRe.IsMatch(s) ? s : null;
        }

        /// <summary>What the Settings show of a saved key: its first characters, as the Virtual Display lists its keys.</summary>
        internal static string Hint(string key) => key != null && key.Length > 12 ? "dcd_" + key.Substring(4, 8) + "…" : "";

        /// <summary>The Virtual Display's address: the live site, or (testing) the variable's address when it is https, or
        /// http on this PC. Anything else gives the live site.</summary>
        internal static string BaseUrl(string set)
        {
            var s = (set ?? "").Trim().TrimEnd('/');
            if (!On || s.Length == 0) return LiveUrl;
            if (!Uri.TryCreate(s, UriKind.Absolute, out var u)) return LiveUrl;
            if (!string.IsNullOrEmpty(u.Query) || !string.IsNullOrEmpty(u.Fragment) || !string.IsNullOrEmpty(u.UserInfo)) return LiveUrl;
            if (u.Scheme == Uri.UriSchemeHttps) return s;
            if (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback) return s;
            return LiveUrl;
        }

        internal static bool SameOrigin(Uri a, Uri b) =>
            a != null && b != null && string.Equals(a.Scheme, b.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) && a.Port == b.Port;

        /// <summary>Where the .glb may go: the Virtual Display itself, or Vercel Blob over https. Null otherwise.</summary>
        internal static Uri UploadTarget(string baseUrl, string uploadUrl)
        {
            if (string.IsNullOrWhiteSpace(uploadUrl) || !Uri.TryCreate(baseUrl + "/", UriKind.Absolute, out var b)) return null;
            if (!Uri.TryCreate(b, uploadUrl.Trim(), out var u)) return null;
            if (SameOrigin(u, b)) return u;
            if (u.Scheme != Uri.UriSchemeHttps) return null;
#if DEEPCARVE_PINNED_HOSTS
            return null;
#else
            var h = u.Host.ToLowerInvariant();
            return h == "vercel.com" || h.EndsWith(".blob.vercel-storage.com", StringComparison.Ordinal) ? u : null;
#endif
        }

        /// <summary>The monument's name as the library shows it: one line, at most 100 characters, "Monument" when blank.</summary>
        internal static string SafeName(string s)
        {
            var t = Regex.Replace(s ?? "", @"[\u0000-\u001f\u007f]+", " ");
            t = Regex.Replace(t, @"\s+", " ").Trim();
            if (t.Length > 100) t = t.Substring(0, 100).TrimEnd();
            return t.Length == 0 ? "Monument" : t;
        }

        /// <summary>Null when every side is a size the Display takes (0.01 to 20 m), else the words.</summary>
        internal static string SizeProblem(double w, double h, double d)
        {
            bool Ok(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && v >= SizeMin && v <= SizeMax;
            return Ok(w) && Ok(h) && Ok(d) ? null
                : "The monument's size could not be read (" + Fmt(w) + " x " + Fmt(h) + " x " + Fmt(d) + " m). Click Load Again, then try again.";
        }

        private static string Fmt(double v) => double.IsNaN(v) ? "?" : Math.Round(v, 3).ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>A small picture for the library: a data: PNG or JPEG of 300 KB or less, else null (sent without one).</summary>
        internal static string Thumb(string dataUrl)
        {
            var m = Regex.Match(dataUrl ?? "", @"^data:image/(png|jpeg);base64,([A-Za-z0-9+/]+={0,2})$");
            if (!m.Success) return null;
            byte[] bytes;
            try { bytes = Convert.FromBase64String(m.Groups[2].Value); } catch (FormatException) { return null; }
            if (bytes.Length == 0 || bytes.Length > MaxThumbBytes) return null;
            bool png = bytes.Length > 4 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
            bool jpg = bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
            return (m.Groups[1].Value == "png" ? png : jpg) ? dataUrl : null;
        }

        /// <summary>The words for a refusal: the Display's own message when it gives one, else plain words for the status.</summary>
        internal static string ErrorText(int status, string body)
        {
            string code = null, msg = null;
            try
            {
                var o = JObject.Parse(body ?? "");
                var e = o["error"];
                if (e is JObject eo) { code = (string)eo["code"]; msg = (string)eo["message"]; }
                else code = (string)e;
                msg = msg ?? (string)o["message"];
            }
            catch (JsonException) { }
            if (status == 401 || code == "bad_token" || code == "not_signed_in") return KeyRefused;
            if (!string.IsNullOrWhiteSpace(msg)) return msg.Trim().Length > 300 ? msg.Trim().Substring(0, 300) : msg.Trim();
            if (status == 403) return "Your Virtual Display account is turned off. Please contact DeepCarve.";
            if (status == 413) return "The 3D file is too big for the Virtual Display (40 MB or less).";
            if (status == 429) return "Too many monuments sent just now. Please wait a while and try again.";
            if (status >= 500) return "The Virtual Display had a problem. Please try again in a moment.";
            return "The Virtual Display did not take the monument (" + status + "). Please try again.";
        }

        /// <summary>The library entry sent after the file (POST /api/library).</summary>
        internal static JObject EntryBody(string name, string url, double w, double h, double d, bool withText, bool withDesign, string thumb,
                                          JArray details = null, JObject packet = null, string displayId = null)
        {
            var o = new JObject
            {
                ["name"] = SafeName(name),
                ["url"] = url,
                ["size"] = new JObject { ["w"] = Math.Round(w, 4), ["h"] = Math.Round(h, 4), ["d"] = Math.Round(d, 4) },
                ["withText"] = withText,
                ["withDesign"] = withDesign
            };
            if (thumb != null) o["thumb"] = thumb;
            if (details != null) o["details"] = details;
            if (packet != null) o["packet"] = packet;
            if (DisplayId(displayId) != null) o["displayId"] = DisplayId(displayId);
            return o;
        }

        /// <summary>What the page says once the monument is in: for the display picked, or the library only.</summary>
        internal static string SentWords(string name, string displayName)
            => "\"" + SafeName(name) + "\" was sent to your Virtual Display library"
               + (displayName != null ? " for \"" + displayName + "\". Open that display's Edit yard" : ". Open Edit yard")
               + " and pick Add monument > From my library to place it.";

        static int Bytes(JToken t) => Encoding.UTF8.GetByteCount(t.ToString(Formatting.None));

        static int Depth(JToken t)
        {
            if (t is JContainer c && c.HasValues) return 1 + c.Children().Max(k => k is JProperty p ? Depth(p.Value) : Depth(k));
            return t is JContainer ? 1 : 0;
        }

        /// <summary>The finishing details the page made, as the Display takes them ([{title, lines: [{label, value}]}],
        /// 32 KB or less), else null (the monument goes without them; the page keeps them in bounds, this is the last check).</summary>
        internal static JArray Details(JToken t)
        {
            if (!(t is JArray a) || a.Count == 0 || a.Count > 20) return null;
            foreach (var g in a)
            {
                if (!(g is JObject go) || (go["lines"] != null && !(go["lines"] is JArray))) return null;
                if (go["lines"] is JArray lines && lines.Count > 60) return null;
            }
            return Bytes(a) <= MaxDetailsBytes ? a : null;
        }

        /// <summary>The design packet: a JSON object of 64 KB or less, nested 16 deep at most, else null.</summary>
        internal static JObject Packet(JToken t)
        {
            if (!(t is JObject o) || !o.HasValues) return null;
            return Bytes(o) <= MaxPacketBytes && Depth(o) <= MaxPacketDepth ? o : null;
        }

        /// <summary>
        /// displayPaint { keys: ["stone|part", ...] } -> { "stone|part": [{ paint, sqIn }] }: the paint on each piece, as the
        /// quote note counts it (ShapeBuilder.PaintCount, read only). A piece with none, or not read, is left out.
        /// </summary>
        public static JObject Paint(JObject args)
        {
            var o = new JObject();
            var source = global::DeepCarve.Corel.ShapeBuilder.PaintCount.Source;
            if (source == null) return o;
            foreach (var k in (args?["keys"] as JArray)?.Select(x => x.Type == JTokenType.String ? ((string)x).Trim() : null)
                                 .Where(x => !string.IsNullOrEmpty(x) && x.Length <= 200).Distinct().Take(40) ?? Enumerable.Empty<string>())
            {
                try
                {
                    var uses = new JArray();
                    foreach (var u in source(k) ?? new System.Collections.Generic.List<global::DeepCarve.Corel.ShapeBuilder.PaintUse>())
                        if (u != null && !string.IsNullOrWhiteSpace(u.Paint) && u.SquareInches > 0)
                            uses.Add(new JObject { ["paint"] = u.Paint.Trim(), ["sqIn"] = Math.Round(u.SquareInches, 1) });
                    if (uses.Count > 0) o[k] = uses;
                }
                catch (Exception ex) { Log.Write("display: paint not counted for a piece: " + ex.GetType().Name); }
            }
            return o;
        }

        // ------------------------------------------------------------------ the key (this Windows user only)

        private static string KeyPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "display-key.bin");

        internal static string ReadKey()
        {
            try
            {
                var p = KeyPath;
                if (!File.Exists(p)) return null;
                var plain = ProtectedData.Unprotect(File.ReadAllBytes(p), Entropy, DataProtectionScope.CurrentUser);
                return CleanKey(Encoding.UTF8.GetString(plain));
            }
            catch (Exception ex) { Log.Write("display: the saved key could not be read (" + ex.GetType().Name + ")"); return null; }
        }

        private static string Site() { try { return new Uri(BaseUrl(Environment.GetEnvironmentVariable(UrlVariable))).Host; } catch { return ""; } }

        /// <summary>display.key -> { set, hint, site }.</summary>
        public static object KeyState()
        {
            var k = ReadKey();
            if (!On) return new { set = false, hint = "", site = "", off = true, offWords = OffWords };
            return new { set = k != null, hint = Hint(k), site = Site(), off = false, offWords = "" };
        }

        /// <summary>display.setKey { key } -> KeyState. The key is checked, never logged.</summary>
        public static object SetKey(JObject p)
        {
            var key = CleanKey((string)p?["key"]);
            if (key == null) throw new ToolStop(BadKeyWords);
            var path = KeyPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, ProtectedData.Protect(Encoding.UTF8.GetBytes(key), Entropy, DataProtectionScope.CurrentUser));
            Log.Write("display: a Virtual Display key was saved (" + Hint(key) + ")");
            return KeyState();
        }

        /// <summary>display.clearKey -> KeyState.</summary>
        public static object ClearKey()
        {
            try { if (File.Exists(KeyPath)) File.Delete(KeyPath); }
            catch (Exception ex) { throw new ToolStop("The key could not be removed (" + ex.Message.TrimEnd('.') + ")."); }
            Log.Write("display: the Virtual Display key was removed");
            return KeyState();
        }

        // ------------------------------------------------------------------ sending

        private static HttpClient _http;
        private static HttpClient Http
        {
            get
            {
                if (_http != null) return _http;
                try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { /* keep the defaults */ }
                // no redirects: the key never follows an answer somewhere else
                var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
                return _http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(5) };
            }
        }

        /// <summary>A refusal with its status and code (the outer call turns it into plain words, ToolStop).</summary>
        private sealed class Refused : Exception
        {
            public readonly int Status; public readonly string Code;
            public Refused(int status, string code, string words) : base(words) { Status = status; Code = code; }
            /// <summary>Worth a new try: no answer, or the server had a problem (docs\CorelDRAW-Library-API.md: 5xx).</summary>
            public bool Again => Status == 0 || Status >= 500;
        }

        /// <summary>The code of a refusal: { error: "code" } (the Display) or { error: { code } } (the file store).</summary>
        internal static string ErrorCode(string body)
        {
            try
            {
                var e = (JToken.Parse(body ?? "") as JObject)?["error"];
                if (e is JObject eo) e = eo["code"];
                return e != null && e.Type == JTokenType.String ? (string)e : null;
            }
            catch (JsonException) { return null; }
        }

        private static async Task<JObject> CallAsync(Func<HttpRequestMessage> make)
        {
            var req = make();
            HttpResponseMessage res;
            try { res = await Http.SendAsync(req).ConfigureAwait(false); }
            catch (HttpRequestException ex) { Log.Write("display: not reached: " + ex.Message); throw new Refused(0, null, Offline); }
            catch (TaskCanceledException) { Log.Write("display: no answer in time"); throw new Refused(0, null, Offline); }
            using (res)
            {
                var body = res.Content == null ? "" : await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                int st = (int)res.StatusCode;
                if (st < 200 || st > 299)
                {
                    var code = ErrorCode(body);
                    Log.Write("display: " + req.Method + " " + req.RequestUri.GetLeftPart(UriPartial.Path) + " answered " + st + (code != null ? " " + code : ""));
                    throw new Refused(st, code, ErrorText(st, body));
                }
                try { return JObject.Parse(body); }
                catch (JsonException) { Log.Write("display: " + req.RequestUri.GetLeftPart(UriPartial.Path) + " gave no JSON"); throw new Refused(st, null, "The Virtual Display gave an answer DeepCarve could not read. Please try again."); }
            }
        }

        private static HttpRequestMessage Json(HttpMethod m, string url, string key, JObject body)
        {
            var r = new HttpRequestMessage(m, url);
            r.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
            r.Headers.TryAddWithoutValidation("Accept", "application/json");
            if (body != null) r.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
            return r;
        }

        /// <summary>display.testKey (Settings > Virtual Display > Test key): GET /api/library with the saved key -> { ok, message, count }.</summary>
        public static async Task<object> TestKeyAsync()
        {
            if (!On) throw new ToolStop(OffWords);
            var key = ReadKey();
            if (key == null) throw new ToolStop(NoKey);
            var site = BaseUrl(Environment.GetEnvironmentVariable(UrlVariable));
            try
            {
                var r = await CallAsync(() => Json(HttpMethod.Get, site + "/api/library", key, null)).ConfigureAwait(false);
                int n = (r["items"] as JArray)?.Count ?? 0;
                Log.Write("display: the key was tested: good (" + n + " in the library)");
                return new { ok = true, count = n, message = "The key works. Your library has " + n + (n == 1 ? " monument." : " monuments.") };
            }
            catch (Refused r) { throw new ToolStop(r.Message); }
        }

        /// <summary>A display's id as the Display gives it (letters, numbers, - and _), else null.</summary>
        internal static string DisplayId(string v)
        {
            var s = (v ?? "").Trim();
            return Regex.IsMatch(s, "^[A-Za-z0-9_-]{1,64}$") ? s : null;
        }

        /// <summary>The displays the shop's list gave ({ displays: [{ id, name, published }] }), cleaned: only those with a
        /// good id, a name of 100 characters or less (else "Display"), at most 200.</summary>
        internal static JArray DisplaysOf(JObject answer)
        {
            var list = new JArray();
            foreach (var d in (answer?["displays"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
            {
                var id = DisplayId(d["id"]?.Type == JTokenType.String ? (string)d["id"] : null);
                if (id == null || list.Count >= 200) continue;
                var name = (d["name"]?.Type == JTokenType.String ? ((string)d["name"]).Trim() : "");
                if (name.Length == 0) name = "Display";
                if (name.Length > 100) name = name.Substring(0, 100);
                list.Add(new JObject { ["id"] = id, ["name"] = name, ["published"] = d["published"]?.Type == JTokenType.Boolean && (bool)d["published"] });
            }
            return list;
        }

        /// <summary>
        /// displayList -> { supported, displays: [{ id, name, published }] }: the shop's displays for Add to Display's
        /// "Display" pick (owner, 2026-12-14: "select the display they want to save to using a drop down of all of their
        /// available displays"). supported is false when the Display does not offer the list yet (404, or 405 from a server that
        /// only knows /api/library/:id): the monument then
        /// goes to the library only, as before.
        /// </summary>
        public static async Task<object> ListDisplaysAsync()
        {
            if (!On) throw new ToolStop(OffWords);
            var key = ReadKey();
            if (key == null) throw new ToolStop(NoKey);
            var site = BaseUrl(Environment.GetEnvironmentVariable(UrlVariable));
            try
            {
                var r = await CallAsync(() => Json(HttpMethod.Get, site + "/api/library/displays", key, null)).ConfigureAwait(false);
                var list = DisplaysOf(r);
                Log.Write("display: " + list.Count + " display(s) listed");
                return new { supported = true, displays = list };
            }
            catch (Refused r) when (r.Status == 404 || r.Status == 405) { return new { supported = false, displays = new JArray() }; }
            catch (Refused r) { throw new ToolStop(r.Message); }
        }

        /// <summary>
        /// addToDisplay { glb (a piece id, Proof3DSave.Pieces), name, size: [w, h, d] (meters), withText, withDesign, thumb,
        /// details, packet, displayId, displayName (the display picked; none = the library only) }
        /// -> { message, id, name }. Refused (ToolStop) with plain words. As docs\CorelDRAW-Library-API.md (deepcarve-showroom)
        /// says: a new ticket for every try of the upload (a ticket works once), up to 3 tries when the Display or the file
        /// store had a problem or could not be reached; the entry tried once more on a server problem, and again without
        /// its picture when the picture is refused (bad_thumb). A refused key (401), a turned-off account (403), a full
        /// library (409) or a day limit (429) is said at once.
        /// </summary>
        public static async Task<object> AddAsync(JObject args)
        {
            var glb = Proof3DSave.Pieces.Take((string)args?["glb"]);
            if (!On) throw new ToolStop(OffWords);
            if (_sending) throw new ToolStop("A monument is being sent to the Virtual Display. Wait a moment, then try again.");
            var key = ReadKey();
            if (key == null) throw new ToolStop(NoKey);
            if (glb == null) throw new ToolStop(Proof3DFiles.NotWhole);
            if (glb.Length > MaxGlbBytes) throw new ToolStop("The 3D file is too big for the Virtual Display (40 MB or less).");
            var bad = Proof3DFiles.CheckGlb(glb);
            if (bad != null) { Log.Write("display: the .glb check failed: " + bad); throw new ToolStop(Proof3DFiles.ArBad); }
            var sz = args?["size"] as JArray;
            double w = sz != null && sz.Count == 3 ? (double)sz[0] : double.NaN, h = sz != null && sz.Count == 3 ? (double)sz[1] : double.NaN,
                   d = sz != null && sz.Count == 3 ? (double)sz[2] : double.NaN;
            var why = SizeProblem(w, h, d);
            if (why != null) throw new ToolStop(why);
            var name = SafeName((string)args?["name"]);
            bool withText = (bool?)args?["withText"] ?? true, withDesign = (bool?)args?["withDesign"] ?? true;
            var thumb = Thumb((string)args?["thumb"]);
            var details = Details(args?["details"]);
            var packet = Packet(args?["packet"]);
            var displayId = DisplayId((string)args?["displayId"]);
            var dn = displayId == null ? "" : Regex.Replace((string)args?["displayName"] ?? "", @"\s+", " ").Trim();
            var displayName = dn.Length == 0 ? null : SafeName(dn);
            bool extrasLeft = args?["details"] is JArray da && da.Count > 0 && details == null;   // said on the page; a packet left off is only logged
            if (extrasLeft || (args?["packet"] is JObject && packet == null)) Log.Write("display: finishing details or packet over the Display's limits; left off");

            var site = BaseUrl(Environment.GetEnvironmentVariable(UrlVariable));
            _sending = true;
            try
            {
                Log.Write("display: sending \"" + name + "\" (" + glb.Length / 1024 + " KB, " + Fmt(w) + " x " + Fmt(h) + " x " + Fmt(d)
                    + " m, lettering " + (withText ? "yes" : "no") + ", design " + (withDesign ? "yes" : "no") + (displayId != null ? ", display " + displayId : "") + ") to " + new Uri(site).Host);
                // 1 and 2: a ticket, then the file; both again from a new ticket when a try fails on a problem at their end
                string url = null;
                for (int attempt = 1; url == null; attempt++)
                {
                    try { url = await UploadAsync(site, key, name, glb).ConfigureAwait(false); }
                    catch (Refused r) when (r.Again && attempt < 3)
                    {
                        Log.Write("display: upload try " + attempt + " failed, trying again with a new ticket");
                        await Task.Delay(1500 * attempt).ConfigureAwait(false);
                    }
                }

                // 3. the library entry, unplaced
                JObject made = null;
                for (int attempt = 1; made == null; attempt++)
                {
                    var t = thumb; var dt = details; var pk = packet;
                    try { made = await CallAsync(() => Json(HttpMethod.Post, site + "/api/library", key, EntryBody(name, url, w, h, d, withText, withDesign, t, dt, pk, displayId))).ConfigureAwait(false); }
                    catch (Refused r) when (r.Code == "bad_thumb" && thumb != null) { Log.Write("display: the picture was refused; sent without it"); thumb = null; }
                    // the monument matters more than its details: sent again without what was refused (nothing was saved)
                    catch (Refused r) when (r.Code == "bad_details" && details != null) { Log.Write("display: the finishing details were refused (" + r.Message + "); sent without them"); details = null; extrasLeft = true; }
                    catch (Refused r) when (r.Code == "bad_packet" && packet != null) { Log.Write("display: the design packet was refused; sent without it"); packet = null; }
                    catch (Refused r) when (r.Again && attempt < 2) { await Task.Delay(2000).ConfigureAwait(false); }
                }
                var item = made["item"] as JObject;
                Log.Write("display: \"" + name + "\" is in the library" + (item?["id"] != null ? " (" + (string)item["id"] + ")" : ""));
                return new
                {
                    message = SentWords(name, displayName)
                              + (extrasLeft ? ExtrasLeft : ""),
                    details = details != null,
                    id = (string)item?["id"],
                    name = (string)item?["name"] ?? name
                };
            }
            catch (Refused r) { throw new ToolStop(r.Message); }
            finally { _sending = false; }
        }

        /// <summary>Steps 1 and 2: a new one-use ticket, then the .glb sent with it -> the file's url.</summary>
        private static async Task<string> UploadAsync(string site, string key, string name, byte[] glb)
        {
            var ticket = await CallAsync(() => Json(HttpMethod.Post, site + "/api/library/upload-ticket", key, new JObject { ["name"] = name })).ConfigureAwait(false);
            var target = UploadTarget(site, (string)ticket["uploadUrl"]);
            if (target == null) { Log.Write("display: the upload address was refused"); throw new ToolStop("The Virtual Display gave an upload address DeepCarve does not use. Please try again later."); }
            var max = (long?)ticket["maxBytes"] ?? MaxGlbBytes;
            if (glb.Length > max) throw new ToolStop("The 3D file is too big for the Virtual Display (" + max / (1024 * 1024) + " MB or less).");
            // the ticket's method and headers; the shop key only to the Virtual Display itself, never to the file store
            var method = string.Equals((string)ticket["method"], "PUT", StringComparison.OrdinalIgnoreCase) ? HttpMethod.Put : HttpMethod.Post;
            var up = await CallAsync(() =>
            {
                var put = new HttpRequestMessage(method, target) { Content = new ByteArrayContent(glb) };
                bool ownAuth = false;
                if (ticket["headers"] is JObject hs)
                    foreach (var kv in hs)
                    {
                        var v = (string)kv.Value;
                        if (v == null) continue;
                        if (string.Equals(kv.Key, "content-type", StringComparison.OrdinalIgnoreCase)) { put.Content.Headers.TryAddWithoutValidation("Content-Type", v); continue; }
                        if (string.Equals(kv.Key, "authorization", StringComparison.OrdinalIgnoreCase)) ownAuth = true;
                        put.Headers.TryAddWithoutValidation(kv.Key, v);
                    }
                if (!ownAuth && SameOrigin(target, new Uri(site + "/"))) put.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
                return put;
            }).ConfigureAwait(false);
            var url = (string)up["url"];
            if (string.IsNullOrWhiteSpace(url)) throw new Refused(0, null, "The 3D file was not taken by the Virtual Display. Please try again.");
            return url;
        }
    }
}
