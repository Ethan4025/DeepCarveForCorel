using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DeepCarve.Corel.Models;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Connection
{
    /// <summary>
    /// "Changed in DeepCarve" (owner answer 5, 2026-12-07; round 7 batch on): tells the Orders docker when an ORDER was
    /// changed in DeepCarve since this PC last looked at it. No new call and no timer: it uses only the reads that already
    /// happen (the order list at sign-in, docker load and Refresh, in <see cref="SessionBridgeClient"/>; the order's details
    /// when an order is opened or followed, WebBridge getInscription).
    ///
    /// What is compared: each piece's item number, type, size (L x W x H), quantity, granite, finishing (group / finish and
    /// sides) and services (name and quantity; price adjustments left out), and, from the order's details only, the
    /// inscription (a hash of the names, dates, weddings and epitaphs; the text itself is never kept). Totals, notes,
    /// documents, revision and updated_at never raise a notice. The list and the details are kept apart ("l" and "d"), so
    /// a list row that carries less than the details never looks like a change.
    ///
    /// The order's status too (owner answer 4, 2026-12-08; round 8 batch st): "Status: Revise to Confirmed", in the words
    /// the order list shows (<see cref="DeepCarveMapper.SiteStatus"/>). One status per order ("st"), kept with the time of
    /// the read that gave it ("sat"), so an older read never overwrites a newer one and never tells a stale change. A
    /// status this PC itself caused is not told: a move to "Design uploaded" after this PC uploaded a proof to the order
    /// (<see cref="OwnUploadAt"/>, the proofs list on this PC, no call) is saved silently. The first sight of a status
    /// (an order opened before round 8 included) is saved without a notice.
    ///
    /// Kept on this PC only (ToolSettings key "orders.seen", listed in ShopSetupFile.NotSetup so "Save shop setup" never
    /// copies it to another PC): for each order opened or followed in the docker, at most <see cref="MaxOrders"/>, the
    /// oldest dropped. Each entry holds the pieces as short lines (types, sizes, quantities, granite, finishing and service
    /// names; never a name, e-mail or price), the status word and when it was read, hashes (the inscription only as a fingerprint), and the site it was read from:
    /// an entry saved for another site (a beta build on the same PC) counts as not seen and is replaced on open.
    /// The first sight of an order is saved without a notice. Nothing is logged but counts.
    /// Self-test: Connection\OrderWatchSelfTest.cs (canned rows, an in-memory store).
    /// </summary>
    internal static class OrderWatch
    {
        internal const string Key = "orders.seen";
        internal const int MaxOrders = 500;

        /// <summary>On in the CorelDRAW add-on only (set by the Orders docker's WebBridge); DeepCarve Files keeps no notices.</summary>
        internal static volatile bool On;

        // where the entries are kept; the self-test swaps these for an in-memory store
        internal static Func<JObject> Load = () => ToolSettings.Get<JObject>(Key);
        internal static Action<JObject> Save = all =>
        {
            ToolSettings.Put(Key, all);
            if (ToolSettings.LastSaveFailed) Log.Write("orders: changed-in-DeepCarve notes not saved (settings file)");
        };
        internal static Func<DateTime> Now = () => DateTime.UtcNow;
        /// <summary>The DeepCarve site this build talks to; each entry carries it, so two builds on one PC never mix their orders.</summary>
        internal static Func<string> SiteOf = () => DeepCarveSession.SiteName;
        /// <summary>When this PC last uploaded a proof to the order (UTC; null: never). Read from the proofs list on this PC
        /// (Proofs\ProofService), no call; the self-test swaps it.</summary>
        internal static Func<string, DateTime?> OwnUploadAt = id => Proofs.ProofService.LastProofUpload(id, SiteOf());

        /// <summary>The status DeepCarve gives an order once a proof is uploaded to it: a move to it after this PC's own
        /// upload is this PC's doing, so no notice.</summary>
        internal const string OwnUploadStatus = "Design uploaded";

        /// <summary>An own upload this long before the status was last read still counts (round 8 review).</summary>
        internal static readonly TimeSpan OwnUploadMargin = TimeSpan.FromMinutes(2);

        private static readonly object Gate = new object();
        /// <summary>The pieces of each order as the last list read gave them (this session, memory only): { h, sum }.</summary>
        private static Dictionary<string, JObject> _latestList = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Each order's status as the last list read gave it, and when that read started (memory only).</summary>
        private static Dictionary<string, string> _latestStatus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static DateTime _listAt = DateTime.MinValue;
        /// <summary>When a list read last found each order still at the status kept ("st"), this session (memory only, so
        /// Refresh writes nothing). Round 8 review: an own proof upload must be newer than this too, so an old or failed
        /// upload does not hide a later "Design uploaded" made by someone else.</summary>
        private static Dictionary<string, DateTime> _stConfirmedAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ pure: what an order's pieces are

        /// <summary>
        /// The pieces as short lines, by item number: { n, t, s: [L, W, H], q, c, f: [...], v: [...] }. Numbers are rounded to
        /// 2 decimals and read from text too, so "24", 24 and 24.00 are the same; the finishing and service lists are sorted.
        /// </summary>
        internal static JArray Lines(JToken lineItemList)
        {
            var rows = (lineItemList as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
            var lines = new List<JObject>();
            var used = new HashSet<int>();
            for (int i = 0; i < rows.Count; i++)
            {
                var it = rows[i];
                int n = ItemNumber(it["line_item_no"]) ?? 0;
                if (n <= 0 || used.Contains(n)) n = i + 1;
                while (used.Contains(n)) n++;
                used.Add(n);
                lines.Add(new JObject
                {
                    ["n"] = n,
                    ["t"] = Clean(DeepCarveMapper.Str(it["item_type"])) ?? "Piece",
                    ["s"] = new JArray(Num(it["granite_length"]), Num(it["granite_width"]), Num(it["granite_height"])),
                    ["q"] = Num(it["granite_quantity"]) ?? new JValue(1.0),
                    ["c"] = Clean(DeepCarveMapper.Str(it["stone_color_name"])),
                    ["f"] = new JArray(Finishing(it["finishing"]).Cast<object>().ToArray()),
                    ["v"] = new JArray(Services(it["service"]).Cast<object>().ToArray())
                });
            }
            return new JArray(lines.OrderBy(l => (int)l["n"]).Cast<object>().ToArray());
        }

        /// <summary>A hash of <see cref="Lines"/>: equal for the same pieces whatever the key order or number writing.</summary>
        internal static string Items(JToken lineItemList) => Hash(Lines(lineItemList).ToString(Formatting.None));

        /// <summary>
        /// A hash of the order's inscription (family name, each person's names, dates and placement, the wedding dates, the
        /// epitaphs and their placement, the date format), from the order's details. The text itself is never kept.
        /// </summary>
        internal static string Ins(string orderId, JObject detail)
        {
            var plan = OrderInscription.FromOrder(orderId, detail);
            var sb = new StringBuilder();
            void Add(string s) { sb.Append(s ?? "").Append('\u0001'); }
            Add(plan.FamilyName); Add(plan.DateFormat);
            foreach (var p in plan.People) { Add(p.First); Add(p.Last); Add(p.Date1); Add(p.Date2); Add(p.Placement); sb.Append('\u0002'); }
            foreach (var w in plan.Weddings) Add(w);
            sb.Append('\u0002');
            for (int i = 0; i < plan.Epitaphs.Count; i++) { Add(plan.Epitaphs[i]); Add(i < plan.EpitaphPlacements.Count ? plan.EpitaphPlacements[i] : null); }
            return Hash(sb.ToString());
        }

        /// <summary>
        /// Plain words for what changed between two <see cref="Lines"/> lists, matched by item number:
        /// "Item 1 Bevel: size 24 x 10 x 12 → 30 x 10 x 12", "Item 2 Base: granite Georgia Grey → Jet Black",
        /// "Item 1 Bevel: Starburst added", "Item 3 Base added", "Item 2 removed".
        /// </summary>
        internal static List<string> Words(JArray before, JArray after)
        {
            var words = new List<string>();
            var old = (before ?? new JArray()).OfType<JObject>().GroupBy(l => (int?)l["n"] ?? 0).ToDictionary(g => g.Key, g => g.First());
            var now = (after ?? new JArray()).OfType<JObject>().GroupBy(l => (int?)l["n"] ?? 0).ToDictionary(g => g.Key, g => g.First());
            foreach (var n in old.Keys.Union(now.Keys).OrderBy(k => k))
            {
                old.TryGetValue(n, out var a);
                now.TryGetValue(n, out var b);
                if (a == null) { words.Add("Item " + n + " " + ((string)b["t"] ?? "Piece") + " added"); continue; }
                if (b == null) { words.Add("Item " + n + " removed"); continue; }
                string ta = (string)a["t"] ?? "Piece", tb = (string)b["t"] ?? "Piece";
                var pre = "Item " + n + " " + tb + ": ";
                if (!string.Equals(ta, tb, StringComparison.Ordinal)) words.Add(pre + "type " + ta + " → " + tb);
                string sa = Size(a["s"]), sbz = Size(b["s"]);
                if (sa != sbz) words.Add(pre + "size " + sa + " → " + sbz);
                string qa = Fmt(a["q"]), qb = Fmt(b["q"]);
                if (qa != qb) words.Add(pre + "quantity " + qa + " → " + qb);
                string ca = (string)a["c"], cb = (string)b["c"];
                if (!string.Equals(ca, cb, StringComparison.Ordinal)) words.Add(pre + "granite " + (ca ?? "none") + " → " + (cb ?? "none"));
                var fa = Strings(a["f"]); var fb = Strings(b["f"]);
                foreach (var f in fb.Where(x => !fa.Contains(x))) words.Add(pre + "finishing " + f + " added");
                foreach (var f in fa.Where(x => !fb.Contains(x))) words.Add(pre + "finishing " + f + " removed");
                var va = ServiceMap(a["v"]); var vb = ServiceMap(b["v"]);
                foreach (var kv in vb)
                {
                    if (!va.TryGetValue(kv.Key, out var qOld)) words.Add(pre + kv.Value.Name + " added" + Qty(kv.Value.Name, kv.Value.Qty, true));
                    else if (qOld.Qty != kv.Value.Qty) words.Add(pre + kv.Value.Name + " " + Qty(kv.Value.Name, qOld.Qty, false) + " → " + Qty(kv.Value.Name, kv.Value.Qty, false));
                }
                foreach (var kv in va.Where(kv => !vb.ContainsKey(kv.Key))) words.Add(pre + kv.Value.Name + " removed");
            }
            return words;
        }

        internal const string InscriptionWords = "The inscription was changed (names, dates or epitaph).";
        internal const string SomethingWords = "The order's pieces were changed.";

        /// <summary>"Status: Revise to Confirmed" (the words the order list shows).</summary>
        internal static string StatusWords(string before, string now) => "Status: " + before + " to " + now;

        /// <summary>
        /// An order's status in the words the order list shows (Revise, Design uploaded, Confirmed, ...); null when DeepCarve
        /// gives none. A list row has "status" (the same word as the details' "order_status"); the details are read
        /// order_status first. Only text counts.
        /// </summary>
        internal static string StatusOf(JObject row, bool detail)
        {
            if (row == null) return null;
            string Text(JToken t) => t != null && t.Type == JTokenType.String ? Clean((string)t) : null;
            var raw = detail ? Text(row["order_status"]) ?? Text(row["status"]) : Text(row["status"]) ?? Text(row["order_status"]);
            return raw == null ? null : DeepCarveMapper.SiteStatus(raw);
        }

        // ------------------------------------------------------------------ the reads that already happen

        /// <summary>
        /// After a read of the order list (SessionBridgeClient): sets <see cref="OrderSummary.ChangedInDeepCarve"/> on each
        /// order this PC has looked at whose pieces differ from what it last saw. An order looked at before any list was
        /// read gets its list state saved here, without a notice. Never throws.
        /// </summary>
        /// <param name="readStarted">When the list read started (UTC; null: now). A status saved from a later read (the
        /// order's details opened while the list was being read) is newer than this list and is neither compared nor replaced.</param>
        internal static void CompareList(IEnumerable<JObject> rows, IEnumerable<OrderSummary> list, DateTime? readStarted = null)
        {
            if (!On || rows == null || list == null) return;
            try
            {
                var listAt = readStarted ?? Now();
                var byNumber = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in rows)
                {
                    var no = Clean(DeepCarveMapper.Str(r?["order_number"]));
                    if (no != null && !byNumber.ContainsKey(no)) byNumber[no] = r;
                }
                var latest = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
                var latestSt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                int changed = 0;
                lock (Gate)
                {
                    var all = Load();
                    bool dirty = false;
                    foreach (var o in list)
                    {
                        if (o?.OrderId == null || !byNumber.TryGetValue(o.OrderId, out var row)) continue;
                        var lines = Lines(row["lineItemList"]);
                        var state = new JObject { ["h"] = Hash(lines.ToString(Formatting.None)), ["sum"] = lines };
                        latest[o.OrderId] = state;
                        var st = StatusOf(row, false);
                        if (st != null) latestSt[o.OrderId] = st;
                        o.ChangedInDeepCarve = null;
                        var entry = Mine(all?[o.OrderId]);
                        if (entry == null) continue;                    // never opened here, or opened for another site
                        var found = new List<string>();
                        // the status (round 8): told on the row until the order is opened; its first sight and a move this
                        // PC's own proof upload caused are saved silently
                        var sw = StatusSeen(o.OrderId, entry, st, listAt, true, ref dirty);
                        if (sw != null) found.Add(sw);
                        var seen = entry["l"] as JObject;
                        if (seen == null)
                        {
                            // the list read before a change the order's details already showed (round 7 review): still that
                            // list, so nothing is said and nothing saved; a newer list is saved silently (first list sight)
                            if (!((string)entry["lwait"] != null && (string)entry["lwait"] == (string)state["h"]))
                            {
                                entry["l"] = state.DeepClone(); entry.Remove("lwait"); dirty = true;
                            }
                        }
                        else if ((string)seen["h"] != (string)state["h"])
                        {
                            var words = Words(seen["sum"] as JArray, lines);
                            found.AddRange(words.Count > 0 ? words : new List<string> { SomethingWords });
                        }
                        if (found.Count == 0) continue;
                        o.ChangedInDeepCarve = found;
                        changed++;
                    }
                    _latestList = latest;
                    _latestStatus = latestSt;
                    _listAt = listAt;
                    if (dirty) Save(all);
                }
                if (changed > 0) Log.Write("orders: " + changed + " changed in DeepCarve since this PC last looked");
            }
            catch (Exception ex) { Log.Write("orders: changed-in-DeepCarve check skipped: " + ex.GetType().Name); }
        }

        /// <summary>
        /// When an order is opened or followed (its details were read for the inscription): the words for what changed
        /// since this PC last looked (pieces from the details and from the list, and the inscription), then the order as it
        /// is now is saved as seen. The first sight saves without words. Never throws; an empty list when nothing changed.
        /// </summary>
        internal static List<string> CompareDetail(string orderId, JObject data)
        {
            var words = new List<string>();
            var id = Clean(orderId);
            if (!On || id == null || data == null) return words;
            try
            {
                var lines = Lines(data["lineItemList"]);
                var d = new JObject
                {
                    ["h"] = Hash(lines.ToString(Formatting.None)), ["sum"] = lines, ["ins"] = Ins(id, data),
                    ["rev"] = Clean(DeepCarveMapper.Str(data["revision"])), ["upd"] = Clean(DeepCarveMapper.Str(data["updated_at"]))
                };
                var stNow = StatusOf(data, true);
                lock (Gate)
                {
                    var all = Load() ?? new JObject();
                    var entry = Mine(all[id]);                         // another site's entry is replaced (first sight)
                    _latestList.TryGetValue(id, out var listNow);
                    if (entry != null)
                    {
                        // the status first (round 8); the details are read now, so they are the newest word on it (saved below)
                        bool unused = false;
                        var sw = StatusSeen(id, entry, stNow, DateTime.MaxValue, false, ref unused);
                        if (sw != null) words.Add(sw);
                        var seenD = entry["d"] as JObject;
                        if (seenD != null)
                        {
                            if ((string)seenD["h"] != (string)d["h"])
                            {
                                var w = Words(seenD["sum"] as JArray, lines);
                                words.AddRange(w.Count > 0 ? w : new List<string> { SomethingWords });
                            }
                            if ((string)seenD["ins"] != (string)d["ins"]) words.Add(InscriptionWords);
                        }
                        var seenL = entry["l"] as JObject;
                        if (seenL != null && listNow != null && (string)seenL["h"] != (string)listNow["h"])
                            foreach (var w in Words(seenL["sum"] as JArray, listNow["sum"] as JArray))
                                if (!words.Contains(w)) words.Add(w);
                    }
                    else entry = new JObject();
                    // round 7 review: the last list may have been read before a change these details show. Saved as seen,
                    // the next list read would show the same change again. So when the details moved (or this is the first
                    // sight), the list disagrees with them and the list itself has not moved since it was seen, that list
                    // is kept only as "lwait": the same list again says nothing, a newer one is saved silently (CompareList)
                    if (listNow != null)
                    {
                        var lh = (string)listNow["h"];
                        var wait = (string)entry["lwait"];
                        var seenD0 = entry["d"] as JObject;
                        var seenL0 = entry["l"] as JObject;
                        bool detailMoved = seenD0 == null || (string)seenD0["h"] != (string)d["h"];
                        bool listStill = seenL0 != null ? (string)seenL0["h"] == lh : wait == null || wait == lh;
                        if ((wait != null && wait == lh) || (detailMoved && listStill && lh != (string)d["h"]))
                        {
                            entry.Remove("l");
                            entry["lwait"] = lh;
                        }
                        else
                        {
                            entry["l"] = listNow.DeepClone();
                            entry.Remove("lwait");
                        }
                    }
                    entry["site"] = SiteOf();
                    entry["d"] = d;
                    if (stNow != null) { entry["st"] = stNow; entry["sat"] = Now().ToString("o", CultureInfo.InvariantCulture); }
                    entry["at"] = Now().ToString("o", CultureInfo.InvariantCulture);
                    all[id] = entry;
                    Cap(all);
                    Save(all);
                }
                if (words.Count > 0) Log.Write("orders: an opened order was changed in DeepCarve (" + words.Count + " changes)");
            }
            catch (Exception ex) { Log.Write("orders: changed-in-DeepCarve check skipped: " + ex.GetType().Name); }
            return words;
        }

        /// <summary>
        /// The order was opened (page action orderSeen): its pieces as the last list read gave them are saved as seen, so
        /// its row loses the notice. An order never seen before is saved too (first sight). Never throws.
        /// </summary>
        internal static void Acknowledge(string orderId)
        {
            var id = Clean(orderId);
            if (!On || id == null) return;
            try
            {
                lock (Gate)
                {
                    if (!_latestList.TryGetValue(id, out var listNow)) return;
                    var all = Load() ?? new JObject();
                    var entry = Mine(all[id]);
                    var seenL = entry?["l"] as JObject;
                    // the list's status, when this list is newer than the status kept (round 8: the order's details read
                    // after this list are newer, and stay)
                    _latestStatus.TryGetValue(id, out var stList);
                    var sat = At(entry?["sat"]);
                    bool stNew = stList != null && !string.Equals((string)entry?["st"], stList, StringComparison.OrdinalIgnoreCase)
                                 && (sat == null || _listAt > sat.Value);
                    // the list read before a change the order's details already showed (CompareDetail): its pieces are not
                    // saved as seen; its status still is (round 8 review: else the row tells the same status again when the
                    // order's details could not be read on open)
                    if (seenL == null && (string)entry?["lwait"] != null && (string)entry["lwait"] == (string)listNow["h"])
                    {
                        if (!stNew) return;
                        entry["st"] = stList; entry["sat"] = _listAt.ToString("o", CultureInfo.InvariantCulture);
                        Save(all);
                        return;
                    }
                    var at = At(entry?["at"]);
                    // nothing new and looked at today: no write
                    if (!stNew && seenL != null && (string)seenL["h"] == (string)listNow["h"] && at != null && Now() - at.Value < TimeSpan.FromDays(1)) return;
                    if (entry == null) all[id] = entry = new JObject();
                    entry["site"] = SiteOf();
                    entry["l"] = listNow.DeepClone();
                    entry.Remove("lwait");
                    if (stNew) { entry["st"] = stList; entry["sat"] = _listAt.ToString("o", CultureInfo.InvariantCulture); }
                    entry["at"] = Now().ToString("o", CultureInfo.InvariantCulture);
                    Cap(all);
                    Save(all);
                }
            }
            catch (Exception ex) { Log.Write("orders: changed-in-DeepCarve note not saved: " + ex.GetType().Name); }
        }

        /// <summary>The self-test starts with no list read.</summary>
        internal static void ForgetList()
        {
            lock (Gate)
            {
                _latestList = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
                _latestStatus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                _stConfirmedAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                _listAt = DateTime.MinValue;
            }
        }

        /// <summary>
        /// The status part of a compare (round 8, owner answer 4): "Status: A to B" when the order's status moved since this
        /// PC last saw it, else null. Saved silently on the entry (with <paramref name="save"/>; <paramref name="dirty"/> set):
        /// the first sight of a status, and a move to <see cref="OwnUploadStatus"/> after this PC's own proof upload. A read
        /// not newer than the status kept ("sat") says nothing and saves nothing. The details are read now (readAt =
        /// MaxValue, always newer) and pass save = false: they save the status every time.
        /// </summary>
        private static string StatusSeen(string id, JObject entry, string now, DateTime readAt, bool save, ref bool dirty)
        {
            if (now == null || entry == null) return null;
            var before = (string)entry["st"];
            var sat = At(entry["sat"]);
            if (before != null && sat != null && readAt <= sat.Value) return null;     // a newer read already gave the status
            bool quiet = before == null;                                                // first sight
            if (!quiet && string.Equals(before, now, StringComparison.OrdinalIgnoreCase))
            {
                // still the status kept: remembered (memory only) as confirmed at this read; the details' read (MaxValue) is not a list time
                if (readAt != DateTime.MaxValue && (!_stConfirmedAt.TryGetValue(id, out var was) || readAt > was)) _stConfirmedAt[id] = readAt;
                return null;
            }
            if (!quiet && string.Equals(now, OwnUploadStatus, StringComparison.OrdinalIgnoreCase))
            {
                DateTime? up = null;
                try { up = OwnUploadAt(id); } catch { /* not read: told */ }
                // the last time the old status was known to hold: the saved time, or a later list read that still showed it
                var since = sat;
                if (_stConfirmedAt.TryGetValue(id, out var confirmed) && (since == null || confirmed > since.Value)) since = confirmed;
                // with a margin: upload times on the proofs list are whole seconds, written once the upload has finished
                if (up != null && (since == null || up.Value + OwnUploadMargin > since.Value))
                {
                    quiet = true;
                    Log.Write("orders: a status change after this PC's own proof upload is not told");
                }
            }
            if (quiet)
            {
                if (save) { entry["st"] = now; entry["sat"] = readAt.ToString("o", CultureInfo.InvariantCulture); dirty = true; }
                return null;
            }
            return StatusWords(before, now);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>The entry when it was saved for this build's site (one with no site is taken as this site's); null otherwise.</summary>
        private static JObject Mine(JToken t)
        {
            if (!(t is JObject e)) return null;
            var site = (string)e["site"];
            return site == null || string.Equals(site, SiteOf(), StringComparison.OrdinalIgnoreCase) ? e : null;
        }

        /// <summary>At most <see cref="MaxOrders"/> orders: the ones looked at longest ago are dropped.</summary>
        private static void Cap(JObject all)
        {
            int extra = all.Count - MaxOrders;
            if (extra <= 0) return;
            var oldest = all.Properties()
                .OrderBy(p => At((p.Value as JObject)?["at"]) ?? DateTime.MinValue)
                .Take(extra).Select(p => p.Name).ToList();
            foreach (var k in oldest) all.Remove(k);
        }

        /// <summary>When an entry was last looked at (UTC), as saved ("o" text, or a date the settings file read as one); null when unreadable.</summary>
        private static DateTime? At(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return null;
            if (t.Type == JTokenType.Date) return ((DateTime)t).ToUniversalTime();
            return DateTime.TryParse((string)t, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)
                ? d : (DateTime?)null;
        }

        private static List<string> Finishing(JToken t)
        {
            var list = new List<string>();
            if (t == null || t.Type == JTokenType.Null) return list;
            foreach (var e in t is JArray a ? (IEnumerable<JToken>)a : new[] { t })
            {
                string s = null;
                if (e is JObject o && (Clean(DeepCarveMapper.Str(o["group_name"])) != null || Clean(DeepCarveMapper.Str(o["type_name"])) != null))
                {
                    var g = Clean(DeepCarveMapper.Str(o["group_name"]));
                    var ty = Clean(DeepCarveMapper.Str(o["type_name"]));
                    s = g == null ? ty : ty == null ? g : g + " / " + ty;
                    var sides = new[] { "front", "back", "top", "bottom", "left", "right" }.Where(k => Truthy(o[k])).ToList();
                    if (sides.Count > 0) s += " (" + string.Join(", ", sides) + ")";
                }
                else s = DeepCarveMapper.Names(e).FirstOrDefault();
                if (s != null) list.Add(s);
            }
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        private static List<string> Services(JToken t)
        {
            var list = new List<string>();
            if (t == null || t.Type == JTokenType.Null) return list;
            foreach (var e in t is JArray a ? (IEnumerable<JToken>)a : new[] { t })
            {
                string name;
                double qty = 1;
                if (e is JObject o)
                {
                    if (Truthy(o["is_price_adjustment"])) continue;
                    name = new[] { "service_type_name", "group_name", "service_group_name" }
                               .Select(k => Clean(DeepCarveMapper.Str(o[k]))).FirstOrDefault(x => x != null)
                           ?? DeepCarveMapper.Names(o).FirstOrDefault();
                    var q = DeepCarveMapper.Number(o["quantity"]);
                    if (q != null) qty = Math.Round(q.Value, 2, MidpointRounding.AwayFromZero);
                }
                else name = DeepCarveMapper.Names(e).FirstOrDefault();
                if (name != null) list.Add(name + " x " + qty.ToString("0.##", CultureInfo.InvariantCulture));
            }
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        private struct Svc { public string Name; public string Qty; }

        /// <summary>"Starburst x 1" lines by name (lower case); the same name twice is numbered.</summary>
        private static Dictionary<string, Svc> ServiceMap(JToken t)
        {
            var map = new Dictionary<string, Svc>(StringComparer.Ordinal);
            foreach (var s in Strings(t))
            {
                int at = s.LastIndexOf(" x ", StringComparison.Ordinal);
                var name = at > 0 ? s.Substring(0, at) : s;
                var qty = at > 0 ? s.Substring(at + 3) : "1";
                var key = name.ToLowerInvariant();
                int k = 2;
                while (map.ContainsKey(key)) key = name.ToLowerInvariant() + "#" + k++;
                map[key] = new Svc { Name = name, Qty = qty };
            }
            return map;
        }

        /// <summary>" (x 2)" for a service in a number other than 1, nothing for 1. Round 8: Starburst is one flat price per
        /// piece (quantity 1), so it is worded like any other service (no square feet).</summary>
        private static string Qty(string name, string qty, bool brackets)
        {
            var text = "x " + qty;
            if (!brackets) return text;
            return qty == "1" ? "" : " (" + text + ")";
        }

        private static List<string> Strings(JToken t) => (t as JArray)?.Select(x => (string)x).Where(x => x != null).ToList() ?? new List<string>();

        private static string Size(JToken s)
        {
            var parts = (s as JArray)?.Select(Fmt).ToList() ?? new List<string>();
            while (parts.Count < 3) parts.Add("?");
            return string.Join(" x ", parts);
        }

        private static string Fmt(JToken t)
            => t == null || t.Type == JTokenType.Null ? "?" : ((double)t).ToString("0.##", CultureInfo.InvariantCulture);

        private static JValue Num(JToken t)
        {
            var d = DeepCarveMapper.Number(t);
            return d == null ? null : new JValue(Math.Round(d.Value, 2, MidpointRounding.AwayFromZero));
        }

        private static bool Truthy(JToken t)
        {
            if (t == null) return false;
            switch (t.Type)
            {
                case JTokenType.Boolean: return (bool)t;
                case JTokenType.Integer: return (long)t != 0;
                case JTokenType.Float: return (double)t != 0;
                case JTokenType.String:
                    var s = ((string)t ?? "").Trim();
                    return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
                default: return false;
            }
        }

        private static int? ItemNumber(JToken t)
        {
            if (t == null) return null;
            var whole = DeepCarveMapper.Int(t);
            if (whole != null && (t.Type == JTokenType.Integer || Regex.IsMatch(DeepCarveMapper.Str(t) ?? "", @"^\s*\d+\s*$"))) return whole;
            var m = Regex.Match(DeepCarveMapper.Str(t) ?? "", @"(\d+)\D*$");
            return m.Success && int.TryParse(m.Groups[1].Value, out var n) ? n : (int?)null;
        }

        private static string Clean(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private static string Hash(string text)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""));
                var sb = new StringBuilder(bytes.Length * 2);
                foreach (var b in bytes) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }
}
