using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DeepCarve.Corel.Production;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Connection
{
    /// <summary>One line item at a production step, as a stage tab lists it.</summary>
    public sealed class StageRow
    {
        public string Id { get; set; }
        public string Version { get; set; }
        /// <summary>2188-26-0009-1</summary>
        public string LineItem { get; set; }
        /// <summary>2188-26-0009</summary>
        public string Order { get; set; }
        public string OrderLineItemId { get; set; }
        public string Family { get; set; }
        public string Color { get; set; }
        /// <summary>"Upright 24 × 6 × 36 in": the item type and its size.</summary>
        public string Type { get; set; }
        public string Org { get; set; }
        public bool Blocked { get; set; }
        /// <summary>Whole days since <see cref="DaysFrom"/>; null when the site gives no date for it.</summary>
        public int? Days { get; set; }
        /// <summary>Which date the days count from ("at this step", "since the last change"); null with no days.</summary>
        public string DaysFrom { get; set; }
        public string CurrentStepId { get; set; }
    }

    /// <summary>A file in one document type of an order's documents.</summary>
    public sealed class DocFile
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Url { get; set; }
        public long? Size { get; set; }
        public string CreatedAt { get; set; }
    }

    /// <summary>A document type of an order's documents, with its files.</summary>
    public sealed class DocTypeFiles
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Key { get; set; }
        public string Category { get; set; }
        public List<DocFile> Files { get; set; } = new List<DocFile>();
    }

    /// <summary>
    /// The answers of DeepCarve's production calls, read without a network so the self-test can check them (seen on
    /// beta.deepcarve.online, 2026-12-09, docs\DeepCarve_API_Map.md "Production (beta only)"):
    ///   GET /api/production/steps          { entries: [ { id, kind, isAnchor, name, requireSignoff, displayOrder, ... } ] }
    ///   GET /api/production/stages/{step}  { step, facets, entries: [ { id, version, lineItemNumber, orderNumber, ... } ] }
    ///   GET /api/order-detail/{order}/documents   { documents: { groups: [ { category, types: [ { id, name, key, files } ] } ] } }
    /// Fields that are missing or of another shape are left empty, never an error.
    /// </summary>
    public static class ProductionParse
    {
        /// <summary>The steps of the production Kanban in their order (displayOrder, then as listed). A "batching" card and
        /// an entry without id or name are left out.</summary>
        public static List<StageTabsSettings.Step> ParseSteps(string body)
        {
            var list = new List<StageTabsSettings.Step>();
            var root = DeepCarveMapper.Parse(body);
            var entries = Entries(root);
            int i = 0;
            foreach (var e in entries)
            {
                i++;
                var o = (e as JObject)?["step"] as JObject ?? e as JObject;      // a Kanban card { step: {...} } or a step itself
                if (o == null) continue;
                var kind = DeepCarveMapper.Str((e as JObject)?["kind"]) ?? DeepCarveMapper.Str(o["kind"]);
                if (string.Equals(kind, "batching", StringComparison.OrdinalIgnoreCase)) continue;
                var id = DeepCarveMapper.Str(o["id"]);
                var name = DeepCarveMapper.Str(o["name"]);
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name)) continue;
                if (list.Any(s => s.Id == id)) continue;
                list.Add(new StageTabsSettings.Step
                {
                    Id = id.Trim(),
                    Name = name.Trim(),
                    Kind = kind,
                    Order = DeepCarveMapper.Int(o["displayOrder"]) ?? 100000 + i,
                    RequireSignoff = True(o["requireSignoff"])
                });
            }
            return list.Select((s, n) => new { s, n }).OrderBy(x => x.s.Order).ThenBy(x => x.n).Select(x => x.s).ToList();
        }

        // No "next step" is worked out here: each line item follows its own workflow (entries' workflow, steps'
        // workflowCount), so the step after this one in the Kanban's order may not be its next step. DeepCarve's own
        // advance call decides it when Next is added (ProductionApi.AdvanceAsync).

        /// <summary>What a list answer says about its pages; each null when the answer does not say.</summary>
        public sealed class Paging
        {
            public int? Total { get; set; }
            public int? Pages { get; set; }
            public bool? HasMore { get; set; }
        }

        /// <summary>The pages of a list answer: { pagination: { total, totalPages, hasMore ... } } (also under meta or
        /// data, and the usual other spellings).</summary>
        public static Paging ParsePaging(string body)
        {
            var root = DeepCarveMapper.Parse(body) as JObject;
            var p = new Paging();
            if (root == null) return p;
            var o = root["pagination"] as JObject ?? (root["meta"] as JObject)?["pagination"] as JObject ?? (root["data"] as JObject)?["pagination"] as JObject
                    ?? root["meta"] as JObject ?? root["pageInfo"] as JObject;
            if (o == null) return p;
            p.Total = FirstInt(o, "total", "totalCount", "totalItems", "totalEntries", "count");
            p.Pages = FirstInt(o, "totalPages", "pageCount", "pages", "lastPage");
            foreach (var k in new[] { "hasMore", "hasNextPage", "hasNext" })
                if (o[k] != null && o[k].Type == JTokenType.Boolean) { p.HasMore = (bool)o[k]; break; }
            return p;
        }

        private static int? FirstInt(JObject o, params string[] keys)
        {
            foreach (var k in keys)
            {
                var v = o[k];
                if (v != null && (v.Type == JTokenType.Integer || v.Type == JTokenType.Float || v.Type == JTokenType.String))
                {
                    var n = DeepCarveMapper.Int(v);
                    if (n != null && n.Value >= 0) return n;
                }
            }
            return null;
        }

        /// <summary>The line items of one page of GET /api/production/stages/{step}.</summary>
        public static List<StageRow> ParseStage(string body, DateTime nowUtc)
        {
            var root = DeepCarveMapper.Parse(body);
            return Entries(root).OfType<JObject>().Select(e => ParseStageRow(e, nowUtc)).Where(r => r != null).ToList();
        }

        private static readonly string[] AtStepDates = { "enteredStepAt", "stepEnteredAt", "currentStepEnteredAt", "enteredAt", "stepStartedAt", "arrivedAt", "movedAt" };
        private static readonly string[] ChangedDates = { "updatedAt", "updated_at" };

        /// <summary>One line item of a stage list; null without a line item number.</summary>
        public static StageRow ParseStageRow(JObject e, DateTime nowUtc)
        {
            if (e == null) return null;
            var line = DeepCarveMapper.Str(e["lineItemNumber"]) ?? DeepCarveMapper.Str(e["line_item_number"]);
            if (string.IsNullOrWhiteSpace(line)) return null;
            line = line.Trim();
            var order = DeepCarveMapper.Str(e["orderNumber"]) ?? DeepCarveMapper.Str(e["order_number"]);
            if (string.IsNullOrWhiteSpace(order))
            {
                var cut = line.LastIndexOf('-');
                order = cut > 0 ? line.Substring(0, cut) : line;
            }
            var typeName = Name(e["itemType"]) ?? DeepCarveMapper.Str(e["itemType"]);
            var size = SizeText(e["dimensions"] as JObject);
            var row = new StageRow
            {
                Id = DeepCarveMapper.Str(e["id"]) ?? line,
                Version = DeepCarveMapper.Str(e["version"]),
                LineItem = line,
                Order = order.Trim(),
                OrderLineItemId = DeepCarveMapper.Str(e["orderLineItemId"]),
                Family = Clean(DeepCarveMapper.Str(e["familyName"])),
                Color = Clean(Name(e["stoneColor"]) ?? DeepCarveMapper.Str(e["stoneColor"])),
                Type = Clean(string.Join(" ", new[] { typeName, size }.Where(x => !string.IsNullOrWhiteSpace(x)))),
                Org = Clean(Name(e["organization"]) ?? DeepCarveMapper.Str(e["organization"])),
                Blocked = (e["blockers"] is JArray b && b.Count > 0) || True(e["blocked"]),
                CurrentStepId = DeepCarveMapper.Str(e["currentStepId"])
            };
            foreach (var pair in new[] { Tuple.Create(AtStepDates, "at this step"), Tuple.Create(ChangedDates, "since the last change") })
            {
                foreach (var f in pair.Item1)
                {
                    var when = Date(e[f]);
                    if (when == null) continue;
                    row.Days = Math.Max(0, (int)Math.Floor((nowUtc - when.Value).TotalDays));
                    row.DaysFrom = pair.Item2;
                    break;
                }
                if (row.Days != null) break;
            }
            return row;
        }

        /// <summary>"24 × 6 × 36 in" from { length, width, height } (sizes DeepCarve leaves out are left out); null with none.</summary>
        public static string SizeText(JObject d)
        {
            if (d == null) return null;
            var parts = new[] { "length", "width", "height" }
                .Select(k => DeepCarveMapper.Number(d[k])).Where(v => v != null && v.Value > 0)
                .Select(v => Math.Round(v.Value, 3).ToString("0.###", CultureInfo.InvariantCulture)).ToList();
            return parts.Count == 0 ? null : string.Join(" × ", parts) + " in";
        }

        /// <summary>Every document type of an order's documents, with its files. A type without files has an empty list.
        /// A type whose files list is missing or empty takes the files of its versions that have an address.</summary>
        public static List<DocTypeFiles> ParseDocTypes(string body)
        {
            var list = new List<DocTypeFiles>();
            var root = DeepCarveMapper.Parse(body);
            var groups = (root?["documents"] as JObject)?["groups"] as JArray
                         ?? ((root?["data"] as JObject)?["documents"] as JObject)?["groups"] as JArray
                         ?? root?["groups"] as JArray;
            if (groups == null) return list;
            foreach (var g in groups.OfType<JObject>())
            {
                var cat = Clean(DeepCarveMapper.Str(g["category"]));
                foreach (var t in (g["types"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    var name = Clean(DeepCarveMapper.Str(t["name"]));
                    if (name == null) continue;
                    var type = new DocTypeFiles { Id = DeepCarveMapper.Str(t["id"]), Name = name, Key = Clean(DeepCarveMapper.Str(t["key"])), Category = cat };
                    foreach (var f in (t["files"] as JArray ?? new JArray()).OfType<JObject>())
                    {
                        var file = File(f);
                        if (file != null) type.Files.Add(file);
                    }
                    if (type.Files.Count == 0)
                        foreach (var v in (t["versions"] as JArray ?? new JArray()).OfType<JObject>())
                        {
                            var file = File(v);
                            if (file != null && file.Url != null) type.Files.Add(file);
                        }
                    list.Add(type);
                }
            }
            return list;
        }

        private static readonly string[] FileNames = { "name", "fileName", "file_name", "originalName", "original_name", "filename", "title" };
        private static readonly string[] FileUrls = { "url", "fileUrl", "file_url", "downloadUrl", "download_url", "signedUrl", "signed_url", "link", "location" };

        private static DocFile File(JObject f)
        {
            var inner = f["file"] as JObject ?? f["media"] as JObject;    // { file: { ... } } on some answers
            JToken Pick(string[] keys)
            {
                foreach (var k in keys) { var v = f[k] ?? inner?[k]; if (DeepCarveMapper.Str(v) != null) return v; }
                return null;
            }
            var url = DeepCarveMapper.Str(Pick(FileUrls));
            if (url != null && !Uri.TryCreate(url, UriKind.Absolute, out _)) url = null;
            var name = Clean(DeepCarveMapper.Str(Pick(FileNames)));
            if (name == null && url != null)
            {
                try { name = Uri.UnescapeDataString(System.IO.Path.GetFileName(new Uri(url).AbsolutePath)); } catch { name = null; }
                name = Clean(name);
            }
            var id = DeepCarveMapper.Str(f["id"] ?? f["fileId"] ?? f["mediaId"] ?? inner?["id"]);
            if (name == null && id == null) return null;
            var size = DeepCarveMapper.Number(f["size"] ?? f["fileSize"] ?? f["file_size"] ?? f["bytes"] ?? inner?["size"]);
            return new DocFile
            {
                Id = id ?? name,
                Name = name ?? ("file " + id),
                Url = url,
                Size = size == null ? (long?)null : (long)size.Value,
                CreatedAt = DeepCarveMapper.Str(f["createdAt"] ?? f["created_at"] ?? f["uploadedAt"] ?? f["uploaded_at"] ?? inner?["createdAt"])
            };
        }

        /// <summary>
        /// The body of the call that moves a line item to the next step. NOT KNOWN YET (the beta stage page's call was
        /// not seen, 2026-12-09): this is the shape it is expected to have, with the entry's version for the site's check
        /// that nobody else moved it meanwhile. <see cref="ProductionApi.AdvanceAsync"/> does not send it until the call
        /// is confirmed.
        /// </summary>
        public static JObject BuildAdvanceBody(StageRow row, StageTabsSettings.Step next, bool signoff)
        {
            var body = new JObject { ["version"] = VersionToken(row?.Version) };
            if (next != null) body["toStepId"] = next.Id;
            if (signoff) body["signoff"] = true;
            return body;
        }

        private static JToken VersionToken(string v)
            => long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? (JToken)n : v == null ? JValue.CreateNull() : (JToken)v;

        /// <summary>What a refusal of a production call says, read the way the site's own client reads it (code, error,
        /// details, requestId). A 404 whose body is not the site's JSON ("Cannot GET") is "no-kanban".</summary>
        public static ApiProblem Problem(int status, string body)
        {
            var root = DeepCarveMapper.Parse(body) as JObject;
            var p = new ApiProblem
            {
                Status = status,
                Code = root == null ? null : DeepCarveMapper.Str(root["code"]),
                Error = root == null ? null : DeepCarveMapper.Message(body),
                RequestId = root == null ? null : DeepCarveMapper.Str(root["requestId"])
            };
            if (status == 404 && (root == null || (body ?? "").IndexOf("Cannot GET", StringComparison.OrdinalIgnoreCase) >= 0)) p.Code = "no-kanban";
            return p;
        }

        public sealed class ApiProblem
        {
            public int Status { get; set; }
            public string Code { get; set; }
            public string Error { get; set; }
            public string RequestId { get; set; }
        }

        // ---- helpers -----------------------------------------------------------------------------------

        private static IEnumerable<JToken> Entries(JToken root)
        {
            if (root is JArray a) return a;
            var o = root as JObject;
            if (o == null) return Enumerable.Empty<JToken>();
            return o["entries"] as JArray ?? (o["data"] as JObject)?["entries"] as JArray ?? (o["data"] as JObject)?["cards"] as JArray
                   ?? o["data"] as JArray ?? o["items"] as JArray ?? (IEnumerable<JToken>)Enumerable.Empty<JToken>();
        }

        private static string Name(JToken t) => t is JObject o ? DeepCarveMapper.Str(o["name"]) : null;

        private static bool True(JToken t) => t != null && t.Type == JTokenType.Boolean && (bool)t;

        private static string Clean(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private static DateTime? Date(JToken t)
        {
            if (t != null && t.Type == JTokenType.Date) return ((DateTime)t).ToUniversalTime();
            var s = DeepCarveMapper.Str(t);
            if (string.IsNullOrWhiteSpace(s)) return null;
            return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at.UtcDateTime : (DateTime?)null;
        }
    }
}
