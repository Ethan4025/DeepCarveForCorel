using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// Prices, item types and slab sizes for the Shape Builder, read from DeepCarve through the add-on's own sign-in
    /// (<see cref="AddonRuntime.Session"/>; the token never leaves it and is never logged). DeepCarve is the only price
    /// book: signed out, every answer says prices are unavailable and nothing is made up.
    ///
    /// The pricing calls are the ones DeepCarve's New Quote screen makes, recorded on the site on 2026-12-06/07
    /// (docs\QuoteIntegration-2026-12-07.md sections 2, 6 and 13): GET /api/item-types, /api/pricing/price-matrix (the
    /// size brackets), /api/pricing/stones/for-line-item (no query: every color with its price cells per bracket), and
    /// /api/pricing/finish-rates/for-line-item and /api/pricing/services/for-line-item with the query stoneId and
    /// itemTypeId (camel case; stoneId is the color's stoneId for that item type). The sums: SbSiteFormulas
    /// (DeepCarve's Calculation_Formulas.pdf).
    /// Price lists (owner, 2026-12-07: "the company can change the price lists"): each answer is kept, in memory only, with
    /// the time it was read, and is read again after each sign-in and when it is a week old (<see cref="ListsDue"/>). The
    /// sign-in also reads the item types, the colors and the Price Matrix at once (<see cref="WarmListsAsync"/>), so nothing
    /// changes under the user in the middle of building a stone. Shown prices come only from Request Quote (SbQuote).
    /// </summary>
    internal static class SbPricing
    {
        private static readonly Dictionary<string, (DateTime At, JToken Data)> Cache = new Dictionary<string, (DateTime, JToken)>();
        // addresses DeepCarve answered "not found" (404): not asked again for the same 10 minutes, so a wrong guessed address
        // does not send (and log) a failed call on every sizes call
        private static readonly Dictionary<string, (DateTime At, string Problem)> NotFound = new Dictionary<string, (DateTime, string)>();
        private static readonly TimeSpan Keep = TimeSpan.FromMinutes(10);
        private const string SignedOut = "Prices are unavailable: sign in to DeepCarve (Settings > DeepCarve account).";

        /// <summary>How old a price list may be before it is read again, signed in the whole time (owner: at least once a week).</summary>
        internal static readonly TimeSpan ListMaxAge = TimeSpan.FromDays(7);

        // the last time a sign-in was seen (UTC); null before the first one. Memory only.
        private static DateTime? _signInAt;
        private static bool _seenSignedIn;

        /// <summary>
        /// True when a price list read at <paramref name="readAt"/> must be read again: never read, read before the last
        /// sign-in, or <see cref="ListMaxAge"/> old or older. Pure (SbQuoteSelfTest).
        /// </summary>
        internal static bool ListsDue(DateTime? readAt, DateTime? signInAt, DateTime now)
        {
            if (readAt == null) return true;
            if (signInAt != null && readAt.Value < signInAt.Value) return true;
            return now - readAt.Value >= ListMaxAge;
        }

        /// <summary>
        /// Tells the price lists whether DeepCarve is signed in now; a change from signed out (or not yet seen) to signed in is
        /// a sign-in, after which every price list is read again. True on that change. Called by the Shape Builder docker on
        /// each sign-in change and before every read (so a sign-in seen first by a read counts too).
        /// </summary>
        internal static bool NoteSignIn(bool signedIn)
        {
            lock (Cache)
            {
                bool fresh = signedIn && !_seenSignedIn;
                _seenSignedIn = signedIn;
                if (fresh) _signInAt = DateTime.UtcNow;
                return fresh;
            }
        }

        /// <summary>The sign-in mark as it is, so SbQuoteSelfTest can put it back after testing <see cref="NoteSignIn"/>.</summary>
        internal static void ReadSignInMark(out bool seen, out DateTime? at)
        {
            lock (Cache) { seen = _seenSignedIn; at = _signInAt; }
        }

        /// <summary>Puts back a sign-in mark read by <see cref="ReadSignInMark"/> (self-tests only).</summary>
        internal static void PutBackSignInMark(bool seen, DateTime? at)
        {
            lock (Cache) { _seenSignedIn = seen; _signInAt = at; }
        }

        /// <summary>
        /// At sign-in: reads the item types, the colors and every Price Matrix page now, so the sizes and Request Quote use
        /// lists read at the sign-in. Background, no CorelDRAW; any problem is only logged (the lists are read again when
        /// they are next needed).
        /// </summary>
        internal static async Task WarmListsAsync()
        {
            try
            {
                if (!SignedIn) return;
                await GetAsync(Paths["item-types"], null, false);
                await GetAsync(Paths["stones"], null, false);
                await MatrixAllAsync(false);
                Log.Write("shape builder: price lists read at sign-in");
            }
            catch (Exception ex) { Log.Write("shape builder: price lists not read at sign-in: " + ex.GetType().Name); }
        }

        /// <summary>The pricing calls the page may ask for, by short name.</summary>
        internal static readonly Dictionary<string, string> Paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["item-types"] = "/api/item-types",
            ["stones"] = "/api/pricing/stones/for-line-item",
            ["finish-rates"] = "/api/pricing/finish-rates/for-line-item",
            ["services"] = "/api/pricing/services/for-line-item",
        };

        /// <summary>
        /// The Price Matrix: { itemTypes, columns: [ { itemTypeId, bracketId, label } ], entries: [ { colour, rows: [ { stoneId,
        /// isPreferred, prices } ] } ] } (recorded on the site, QuoteIntegration section 2). Its columns are the item type's
        /// size brackets (a thickness such as 8" Bevel, or a slant's width x height); its rows are colors, not slab sizes.
        /// </summary>
        internal const string MatrixPath = "/api/pricing/price-matrix";

        /// <summary>
        /// The whole Price Matrix, read fresh: beta (2026-12-07) answers 20 colors a page with pagination { page, pageCount,
        /// hasMore }, takes limit=100 (500 is refused with 422), and gives every column on each page. Up to 20 pages of 100
        /// are read and their colors put together; the first page's answer otherwise.
        /// </summary>
        internal static async Task<ApiAnswer> MatrixAllAsync(bool fresh = true)
        {
            var first = await GetAsync(MatrixPath, new JObject { ["limit"] = 100, ["page"] = 1 }, fresh);
            if (!(first.Data is JObject cached)) return first;
            var all = (JObject)cached.DeepClone();     // the cached page stays as DeepCarve gave it
            first.Data = all;
            var entries = all["entries"] as JArray;
            for (int page = 2; page <= 20 && entries != null && MatrixHasMore(all, page - 1); page++)
            {
                var next = await GetAsync(MatrixPath, new JObject { ["limit"] = 100, ["page"] = page }, fresh);
                if (!(next.Data is JObject more) || !(more["entries"] is JArray add) || add.Count == 0) break;
                foreach (var e in add) entries.Add(e.DeepClone());
                all["pagination"] = more["pagination"]?.DeepClone();
            }
            return first;
        }

        // pagination { hasMore } or { page, pageCount } after page n
        internal static bool MatrixHasMore(JObject answer, int page)
        {
            var p = answer?["pagination"] as JObject;
            if (p == null) return false;
            if (p["hasMore"] != null && p["hasMore"].Type == JTokenType.Boolean) return (bool)p["hasMore"];
            var count = Num(p["pageCount"]);
            return count != null && page < count.Value;
        }

        /// <summary>
        /// The builder's item types that mean exactly the same as a DeepCarve item type of the same name (owner's rule:
        /// map only where certain). Every other builder item type stays unmapped: docs\ShapeBuilder_ItemType_Mapping.md.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> CertainItemTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["tablet"] = "Tablet",
            ["base"] = "Base",
            ["flush"] = "Flush",
            ["bevel"] = "Bevel",
            ["slant"] = "Slant",
            ["benchTop"] = "Bench Top",
        };

        private static IDeepCarveClient Client { get { try { AddonRuntime.EnsureStarted(); } catch { } return AddonRuntime.Client; } }

        public static bool SignedIn { get { try { return Client?.IsConnected == true; } catch { return false; } } }

        private static string ApiHost => new Uri(DeepCarveSession.ApiBase).GetLeftPart(UriPartial.Authority);

        // ------------------------------------------------------------------ reading

        internal sealed class ApiAnswer { public int Status; public JToken Data; public string Problem; }

        internal static async Task<ApiAnswer> GetAsync(string path, JObject query, bool fresh)
        {
            var url = ApiHost + path + Query(query);
            // signed out: prices are unavailable, even ones read before (never served from the cache)
            var session = AddonRuntime.Session;
            if (session == null || !SignedIn) { NoteSignIn(false); return new ApiAnswer { Status = 401, Problem = SignedOut }; }
            NoteSignIn(true);
            if (!fresh)
                lock (Cache)
                {
                    // a price list is kept until the next sign-in or for a week (ListsDue), never re-read mid-flow
                    if (Cache.TryGetValue(url, out var hit) && !ListsDue(hit.At, _signInAt, DateTime.UtcNow)) return new ApiAnswer { Status = 200, Data = hit.Data };
                    if (NotFound.TryGetValue(url, out var gone) && DateTime.UtcNow - gone.At < Keep) return new ApiAnswer { Status = 404, Problem = gone.Problem };
                }
            try
            {
                var res = await session.SendApiAsync(() => new HttpRequestMessage(HttpMethod.Get, url));
                if (!res.Ok)
                {
                    Log.Write("shape builder: DeepCarve " + path + " answered " + res.Status + (res.Status == 404 ? " (not asked again for 10 minutes)" : ""));
                    var problem = "DeepCarve did not give the prices (" + res.Status + (DeepCarveMapper.Message(res.Body) is string m ? ": " + m.TrimEnd('.') : "") + ").";
                    if (res.Status == 404) lock (Cache) NotFound[url] = (DateTime.UtcNow, problem);
                    return new ApiAnswer { Status = res.Status, Problem = problem };
                }
                JToken data;
                try { data = string.IsNullOrWhiteSpace(res.Body) ? JValue.CreateNull() : JToken.Parse(res.Body); }
                catch { return new ApiAnswer { Status = 502, Problem = "DeepCarve's answer could not be read." }; }
                lock (Cache) Cache[url] = (DateTime.UtcNow, data);
                return new ApiAnswer { Status = res.Status, Data = data };
            }
            catch (NotSignedInException) { return new ApiAnswer { Status = 401, Problem = SignedOut }; }
            catch (HttpRequestException) { return new ApiAnswer { Status = 0, Problem = "Prices are unavailable: DeepCarve could not be reached. Check the internet connection." }; }
            catch (TaskCanceledException) { return new ApiAnswer { Status = 0, Problem = "Prices are unavailable: DeepCarve took too long to answer." }; }
            catch (Exception ex)
            {
                // e.g. the sign-in's browser is closed or still starting: prices unavailable, never a crash
                Log.Write("shape builder: DeepCarve " + path + " not read: " + ex.GetType().Name);
                return new ApiAnswer { Status = 0, Problem = "Prices are unavailable right now. Open the DeepCarve Orders docker to check the sign-in, then try again." };
            }
        }

        private static string Query(JObject q)
        {
            if (q == null || !q.HasValues) return "";
            var parts = new List<string>();
            foreach (var p in q.Properties())
            {
                if (p.Value == null || p.Value.Type == JTokenType.Null || p.Value.Type == JTokenType.Object) continue;
                IEnumerable<JToken> values = p.Value is JArray a ? (IEnumerable<JToken>)a : new[] { p.Value };
                foreach (var v in values)
                {
                    var s = v.Type == JTokenType.Float ? ((double)v).ToString(CultureInfo.InvariantCulture)
                          : v.Type == JTokenType.Boolean ? ((bool)v ? "true" : "false") : v.ToString();
                    parts.Add(Uri.EscapeDataString(p.Name) + "=" + Uri.EscapeDataString(s));
                }
            }
            return parts.Count == 0 ? "" : "?" + string.Join("&", parts);
        }

        /// <summary>The list inside an answer: the answer itself, or its first array under data / items / results ...</summary>
        public static JArray ListOf(JToken t)
        {
            if (t is JArray a) return a;
            if (t is JObject o)
            {
                foreach (var name in new[] { "data", "items", "itemTypes", "item_types", "results", "rows", "list" })
                {
                    var v = o[name];
                    if (v is JArray va) return va;
                    if (v is JObject vo) { var inner = ListOf(vo); if (inner.Count > 0) return inner; }
                }
                foreach (var p in o.Properties()) if (p.Value is JArray pa) return pa;
            }
            return new JArray();
        }

        private static string Str(JToken o, params string[] names)
        {
            foreach (var n in names) { var v = o?[n]; if (v != null && v.Type != JTokenType.Null && v.Type != JTokenType.Object && v.Type != JTokenType.Array) return v.ToString(); }
            return null;
        }

        // ------------------------------------------------------------------ sizes used on this PC

        private const string LastSizesKey = "shapebuilder.last-sizes";

        /// <summary>Remembers the sizes used for an item type (the last five), shown first next time.</summary>
        public static void RememberSizes(string itemType, JObject dims)
        {
            if (string.IsNullOrWhiteSpace(itemType) || dims == null) return;
            try
            {
                var all = ToolSettings.Get<JObject>(LastSizesKey) ?? new JObject();
                var list = all[itemType] as JArray ?? new JArray();
                var now = new JObject { ["length"] = Num(dims["length"]), ["width"] = Num(dims["width"]), ["height"] = Num(dims["height"]) };
                foreach (var x in list.ToList()) if (JToken.DeepEquals(x, now)) x.Remove();
                list.Insert(0, now);
                while (list.Count > 5) list.Last.Remove();
                all[itemType] = list;
                ToolSettings.Put(LastSizesKey, all);
            }
            catch (Exception ex) { Log.Write("shape builder: sizes not remembered: " + ex.Message); }
        }

        private static double? Num(JToken t)
        {
            if (t == null) return null;
            if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) return (double)t;
            if (t.Type == JTokenType.String && double.TryParse((string)t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return v;
            return null;
        }

        // ------------------------------------------------------------------ the bridge (docs\ShapeBuilder_Bridge.md)

        private const string PricesSignedOut = "Prices are unavailable: sign in to DeepCarve (Settings > DeepCarve account).";


        /// <summary>
        /// The DeepCarve item type for the builder's item type: the certain mapping the page sends (itemType.deepcarve,
        /// certain) or <see cref="CertainItemTypes"/>, matched to DeepCarve's list by that exact name, else null (unmapped).
        /// Returns (id, name) of DeepCarve's item type; id is null when DeepCarve's list could not be read.
        /// </summary>
        internal static async Task<(string Id, string Name)?> DcItemTypeAsync(JToken itemType)
        {
            if (!(itemType is JObject it)) return null;
            string want = null;
            if (it["deepcarve"] is JObject dc && ((bool?)dc["certain"] ?? false)) want = (string)dc["name"];
            if (want == null && CertainItemTypes.TryGetValue((string)it["id"] ?? "", out var certain)) want = certain;
            // owner's rule: only the certain mappings; an unmapped builder type is never matched by its name alone
            if (want == null) return null;
            var a = await GetAsync(Paths["item-types"], null, false);
            // { data: [ { item_type_id, name … } ] } (QuoteIntegration section 2)
            var id = a.Data == null ? null : SbSiteBook.ItemTypeId(a.Data, want);
            return (id, want);
        }

        // the finish-rates and services lists for one color and item type: ?stoneId=&itemTypeId= (camel case, section 2)
        internal static JObject LineQuery(string stoneId, string itemTypeId)
            => new JObject { ["stoneId"] = stoneId, ["itemTypeId"] = itemTypeId };

        // 30 -> "2-6"
        private static string FtIn(double? inches)
        {
            if (inches == null) return "?";
            var v = Math.Round(inches.Value, 2);
            int ft = (int)Math.Floor(v / 12);
            var rest = v - ft * 12;
            return ft + "-" + rest.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static string InchText(double v) => v.ToString("0.##", CultureInfo.InvariantCulture) + "\"";

        /// <summary>
        /// Bridge 3.6 "sizes" { itemType: { id, name, family, axis?, deepcarve }, granite } -> { signedIn, thickness:
        /// [{ value, label, shop, recent, group }], sizes: [{ length, width, height, label, shop, recent, group }], axis, message }.
        /// Order: the shop's defaults (the shared list &lt;Shape Builder folder&gt;\shop-sizes.json, then Price Matrix rows
        /// DeepCarve marks as default), then the sizes recently used for this item type on this PC (labelled so), then the
        /// rest of DeepCarve's Price Matrix. The thickness list is built from the item type's thickness dimension (its
        /// axis: the height of a base, flush, bevel, bench top or ledger; the width of a tablet), never always the width.
        /// Signed out or unmapped: the shop's and recent sizes and a message.
        /// </summary>
        public static async Task<object> SizesBridgeAsync(JObject args)
        {
            var itemType = args["itemType"] as JObject;
            var builderId = (string)itemType?["id"] ?? "";
            var axis = AxisOf(itemType);
            bool signedIn = SignedIn;
            var entries = new List<(int Rank, double? L, double? W, double? H)>();
            var seenS = new HashSet<string>();
            void AddSize(double? l, double? w, double? h, int rank)
            {
                if (l == null && w == null && h == null) return;
                if (!seenS.Add(l + "|" + w + "|" + h)) return;
                entries.Add((rank, l, w, h));
            }
            // 0: the shop's shared defaults (every PC reads the same file)
            foreach (var s in SharedShopSizes(builderId, (string)itemType?["name"])) AddSize(s.L, s.W, s.H, 0);
            // 1: recently used on this PC
            var last = ToolSettings.Get<JObject>(LastSizesKey);
            if (last?[builderId] is JArray lastFor)
                foreach (var s in lastFor) AddSize(Num(s["length"]), Num(s["width"]), Num(s["height"]), 1);

            var extraThickness = new List<double>();
            string message = "";
            if (!signedIn) message = "Sign in to DeepCarve (Settings > DeepCarve account) for slab sizes.";
            else
            {
                var dcType = await DcItemTypeAsync(itemType);
                if (dcType == null) message = "DeepCarve has no sizes for this item type.";
                else
                {
                    var a = await MatrixAllAsync(false);
                    if (a.Data == null) message = a.Problem ?? "DeepCarve did not answer.";
                    else if (dcType.Value.Id == null) message = "DeepCarve has no " + dcType.Value.Name + " item type.";
                    else
                    {
                        // the Price Matrix gives the item type's size brackets only (no slab lengths): a thickness each, or a
                        // slant's width x height
                        int before = entries.Count;
                        foreach (var b in SbSiteBook.Brackets(a.Data, dcType.Value.Id))
                        {
                            if (b.Thick is double t && t > 0 && t < 60) extraThickness.Add(t);
                            else if (b.W != null && b.H != null) AddSize(null, b.W, b.H, 2);
                        }
                        if (entries.Count == before && extraThickness.Count == 0) message = "DeepCarve has no sizes for this item type.";
                    }
                }
            }

            // shop defaults first, then recent, then the Price Matrix (in their own order within each)
            var ordered = entries.Select((e, i) => (e, i)).OrderBy(x => x.e.Rank).ThenBy(x => x.i).Select(x => x.e).ToList();
            var sizes = new List<object>();
            var thickness = new List<object>();
            var seenT = new HashSet<double>();
            foreach (var e in ordered)
            {
                bool recent = e.Rank == 1;
                // the page has two groups (shop / Price Matrix): a recent size goes with the shop's but says what it is
                // a slant's size bracket has no length: its width x height in inches, as DeepCarve writes it
                var label = (e.L == null && e.W != null && e.H != null ? InchText(e.W.Value) + " x " + InchText(e.H.Value)
                            : FtIn(e.L) + " x " + FtIn(e.W) + " x " + FtIn(e.H)) + (recent ? " (recently used)" : "");
                sizes.Add(new { length = e.L, width = e.W, height = e.H, label, shop = e.Rank < 2, recent, group = GroupName(e.Rank) });
                var t = axis == "height" ? e.H : axis == "length" ? e.L : e.W;
                if (t is double tv && tv > 0 && seenT.Add(tv))
                    thickness.Add(new { value = tv, label = InchText(tv) + (recent ? " (recently used)" : ""), shop = e.Rank < 2, recent, group = GroupName(e.Rank) });
            }
            foreach (var t in extraThickness.Distinct().OrderBy(x => x))
                if (seenT.Add(t)) thickness.Add(new { value = t, label = InchText(t), shop = false, recent = false, group = GroupName(2) });
            return new { signedIn, thickness, sizes, axis, message };
        }

        private static string GroupName(int rank) => rank == 0 ? "Shop sizes" : rank == 1 ? "Recently used" : "DeepCarve Price Matrix";

        // the builder's item types and the dimension that is their thickness (ui\shapebuilder\sb-data.js DEF_ITEMS "axis")
        private static readonly Dictionary<string, string> ItemAxis = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["tablet"] = "width", ["benchLegs"] = "width", ["benchPed"] = "width", ["cross"] = "width",
            ["base"] = "height", ["flush"] = "height", ["bevel"] = "height", ["benchTop"] = "height", ["ledger"] = "height",
        };

        /// <summary>
        /// The dimension that is the item type's thickness: the page's itemType.axis when it sends one (length, width or
        /// height), else the builder's own item type, else by family (profile pieces lie flat: height; uprights: width).
        /// </summary>
        internal static string ThicknessAxis(JObject itemType) => AxisOf(itemType);

        private static string AxisOf(JObject itemType)
        {
            var sent = ((string)itemType?["axis"] ?? "").Trim().ToLowerInvariant();
            if (sent == "length" || sent == "width" || sent == "height") return sent;
            if (ItemAxis.TryGetValue((string)itemType?["id"] ?? "", out var known)) return known;
            var family = ((string)itemType?["family"] ?? "").Trim().ToLowerInvariant();
            return family == "profile" ? "height" : "width";
        }

        private static bool Bool(JToken t)
        {
            if (t == null) return false;
            switch (t.Type)
            {
                case JTokenType.Boolean: return (bool)t;
                case JTokenType.Integer: return (long)t != 0;
                case JTokenType.String:
                    var s = ((string)t).Trim().ToLowerInvariant();
                    return s == "true" || s == "yes" || s == "1";
                default: return false;
            }
        }

        /// <summary>The shared shop sizes file, in the Shape Builder folder (every PC reads the same one).</summary>
        public const string ShopSizesFile = "shop-sizes.json";

        /// <summary>
        /// The shop's default sizes for an item type from &lt;Shape Builder folder&gt;\shop-sizes.json:
        /// { "base": [ { "length": 48, "width": 14, "height": 8 }, ... ], "tablet": [ ... ] } (keys: the builder's item type
        /// id or name). A missing or unreadable file gives none (logged), never an error.
        /// </summary>
        private static List<(double? L, double? W, double? H)> SharedShopSizes(string id, string name)
        {
            var list = new List<(double? L, double? W, double? H)>();
            try
            {
                var file = Path.Combine(ShapeBuilderTools.Folder, ShopSizesFile);
                if (!File.Exists(file)) return list;
                if (new FileInfo(file).Length > 1024 * 1024) { Log.Write("shape builder: shop-sizes.json is too big; left out"); return list; }
                var all = JObject.Parse(File.ReadAllText(file));
                JToken got = null;
                foreach (var p in all.Properties())
                    if (string.Equals(p.Name, id, StringComparison.OrdinalIgnoreCase) || (!string.IsNullOrEmpty(name) && string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
                    { got = p.Value; break; }
                if (got is JArray arr)
                    foreach (var s in arr.OfType<JObject>())
                        list.Add((Num(s["length"]), Num(s["width"]), Num(s["height"])));
            }
            catch (Exception ex) { Log.Write("shape builder: shop-sizes.json not read: " + ex.GetType().Name + " " + ex.Message); }
            return list;
        }

        /// <summary>What the Signed in word's tip says (the shown prices come only from Request Quote).</summary>
        internal const string PricedNote = "Prices are DeepCarve's own. They are shown after you press Request Quote, from the quote DeepCarve makes.";

        /// <summary>
        /// Bridge 3.7 "pricing" was the background price check of each line while the user worked. The owner turned it off
        /// on 2026-12-07 (round 6): prices are asked only when Request Quote is pressed (SbQuote.SendAsync). An older page
        /// that still asks gets every line back unpriced, and nothing is asked of DeepCarve.
        /// </summary>
        public static object PricingBridgeOff(JObject args)
        {
            var outLines = new List<object>();
            foreach (var l in args?["lines"] as JArray ?? new JArray()) outLines.Add(new { n = (int?)l["n"] ?? 0, rate = (double?)null, amount = (double?)null, note = "" });
            return new { signedIn = SignedIn, lines = outLines, priceBook = "DeepCarve pricing", message = PricedNote };
        }
    }
}
