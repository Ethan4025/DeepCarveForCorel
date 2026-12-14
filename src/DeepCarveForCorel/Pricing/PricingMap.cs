using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Pricing
{
    /// <summary>
    /// The shop's own matches from the Pricing docker (docs\Pricing-Docker-Plan.md B4, E2.5): our colours, finishes and
    /// services to DeepCarve's names. One shop-wide file, Pricing\pricing-map.json in the shop folder
    /// (<see cref="ToolSettings.ShopFile"/>; this PC's own copy when there is no shop folder). Anyone may change it (owner,
    /// 2026-12-09). A row keeps DeepCarve's id and name; when DeepCarve renames a group or re-makes it with a new id, the row
    /// follows it by id or by name and says "DeepCarve renamed this".
    /// With no file, or an empty one, nothing changes: every quote uses the built-in rules (PricingMapDefaults) exactly as
    /// before. The map never holds a price.
    /// </summary>
    internal sealed class PricingMap
    {
        internal const int Schema = 1;
        internal const string ShopRelative = "Pricing\\pricing-map.json";
        internal const string Renamed = "DeepCarve renamed this";
        internal const string NotSentWhy = "Set to Not sent in the Pricing docker: add it on the quote in DeepCarve.";

        /// <summary>One match. Tab: colours, finishes or services. NotSent: the shop chose "Not sent: add it on the quote in DeepCarve".</summary>
        internal sealed class Row
        {
            public string Tab, ItemType, Key, Name;
            public string DcName, DcId, DcSupplierId, DcSupplierName;
            public bool NotSent;
            /// <summary>Set when loaded against the price copy: the id or name moved in DeepCarve (not saved).</summary>
            public string Flag;
        }

        public List<Row> Rows = new List<Row>();
        /// <summary>The file's updatedUtc as read: the optimistic check on save (another PC may have changed it).</summary>
        public string Since;
        public string Path;

        internal static string LocalPath(string localRoot)
            => System.IO.Path.Combine(localRoot ?? DefaultLocalRoot, "pricing-map.json");

        internal static string DefaultLocalRoot
            => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel");

        /// <summary>The map's file: the shop folder's when there is one (refuses forEdit when the share is offline), else this PC's.</summary>
        internal static string FilePath(bool forEdit) => ToolSettings.ShopFile(ShopRelative, LocalPath(null), forEdit);

        static string Norm(string s) => (s ?? "").Trim();

        // ------------------------------------------------------------------ read and write

        /// <summary>The map in <paramref name="path"/>; an empty map when there is no file. A file that cannot be read is
        /// an empty map too (the built-in rules), with one log line.</summary>
        internal static PricingMap Load(string path)
        {
            var m = new PricingMap { Path = path };
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return m;
                var o = PricingSync.Parse(File.ReadAllText(path));
                var schema = (int?)o["schema"] ?? 1;
                if (schema != Schema) { Log.Write("pricing: pricing-map.json has another schema (" + schema + "): the built-in rules are used"); return m; }
                m.Since = (string)o["updatedUtc"];
                foreach (var r in (o["colours"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                    m.Rows.Add(new Row { Tab = "colours", Key = (string)r["builderId"], Name = (string)r["builderName"], DcName = (string)r["dcName"], DcId = (string)r["dcId"],
                                         DcSupplierId = (string)r["dcSupplierId"], DcSupplierName = (string)r["dcSupplierName"], NotSent = (bool?)r["notSent"] == true });
                foreach (var r in (o["finishes"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                    m.Rows.Add(new Row { Tab = "finishes", ItemType = (string)r["itemType"] ?? "", Key = (string)r["key"], Name = (string)r["builderName"],
                                         DcName = (string)r["dcName"], DcId = (string)r["dcId"], NotSent = (bool?)r["notSent"] == true });
                foreach (var r in (o["services"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                    m.Rows.Add(new Row { Tab = "services", Key = (string)r["builder"], Name = (string)r["builderName"], DcName = (string)r["dcName"], DcId = (string)r["dcId"],
                                         NotSent = (bool?)r["notSent"] == true });
                m.Rows.RemoveAll(r => string.IsNullOrWhiteSpace(r.Key) || (!r.NotSent && string.IsNullOrWhiteSpace(r.DcName)));
                if (m.Rows.RemoveAll(OldSandblast) > 0) Log.Write("pricing: round 11's sandblast match left out (sandblast is now by the square foot)");
            }
            catch (Exception ex)
            {
                Log.Write("pricing: pricing-map.json not read, the built-in rules are used: " + ex.GetType().Name);
                m.Rows.Clear();
            }
            return m;
        }

        /// <summary>Round 11's row label for the sandblast service (square inches on faces other than the front).</summary>
        internal const string OldSandblastLabel = "Sandblast design on other faces";

        /// <summary>
        /// Review (owner, 2026-12-09): a services "sandblast" row matched or set to Not sent for round 11's meaning (its label
        /// "Sandblast design on other faces", or the placeholder service "Sandblast - Additional Face") is left out, so the
        /// square-foot rule uses DeepCarve's "Sandblast" until the shop matches the row again. Pure.
        /// </summary>
        internal static bool OldSandblast(Row r)
            => r != null && r.Tab == "services" && Norm(r.Key) == "sandblast"
               && (string.Equals(Norm(r.Name), OldSandblastLabel, StringComparison.OrdinalIgnoreCase)
                   || string.Equals(Norm(r.DcName), SbArt.Config.OldSandblast, StringComparison.OrdinalIgnoreCase));

        internal JObject ToJson(string updatedUtc)
        {
            JArray Of(string tab, Func<Row, JObject> f) => new JArray(Rows.Where(r => r.Tab == tab).Select(f));
            return new JObject
            {
                ["schema"] = Schema,
                ["version"] = 1,
                ["updatedUtc"] = updatedUtc,
                ["colours"] = Of("colours", r => new JObject { ["builderId"] = r.Key, ["builderName"] = r.Name, ["dcName"] = r.DcName, ["dcId"] = r.DcId,
                                                                ["dcSupplierId"] = r.DcSupplierId, ["dcSupplierName"] = r.DcSupplierName, ["notSent"] = r.NotSent, ["state"] = r.NotSent ? "notSent" : "confirmed" }),
                ["finishes"] = Of("finishes", r => new JObject { ["itemType"] = r.ItemType ?? "", ["key"] = r.Key, ["builderName"] = r.Name, ["dcName"] = r.DcName, ["dcId"] = r.DcId,
                                                                  ["notSent"] = r.NotSent, ["state"] = r.NotSent ? "notSent" : "confirmed" }),
                ["services"] = Of("services", r => new JObject { ["builder"] = r.Key, ["builderName"] = r.Name, ["dcName"] = r.DcName, ["dcId"] = r.DcId,
                                                                  ["notSent"] = r.NotSent, ["state"] = r.NotSent ? "notSent" : "confirmed" })
            };
        }

        /// <summary>The words when another PC saved the map after this one read it.</summary>
        internal const string ChangedElsewhere = "Another PC changed the pricing matches after this PC read them. The newest ones are shown now. Make your change again.";

        /// <summary>
        /// Saves the map to <see cref="Path"/>: refused (ToolStop) when the file on disk is not the one this map was read
        /// from (another PC saved in between). Written beside the file, then swapped in. Returns the new updatedUtc.
        /// </summary>
        internal string Save(DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(Path)) throw new ToolStop("The pricing matches have no file to be saved in.");
            var onDisk = File.Exists(Path) ? Load(Path).Since : null;
            if ((onDisk ?? "") != (Since ?? "")) throw new ToolStop(ChangedElsewhere);
            var stamp = nowUtc.ToString("o");
            if (stamp == Since) stamp = nowUtc.AddTicks(1).ToString("o");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            var tmp = Path + ".tmp";
            File.WriteAllText(tmp, ToJson(stamp).ToString(Formatting.Indented));
            if (File.Exists(Path)) File.Replace(tmp, Path, null);
            else File.Move(tmp, Path);
            Since = stamp;
            return stamp;
        }

        // ------------------------------------------------------------------ changing it (the docker)

        Row Find(string tab, string itemType, string key)
            => Rows.FirstOrDefault(r => r.Tab == tab && Norm(r.ItemType) == Norm(itemType) && string.Equals(Norm(r.Key), Norm(key), StringComparison.Ordinal));

        /// <summary>Sets (or replaces) one row. dcName null with notSent false is refused by the caller.</summary>
        internal void Set(Row row)
        {
            var had = Find(row.Tab, row.ItemType, row.Key);
            if (had != null) Rows.Remove(had);
            Rows.Add(row);
        }

        internal bool Clear(string tab, string itemType, string key)
        {
            var had = Find(tab, itemType, key);
            return had != null && Rows.Remove(had);
        }

        // ------------------------------------------------------------------ resolving (the quote)

        /// <summary>What a confirmed row says: a DeepCarve name (and id, supplier), or Not sent.</summary>
        internal sealed class Hit
        {
            public string Name, Id, SupplierId, SupplierName, Flag;
            public bool NotSent;
        }

        static Hit HitOf(Row r) => r == null ? null : new Hit { Name = r.DcName, Id = r.DcId, SupplierId = r.DcSupplierId, SupplierName = r.DcSupplierName, NotSent = r.NotSent, Flag = r.Flag };

        /// <summary>
        /// A finishing row for a DeepCarve item type: <paramref name="kind"/> face, top, end, edge, addition (key as
        /// PricingMapDefaults.RowOf), or "finish" (key "finish:&lt;builder finish id&gt;", any item type; then
        /// <paramref name="finish"/> is the builder finish id). Null when the shop has no row: the built-in rule then.
        /// </summary>
        internal Hit Resolve(string itemType, string kind, string key, string finish)
        {
            if (kind == "finish")
            {
                var id = Norm(finish ?? (key ?? "").Replace("finish:", ""));
                return HitOf(Find("finishes", itemType, "finish:" + id) ?? Find("finishes", "", "finish:" + id));
            }
            return HitOf(Find("finishes", itemType, key));
        }

        /// <summary>A colour row: by the builder's granite id, else by its name.</summary>
        internal Hit Colour(string builderId, string builderName)
        {
            var r = builderId == null ? null : Find("colours", null, builderId);
            if (r == null && builderName != null)
                r = Rows.FirstOrDefault(x => x.Tab == "colours" && SbSiteBook.SameName(x.Name, builderName));
            return HitOf(r);
        }

        /// <summary>A services row by our key (starburst, sandblast, etch-corner, etch-scene-small, etch-scene-large, etch-custom,
        /// etch-custom-corner, band, band-shape).</summary>
        internal Hit Service(string key) => HitOf(Find("services", null, key));

        /// <summary>The services row of a DeepCarve service name as the built-in rules call it (e.g. "Starburst").</summary>
        internal Hit ServiceByBuiltIn(string builtInName, SbArt.Config c)
        {
            foreach (var s in PricingMapDefaults.Services(c))
                if (SbSiteBook.SameName(s.BuiltIn, builtInName)) return Service(s.Key);
            return null;
        }

        /// <summary>The sandblast and etching service names with the shop's confirmed rows put in (Not sent: an empty name,
        /// which SbArt never finds, so the note says it is not on the quote). A copy: <paramref name="c"/> is not changed.</summary>
        internal SbArt.Config Apply(SbArt.Config c)
        {
            c = c ?? new SbArt.Config();
            var o = c.Copy();   // the shop's prices (owner, 2026-12-09) come along unchanged: the map never holds a price
            string Of(string key, string had) { var h = Service(key); return h == null ? had : h.NotSent ? "" : h.Name; }
            o.Sandblast = Of("sandblast", o.Sandblast);
            o.Corner = Of("etch-corner", o.Corner);
            o.SceneSmall = Of("etch-scene-small", o.SceneSmall);
            o.SceneLarge = Of("etch-scene-large", o.SceneLarge);
            o.Custom = Of("etch-custom", o.Custom);
            o.CustomCorner = Of("etch-custom-corner", o.CustomCorner);
            o.Band = Of("band", o.Band);
            o.BandShape = Of("band-shape", o.BandShape);
            return o;
        }

        /// <summary>
        /// Follows DeepCarve's renames with the price copy: a row whose id is in the copy under another name takes that name;
        /// a row whose id is gone but whose name is there takes the new id. Both are flagged "DeepCarve renamed this".
        /// <paramref name="byId"/> and <paramref name="byName"/> give a row's DeepCarve name for its id and id for its name
        /// (null: unknown). Not saved: the next save keeps the new id and name.
        /// </summary>
        internal void Rebind(Func<Row, string> byId, Func<Row, string> byName)
        {
            foreach (var r in Rows.Where(x => !x.NotSent))
            {
                var nameNow = r.DcId == null ? null : byId?.Invoke(r);
                if (nameNow != null)
                {
                    if (!SbSiteBook.SameName(nameNow, r.DcName)) { r.DcName = nameNow; r.Flag = Renamed; }
                    continue;
                }
                var idNow = byName?.Invoke(r);
                if (idNow != null && idNow != r.DcId && r.DcId != null) { r.DcId = idNow; r.Flag = Renamed; }
            }
        }

        /// <summary>
        /// The map for Request Quote: the shop's file followed through the price copy (renames), or null (the built-in rules)
        /// when it cannot be read. Never throws.
        /// </summary>
        internal static PricingMap ForQuote()
        {
            try
            {
                var m = Load(FilePath(false));
                if (m.Rows.Count == 0) return null;
                try { PricingCopy.Load(PricingCopy.DefaultRoot)?.RebindMap(m); } catch (Exception ex) { Log.Write("pricing: matches not checked against the price copy: " + ex.GetType().Name); }
                return m;
            }
            catch (Exception ex) { Log.Write("pricing: the shop's matches were not read, the built-in rules are used: " + ex.GetType().Name); return null; }
        }
    }
}
