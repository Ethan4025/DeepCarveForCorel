using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Pricing
{
    /// <summary>
    /// The weekly read-only copy of DeepCarve's price lists on this PC (docs\Pricing-Docker-Plan.md E1). It READS only: a
    /// fixed list of GET addresses (<see cref="Paths"/>), one call at a time, 250 ms apart. It never writes to DeepCarve,
    /// never goes through SbPricing (whose lists and re-read rule are unchanged), and never sets a price.
    /// When (owner, 2026-12-09: "Sync on sign in"): at a sign-in, when there is no copy or the last good one is 7 days old
    /// or more (<see cref="Due"/>); Sync now in the Pricing docker forces it. One run at a time.
    /// Where: &lt;LocalApplicationData&gt;\DeepCarveForCorel\pricing\&lt;yyyyMMdd-HHmmss&gt;\ (written as ".partial", renamed
    /// when complete), current.json points to the newest; the newest two are kept. A failed run leaves the current copy as
    /// it is and says why in last-try.json (plain words, never an answer's body). Before anything is written, every
    /// property whose name holds email, token, password, phone, user, created_by or updated_by is dropped.
    /// Every class takes its folder as a parameter, so the self-tests use a temporary folder (never the real one).
    /// </summary>
    internal static class PricingSync
    {
        /// <summary>What a GET answered.</summary>
        internal sealed class Answer { public int Status; public string Body; }

        /// <summary>The only way the sync reaches DeepCarve: a GET of a path from <see cref="Paths"/>.</summary>
        internal abstract class Client
        {
            public abstract Task<Answer> GetAsync(string path, CancellationToken ct);
        }

        /// <summary>The live client: the add-on's own sign-in (AddonRuntime.Session), GET only (as SessionBridgeClient).</summary>
        internal sealed class LiveClient : Client
        {
            public override async Task<Answer> GetAsync(string path, CancellationToken ct)
            {
                var session = AddonRuntime.Session ?? throw new NotSignedInException();
                var url = new Uri(DeepCarveSession.ApiBase).GetLeftPart(UriPartial.Authority) + path;
                var res = await session.SendApiAsync(() => new HttpRequestMessage(HttpMethod.Get, url), ct).ConfigureAwait(false);
                return new Answer { Status = res.Status, Body = res.Body };
            }
        }

        /// <summary>The fixed list of addresses the sync may read (E1 table, rows 1-8). Nothing else is ever asked.</summary>
        internal static readonly string[] Paths =
        {
            "/api/item-types",
            "/api/item-types/{id}/dimension-brackets",
            "/api/pricing/price-matrix?limit=100&page={n}",
            "/api/pricing/stones/for-line-item",
            "/api/pricing/finish-rates/for-line-item?stoneId={stoneId}&itemTypeId={itemTypeId}",
            "/api/pricing/services/for-line-item?stoneId={stoneId}&itemTypeId={itemTypeId}",
            "/api/pricing/adjustment-types?limit=200",
            "/api/pricing/config"
        };

        static readonly Regex[] Allowed = Paths.Select(p => new Regex("^" + Regex.Replace(Regex.Escape(p), @"\\\{[a-zA-Z]+}", "[A-Za-z0-9_.%-]+") + "$", RegexOptions.CultureInvariant)).ToArray();

        /// <summary>True when <paramref name="path"/> is one of <see cref="Paths"/> with its blanks filled.</summary>
        internal static bool IsAllowed(string path) => path != null && Allowed.Any(r => r.IsMatch(path));

        static string Fill(int row, params (string K, string V)[] values)
        {
            var p = Paths[row];
            foreach (var (k, v) in values) p = p.Replace("{" + k + "}", Uri.EscapeDataString(v ?? ""));
            return p;
        }

        /// <summary>The pause between two calls (self-tests set 0).</summary>
        internal static int PauseMs = 250;
        internal const int MaxMatrixPages = 20;
        internal static readonly TimeSpan Week = TimeSpan.FromDays(7);

        /// <summary>A copy is due when there is none, or the last good one is 7 days old or more.</summary>
        internal static bool Due(DateTime? lastGoodUtc, DateTime nowUtc) => lastGoodUtc == null || nowUtc - lastGoodUtc.Value >= Week;

        /// <summary>After a failed try, the copy at sign-in waits this long (review, 2026-12-09: a copy that keeps failing, a
        /// 403 or a 429, is not tried again at every sign-in and every reconnect). Sync now is never held back.</summary>
        internal static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(12);

        /// <summary>Whether the copy at sign-in starts: <see cref="Due"/>, and no failed try in the last 12 hours. Pure.</summary>
        internal static bool DueAtSignIn(State s, DateTime nowUtc)
            => s != null && Due(s.LastGoodUtc, nowUtc)
               && !(s.LastProblem != null && s.LastTryUtc != null && nowUtc - s.LastTryUtc.Value < RetryAfterFailure && nowUtc >= s.LastTryUtc.Value);

        /// <summary>JSON text read as it is: a date-like string stays the same string (no DateTime round trip).</summary>
        internal static JToken ParseToken(string text)
        {
            using (var r = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Double })
                return JToken.ReadFrom(r);
        }

        internal static JObject Parse(string text) => ParseToken(text) as JObject ?? throw new JsonReaderException("not a JSON object");

        // ------------------------------------------------------------------ scrub

        static readonly string[] Drop = { "email", "token", "password", "phone", "user", "created_by", "updated_by" };

        /// <summary>Drops every property whose name holds one of the words (any case, any depth). Changes <paramref name="t"/>.</summary>
        internal static JToken Scrub(JToken t)
        {
            if (t is JObject o)
            {
                foreach (var p in o.Properties().ToList())
                {
                    var n = p.Name.ToLowerInvariant();
                    if (Drop.Any(d => n.Contains(d))) p.Remove();
                    else Scrub(p.Value);
                }
            }
            else if (t is JArray a) foreach (var x in a) Scrub(x);
            return t;
        }

        // ------------------------------------------------------------------ one run

        sealed class Stop : Exception { public Stop(string m) : base(m) { } }

        static readonly object Gate = new object();
        static bool _running;
        internal static bool Running { get { lock (Gate) return _running; } }

        /// <summary>The words when Sync now is pressed during a run.</summary>
        internal const string AlreadyRunning = "A sync is already running.";

        /// <summary>
        /// One sync into <paramref name="root"/>. Returns null when the copy was made, else the plain reason it was not (the
        /// current copy is kept). Throws ToolStop when a run is already going.
        /// </summary>
        internal static async Task<string> RunAsync(Client client, string root, CancellationToken ct, string apiBase = null, DateTime? now = null)
        {
            lock (Gate)
            {
                if (_running) throw new Tools.ToolStop(AlreadyRunning);
                _running = true;
            }
            var started = now ?? DateTime.UtcNow;
            string partial = null, problem = null;
            try
            {
                Directory.CreateDirectory(root);
                CleanPartials(root);
                var name = started.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                for (int k = 2; Directory.Exists(Path.Combine(root, name)) || Directory.Exists(Path.Combine(root, name + ".partial")); k++)
                    name = started.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + k;
                partial = Path.Combine(root, name + ".partial");
                Directory.CreateDirectory(partial);
                var files = await ReadAllAsync(client, partial, ct);
                var manifest = new JObject
                {
                    ["schema"] = 1,
                    ["apiBase"] = apiBase ?? DeepCarveSession.ApiBase,
                    ["startedUtc"] = started.ToString("o"),
                    ["finishedUtc"] = (now ?? DateTime.UtcNow).ToString("o"),
                    ["complete"] = true,
                    ["addonVersion"] = AddonVersion(),
                    ["files"] = files.Files,
                    ["gaps"] = new JArray(files.Gaps)
                };
                File.WriteAllText(Path.Combine(partial, "manifest.json"), manifest.ToString(Formatting.Indented));
                var done = Path.Combine(root, name);
                Directory.Move(partial, done);
                partial = null;
                WriteAtomic(Path.Combine(root, "current.json"), new JObject { ["schema"] = 1, ["folder"] = name });
                KeepNewest(root, 2);
                Log.Write("pricing: price copy made (" + files.Files.Count + " files" + (files.Gaps.Count > 0 ? ", " + files.Gaps.Count + " not offered by DeepCarve" : "") + ")");
            }
            catch (Stop s) { problem = s.Message; }
            catch (NotSignedInException) { problem = "not signed in"; }
            catch (HttpRequestException) { problem = "no connection"; }
            catch (OperationCanceledException) { problem = ct.IsCancellationRequested ? "stopped" : "DeepCarve took too long"; }
            catch (Exception ex)
            {
                problem = "a problem on this PC";
                Log.Write("pricing: price copy failed: " + ex.GetType().Name + " " + ex.Message);
            }
            finally
            {
                if (partial != null) { try { Directory.Delete(partial, true); } catch { } }
                try { WriteAtomic(Path.Combine(root, "last-try.json"), new JObject { ["tryUtc"] = started.ToString("o"), ["ok"] = problem == null, ["problem"] = problem }); }
                catch (Exception ex) { Log.Write("pricing: last-try.json not written: " + ex.GetType().Name); }
                lock (Gate) _running = false;
            }
            if (problem != null) Log.Write("pricing: price copy not made (" + problem + "); the current copy is kept");
            return problem;
        }

        sealed class Read { public JObject Files = new JObject(); public List<string> Gaps = new List<string>(); }

        static async Task<Read> ReadAllAsync(Client client, string folder, CancellationToken ct)
        {
            var read = new Read();
            bool first = true;
            async Task<JToken> Get(string path, bool gapOn404)
            {
                if (!IsAllowed(path)) throw new InvalidOperationException("not on the sync's list: " + path);
                ct.ThrowIfCancellationRequested();
                if (!first && PauseMs > 0) await Task.Delay(PauseMs, ct);
                first = false;
                var a = await client.GetAsync(path, ct);
                if (a == null) throw new Stop("no answer");
                if (a.Status == 404 && gapOn404) { read.Gaps.Add(path); return null; }
                if (a.Status == 401 || a.Status == 403) throw new Stop("not signed in or not allowed (" + a.Status + ")");
                if (a.Status == 429) throw new Stop("DeepCarve asked to wait (429)");
                if (a.Status >= 500) throw new Stop("DeepCarve had a problem (" + a.Status + ")");
                if (a.Status < 200 || a.Status >= 300) throw new Stop("DeepCarve answered " + a.Status);
                try { return string.IsNullOrWhiteSpace(a.Body) ? JValue.CreateNull() : ParseToken(a.Body); }
                catch { throw new Stop("DeepCarve's answer could not be read"); }
            }
            void Save(string file, string path, JToken data, int count)
            {
                var now = DateTime.UtcNow.ToString("o");
                Scrub(data);
                File.WriteAllText(Path.Combine(folder, file), new JObject { ["schema"] = 1, ["path"] = path, ["readUtc"] = now, ["data"] = data }.ToString(Formatting.None));
                read.Files[file] = new JObject { ["readUtc"] = now, ["count"] = count };
            }
            int Count(JToken t) => SbPricing.ListOf(t)?.Count ?? (t is JObject o && o["entries"] is JArray e ? e.Count : 0);

            // 1. item types
            var types = await Get(Fill(0), false);
            Save("item-types.json", Paths[0], types, Count(types));
            var typeIds = SbPricing.ListOf(types)?.OfType<JObject>().Select(t => SbSiteBook.Str(t, "item_type_id", "id")).Where(x => x != null).Distinct().ToList() ?? new List<string>();
            // an answer that reads as empty never replaces a good copy (review, 2026-12-09): the run stops, the current copy stays
            if (typeIds.Count == 0) throw new Stop("DeepCarve's item types could not be read");

            // 2. each item type's dimension brackets (shape unknown: stored as given; 404 = a gap)
            var brackets = new JObject();
            foreach (var id in typeIds)
            {
                var b = await Get(Fill(1, ("id", id)), true);
                if (b != null) brackets[id] = b;
            }
            Save("dimension-brackets.json", Paths[1], brackets, brackets.Count);

            // 3. the Price Matrix, page by page while hasMore (at most 20 pages)
            JObject matrix = null;
            for (int page = 1; page <= MaxMatrixPages; page++)
            {
                var m = await Get(Fill(2, ("n", page.ToString(CultureInfo.InvariantCulture))), false) as JObject;
                if (m == null) break;
                if (matrix == null) matrix = (JObject)m.DeepClone();
                else
                {
                    if (matrix["entries"] is JArray all && m["entries"] is JArray add) foreach (var e in add) all.Add(e.DeepClone());
                    matrix["pagination"] = m["pagination"]?.DeepClone();
                }
                if (!SbPricing.MatrixHasMore(m, page)) break;
            }
            if (((matrix?["entries"] as JArray)?.Count ?? 0) == 0) throw new Stop("DeepCarve's Price Matrix could not be read");
            Save("price-matrix.json", Paths[2], matrix, ((JArray)matrix["entries"]).Count);

            // 4. the stones
            var stones = await Get(Fill(3), false);
            Save("stones.json", Paths[3], stones, Count(stones));

            // 5-6. finish rates and services: per item type, one stone per supplier (each supplier has its own rates)
            var rates = new JObject();
            var services = new JObject();
            var stoneList = SbPricing.ListOf(stones)?.OfType<JObject>().ToList() ?? new List<JObject>();
            if (stoneList.Count == 0) throw new Stop("DeepCarve's stones could not be read");
            foreach (var (supplier, typeId, stoneId) in OneStonePerSupplier(stoneList, typeIds))
            {
                var key = "sup" + supplier + ":" + typeId;
                rates[key] = await Get(Fill(4, ("stoneId", stoneId), ("itemTypeId", typeId)), false);
                services[key] = await Get(Fill(5, ("stoneId", stoneId), ("itemTypeId", typeId)), false);
            }
            Save("finish-rates.json", Paths[4], rates, rates.Count);
            Save("services.json", Paths[5], services, services.Count);

            // 7-8. adjustment types and the pricing config (404 = a gap; the copy is still complete)
            var adj = await Get(Fill(6), true);
            if (adj != null) Save("adjustment-types.json", Paths[6], adj, Count(adj));
            var cfg = await Get(Fill(7), true);
            if (cfg != null) Save("config.json", Paths[7], cfg, 1);
            return read;
        }

        /// <summary>For each item type and supplier, the first stone of that supplier that has the item type. Pure.</summary>
        internal static List<(string Supplier, string ItemType, string Stone)> OneStonePerSupplier(List<JObject> stones, List<string> itemTypeIds)
        {
            var list = new List<(string, string, string)>();
            foreach (var t in itemTypeIds)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var e in stones)
                {
                    var sup = SbSiteBook.Str(e, "supplierId") ?? "";
                    if (seen.Contains(sup)) continue;
                    var it = (e["itemTypes"] as JArray)?.OfType<JObject>().FirstOrDefault(x => SbSiteBook.Str(x, "itemTypeId", "item_type_id") == t);
                    var stone = SbSiteBook.Str(it, "stoneId");
                    if (stone == null) continue;
                    seen.Add(sup);
                    list.Add((sup, t, stone));
                }
            }
            return list;
        }

        static string AddonVersion()
        {
            try { return System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? ""; } catch { return ""; }
        }

        // ------------------------------------------------------------------ the folders

        internal static void WriteAtomic(string path, JObject o)
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, o.ToString(Formatting.Indented));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        static void CleanPartials(string root)
        {
            foreach (var d in Directory.GetDirectories(root, "*.partial"))
                try { Directory.Delete(d, true); } catch (Exception ex) { Log.Write("pricing: an old unfinished copy was not deleted: " + ex.GetType().Name); }
        }

        // the copy folders (yyyyMMdd-HHmmss, maybe -2): the newest n stay, and always the one current.json names
        static void KeepNewest(string root, int n)
        {
            string current = null;
            try { current = (string)Parse(File.ReadAllText(Path.Combine(root, "current.json")))["folder"]; } catch { }
            var copies = Directory.GetDirectories(root).Select(Path.GetFileName)
                .Where(x => Regex.IsMatch(x, @"^\d{8}-\d{6}(-\d+)?$")).OrderByDescending(x => x, StringComparer.Ordinal).ToList();
            foreach (var old in copies.Skip(n))
            {
                if (old == current) continue;
                try { Directory.Delete(Path.Combine(root, old), true); } catch (Exception ex) { Log.Write("pricing: an old price copy was not deleted: " + ex.GetType().Name); }
            }
        }

        // ------------------------------------------------------------------ status

        internal sealed class State
        {
            public DateTime? LastGoodUtc, LastTryUtc;
            public string LastProblem;
            public List<string> Gaps = new List<string>();
            public bool Running;
        }

        static DateTime? When(string s) => DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d.ToUniversalTime() : (DateTime?)null;

        /// <summary>The copy's state in <paramref name="root"/>: the last good copy, the last try and its problem, the gaps.</summary>
        internal static State Status(string root, string apiBase = null)
        {
            var s = new State { Running = Running };
            var copy = PricingCopy.Load(root, apiBase);
            if (copy != null)
            {
                s.LastGoodUtc = copy.FinishedUtc;
                s.Gaps = (copy.Manifest?["gaps"] as JArray)?.Select(x => (string)x).Where(x => x != null).ToList() ?? new List<string>();
            }
            try
            {
                var p = Path.Combine(root, "last-try.json");
                if (File.Exists(p))
                {
                    var t = Parse(File.ReadAllText(p));
                    s.LastTryUtc = When((string)t["tryUtc"]);
                    if ((bool?)t["ok"] != true) s.LastProblem = (string)t["problem"] ?? "unknown";
                }
            }
            catch { }
            return s;
        }

        static string Day(DateTime utc) => utc.ToLocalTime().ToString("ddd d MMM", CultureInfo.GetCultureInfo("en-GB"));

        /// <summary>The docker's status line (E1), in plain words. Pure apart from the time zone.</summary>
        internal static string Words(State s)
        {
            if (s.Running) return "Copying the prices from DeepCarve now.";
            if (s.LastGoodUtc == null)
                return s.LastProblem != null ? "No copy yet: the last try failed (" + s.LastProblem + "). Sign in to DeepCarve, then press Sync now." : "No copy yet: sign in to DeepCarve.";
            var good = s.LastGoodUtc.Value;
            if (s.LastProblem != null && s.LastTryUtc != null && s.LastTryUtc.Value > good)
                return "Last copy failed (" + s.LastProblem + "). Using the copy from " + good.ToLocalTime().ToString("d MMM", CultureInfo.GetCultureInfo("en-GB")) + ".";
            return "Prices copied from DeepCarve " + Day(good) + " " + good.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + ". Next copy after " + Day(good + Week) + ", at sign-in.";
        }

        // ------------------------------------------------------------------ at sign-in (owner, 2026-12-09: "Sync on sign in")

        static bool _watching;

        /// <summary>Hooks the sign-in once (AddonRuntime.EnsureStarted): at a sign-in, a copy in the background when one is due.</summary>
        internal static void Watch(ConnectionManager connection)
        {
            if (connection == null || _watching) return;
            _watching = true;
            connection.ConnectionChanged += (s, signedIn) =>
            {
                if (!signedIn) return;
                try
                {
                    var root = PricingCopy.DefaultRoot;
                    if (Running || !DueAtSignIn(Status(root), DateTime.UtcNow)) return;
                    Task.Run(async () =>
                    {
                        try { await RunAsync(new LiveClient(), root, CancellationToken.None); }
                        catch (Exception ex) { Log.Write("pricing: price copy at sign-in not made: " + ex.GetType().Name); }
                    });
                }
                catch (Exception ex) { Log.Write("pricing: price copy at sign-in not started: " + ex.GetType().Name); }
            };
        }
    }
}
