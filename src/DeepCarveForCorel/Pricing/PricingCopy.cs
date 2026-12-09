using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.ShapeBuilder;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Pricing
{
    /// <summary>
    /// The newest complete weekly copy of DeepCarve's price lists on this PC (written by <see cref="PricingSync"/>;
    /// docs\Pricing-Docker-Plan.md E1). Read only. It is for the Pricing docker (DeepCarve's names, which groups have a rate
    /// for an item type) and the quote note's information only: it never feeds SbPricing and never sets a price
    /// (DeepCarve's own answer to each quote is the price). A copy made for another DeepCarve address, or in a schema this
    /// add-on does not know, is not loaded.
    /// </summary>
    internal sealed class PricingCopy
    {
        internal static string DefaultRoot
            => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "pricing");

        public string Folder;
        public JObject Manifest;
        private readonly Dictionary<string, JToken> _data = new Dictionary<string, JToken>(StringComparer.OrdinalIgnoreCase);

        public DateTime? FinishedUtc
        {
            get
            {
                var s = (string)Manifest?["finishedUtc"];
                return DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d.ToUniversalTime() : (DateTime?)null;
            }
        }

        /// <summary>The current copy's folder and manifest under <paramref name="root"/> (current.json, then manifest.json
        /// only), or null (no copy, another apiBase, unknown schema, not complete).</summary>
        static (string Folder, string ManifestFile, JObject Manifest)? Current(string root, string apiBase)
        {
            apiBase = apiBase ?? DeepCarveSession.ApiBase;
            var cur = Path.Combine(root, "current.json");
            if (!File.Exists(cur)) return null;
            var c = PricingSync.Parse(File.ReadAllText(cur));
            if ((int?)c["schema"] != 1) return null;
            var name = (string)c["folder"];
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] { '\\', '/', ':' }) >= 0 || name.Contains("..")) return null;
            var folder = Path.Combine(root, name);
            var mf = Path.Combine(folder, "manifest.json");
            if (!File.Exists(mf)) return null;
            var m = PricingSync.Parse(File.ReadAllText(mf));
            if ((int?)m["schema"] != 1 || (bool?)m["complete"] != true) return null;
            if (!string.Equals((string)m["apiBase"], apiBase, StringComparison.OrdinalIgnoreCase)) return null;
            return (folder, mf, m);
        }

        /// <summary>When the current copy was finished, from its manifest alone (Request Quote's note: review, 2026-12-09,
        /// the price lists are not read for it). Null when there is no copy this add-on can use.</summary>
        internal static DateTime? FinishedUtcOf(string root, string apiBase = null)
        {
            try { var c = Current(root, apiBase); return c == null ? null : new PricingCopy { Manifest = c.Value.Manifest }.FinishedUtc; }
            catch { return null; }
        }

        // the last copy read (review, 2026-12-09: the docker asks for it several times a tab, and each read parsed every file
        // on CorelDRAW's thread). A copy folder is never changed once written (PricingSync writes it as .partial, then renames
        // it), so the folder, the address and the manifest's write time name it.
        static readonly object CacheGate = new object();
        static string _cacheKey;
        static PricingCopy _cache;

        /// <summary>The newest complete copy under <paramref name="root"/>, or null (no copy, another apiBase, unknown schema).
        /// Read once and kept while it stays the current copy. Read only: callers never change what it holds.</summary>
        internal static PricingCopy Load(string root, string apiBase = null)
        {
            try
            {
                var c = Current(root, apiBase);
                if (c == null) return null;
                var (folder, mf, m) = c.Value;
                var key = Path.GetFullPath(folder) + "|" + (apiBase ?? DeepCarveSession.ApiBase) + "|" + File.GetLastWriteTimeUtc(mf).Ticks;
                lock (CacheGate) if (_cacheKey == key && _cache != null) return _cache;
                var copy = new PricingCopy { Folder = folder, Manifest = m };
                foreach (var f in Directory.GetFiles(folder, "*.json"))
                {
                    var n = Path.GetFileName(f);
                    if (n.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)) continue;
                    var o = PricingSync.Parse(File.ReadAllText(f));
                    if ((int?)o["schema"] != 1) continue;
                    copy._data[n] = o["data"];
                }
                lock (CacheGate) { _cacheKey = key; _cache = copy; }
                return copy;
            }
            catch (Exception ex)
            {
                Log.Write("pricing: the price copy was not read: " + ex.GetType().Name);
                return null;
            }
        }

        JToken Data(string file) => _data.TryGetValue(file, out var t) ? t : null;

        static IEnumerable<JObject> Entries(JToken t)
            => (t as JArray ?? (t as JObject)?["entries"] as JArray ?? (t as JObject)?["data"] as JArray ?? ((t as JObject)?["data"] as JObject)?["entries"] as JArray ?? new JArray()).OfType<JObject>();

        public JToken ItemTypes => Data("item-types.json");
        public JToken Stones => Data("stones.json");
        public JToken Matrix => Data("price-matrix.json");
        public JToken AdjustmentTypes => Data("adjustment-types.json");
        public JToken Config => Data("config.json");

        /// <summary>DeepCarve's id of an item type by its name (CertainItemTypes' names), or null.</summary>
        public string ItemTypeId(string name) => ItemTypes == null ? null : SbSiteBook.ItemTypeId(ItemTypes, name);

        /// <summary>The finish-rates answer kept for one supplier and item type ("sup&lt;supplierId&gt;:&lt;itemTypeId&gt;").</summary>
        public JToken FinishRates(string supplierId, string itemTypeId) => (Data("finish-rates.json") as JObject)?["sup" + supplierId + ":" + itemTypeId];

        public JToken Services(string supplierId, string itemTypeId) => (Data("services.json") as JObject)?["sup" + supplierId + ":" + itemTypeId];

        IEnumerable<(string Key, JToken Value)> PerType(string file, string itemTypeId)
        {
            if (!(Data(file) is JObject o)) yield break;
            foreach (var p in o.Properties())
                if (itemTypeId == null || p.Name.EndsWith(":" + itemTypeId, StringComparison.Ordinal)) yield return (p.Name, p.Value);
        }

        static bool HasRateFor(JObject g, string itemTypeId)
            => (g["rates"] as JArray)?.OfType<JObject>().Any(r => itemTypeId == null || SbSiteBook.Str(r["itemType"], "id") == itemTypeId) == true;

        /// <summary>One DeepCarve finishing group of an item type: its id, name and finish types (names).</summary>
        public sealed class Group
        {
            public string Id, Name;
            public List<string> FinishTypes = new List<string>();
        }

        /// <summary>The finishing groups that have a rate for the item type at any supplier (one per name, the first seen).</summary>
        public List<Group> FinishGroups(string itemTypeId)
        {
            var list = new List<Group>();
            foreach (var (_, v) in PerType("finish-rates.json", itemTypeId))
                foreach (var g in Entries(v))
                {
                    var name = SbSiteBook.Str(g, "name");
                    if (name == null || !HasRateFor(g, itemTypeId)) continue;
                    var had = list.FirstOrDefault(x => SbSiteBook.SameName(x.Name, name));
                    if (had == null) list.Add(had = new Group { Id = SbSiteBook.Str(g, "id"), Name = name });
                    foreach (var ft in (g["finishTypes"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                    {
                        var fn = SbSiteBook.Str(ft, "name");
                        if (fn != null && !had.FinishTypes.Any(x => SbSiteBook.SameName(x, fn))) had.FinishTypes.Add(fn);
                    }
                }
            return list;
        }

        /// <summary>The names of the finishing groups with a rate for the item type at any supplier.</summary>
        public List<string> FinishGroupNames(string itemTypeId) => FinishGroups(itemTypeId).Select(g => g.Name).ToList();

        /// <summary>Every finishing group name in the copy, whatever its item types.</summary>
        public List<string> AllFinishGroupNames()
            => PerType("finish-rates.json", null).SelectMany(x => Entries(x.Value)).Select(g => SbSiteBook.Str(g, "name")).Where(n => n != null)
                   .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>Every finish type name (Polish, Sawn ...) in the copy.</summary>
        public List<string> FinishTypeNames()
            => PerType("finish-rates.json", null).SelectMany(x => Entries(x.Value)).SelectMany(g => (g["finishTypes"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                   .Select(f => SbSiteBook.Str(f, "name")).Where(n => n != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>Every service name in the copy (any item type, any supplier).</summary>
        public List<string> ServiceNames()
            => PerType("services.json", null).SelectMany(x => Entries(x.Value)).Select(s => SbSiteBook.Str(s, "name")).Where(n => n != null)
                   .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>One granite DeepCarve offers: its name and supplier.</summary>
        public sealed class Granite { public string Name, SupplierId, SupplierName; }

        /// <summary>Every granite and supplier in DeepCarve's stones list.</summary>
        public List<Granite> Granites()
            => Entries(Stones).Select(e => new Granite { Name = SbSiteBook.Str(e, "name"), SupplierId = SbSiteBook.Str(e, "supplierId"), SupplierName = SbSiteBook.Str(e, "supplierName") })
                   .Where(g => g.Name != null).ToList();

        /// <summary>The granite names (each once).</summary>
        public List<string> GraniteNames() => Granites().Select(g => g.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>
        /// The id-to-name and name-to-id lookups the map follows renames with (PricingMap.Rebind): finishing groups by
        /// their id, services by theirs; colours have no id of their own in the map (their supplier is checked by name).
        /// </summary>
        internal void RebindMap(PricingMap map)
        {
            if (map == null) return;
            var groups = PerType("finish-rates.json", null).SelectMany(x => Entries(x.Value)).ToList();
            var types = groups.SelectMany(g => (g["finishTypes"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>()).ToList();
            var services = PerType("services.json", null).SelectMany(x => Entries(x.Value)).ToList();
            // a finish row (key finish:...) is a finish type; a finishing row a group; a services row a service; a colour has
            // no DeepCarve id of its own in the map
            List<JObject> Of(PricingMap.Row r) => r.Tab == "services" ? services
                : r.Tab == "finishes" ? ((r.Key ?? "").StartsWith("finish:", StringComparison.Ordinal) ? types : groups) : new List<JObject>();
            map.Rebind(
                r => SbSiteBook.Str(Of(r).FirstOrDefault(g => SbSiteBook.Str(g, "id") == r.DcId), "name"),
                r => SbSiteBook.Str(Of(r).FirstOrDefault(g => SbSiteBook.SameName(SbSiteBook.Str(g, "name"), r.DcName)), "id"));
        }
    }
}
