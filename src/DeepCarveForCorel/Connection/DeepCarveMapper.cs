using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using DeepCarve.Corel.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Connection
{
    /// <summary>
    /// Turns DeepCarve's JSON (docs\DeepCarve_API_Map.md) into the add-on's own order shape. There is
    /// no official contract, so nothing here throws on JSON it does not expect: nulls, numbers sent as
    /// text and missing fields all map to an empty value.
    /// </summary>
    public static class DeepCarveMapper
    {
        // The proof statuses the page knows (STATUS_ORDER in ui\app.js), spelled exactly as there.
        public const string Draft = "Draft", Pending = "Pending", Revise = "Need to Revise",
                            InProcess = "Proof in Process", Rejected = "Rejected", Approved = "Approved";

        private static readonly string[] ProductionStatuses = { "Production", "Ready to Ship", "Ready to Deliver", "Delivered" };

        // ---- reading a page of a list ----------------------------------------------------------------

        public static JToken Parse(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            try
            {
                // dates stay text: they are read where they are used
                using (var reader = new JsonTextReader(new System.IO.StringReader(body)) { DateParseHandling = DateParseHandling.None })
                    return JToken.ReadFrom(reader);
            }
            catch (JsonException) { return null; }
        }

        /// <summary>
        /// The rows of { success, data: [ … ], pagination: { total, page, limit, pages } }.
        /// <paramref name="pages"/> is 0 when DeepCarve did not say how many pages there are.
        /// </summary>
        public static List<JObject> ParsePage(string body, out int pages)
        {
            pages = 0;
            var rows = new List<JObject>();
            var root = Parse(body);
            JToken data = root;
            if (root is JObject o)
            {
                data = o["data"];
                if (data is JObject inner && inner["data"] is JArray) data = inner["data"];
                var pg = o["pagination"] as JObject ?? (o["data"] as JObject)?["pagination"] as JObject;
                if (pg != null) pages = Int(pg["pages"]) ?? Int(pg["totalPages"]) ?? 0;
            }
            if (data is JArray list)
                foreach (var t in list)
                    if (t is JObject row) rows.Add(row);
            return rows;
        }

        /// <summary>The "message" (or "error") text of an answer, shortened; null when there is none.</summary>
        public static string Message(string body)
        {
            var o = Parse(body) as JObject;
            var text = o == null ? null : Str(o["message"]) ?? Str(o["error"]);
            if (string.IsNullOrWhiteSpace(text)) return null;
            text = Regex.Replace(text, @"\s+", " ").Trim();
            return text.Length > 160 ? text.Substring(0, 160) + "…" : text;
        }

        // ---- statuses ------------------------------------------------------------------------------------

        /// <summary>
        /// A design's reviewStatus as the proof status the page shows. Not called while the design list
        /// (GET /designs-management) is not read; kept as the known mapping for when it comes back.
        /// </summary>
        public static string MapStatus(string reviewStatus)
        {
            var s = Regex.Replace((reviewStatus ?? "").Trim().ToUpperInvariant(), @"[\s_\-]+", " ");
            switch (s)
            {
                case "DRAFT": return Draft;
                case "PENDING": return Pending;
                case "CHANGES REQUESTED": return Revise;
                case "APPROVED": return Approved;
                case "REJECTED": return Rejected;
            }
            if (s.Contains("PROCESS") || s.Contains("REVIEW")) return InProcess;
            return Draft;
        }

        /// <summary>
        /// An order's status as DeepCarve gives it, in the words the order list shows: Revise, Design uploaded (DeepCarve
        /// writes DesignUploaded), Confirmed, Production, Ready to Ship, Ready to Deliver, Delivered. Another word DeepCarve
        /// sends is shown as it comes (spacing tidied). Null when there is none. ui\app.js keeps the same words.
        /// </summary>
        public static string SiteStatus(string orderStatus)
        {
            var s = Regex.Replace((orderStatus ?? "").Trim(), @"\s+", " ");
            if (s.Length == 0) return null;
            switch (Regex.Replace(s, @"[\s_\-]+", "").ToUpperInvariant())
            {
                case "REVISE": return "Revise";
                case "DESIGNUPLOADED": return "Design uploaded";
                case "CONFIRMED": return "Confirmed";
                case "PRODUCTION": return "Production";
                case "READYTOSHIP": return "Ready to Ship";
                case "READYTODELIVER": return "Ready to Deliver";
                case "DELIVERED": return "Delivered";
            }
            return s;
        }

        /// <summary>Where a piece is in production, from the order's own status.</summary>
        public static string ProductionStage(string orderStatus)
        {
            var s = (orderStatus ?? "").Trim();
            foreach (var p in ProductionStatuses)
                if (string.Equals(p, s, StringComparison.OrdinalIgnoreCase)) return p;
            return "Design";
        }

        // ---- orders --------------------------------------------------------------------------------------

        /// <summary>The rows of GET /order as orders. Rows without an order number are left out.</summary>
        public static List<OrderSummary> MapOrders(IEnumerable<JObject> orders)
        {
            var list = new List<OrderSummary>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int skipped = 0;
            string firstProblem = null;
            foreach (var row in orders ?? Enumerable.Empty<JObject>())
            {
                OrderSummary o;
                try { o = MapOrder(row); }
                catch (Exception ex)                   // one odd row never hides the rest
                {
                    if (skipped++ == 0) firstProblem = ex.GetType().Name + ": " + ex.Message;
                    continue;
                }
                if (o != null && seen.Add(o.OrderId)) list.Add(o);
            }
            if (skipped > 0) Log.Write("orders: " + skipped + " rows skipped (first: " + firstProblem + ")");
            return list;
        }

        public static OrderSummary MapOrder(JObject row)
        {
            if (row == null) return null;
            var id = Str(row["order_number"]);
            if (string.IsNullOrWhiteSpace(id)) return null;
            id = id.Trim();

            var rawStatus = Str(row["status"]) ?? Str(row["order_status"]);
            // the list gives design_id / design_number; one order (GET /order/<id>) gives design: { id, design_number }
            var design = row["design"] as JObject;
            var rawDesignId = row["design_id"];
            var rawText = Str(rawDesignId)?.Trim();
            var refText = Str(row["ref_design_id"])?.Trim();
            // a reference number typed on the order is not a design id: text equal to ref_design_id, or text that is not a whole number
            bool isReference = rawText != null && rawDesignId.Type != JTokenType.Integer
                               && (!Regex.IsMatch(rawText, @"^\d+$") || (refText != null && rawText == refText));
            var designId = (isReference ? null : Int(rawDesignId)) ?? (design == null ? null : Int(design["id"]));
            var designNumber = Str(row["design_number"]) ?? (design == null ? null : Str(design["design_number"]));
            // only a design made in DeepCarve (it has a design number) can take an upload and has a review status
            bool hasDesign = !string.IsNullOrWhiteSpace(designNumber);
            var reference = hasDesign ? null : Str(row["ref_design_id"]) ?? Str(row["design_id"]);
            // the upload goes to the design the order names (its first version has the design's id)
            designId = hasDesign ? designId : null;
            // the order's own status as DeepCarve says it (Q3, 2026-12-07): the list's "status" is the real status, the same
            // word as order_status in the order detail (docs\QuoteIntegration-2026-12-07.md section 8). Draft only when
            // DeepCarve gives none.
            var status = SiteStatus(rawStatus) ?? Draft;

            var order = new OrderSummary
            {
                OrderId = id,
                FamilyLastName = Clean(Str(row["family_name"]) ?? Str(row["last_name"])),
                Organization = Clean(Str(row["org_name"]) ?? Str((row["organization"] as JObject)?["organization_name"])),
                Status = status,
                ReceivedOn = Date(row["created_at"]),
                DesignId = designId,
                DesignNumber = string.IsNullOrWhiteSpace(designNumber) ? null : designNumber.Trim(),
                ReferenceDesign = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(),
                DeepCarveStatus = Clean(rawStatus),
                IsSample = false
            };

            var stage = ProductionStage(rawStatus);
            var items = (row["lineItemList"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
            var used = new HashSet<int>();
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                int number = ItemNumber(it["line_item_no"]) ?? 0;
                if (number <= 0 || used.Contains(number)) number = i + 1;
                while (used.Contains(number)) number++;
                used.Add(number);
                order.Items.Add(new LineItem
                {
                    OrderId = id,
                    ItemNumber = number,
                    PieceType = Clean(Str(it["item_type"])) ?? "Piece",
                    WidthInches = Number(it["granite_length"]) ?? 0,
                    ThicknessInches = Number(it["granite_width"]) ?? 0,
                    HeightInches = Number(it["granite_height"]) ?? 0,
                    Granite = Clean(Str(it["stone_color_name"])),
                    Finishing = Clean(string.Join(", ", Names(it["finishing"]))),
                    Services = Names(it["service"]),
                    ProductionStage = stage
                });
            }
            return order;
        }

        // ---- tolerant readers ----------------------------------------------------------------------------

        /// <summary>The text of a value; null for null, objects and lists.</summary>
        public static string Str(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null || t.Type == JTokenType.Undefined || t is JContainer) return null;
            if (t.Type == JTokenType.Float) return ((double)t).ToString("R", CultureInfo.InvariantCulture);
            return t.ToString();
        }

        private static string Clean(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        /// <summary>A number, also when it is sent as text ("24", "24.50", "24 in").</summary>
        public static double? Number(JToken t)
        {
            if (t == null) return null;
            try
            {
                if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float)
                {
                    var d = (double)t;
                    return double.IsNaN(d) || double.IsInfinity(d) ? (double?)null : d;
                }
            }
            catch (Exception) { return null; }
            var s = Str(t);
            if (s == null) return null;
            var m = Regex.Match(s, @"-?\d+(\.\d+)?");
            return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;
        }

        public static int? Int(JToken t)
        {
            var d = Number(t);
            return d == null || d.Value < int.MinValue || d.Value > int.MaxValue || Math.Floor(d.Value) != d.Value ? (int?)null : (int)d.Value;
        }

        /// <summary>A line item number: 2, "2", or the last number of "0002-26-0052-2".</summary>
        private static int? ItemNumber(JToken t)
        {
            var whole = Int(t);
            if (whole != null && (t.Type == JTokenType.Integer || Regex.IsMatch(Str(t) ?? "", @"^\s*\d+\s*$"))) return whole;
            var m = Regex.Match(Str(t) ?? "", @"(\d+)\D*$");
            return m.Success && int.TryParse(m.Groups[1].Value, out var n) ? n : (int?)null;
        }

        private static DateTime? Date(JToken t)
        {
            var s = Str(t);
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim();
            // a date without a time is that calendar day, whatever the time zone
            if (Regex.IsMatch(s, @"^\d{4}-\d{2}-\d{2}$"))
                return DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : (DateTime?)null;
            if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
                return DateTime.SpecifyKind(at.LocalDateTime, DateTimeKind.Unspecified);
            return null;
        }

        private static readonly string[] NameFields =
            { "name", "finishing_name", "service_name", "finish_name", "title", "label", "description", "type", "value" };

        /// <summary>
        /// The names in a "finishing" or "service" list. Its element shape is not known: text is taken
        /// as it is, and from an object the first name-like field.
        /// </summary>
        public static List<string> Names(JToken t)
        {
            var names = new List<string>();
            if (t == null || t.Type == JTokenType.Null) return names;
            IEnumerable<JToken> elements = t is JArray a ? (IEnumerable<JToken>)a : new[] { t };
            foreach (var e in elements)
            {
                string name = null;
                if (e is JObject o)
                {
                    foreach (var f in NameFields)
                        if (!string.IsNullOrWhiteSpace(name = Str(o[f]))) break;
                    if (string.IsNullOrWhiteSpace(name))
                        name = o.Properties()
                                .Where(p => p.Name.IndexOf("name", StringComparison.OrdinalIgnoreCase) >= 0)
                                .Select(p => Str(p.Value)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
                }
                else if (e != null && e.Type == JTokenType.String) name = Str(e);
                name = Clean(name);
                if (name != null && !names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
            }
            return names;
        }
    }
}
