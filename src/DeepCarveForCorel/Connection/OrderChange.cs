using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Connection
{
    /// <summary>
    /// Order change request (owner answer 5, 2026-12-07; round 7 batch cr; docs\QuoteIntegration-2026-12-07.md section 15):
    /// when the design of a stone that belongs to an ORDER changes in the add-on (Shape Builder Request Change on an order's
    /// stone; a new proof uploaded for an order already in Confirmed or later), the user is offered a change request. It is
    /// always one window the user confirms: never automatic, never from a CorelDRAW event.
    ///
    /// The request is the one DeepCarve's own order list > Actions > Change Request sends:
    /// POST {api host}/api/order-requests with exactly 11 keys, { order_id, order_number, type: "Change", reason, family_name,
    /// customer_email, fk_org_id, payload, diffs: [ { label, old, new } ], snapshot_x1, snapshot_x2 }.
    ///
    /// Round 9, batch cr2 (2026-12-08): the body is built to match the beta capture (QuoteIntegration section 17): payload is the
    /// order's PUT body made from the order details as read (<see cref="Payload"/>), snapshot_x1 / snapshot_x2 have the capture's
    /// shape (<see cref="Snapshot"/>), prices stay the order's own and the diffs say "Price to be set by DeepCarve"
    /// (<see cref="PriceDiffs"/>). Orders that left production are refused before any window (<see cref="LeftProduction"/>); a 409
    /// shows DeepCarve's own words. Copy Change Request also opens the order's Change Request page in the default browser (owner
    /// answer 7). The add-on never approves or denies a request (PATCH /api/order-requests/{id}/status is never called).
    ///
    /// Sending STAYS SWITCHED OFF by default: the POST is made only when the per-PC setting "Send change requests to DeepCarve"
    /// (<see cref="SettingKey"/>, Settings, Admin accounts only) is on. While off, the window says so and Copy puts the reason and
    /// the changes on the clipboard and opens DeepCarve's own Change Request page; nothing is sent. docs\Later.md ("Order change request").
    ///
    /// What is held: between the window opening and Send, only the pieces as the add-on knows them, the order's revision and
    /// last-changed time, and the changes list (no name, e-mail or price). The order itself (snapshot_x1, which carries the
    /// family name and the customer e-mail) is read again just before sending, used for the one POST and dropped. This PC keeps
    /// (ToolSettings, this PC only, never in a shop setup file): "orders.requests" (per order: request id, ORR number, a
    /// fingerprint of the changes, when, status) and "shapebuilder.orderLines" (which order item a stone's piece is).
    /// Nothing is logged but counts and the ORR number. Self-test: Connection\OrderChangeSelfTest.cs (canned JSON, no call).
    /// </summary>
    internal static class OrderChange
    {
        /// <summary>"Send change requests to DeepCarve": on this PC only, off unless an Admin account turns it on.</summary>
        internal const string SettingKey = "orders.change-requests";
        internal const string RequestsKey = "orders.requests";
        internal const string LinesKey = "shapebuilder.orderLines";
        internal const string RequestsPath = "/api/order-requests";
        internal const int MaxReason = 1000, MaxSummary = 300;

        // ------------------------------------------------------------------ words

        internal const string OffWords = "Change requests are not switched on yet. Copy Change Request copies the reason and opens this order's Change Request page in DeepCarve.";
        internal const string CopiedWords = "Copied. DeepCarve's Change Request page is opening: paste the reason there, make the same changes, then press Submit Change Request.";
        internal const string CopiedNotOpenedWords = "Copied. DeepCarve's Change Request page could not be opened: in DeepCarve, open the order list > Actions > Change Request, paste the reason there, make the same changes, then press Submit Change Request.";
        internal const string NotCopiedWords = "The reason and the changes could not be copied. Copy the reason from this window, paste it into DeepCarve's Change Request page, and make the same changes there.";
        internal const string NotCopiedNotOpenedWords = "The reason could not be copied and DeepCarve's Change Request page could not be opened. Copy the reason from this window; in DeepCarve, open the order list > Actions > Change Request, paste it there and make the same changes.";
        /// <summary>A 409 with no words of DeepCarve's own (round 9 review: not every conflict is an order that left production).</summary>
        internal const string Refused409Words = "DeepCarve refused the change request (409).";
        internal const string LeftWords = "This order has left production, so DeepCarve won't take a change request.";
        internal const string PriceWords = "Price to be set by DeepCarve";
        internal const string SignedOutWords = "Sign in to DeepCarve first (Settings > DeepCarve account) to ask for an order change.";
        internal const string SampleWords = "Sample orders cannot take change requests.";
        internal const string BusyWords = "A change request is being sent already.";
        internal const string NoReasonWords = "Say why the order changes.";
        internal const string ReasonTooLong = "Keep the reason to 1,000 characters or fewer.";
        internal const string OutOfDateWords = "This change request window is out of date. Close it and ask again. Nothing was sent.";
        internal const string MayHaveWords = "DeepCarve may have the change request, but its answer could not be read. Check the order's change requests in DeepCarve before sending again.";
        internal const string UnreachableWords = "DeepCarve could not be reached. Check the internet connection, then try again. Nothing was sent.";
        internal const string ChooseEachWords = "Choose a different order item for each piece.";
        internal static string NoDiffWords(string order) => "This stone matches order " + order + " in DeepCarve, so there is no change to ask for.";
        internal static string NotOnOrderWords(string order) => "This stone is not on order " + order + ". Ask for an addition on the DeepCarve site.";
        internal static string NotFoundWords(string order) => "DeepCarve could not find order " + order + ". Nothing was sent.";
        internal static string GetFailedWords(string order, int status) => "DeepCarve did not give order " + order + " (answer " + status + "). Nothing was sent.";
        internal static string ChangedWhileOpenWords(string order) => "Order " + order + " was changed in DeepCarve while this was open. Look at what changed, then send again. Nothing was sent.";
        internal static string SameSentWords(string number) => "This same change was already sent (" + (number ?? "its number was not read") + "). Nothing was sent again.";
        internal static string WaitingWords(string order, string number) => "Order " + order + " already has change request " + (number ?? "(number not read)") + " waiting. Send another one?";
        internal static string DoneWords(string number, string order) => "Change request " + number + " sent for order " + order + ". DeepCarve will review it.";
        internal static string Title(string order) => "Ask DeepCarve to change order " + order;
        internal const string Intro = "This design is different from the order in DeepCarve. Nothing on the order changes until DeepCarve accepts the request.";

        /// <summary>The order statuses a new proof may offer a change request for (Revise and Design uploaded are the normal proofing
        /// loop; Ready to Ship, Ready to Deliver and Delivered left production: round 9, the beta capture's 409).</summary>
        internal static readonly string[] OfferStatuses = { "Confirmed", "Production" };

        /// <summary>The statuses after production (DeepCarve answered 409 for Ready to Deliver on beta; Ready to Ship and Delivered
        /// are refused the same way here without trying).</summary>
        internal static readonly string[] LeftStatuses = { "Ready to Ship", "Ready to Deliver", "Delivered" };

        /// <summary>Whether the order left production: Ready to Ship, Ready to Deliver, Delivered, or a status word after them
        /// (one that speaks of shipping, delivery, installing, completing or closing). Revise, Design uploaded, Confirmed and
        /// Production are not; an empty status is not (DeepCarve decides, and its 409 words are shown).</summary>
        internal static bool LeftProduction(string status)
        {
            var s = DeepCarveMapper.SiteStatus(status);
            if (s == null) return false;
            if (LeftStatuses.Contains(s, StringComparer.OrdinalIgnoreCase)) return true;
            if (new[] { "Revise", "Design uploaded", "Confirmed", "Production" }.Contains(s, StringComparer.OrdinalIgnoreCase)) return false;
            return Regex.IsMatch(s, @"ship|deliver|install|complet|closed", RegexOptions.IgnoreCase);
        }

        // ------------------------------------------------------------------ hooks (the self-test swaps these)

        internal static Func<bool> SendOn = () => ToolSettings.Switch(SettingKey, false);
        internal static Func<string, JObject> Load = key => ToolSettings.Get<JObject>(key);
        internal static Action<string, JObject> Save = (key, all) =>
        {
            ToolSettings.Put(key, all);
            if (ToolSettings.LastSaveFailed) Log.Write("orders: change request note not saved (settings file)");
        };
        internal static Func<DateTime> Now = () => DateTime.UtcNow;
        internal static Func<string> SiteOf = () => DeepCarveSession.SiteName;
        internal static Action<string> Write = text => Log.Write(text);
        /// <summary>GET the order's details: (status, body). Throws NotSignedInException, HttpRequestException or TaskCanceledException.</summary>
        internal static Func<string, Task<ApiResult>> GetOrder = DefaultGet;
        /// <summary>POST the request body: (status, body). Only reached when <see cref="SendOn"/> is true.</summary>
        internal static Func<string, Task<ApiResult>> Post = DefaultPost;
        /// <summary>Puts text on the Windows clipboard; false when it could not.</summary>
        internal static Func<string, bool> Copy = DefaultCopy;
        /// <summary>Opens a web page in the default browser; false when it could not (owner answer 7).</summary>
        internal static Func<string, bool> Open = DefaultOpen;
        /// <summary>The DeepCarve web host the Change Request page is on: the session's site (production in the shipped add-on).</summary>
        internal static Func<string> WebOf = () => DeepCarveSession.WebBase;

        // ------------------------------------------------------------------ the pieces as the add-on knows them

        /// <summary>One piece of the stone as it is in the drawing (no name, e-mail or price).</summary>
        internal sealed class PieceNow
        {
            public string Part;          // the Shape Builder part id ("main", "base")
            public string Name;          // "Bevel", "Base"
            public string ItemType;      // DeepCarve's item type name
            public double L, W, H;
            public string Granite;
            /// <summary>Whether Starburst shows on the piece's face pages (round 8: presence only, one flat price per piece);
            /// null = not looked at (no Starburst diff).</summary>
            public bool? Starburst;
        }

        /// <summary>One line of the order the user may pick for a piece.</summary>
        internal sealed class Choice { public string Id; public string Words; }

        /// <summary>The piece's order item to ask the user for: every line of that item type.</summary>
        internal sealed class Ask { public string Part; public string Name; public List<Choice> Lines = new List<Choice>(); }

        // ------------------------------------------------------------------ pure: reading the order

        /// <summary>The order's data from a GET /v1/order/{n} answer ({ data: {...} }, or the order itself).</summary>
        internal static JObject DataOf(JToken answer)
        {
            if (answer?["data"] is JObject d) return d;
            return answer is JObject o && o["lineItemList"] != null ? o : null;
        }

        internal static List<JObject> Rows(JObject data) => (data?["lineItemList"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();

        internal static string LineId(JObject row) => Clean(DeepCarveMapper.Str(row?["order_line_item_id"]));

        private static int LineNo(JObject row, int index) => DeepCarveMapper.Int(row?["line_item_no"]) is int n && n > 0 ? n : index + 1;

        private static string TypeOf(JObject row) => Clean(DeepCarveMapper.Str(row?["item_type"])) ?? "Piece";

        /// <summary>"24 x 10 x 12": 2 decimals at most, trailing zeros dropped; "?" for a missing size.</summary>
        internal static string Size(double? l, double? w, double? h) => N(l) + " x " + N(w) + " x " + N(h);

        private static string RowSize(JObject row)
            => Size(DeepCarveMapper.Number(row["granite_length"]), DeepCarveMapper.Number(row["granite_width"]), DeepCarveMapper.Number(row["granite_height"]));

        /// <summary>"Item 1 Bevel 24 x 10 x 12 Georgia Grey": a line as the picker shows it.</summary>
        internal static string LineWords(JObject row, int index)
            => ("Item " + LineNo(row, index) + " " + TypeOf(row) + " " + RowSize(row) + " " + (Clean(DeepCarveMapper.Str(row["stone_color_name"])) ?? "")).Trim();

        /// <summary>Whether the line has a Starburst (a service row named Starburst with a quantity above 0; round 8: one flat
        /// price per piece, so only whether it is there counts, not its quantity).</summary>
        internal static bool StarburstOf(JObject row)
        {
            foreach (var s in (row?["service"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
            {
                if (Truthy(s["is_price_adjustment"])) continue;
                var name = new[] { "service_type_name", "group_name", "service_group_name", "name" }
                    .Select(k => Clean(DeepCarveMapper.Str(s[k]))).FirstOrDefault(x => x != null);
                if (name == null || name.IndexOf("starburst", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if ((DeepCarveMapper.Number(s["quantity"]) ?? 1) > 0) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ pure: which order item each piece is

        /// <summary>
        /// The order line of each piece (its order_line_item_id), in the pieces' order: the one the user chose in the window,
        /// else the one remembered for that piece on this PC (when still on the order), else the only line of the piece's item
        /// type not taken by another piece. A piece with several possible lines gets null and an <see cref="Ask"/>; a piece
        /// whose item type is not on the order at all (or has no line left) gives <paramref name="refusal"/>.
        /// </summary>
        internal static List<string> Match(JObject data, IList<PieceNow> pieces, IDictionary<string, string> chosen, IDictionary<string, string> remembered,
                                           out List<Ask> asks, out string refusal)
        {
            asks = new List<Ask>();
            refusal = null;
            var order = Clean(DeepCarveMapper.Str(data?["order_number"])) ?? "";
            var rows = Rows(data);
            var ids = rows.Select(LineId).ToList();
            var result = new List<string>();
            var taken = new HashSet<string>(StringComparer.Ordinal);
            // first the lines given (chosen, then remembered), so the only-line rule never takes one of them
            foreach (var p in pieces)
            {
                string id = null;
                if (chosen != null && chosen.TryGetValue(p.Part ?? "", out var c) && ids.Contains(c)) id = c;
                else if (remembered != null && remembered.TryGetValue(p.Part ?? "", out var r) && ids.Contains(r)) id = r;
                if (id != null && !taken.Add(id))
                {
                    if (chosen != null && chosen.ContainsKey(p.Part ?? "")) { refusal = ChooseEachWords; return result; }
                    id = null;                                  // a remembered line another piece has: ask
                }
                result.Add(id);
            }
            for (int i = 0; i < pieces.Count; i++)
            {
                if (result[i] != null) continue;
                var p = pieces[i];
                var same = rows.Select((row, k) => (row, k)).Where(x => LineId(x.row) != null && SameWords(TypeOf(x.row), p.ItemType)).ToList();
                var free = same.Where(x => !taken.Contains(LineId(x.row))).ToList();
                if (free.Count == 0) { refusal = NotOnOrderWords(order); return result; }
                // the only line of that item type left: it is this piece's
                if (free.Count == 1) { result[i] = LineId(free[0].row); taken.Add(result[i]); continue; }
                asks.Add(new Ask { Part = p.Part, Name = p.Name, Lines = same.Select(x => new Choice { Id = LineId(x.row), Words = LineWords(x.row, x.k) }).ToList() });
            }
            return result;
        }

        // ------------------------------------------------------------------ pure: what changed

        /// <summary>
        /// { label, old, new } for each change, in piece order: size, then granite, then Starburst (when looked at; Yes or None). Finishing is
        /// not compared (the add-on's finishing match is not proven on orders). "24", 24 and 24.00 are the same.
        /// </summary>
        internal static JArray Diffs(JObject data, IList<PieceNow> pieces, IList<string> lineIds)
        {
            var diffs = new JArray();
            var rows = Rows(data);
            for (int i = 0; i < pieces.Count && i < (lineIds?.Count ?? 0); i++)
            {
                var id = lineIds[i];
                int k = rows.FindIndex(r => LineId(r) == id);
                if (id == null || k < 0) continue;
                var row = rows[k];
                var p = pieces[i];
                var pre = "Item " + LineNo(row, k) + " " + TypeOf(row) + ": ";
                string was = RowSize(row), now = Size(p.L, p.W, p.H);
                if (was != now) diffs.Add(Diff(pre + "size", was, now));
                var g = Clean(DeepCarveMapper.Str(row["stone_color_name"]));
                if (!SameWords(g, p.Granite) && Clean(p.Granite) != null) diffs.Add(Diff(pre + "granite", g ?? "None", p.Granite.Trim()));
                if (p.Starburst is bool sb)
                {
                    var old = StarburstOf(row);
                    if (old != sb) diffs.Add(Diff(pre + "Starburst", YesNo(old), YesNo(sb)));
                }
            }
            return diffs;
        }

        /// <summary>The one change a new proof makes: "Design proof", v2 to "v3 (0010-26-2044-v3.png)".</summary>
        internal static JArray ProofDiffs(int oldVersion, int newVersion, string file)
            => new JArray(Diff("Design proof", oldVersion > 0 ? "v" + oldVersion : "None",
                               "v" + newVersion + (string.IsNullOrWhiteSpace(file) ? "" : " (" + file.Trim() + ")")));

        internal static JObject Diff(string label, string old, string now) => new JObject { ["label"] = label, ["old"] = old, ["new"] = now };

        /// <summary>
        /// The prefilled reason (the user can change it): "Design changed in CorelDRAW: Item 1 Bevel: size 24 x 10 x 12 to
        /// 30 x 10 x 12; Item 1 Bevel: granite Georgia Grey to Jet Black." At most 300 characters, with every label in it
        /// (when the old and new words make it too long, the labels alone).
        /// </summary>
        internal static string Summary(JArray diffs)
        {
            var list = (diffs ?? new JArray()).OfType<JObject>().ToList();
            const string head = "Design changed in CorelDRAW: ";
            var full = head + string.Join("; ", list.Select(d => (string)d["label"] + " " + (string)d["old"] + " to " + (string)d["new"])) + ".";
            if (full.Length <= MaxSummary) return full;
            var labels = head + string.Join("; ", list.Select(d => (string)d["label"])) + ".";
            return labels.Length <= MaxSummary ? labels : labels.Substring(0, MaxSummary - 1).TrimEnd() + ".";
        }

        /// <summary>The text Copy puts on the clipboard, ready to paste into Reason for Change on DeepCarve's page (round 9): the
        /// reason, then every change on its own line ("- Item 1 Bevel: size 24 x 10 x 12 → 30 x 10 x 12": the label already ends
        /// in its own colon).</summary>
        internal static string ClipText(string order, string reason, JArray diffs)
        {
            var sb = new StringBuilder();
            sb.Append((reason ?? "").Trim()).Append("\r\n\r\n");
            sb.Append("Changes in the CorelDRAW drawing (order ").Append(order).Append("):\r\n");
            foreach (var d in (diffs ?? new JArray()).OfType<JObject>())
                sb.Append("- ").Append((string)d["label"]).Append(" ").Append((string)d["old"]).Append(" → ").Append((string)d["new"]).Append("\r\n");
            return sb.ToString();
        }

        /// <summary>A fingerprint of the order and its changes (the same changes asked twice are caught).</summary>
        internal static string Sig(string order, JArray diffs)
            => Hash((order ?? "").Trim().ToUpperInvariant() + "\u0001" + (diffs ?? new JArray()).ToString(Formatting.None)).Substring(0, 24);

        // ------------------------------------------------------------------ pure: the request body

        /// <summary>
        /// The order details as they would be after the change (the source of payload and snapshot_x2). A deep copy of the order
        /// with only the matched lines' sizes (granite_length, granite_width, granite_height, written as the order writes them:
        /// text stays text) changed. Never a removed line, never a new line, and no Starburst row added or taken off (the diffs
        /// say it). The granite (stone_color_name and its ids: supplier, stone, bracket, price cell), the prices and the weights
        /// are left as the order has them: a new granite is listed only in the diffs, next to "Price to be set by DeepCarve"
        /// (round 9 fix: a new granite name with the old granite's ids would make an inconsistent order row; DeepCarve works
        /// the granite's ids and price out itself, QuoteIntegration section 17).
        /// </summary>
        internal static JObject Snapshot2(JObject x1, IList<PieceNow> pieces, IList<string> lineIds)
        {
            var x2 = (JObject)x1.DeepClone();
            var rows = Rows(x2);
            for (int i = 0; pieces != null && i < pieces.Count && i < (lineIds?.Count ?? 0); i++)
            {
                var row = rows.FirstOrDefault(r => lineIds[i] != null && LineId(r) == lineIds[i]);
                if (row == null) continue;
                var p = pieces[i];
                SetNum(row, "granite_length", p.L);
                SetNum(row, "granite_width", p.W);
                SetNum(row, "granite_height", p.H);
            }
            return x2;
        }

        /// <summary>Whether any order line's size differs between the order as read and after the change (round 9 fix:
        /// snapshot_x2's totalWeight is then null, since the add-on keeps the old weights and never works out new ones).</summary>
        internal static bool SizesChanged(JObject x1, JObject x2)
        {
            var a = Rows(x1); var b = Rows(x2);
            foreach (var r in b)
            {
                var id = LineId(r);
                var o = a.FirstOrDefault(q => id != null && LineId(q) == id);
                if (o == null) continue;
                foreach (var k in new[] { "granite_length", "granite_width", "granite_height" })
                    if (DeepCarveMapper.Number(o[k]) != DeepCarveMapper.Number(r[k])) return true;
            }
            return false;
        }

        /// <summary>A whole number when the value reads as one ("812" or 812.0 gives 812), else the value as read (round 9 fix:
        /// order_id and fk_org_id are numbers in the capture).</summary>
        internal static JToken WholeOrSame(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return JValue.CreateNull();
            if (t.Type == JTokenType.Integer) return t.DeepClone();
            var s = DeepCarveMapper.Str(t)?.Trim();
            if (s != null && Regex.IsMatch(s, @"^\d{1,18}$") && long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return new JValue(n);
            if (t.Type == JTokenType.Float && DeepCarveMapper.Number(t) is double v && v >= 0 && v < 1e15 && Math.Floor(v) == v) return new JValue((long)v);
            return t.DeepClone();
        }

        /// <summary>payload's keys, in the capture's order (QuoteIntegration section 17).</summary>
        internal static readonly string[] PayloadKeys =
        {
            "first_name", "last_name", "family_name", "email", "phone", "customer_latitude", "customer_longitude", "customer",
            "organization_name", "cemetery", "delivery_address_line_1", "delivery_city", "delivery_state", "delivery_county",
            "delivery_zip_code", "latitude", "longitude", "items", "materialFinish", "decedent_info", "designId", "order_transaction_id",
            "payment_method", "order_taken_from", "fk_org_id", "fk_cemetry_id", "ref_file_url", "street_address", "city", "state",
            "zip_code", "memorial_cost", "foundation", "fk_foundation_id", "foundation_cost", "total_amount", "doc_type"
        };

        /// <summary>The keys of one items[] / materialFinish[] row in payload, in the capture's order.</summary>
        internal static readonly string[] RowKeys =
        {
            "order_line_item_id", "stone_color_name", "fk_stone_color_pricing_id", "fk_supplier_id", "supplier_name", "item_type",
            "fk_item_type_id", "granite_length", "granite_width", "granite_height", "granite_quantity", "granite_total_price",
            "granite_weight", "total_finishing_price", "total_service_price", "specs", "fk_ps_stone_id", "fk_bracket_id",
            "size_limits_applied", "markup_amount", "applied_multiplier", "applied_fixed_fee", "finishing", "service"
        };

        /// <summary>
        /// The payload keys the order details (GET /v1/order/{n}, as the order layout file shows them) do not carry under the
        /// same name: sent as the order has them when it does, else null, never made up. Written down in docs\Later.md.
        /// </summary>
        internal static readonly string[] NotReadKeys = { "customer_latitude", "customer_longitude", "order_transaction_id", "payment_method", "order_taken_from" };

        private static JToken Val(JObject o, string key) => o?[key] == null ? JValue.CreateNull() : o[key].DeepClone();

        private static JToken FirstOf(JObject o, params string[] keys)
        {
            foreach (var k in keys)
                if (o?[k] != null && o[k].Type != JTokenType.Null) return o[k].DeepClone();
            return JValue.CreateNull();
        }

        /// <summary>The customer block, from the order's own fields (payload and both snapshots).</summary>
        private static JObject CustomerOf(JObject data) => new JObject
        {
            ["organization_name"] = Val(data, "organization_name"),
            ["firstName"] = Val(data, "first_name"),
            ["lastName"] = Val(data, "last_name"),
            ["familyName"] = Val(data, "family_name"),
            ["email"] = Val(data, "email"),
            ["phone"] = Val(data, "phone"),
            ["street"] = Val(data, "street_address"),
            ["city"] = Val(data, "city"),
            ["state"] = Val(data, "state"),
            ["zip"] = Val(data, "zip_code"),
            ["organizationName"] = Val(data, "organization_name")
        };

        /// <summary>The cemetery block from the order's "cemetry" object (the site's spelling); <paramref name="idKey"/> is
        /// "cemetry_id" in payload and "cemeteryId" in the snapshots.</summary>
        private static JObject CemeteryOf(JObject data, string idKey)
        {
            var c = data?["cemetry"] as JObject;
            var id = FirstOf(c, "cemetry_id", "id");
            if (id.Type == JTokenType.Null) id = Val(data, "fk_cemetry_id");
            return new JObject
            {
                [idKey] = id,
                ["cemeteryName"] = FirstOf(c, "name", "cemeteryName"),
                ["street"] = FirstOf(c, "physical_address", "street"),
                ["city"] = FirstOf(c, "physical_city", "city"),
                ["state"] = FirstOf(c, "physical_state", "state"),
                ["zip"] = FirstOf(c, "physical_zip", "zip"),
                ["county"] = FirstOf(c, "physical_county", "county"),
                ["latitude"] = Val(c, "latitude"),
                ["longitude"] = Val(c, "longitude")
            };
        }

        /// <summary>One order line as a payload items[] / materialFinish[] row (the capture's keys; fk_stone_color_pricing_id null
        /// as the site sends it; specs, finishing and service as the order has them, else empty lists).</summary>
        internal static JObject PayloadRow(JObject row)
        {
            var o = new JObject();
            foreach (var k in RowKeys)
            {
                if (k == "fk_stone_color_pricing_id") { o[k] = JValue.CreateNull(); continue; }
                if (k == "specs" || k == "finishing" || k == "service") { o[k] = row?[k] is JArray a ? a.DeepClone() : new JArray(); continue; }
                o[k] = Val(row, k);
            }
            return o;
        }

        private static double? Money(JToken t) => DeepCarveMapper.Number(t);

        /// <summary>A sum of money written as the site writes it in text ("1236.4": 2 decimals at most, trailing zeros dropped).</summary>
        private static string MoneyText(double v) => Math.Round(v, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>memorial_cost: the order's own when it has one, else the sum of its lines as read (stone, finishing and
        /// services); null when no line has a price.</summary>
        internal static string MemorialCost(JObject data)
        {
            var own = data?["memorial_cost"];
            if (own != null && own.Type != JTokenType.Null) return Money(own) is double m ? MoneyText(m) : DeepCarveMapper.Str(own);
            double sum = 0; bool any = false;
            foreach (var r in Rows(data))
                foreach (var k in new[] { "granite_total_price", "total_finishing_price", "total_service_price" })
                    if (Money(r[k]) is double v) { sum += v; any = true; }
            return any ? MoneyText(sum) : null;
        }

        private static JToken TextOrNull(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return JValue.CreateNull();
            return Money(t) is double v ? Txt(MoneyText(v)) : Txt(DeepCarveMapper.Str(t));
        }

        private static JToken Txt(string s) => s == null ? JValue.CreateNull() : new JValue(s);

        private static JToken NumberOrNull(JToken t) => Money(t) is double v ? (JToken)new JValue(v) : JValue.CreateNull();

        /// <summary>
        /// payload: the order's PUT body (PUT /v1/order/{id}) with the capture's keys and types, made from the order details as
        /// read (<paramref name="after"/>: the order with the new sizes; the granite stays the order's own). Customer and cemetery blocks are copied from
        /// the order, never made up; memorial_cost and foundation_cost are text, total_amount a number and the OLD total (the
        /// site re-prices; round 9: the add-on keeps the order's prices). The keys in <see cref="NotReadKeys"/> are not in the
        /// order details: null unless the order has them.
        /// </summary>
        internal static JObject Payload(JObject after)
        {
            var d = after ?? new JObject();
            var rows = Rows(d);
            var info = d["decedent_info"] as JObject;
            var p = new JObject();
            foreach (var k in PayloadKeys)
            {
                switch (k)
                {
                    case "customer": p[k] = CustomerOf(d); break;
                    case "cemetery": p[k] = CemeteryOf(d, "cemetry_id"); break;
                    case "items":
                    case "materialFinish": p[k] = new JArray(rows.Select(PayloadRow)); break;
                    case "decedent_info":
                        p[k] = info != null ? (JToken)info.DeepClone() : new JObject
                        {
                            ["names_date_format"] = JValue.CreateNull(), ["wedding_date_format"] = JValue.CreateNull(),
                            ["decedents"] = Val(d, "decedents").Type == JTokenType.Null ? new JArray() : Val(d, "decedents"),
                            ["epitaphs"] = Val(d, "epitaphs").Type == JTokenType.Null ? new JArray() : Val(d, "epitaphs"),
                            ["weddings"] = Val(d, "weddings").Type == JTokenType.Null ? new JArray() : Val(d, "weddings"),
                            ["inscription_note"] = JValue.CreateNull()
                        };
                        break;
                    case "ref_file_url": p[k] = d["ref_file_url"] != null ? Val(d, "ref_file_url") : Val(d, "ref_file_urls"); break;
                    case "memorial_cost": p[k] = Txt(MemorialCost(d)); break;
                    case "foundation_cost": p[k] = TextOrNull(d["foundation_cost"]); break;
                    case "total_amount": p[k] = NumberOrNull(d["total_amount"]); break;
                    default: p[k] = Val(d, k); break;
                }
            }
            return p;
        }

        /// <summary>
        /// snapshot_x1 (<paramref name="after"/> false: the order as read) or snapshot_x2 (true: the order after the change), in
        /// the capture's shape: { doc_type, customer, cemetery { cemeteryId, ... }, foundation { foundation_id, foundation_cost,
        /// foundation_name }, lineItems [the order's full rows], materialFinish { items } (x2 only, with shape_id and
        /// granite_base_price), totalPrice, totalWeight (x2 only), decedentInfo { namesDateFormat, ... }, costs { memorialCost,
        /// foundationCost, total }, files, meta { id, orderNumber, fk_org_id, designId, isQuoteConverted, isDesignLinked,
        /// orderStatus } }. Prices and weights are the order's own in both (DeepCarve sets the new price); <see cref="Body"/> sets
        /// snapshot_x2's totalWeight to null when a size changed (round 9 fix: the old weights would not match the new size).
        /// </summary>
        internal static JObject Snapshot(JObject data, bool after)
        {
            var d = data ?? new JObject();
            var rows = Rows(d);
            var fd = d["foundation_details"] as JObject;
            var info = d["decedent_info"] as JObject;
            var total = NumberOrNull(d["total_amount"]);
            var s = new JObject
            {
                ["doc_type"] = Val(d, "doc_type"),
                ["customer"] = CustomerOf(d),
                ["cemetery"] = CemeteryOf(d, "cemeteryId"),
                ["foundation"] = new JObject
                {
                    ["foundation_id"] = d["fk_foundation_id"] != null && d["fk_foundation_id"].Type != JTokenType.Null ? Val(d, "fk_foundation_id") : Val(fd, "foundation_id"),
                    ["foundation_cost"] = TextOrNull(d["foundation_cost"]),
                    ["foundation_name"] = fd?["foundation_name"] != null ? Val(fd, "foundation_name") : Val(d, "foundation")
                },
                ["lineItems"] = new JArray(rows.Select(r => r.DeepClone()))
            };
            if (after)
                s["materialFinish"] = new JObject
                {
                    ["items"] = new JArray(rows.Select(r =>
                    {
                        var m = PayloadRow(r);
                        m["shape_id"] = Val(r, "shape_id");
                        m["granite_base_price"] = Val(r, "granite_base_price");
                        return m;
                    }))
                };
            s["totalPrice"] = total.DeepClone();
            if (after)
            {
                double w = 0; bool any = false;
                foreach (var r in rows) if (DeepCarveMapper.Number(r["granite_weight"]) is double v) { w += v; any = true; }
                s["totalWeight"] = any ? (JToken)new JValue(Math.Round(w, 2)) : JValue.CreateNull();
            }
            s["decedentInfo"] = new JObject
            {
                ["namesDateFormat"] = Val(info, "names_date_format"),
                ["weddingDateFormat"] = Val(info, "wedding_date_format"),
                ["decedents"] = info?["decedents"] is JArray a1 ? a1.DeepClone() : d["decedents"] is JArray b1 ? b1.DeepClone() : new JArray(),
                ["epitaphs"] = info?["epitaphs"] is JArray a2 ? a2.DeepClone() : d["epitaphs"] is JArray b2 ? b2.DeepClone() : new JArray(),
                ["weddings"] = info?["weddings"] is JArray a3 ? a3.DeepClone() : d["weddings"] is JArray b3 ? b3.DeepClone() : new JArray(),
                ["inscriptionNote"] = Val(info, "inscription_note")
            };
            s["costs"] = new JObject
            {
                ["memorialCost"] = Txt(MemorialCost(d)),
                ["foundationCost"] = TextOrNull(d["foundation_cost"]),
                ["total"] = total.DeepClone()
            };
            s["files"] = d["ref_file_urls"] is JArray f ? f.DeepClone() : new JArray();
            var design = Clean(DeepCarveMapper.Str(d["designId"]));
            s["meta"] = new JObject
            {
                ["id"] = Val(d, "id"),
                ["orderNumber"] = Val(d, "order_number"),
                ["fk_org_id"] = Val(d, "fk_org_id"),
                ["designId"] = Val(d, "designId"),
                // not in the order details: worked out from what is (a line from a quote; a design id on the order)
                ["isQuoteConverted"] = d["isQuoteConverted"] != null ? Val(d, "isQuoteConverted") : new JValue(rows.Any(r => r["fk_quote_id"] != null && r["fk_quote_id"].Type != JTokenType.Null)),
                ["isDesignLinked"] = d["isDesignLinked"] != null ? Val(d, "isDesignLinked") : new JValue(design != null),
                // the details give "order_status"; "status" as well, as OrderWatch.StatusOf reads them (round 9 fix)
                ["orderStatus"] = FirstOf(d, "order_status", "status")
            };
            return s;
        }

        /// <summary>
        /// The money rows added to the sent diffs (round 9; built from the order read just before sending, never kept): for each
        /// order line with a size or granite change, "Item 1 Bevel: granite price" $old to "Price to be set by DeepCarve"; with a
        /// Starburst change, "Item 1 Bevel: services price" the same way (round 9 review); then "Memorial Cost" the same way. The add-on never works out a new price: DeepCarve re-prices the order from its own price matrix.
        /// </summary>
        internal static JArray PriceDiffs(JObject data, IList<string> lineIds, JArray diffs)
        {
            var list = new JArray();
            var rows = Rows(data);
            var labels = (diffs ?? new JArray()).OfType<JObject>().Select(x => (string)x["label"] ?? "").ToList();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in lineIds ?? new List<string>())
            {
                int k = rows.FindIndex(r => id != null && LineId(r) == id);
                if (k < 0 || !seen.Add(id)) continue;
                var pre = "Item " + LineNo(rows[k], k) + " " + TypeOf(rows[k]) + ": ";
                // round 9 review: a size or granite change moves the granite price; a Starburst change moves the services price
                // (a Starburst-only change never says the granite price changes)
                if (labels.Any(l => l.StartsWith(pre + "size", StringComparison.Ordinal) || l.StartsWith(pre + "granite", StringComparison.Ordinal)))
                {
                    var old = Money(rows[k]["granite_total_price"]);
                    list.Add(Diff(pre + "granite price", old is double v ? "$" + v.ToString("0.00", CultureInfo.InvariantCulture) : "None", PriceWords));
                }
                if (labels.Any(l => l.StartsWith(pre + "Starburst", StringComparison.Ordinal)))
                {
                    var oldS = Money(rows[k]["total_service_price"]);
                    list.Add(Diff(pre + "services price", oldS is double s ? "$" + s.ToString("0.00", CultureInfo.InvariantCulture) : "None", PriceWords));
                }
            }
            if (list.Count > 0)
            {
                var m = MemorialCost(data);
                list.Add(Diff("Memorial Cost", m ?? "None", PriceWords));
            }
            return list;
        }

        /// <summary>The 11 keys, in the site's order; null with <paramref name="why"/> for a body DeepCarve would refuse.
        /// <paramref name="x1"/>: the order as read; <paramref name="x2"/>: the order after the change (<see cref="Snapshot2"/>);
        /// snapshot_x1 / snapshot_x2 are made from them (<see cref="Snapshot"/>), payload from <paramref name="x2"/> when not given.</summary>
        internal static JObject Body(JObject x1, JObject x2, JArray diffs, string reason, JObject payload, out string why)
        {
            why = null;
            var text = (reason ?? "").Trim();
            if (text.Length == 0) { why = NoReasonWords; return null; }
            if (text.Length > MaxReason) { why = ReasonTooLong; return null; }
            if (diffs == null || diffs.Count == 0) { why = "There is no change to ask for. Nothing was sent."; return null; }
            var id = x1?["id"];
            var number = Clean(DeepCarveMapper.Str(x1?["order_number"]));
            var org = x1?["fk_org_id"];
            if (id == null || id.Type == JTokenType.Null || number == null || org == null || org.Type == JTokenType.Null)
            {
                why = "DeepCarve's order details are missing the order's id or organization, so the change request cannot be made. Nothing was sent.";
                return null;
            }
            return new JObject
            {
                ["order_id"] = WholeOrSame(id),
                ["order_number"] = number,
                ["type"] = "Change",
                ["reason"] = text,
                ["family_name"] = x1["family_name"]?.DeepClone() ?? JValue.CreateNull(),
                ["customer_email"] = x1["email"]?.DeepClone() ?? JValue.CreateNull(),
                ["fk_org_id"] = WholeOrSame(org),
                ["payload"] = payload ?? Payload(x2 ?? x1),
                ["diffs"] = diffs.DeepClone(),
                ["snapshot_x1"] = Snapshot(x1, false),
                ["snapshot_x2"] = After(x1, x2 ?? x1)
            };
        }

        /// <summary>snapshot_x2; its totalWeight is null when a size changed (the weights are the order's old ones; round 9 fix).</summary>
        private static JObject After(JObject x1, JObject x2)
        {
            var s = Snapshot(x2, true);
            if (SizesChanged(x1, x2)) s["totalWeight"] = JValue.CreateNull();
            return s;
        }

        /// <summary>The order's status from its details: "order_status", else "status" (as OrderWatch.StatusOf reads the details).</summary>
        internal static string StatusOf(JObject data)
            => Clean(DeepCarveMapper.Str(data?["order_status"])) ?? Clean(DeepCarveMapper.Str(data?["status"]));

        /// <summary>The request's id and ORR number from DeepCarve's answer ({ data: {...} } or the row itself); nulls when not there.</summary>
        internal static (string Id, string Number) Answer(JToken answer)
        {
            var o = answer?["data"] as JObject ?? answer as JObject;
            var number = Clean(DeepCarveMapper.Str(o?["request_number"]));
            var id = Clean(DeepCarveMapper.Str(o?["id"]));
            return (id, number);
        }

        /// <summary>The refusal of the POST in plain words (only the site's short message, never the body).</summary>
        internal static string SiteWords(int status, string body, string order)
        {
            var m = DeepCarveMapper.Message(body);
            var said = m == null ? "" : " DeepCarve said: " + m.TrimEnd('.') + ".";
            switch (status)
            {
                case 400: case 422: return "DeepCarve did not take the change request." + said + " Nothing was sent.";
                case 401: return SignedOutWords;
                case 403: return "Your DeepCarve account may not ask for order changes. Ask your DeepCarve admin." + said;
                case 404: return NotFoundWords(order);
                // round 9: DeepCarve answers 409 for an order that left production ("This order has left production for
                // Delivery or Shipping, so changes can no longer be requested."); its own words are shown, nothing was made
                // (with no words of its own, neutral words: a 409 may be another conflict; round 9 review)
                case 409: return (m == null ? Refused409Words : m.TrimEnd('.') + ".") + " Nothing was sent.";
                default:
                    return status >= 500 ? "DeepCarve had a problem (" + status + "). Nothing was sent; try again later." + said
                                         : "DeepCarve answered " + status + " to the change request." + said;
            }
        }

        /// <summary>
        /// Whether a new proof offers a change request: a real order (not a sample) in Confirmed or Production, proof version 2 or
        /// more, uploaded to DeepCarve. An order that left production (<see cref="LeftProduction"/>) gives { order, version, file,
        /// refused }: the page shows the plain words instead of asking (round 9). Null otherwise (Revise, Design uploaded, v1).
        /// </summary>
        internal static object Offer(string orderId, string status, int version, string file, bool uploaded, bool sample)
        {
            if (sample || !uploaded || version < 2 || string.IsNullOrWhiteSpace(orderId)) return null;
            if (LeftProduction(status)) return new { order = orderId.Trim(), version, file = file ?? "", refused = LeftWords };
            var s = DeepCarveMapper.SiteStatus(status);
            if (s == null || !OfferStatuses.Contains(s, StringComparer.OrdinalIgnoreCase)) return null;
            return new { order = orderId.Trim(), version, file = file ?? "" };
        }

        // ------------------------------------------------------------------ this PC's notes (no name, e-mail or price)

        /// <summary>The remembered order item of each piece of a stone on an order: part -> order_line_item_id.</summary>
        internal static Dictionary<string, string> Remembered(string order, string stone)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                var all = Load(LinesKey);
                var pre = Key(order) + "|" + (stone ?? "").Trim() + "|";
                foreach (var p in all?.Properties() ?? Enumerable.Empty<JProperty>())
                    if (p.Name.StartsWith(pre, StringComparison.Ordinal) && p.Value.Type == JTokenType.String) map[p.Name.Substring(pre.Length)] = (string)p.Value;
            }
            catch (Exception ex) { Write("orders: remembered order items not read: " + ex.GetType().Name); }
            return map;
        }

        internal static void RememberLines(string order, string stone, IList<PieceNow> pieces, IList<string> lineIds)
        {
            if (string.IsNullOrWhiteSpace(stone) || pieces == null || lineIds == null) return;
            try
            {
                var all = Load(LinesKey) ?? new JObject();
                bool dirty = false;
                for (int i = 0; i < pieces.Count && i < lineIds.Count; i++)
                {
                    if (lineIds[i] == null) continue;
                    var k = Key(order) + "|" + stone.Trim() + "|" + (pieces[i].Part ?? "");
                    if ((string)all[k] == lineIds[i]) continue;
                    all[k] = lineIds[i];
                    dirty = true;
                }
                // at most 2,000 pieces remembered: the oldest written first go
                while (all.Count > 2000) { all.Properties().First().Remove(); dirty = true; }
                if (dirty) Save(LinesKey, all);
            }
            catch (Exception ex) { Write("orders: order items not remembered: " + ex.GetType().Name); }
        }

        /// <summary>This PC's last request for the order that is not settled ("Pending" or "Unknown"), or null.</summary>
        internal static JObject Waiting(string order)
            => Requests(order).LastOrDefault(r => (string)r["status"] == "Pending" || (string)r["status"] == "Unknown");

        /// <summary>The request this PC already made for exactly these changes, or null.</summary>
        internal static JObject SentBefore(string order, string sig)
            => Requests(order).LastOrDefault(r => (string)r["sig"] == sig);

        private static List<JObject> Requests(string order)
        {
            try
            {
                var all = Load(RequestsKey);
                var list = all?[Key(order)] as JArray;
                return list?.OfType<JObject>().Where(r => r["site"] == null || string.Equals((string)r["site"], SiteOf(), StringComparison.OrdinalIgnoreCase)).ToList()
                       ?? new List<JObject>();
            }
            catch (Exception ex) { Write("orders: change request notes not read: " + ex.GetType().Name); return new List<JObject>(); }
        }

        internal static void RememberRequest(string order, string id, string number, string sig, string status)
        {
            try
            {
                var all = Load(RequestsKey) ?? new JObject();
                var list = all[Key(order)] as JArray ?? new JArray();
                list.Add(new JObject
                {
                    ["id"] = id, ["number"] = number, ["sig"] = sig, ["status"] = status, ["site"] = SiteOf(),
                    ["at"] = Now().ToString("o", CultureInfo.InvariantCulture)
                });
                while (list.Count > 20) list.RemoveAt(0);
                all[Key(order)] = list;
                // at most 500 orders: the first written go
                while (all.Count > 500) all.Properties().First().Remove();
                Save(RequestsKey, all);
            }
            catch (Exception ex) { Write("orders: change request note not saved: " + ex.GetType().Name); }
        }

        // ------------------------------------------------------------------ the window: draft, then send or copy

        /// <summary>What the open window is about (memory only; no name, e-mail or price).</summary>
        internal sealed class Draft
        {
            public string Id, Order, Stone, Rev, Upd, Sig;
            public bool Proof;
            /// <summary>The window opened as Send (sending on) rather than Copy; the press does what the window said (round 7 review).</summary>
            public bool Send;
            /// <summary>The order's Change Request page was opened for this window already (opened once per window; round 9 fix).</summary>
            public bool PageOpened;
            public int ProofOld, ProofNew;
            public string ProofFile;
            public List<PieceNow> Pieces = new List<PieceNow>();
            public Dictionary<string, string> Chosen = new Dictionary<string, string>(StringComparer.Ordinal);
            public List<string> LineIds = new List<string>();
            public JArray Diffs = new JArray();
            public List<string> Notes = new List<string>();
        }

        private static readonly object Gate = new object();
        private static Draft _open;
        private static bool _busy;

        /// <summary>The window was closed (Cancel): nothing is kept.</summary>
        internal static void Forget(string id) { lock (Gate) if (_open != null && _open.Id == id) _open = null; }

        /// <summary>The changes of a draft from the order as DeepCarve gives it now; a refusal in plain words, or null.</summary>
        internal static string Fill(Draft d, JObject data, out List<Ask> asks)
        {
            asks = new List<Ask>();
            // round 9: an order that left production is refused before any window (DeepCarve answers 409 for it)
            if (LeftProduction(StatusOf(data))) return LeftWords;
            d.Rev = Clean(DeepCarveMapper.Str(data["revision"]));
            d.Upd = Clean(DeepCarveMapper.Str(data["updated_at"]));
            if (d.Proof)
            {
                d.LineIds = new List<string>();
                d.Diffs = ProofDiffs(d.ProofOld, d.ProofNew, d.ProofFile);
            }
            else
            {
                d.LineIds = Match(data, d.Pieces, d.Chosen, Remembered(d.Order, d.Stone), out asks, out var refusal);
                if (refusal != null) return refusal;
                if (asks.Count > 0) { d.Diffs = new JArray(); d.Sig = null; return null; }
                d.Diffs = Diffs(data, d.Pieces, d.LineIds);
                if (d.Diffs.Count == 0) return NoDiffWords(d.Order);
            }
            d.Sig = Sig(d.Order, d.Diffs);
            return null;
        }

        /// <summary>
        /// Reads the order (GET /v1/order/{n}) and works out the window: { id, order, title, intro, diffs, reason, mode ("send" or
        /// "copy"), off (the switched-off words), waiting (an ORR number this PC sent that is not settled), notes } or { choose:
        /// [ { part, name, lines: [ { id, words } ] } ] } when a piece's order item must be picked, or { error }. Never throws.
        /// </summary>
        internal static async Task<object> DraftAsync(Draft d, bool signedIn)
        {
            if (!signedIn) return new { error = SignedOutWords };
            if (string.IsNullOrWhiteSpace(d?.Order)) return new { error = "Open the order first." };
            var read = await ReadAsync(d.Order);
            if (read.Error != null) return new { error = read.Error };
            var refusal = Fill(d, read.Data, out var asks);
            if (refusal != null) return new { error = refusal };
            if (asks.Count > 0)
            {
                d.Id = Guid.NewGuid().ToString("N");
                lock (Gate) _open = d;
                return new { id = d.Id, order = d.Order, choose = asks.Select(a => new { part = a.Part, name = a.Name, lines = a.Lines.Select(l => new { id = l.Id, words = l.Words }) }) };
            }
            var same = SentBefore(d.Order, d.Sig);
            if (same != null && (string)same["status"] == "Pending") return new { error = SameSentWords((string)same["number"]) };   // "Unknown" goes on to the "Send another one?" question (round 7 review)
            d.Id = Guid.NewGuid().ToString("N");
            lock (Gate) _open = d;
            return Window(d);
        }

        private static object Window(Draft d)
        {
            bool on = SendOn();
            d.Send = on;   // the press does what this window says, even if Settings change while it is open (round 7 review)
            var w = on ? Waiting(d.Order) : null;
            return new
            {
                id = d.Id, order = d.Order, title = Title(d.Order), intro = Intro,
                diffs = d.Diffs, reason = Summary(d.Diffs),
                mode = on ? "send" : "copy",
                off = on ? null : OffWords,
                waiting = w == null ? null : (string)w["number"] ?? "(number not read)",
                notes = d.Notes.Count > 0 ? d.Notes : null
            };
        }

        /// <summary>The window's lines were picked: the draft again with them (one more read of the order).</summary>
        internal static async Task<object> ChooseAsync(string id, IDictionary<string, string> chosen, bool signedIn)
        {
            Draft d;
            lock (Gate) d = _open != null && _open.Id == id ? _open : null;
            if (d == null) return new { error = OutOfDateWords };
            foreach (var kv in chosen ?? new Dictionary<string, string>()) d.Chosen[kv.Key] = kv.Value;
            return await DraftAsync(d, signedIn);
        }

        /// <summary>The order's Change Request page, opened at most once per window; whether it is open.</summary>
        private static bool OpenOnce(Draft d)
        {
            if (d.PageOpened) return true;
            var url = PageUrl(d.Order);
            if (url == null) return false;
            bool opened = false;
            try { opened = Open(url); }
            catch (Exception ex) { Write("orders: change request page not opened: " + ex.GetType().Name); }
            d.PageOpened = opened;
            return opened;
        }

        /// <summary>
        /// The open action (round 9 review): after the add-on's copy failed, the window tried its own copy (<paramref name="copied"/>:
        /// whether that worked), then asks for the order's Change Request page. Opens it once per window (only while the window is
        /// the open one and was opened as Copy); { opened, message } with the plain words for what happened, or { error }. Never
        /// sends anything; the window is let go by the cancel action as before.
        /// </summary>
        internal static object OpenPage(string id, bool copied)
        {
            Draft d;
            lock (Gate) d = _open != null && _open.Id == id ? _open : null;
            if (d == null) return new { error = OutOfDateWords };
            if (d.Send && SendOn()) return new { opened = false, message = (string)null };   // a Send window opens no page
            bool opened = OpenOnce(d);
            Write("orders: change request page " + (opened ? "opened" : "not opened") + " after the window's own copy (" + (copied ? "copied" : "not copied") + ")");
            return new { opened, message = copied ? (opened ? CopiedWords : CopiedNotOpenedWords) : (opened ? NotCopiedWords : NotCopiedNotOpenedWords) };
        }

        /// <summary>
        /// Send (or Copy, while switched off). Off: the reason and the changes go on the clipboard and nothing is sent ({ copied,
        /// text, message }). On: the order is read again; changed since the window opened gives { changed, diffs, reason, message }
        /// (the window stays open); another request of this PC waiting gives { ask } unless <paramref name="another"/>; then ONE
        /// POST, no retry: { ok, number, message } or { error }. Never throws.
        /// </summary>
        internal static async Task<object> SendAsync(string id, string reason, bool another, bool signedIn)
        {
            Draft d;
            lock (Gate) d = _open != null && _open.Id == id ? _open : null;
            if (d == null || d.Sig == null) return new { error = OutOfDateWords };
            var text = (reason ?? "").Trim();
            if (text.Length == 0) return new { error = NoReasonWords };
            if (text.Length > MaxReason) return new { error = ReasonTooLong };

            // a window opened as Copy only ever copies, even if sending was turned on while it was open (round 7 review); one
            // opened as Send copies too when sending was turned off since
            if (!d.Send || !SendOn())
            {
                var clip = ClipText(d.Order, text, d.Diffs);
                bool copied = Copy(clip);
                if (!d.Proof) RememberLines(d.Order, d.Stone, d.Pieces, d.LineIds);
                // owner answer 7: after copying, the order's own Change Request page opens in the default browser. Opened once
                // per window (round 9 fix). Round 9 review: when the add-on's copy failed the page is NOT opened here: the
                // window tries its own copy first (a browser taking the focus would make that copy fail), then asks for the
                // page with the open action (OpenPage)
                bool opened = copied ? OpenOnce(d) : d.PageOpened;
                Write("orders: change request " + (copied ? "copied" : "not copied") + " for DeepCarve's own page (" + d.Diffs.Count + " changes, sending is switched off" + (opened ? ", page opened)" : ", page not opened yet)"));
                // not copied: the window stays open (the page tries its own copy, or the user copies the reason by hand)
                if (copied) lock (Gate) if (_open == d) _open = null;
                var done = opened ? CopiedWords : CopiedNotOpenedWords;
                return new { copied, opened, text = clip, message = copied ? done : opened ? NotCopiedWords : NotCopiedNotOpenedWords, copiedMessage = done };
            }

            if (!signedIn) return new { error = SignedOutWords };
            lock (Gate) { if (_busy) return new { error = BusyWords }; _busy = true; }
            try
            {
                var read = await ReadAsync(d.Order);
                if (read.Error != null) return new { error = read.Error };
                var x1 = read.Data;
                string rev = d.Rev, upd = d.Upd, sig = d.Sig;
                var refusal = Fill(d, x1, out var asks);
                if (refusal != null) return new { error = refusal };
                if (asks.Count > 0) return new { error = ChangedWhileOpenWords(d.Order) };
                if (rev != d.Rev || upd != d.Upd || sig != d.Sig)
                    return new { changed = true, diffs = d.Diffs, reason = Summary(d.Diffs), message = ChangedWhileOpenWords(d.Order) };
                var same = SentBefore(d.Order, d.Sig);
                if (same != null && (string)same["status"] == "Pending") return new { error = SameSentWords((string)same["number"]) };   // "Unknown" goes on to the "Send another one?" question (round 7 review)
                var waiting = Waiting(d.Order);
                if (waiting != null && !another) return new { ask = WaitingWords(d.Order, (string)waiting["number"]) };

                var x2 = d.Proof ? (JObject)x1.DeepClone() : Snapshot2(x1, d.Pieces, d.LineIds);
                // the sent diffs: the draft's changes, then the money rows ("Price to be set by DeepCarve"; never kept)
                var sentDiffs = (JArray)d.Diffs.DeepClone();
                if (!d.Proof) foreach (var row in PriceDiffs(x1, d.LineIds, d.Diffs)) sentDiffs.Add(row);
                var body = Body(x1, x2, sentDiffs, text, Payload(x2), out var why);
                if (body == null) return new { error = why };
                ApiResult res;
                try { res = await Post(body.ToString(Formatting.None)); }
                catch (NotSignedInException) { return new { error = SignedOutWords }; }
                catch (HttpRequestException)
                {
                    // the request may have left: kept as Unknown, so the same changes are not sent again without a look
                    RememberRequest(d.Order, null, null, d.Sig, "Unknown");
                    return new { error = MayHaveWords };
                }
                catch (TaskCanceledException)
                {
                    RememberRequest(d.Order, null, null, d.Sig, "Unknown");
                    return new { error = MayHaveWords };
                }
                finally { body = null; x1 = null; x2 = null; }
                if (res.Status == 502 || res.Status == 503 || res.Status == 504)
                {
                    // a gateway fault: DeepCarve may still have made the request (round 7 review), so it is kept as Unknown and
                    // the "may have it" words are shown, never "Nothing was sent"
                    RememberRequest(d.Order, null, null, d.Sig, "Unknown");
                    Write("orders: change request answer not read (" + res.Status + ")");
                    return new { error = MayHaveWords };
                }
                if (!res.Ok)
                {
                    Write("orders: change request not taken (" + res.Status + ")");
                    return new { error = SiteWords(res.Status, res.Body, d.Order) };
                }
                var (rid, number) = Answer(DeepCarveMapper.Parse(res.Body));
                if (number == null)
                {
                    RememberRequest(d.Order, rid, null, d.Sig, "Unknown");
                    Write("orders: change request answer not read (" + res.Status + ")");
                    return new { error = MayHaveWords };
                }
                RememberRequest(d.Order, rid, number, d.Sig, "Pending");
                if (!d.Proof) RememberLines(d.Order, d.Stone, d.Pieces, d.LineIds);
                Write("change request: " + number + " sent (" + d.Diffs.Count + " changes)");
                lock (Gate) if (_open == d) _open = null;
                return new { ok = true, number, message = DoneWords(number, d.Order) };
            }
            finally { lock (Gate) _busy = false; }
        }

        private sealed class Read { public JObject Data; public string Error; }

        private static async Task<Read> ReadAsync(string order)
        {
            try
            {
                var res = await GetOrder(order);
                if (res.Status == 404) return new Read { Error = NotFoundWords(order) };
                if (res.Status == 401) return new Read { Error = SignedOutWords };
                if (!res.Ok) return new Read { Error = GetFailedWords(order, res.Status) };
                var data = DataOf(DeepCarveMapper.Parse(res.Body));
                if (data == null) return new Read { Error = GetFailedWords(order, res.Status) };
                // the number DeepCarve gives is the order (a draft never carries another order's details)
                if (Clean(DeepCarveMapper.Str(data["order_number"])) == null) data["order_number"] = order;
                return new Read { Data = data };
            }
            catch (NotSignedInException) { return new Read { Error = SignedOutWords }; }
            catch (HttpRequestException) { return new Read { Error = UnreachableWords }; }
            catch (TaskCanceledException) { return new Read { Error = "DeepCarve took too long to give order " + order + ". Nothing was sent." }; }
        }

        // ------------------------------------------------------------------ the real calls

        private static string ApiHost => new Uri(DeepCarveSession.ApiBase).GetLeftPart(UriPartial.Authority);

        private static async Task<ApiResult> DefaultGet(string order)
        {
            var client = AddonRuntime.Client as SessionBridgeClient ?? throw new NotSignedInException();
            return await client.GetOrderDetailAsync(order).ConfigureAwait(false);
        }

        private static async Task<ApiResult> DefaultPost(string json)
        {
            var session = AddonRuntime.Session ?? throw new NotSignedInException();
            var url = ApiHost + RequestsPath;
            return await session.SendApiAsync(() => new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            }).ConfigureAwait(false);
        }

        /// <summary>
        /// The order's Change Request page on the session's DeepCarve site (owner answer 7): {web}/admin/orders/order-list/edit/
        /// {order number}?mode=modify. Null for an order number that is not letters, digits and dashes (never a made-up address).
        /// </summary>
        internal static string PageUrl(string order)
        {
            var n = (order ?? "").Trim();
            if (n.Length == 0 || n.Length > 40 || !Regex.IsMatch(n, @"^[A-Za-z0-9][A-Za-z0-9\-]*$")) return null;
            var web = (WebOf() ?? "").Trim().TrimEnd('/');
            if (!Uri.TryCreate(web, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return null;
            return u.GetLeftPart(UriPartial.Authority) + "/admin/orders/order-list/edit/" + Uri.EscapeDataString(n) + "?mode=modify";
        }

        private static bool DefaultOpen(string url)
        {
            try
            {
                using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })) { }
                return true;
            }
            catch (Exception ex) { Log.Write("orders: change request page not opened: " + ex.GetType().Name); return false; }
        }

        private static bool DefaultCopy(string text)
        {
            try { System.Windows.Clipboard.SetText(text ?? ""); return true; }
            catch (Exception ex) { Log.Write("orders: change request not copied: " + ex.GetType().Name); return false; }
        }

        // ------------------------------------------------------------------ helpers

        private static string Key(string order) => (order ?? "").Trim().ToUpperInvariant();

        internal static string N(double? v) => v == null ? "?" : Math.Round(v.Value, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture);

        private static string YesNo(bool v) => v ? "Yes" : "None";

        /// <summary>A size on the order written as the order writes it: text stays text ("30"), a number stays a number.</summary>
        private static void SetNum(JObject row, string key, double value)
        {
            var was = row[key];
            if (DeepCarveMapper.Number(was) is double d && Math.Abs(d - value) < 0.005) return;
            var v = Math.Round(value, 2, MidpointRounding.AwayFromZero);
            row[key] = was != null && was.Type == JTokenType.String ? (JToken)N(v) : new JValue(v);
        }

        private static bool SameWords(string a, string b)
            => a != null && b != null && string.Equals(Regex.Replace(a.Trim(), @"\s+", " "), Regex.Replace(b.Trim(), @"\s+", " "), StringComparison.OrdinalIgnoreCase);

        private static bool Truthy(JToken t)
        {
            if (t == null) return false;
            switch (t.Type)
            {
                case JTokenType.Boolean: return (bool)t;
                case JTokenType.Integer: return (long)t != 0;
                case JTokenType.String: var s = ((string)t ?? "").Trim(); return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
                default: return false;
            }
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
