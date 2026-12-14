using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Pricing
{
    /// <summary>
    /// The Pricing docker's calls (ui\pricing.html; docs\Pricing-Docker-Plan.md E2): hello, status, syncNow, list, options,
    /// setMatch, clearMatch. The page shows the shop's table of our colours, finishes and services against DeepCarve's
    /// names; anyone may change it (owner, 2026-12-09). Nothing here writes to DeepCarve: Sync now only READS (PricingSync),
    /// and a match is saved in the shop's own file (PricingMap). Every folder comes through <see cref="Env"/>, so the
    /// self-tests use a temporary folder and a fake client.
    /// </summary>
    internal static class PricingHost
    {
        /// <summary>Where the copy and the map are, and the DeepCarve client (the self-tests give their own).</summary>
        internal sealed class Env
        {
            public string CopyRoot;
            /// <summary>The map's file; null: the shop folder's (PricingMap.FilePath).</summary>
            public string MapPath;
            public string ApiBase;
            public Func<PricingSync.Client> Client;
            public Func<DateTime> Now = () => DateTime.UtcNow;
            /// <summary>The granite library's granites (id, name) besides the builder's own; null: none.</summary>
            public Func<List<(string Id, string Name)>> Library;
        }

        internal static Env Live() => new Env
        {
            CopyRoot = PricingCopy.DefaultRoot,
            Client = () => new PricingSync.LiveClient(),
            Library = LibraryGranites
        };

        // the granite library's granites, as the Shape Builder names them (lib-...; SbGranites.BridgeList)
        static List<(string Id, string Name)> LibraryGranites()
        {
            var list = new List<(string, string)>();
            try
            {
                var o = JObject.FromObject(SbGranites.BridgeList());
                foreach (var g in (o["granites"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                {
                    var name = (string)g["name"];
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var id = (string)g["builderId"];
                    list.Add((string.IsNullOrWhiteSpace(id) ? "lib-" + Slug(name) : id, name.Trim()));
                }
            }
            catch (Exception ex) { Log.Write("pricing: granite library not read: " + ex.GetType().Name); }
            return list;
        }

        static string Slug(string s) => new string((s ?? "").ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');

        internal static bool IsAsync(string action) => action == "syncNow";

        static string MapPath(Env env, bool forEdit) => env.MapPath ?? PricingMap.FilePath(forEdit);

        static PricingCopy Copy(Env env) => PricingCopy.Load(env.CopyRoot, env.ApiBase);

        internal const string NoCopy = "There is no copy of DeepCarve's prices on this PC yet. Sign in to DeepCarve, then press Sync now.";

        /// <summary>The words for "Not sent" in the drop-down (owner, 2026-12-09).</summary>
        internal const string NotSentChoice = "Not sent: add it on the quote in DeepCarve";

        // ------------------------------------------------------------------ calls

        internal static async Task<object> CallAsync(string action, JObject args, Env env)
        {
            if (action != "syncNow") return Call(action, args, env);
            if (PricingSync.Running) throw new ToolStop(PricingSync.AlreadyRunning);
            var problem = await PricingSync.RunAsync(env.Client(), env.CopyRoot, CancellationToken.None, env.ApiBase);
            var s = PricingSync.Status(env.CopyRoot, env.ApiBase);
            return new { ok = problem == null, problem, words = PricingSync.Words(s) };
        }

        internal static object Call(string action, JObject args, Env env)
        {
            args = args ?? new JObject();
            switch (action)
            {
                case "hello":
                case "status":
                {
                    var s = PricingSync.Status(env.CopyRoot, env.ApiBase);
                    return new { words = PricingSync.Words(s), running = s.Running, hasCopy = s.LastGoodUtc != null, lastGoodUtc = s.LastGoodUtc?.ToString("o"), gaps = s.Gaps, notSent = NotSentChoice };
                }
                case "list": return List((string)args["tab"], args, env);
                case "options": return Options((string)args["tab"], (string)args["itemType"], env);
                case "setMatch": return Set(args, env);
                case "clearMatch": return Clear(args, env);
                default: throw new ToolStop("The Pricing docker does not know \"" + action + "\".");
            }
        }

        // ------------------------------------------------------------------ list

        static JObject Row(string tab, string itemType, string key, string name, string kind)
            => new JObject { ["tab"] = tab, ["itemType"] = itemType ?? "", ["key"] = key, ["name"] = name, ["kind"] = kind };

        static void Confirmed(JObject r, PricingMap.Row m)
        {
            r["state"] = "confirmed";
            r["dcName"] = m.NotSent ? null : m.DcName;
            r["dcSupplierName"] = m.DcSupplierName;
            r["notSent"] = m.NotSent;
            if (m.Flag != null) r["flag"] = m.Flag;
        }

        static int Order(JObject r) => (string)r["state"] == "unmatched" ? 0 : (string)r["state"] == "builtin" ? 1 : 2;

        /// <summary>The rows of one tab, unmatched first (red), then built in (yellow), then confirmed (green). Pure apart from the files.</summary>
        internal static object List(string tab, JObject args, Env env)
        {
            var copy = Copy(env);
            var map = PricingMap.Load(MapPath(env, false));
            copy?.RebindMap(map);
            var rows = new List<JObject>();
            switch (tab)
            {
                case "colours": rows = Colours(args, copy, map, env); break;
                case "finishes": rows = Finishes(copy, map); break;
                case "services": rows = Services(copy, map); break;
                default: throw new ToolStop("The Pricing docker has no \"" + tab + "\" tab.");
            }
            var sorted = rows.Select((r, i) => (r, i)).OrderBy(x => Order(x.r)).ThenBy(x => x.i).Select(x => x.r).ToList();
            return new { tab, rows = sorted, hasCopy = copy != null, since = map.Since, noCopy = copy == null ? NoCopy : null };
        }

        static List<JObject> Colours(JObject args, PricingCopy copy, PricingMap map, Env env)
        {
            var ours = new List<(string Id, string Name)>();
            foreach (var g in (args["granites"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
            {
                var id = (string)g["id"]; var name = (string)g["name"];
                if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name)) ours.Add((id.Trim(), name.Trim()));
            }
            foreach (var g in env.Library?.Invoke() ?? new List<(string, string)>())
                if (!ours.Any(o => o.Id == g.Id || SbSiteBook.SameName(o.Name, g.Name))) ours.Add(g);
            var dc = copy?.Granites() ?? new List<PricingCopy.Granite>();
            var rows = new List<JObject>();
            foreach (var (id, name) in ours)
            {
                var r = Row("colours", null, id, name, "colour");
                var m = map.Rows.FirstOrDefault(x => x.Tab == "colours" && x.Key == id);
                var same = dc.Where(g => SbSiteBook.SameName(g.Name, name)).ToList();
                if (m != null) Confirmed(r, m);
                else if (copy == null || same.Count > 0)
                {
                    // the built-in rule: the granite of the same name (the preferred supplier at quote time)
                    r["state"] = "builtin";
                    r["dcName"] = name;
                    if (same.Count == 1) r["dcSupplierName"] = same[0].SupplierName;
                }
                else { r["state"] = "unmatched"; r["why"] = "DeepCarve has no granite called " + name; }
                rows.Add(r);
            }
            return rows;
        }

        static List<JObject> Finishes(PricingCopy copy, PricingMap map)
        {
            var rows = new List<JObject>();
            foreach (var type in PricingMapDefaults.ItemTypes)
            {
                var typeId = copy?.ItemTypeId(type);
                var groups = copy == null ? null : copy.FinishGroupNames(typeId);
                foreach (var c in PricingMapDefaults.Catalogue(type))
                {
                    var r = Row("finishes", type, c.Key, c.Name, c.Kind);
                    var pick = PricingMapDefaults.BuiltIn(type, c.Ask, c.Shape);
                    if (pick.Factor != 1) r["factorNote"] = "x " + pick.Factor.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " when sent as Straight Side (owner rule), also when the shop picks Straight Side here: said in the quote note, never multiplied";
                    var m = map.Rows.FirstOrDefault(x => x.Tab == "finishes" && (x.ItemType ?? "") == type && x.Key == c.Key);
                    if (m != null) { Confirmed(r, m); rows.Add(r); continue; }
                    // owner, 2026-12-09: a 2" margin on a Tablet costs nothing and is never sent (not a missing DeepCarve rate)
                    if (pick.Why == PricingMapDefaults.NoCharge) { r["state"] = "builtin"; r["dcName"] = "No charge (not sent)"; r["info"] = pick.Why; rows.Add(r); continue; }
                    if (pick.Why != null) { r["state"] = "unmatched"; r["why"] = pick.Why; rows.Add(r); continue; }
                    var found = groups == null ? pick.Groups.FirstOrDefault() : pick.Groups.FirstOrDefault(g => groups.Any(x => SbSiteBook.SameName(x, g)));
                    if (found != null) { r["state"] = "builtin"; r["dcName"] = found; }
                    else
                    {
                        r["state"] = "unmatched";
                        r["noRate"] = "DeepCarve has no " + type + " rate for " + string.Join(" or ", pick.Groups);
                    }
                    rows.Add(r);
                }
            }
            // the builder's finishes (any item type): DeepCarve's finish type
            var types = copy?.FinishTypeNames();
            foreach (var f in PricingMapDefaults.Finishes)
            {
                var r = Row("finishes", "", "finish:" + f.Id, "Finish: " + f.Name, "finish");
                var m = map.Rows.FirstOrDefault(x => x.Tab == "finishes" && (x.ItemType ?? "") == "" && x.Key == "finish:" + f.Id);
                var builtIn = SbSiteBook.FinishType(f.Id);
                if (m != null) Confirmed(r, m);
                else if (builtIn != null && (types == null || types.Any(t => SbSiteBook.SameName(t, builtIn)))) { r["state"] = "builtin"; r["dcName"] = builtIn; }
                else { r["state"] = "unmatched"; r["why"] = "DeepCarve has no finish type called " + (builtIn ?? f.Name); }
                rows.Add(r);
            }
            return rows;
        }

        static List<JObject> Services(PricingCopy copy, PricingMap map)
        {
            var names = copy?.ServiceNames();
            var rows = new List<JObject>();
            var config = SbArt.Config.FromSettings();
            foreach (var s in PricingMapDefaults.Services(config))
            {
                var r = Row("services", null, s.Key, s.Name, "service");
                var info = ShopInfo(s.Key, config);
                if (info != null) r["info"] = info;
                var m = map.Rows.FirstOrDefault(x => x.Tab == "services" && x.Key == s.Key);
                // owner, 2026-12-09: the Custom Corner etching is also found under the DeepCarve service's old names
                var tried = s.Key == "etch-custom-corner" ? SbArt.Config.CustomCornerNames(s.BuiltIn).ToList() : new List<string> { s.BuiltIn };
                var hit = names == null ? s.BuiltIn : tried.Select(t => names.FirstOrDefault(n => SbSiteBook.SameName(n, t))).FirstOrDefault(n => n != null);
                if (m != null) Confirmed(r, m);
                else if (!string.IsNullOrWhiteSpace(s.BuiltIn) && hit != null) { r["state"] = "builtin"; r["dcName"] = hit; }
                else { r["state"] = "unmatched"; r["why"] = "DeepCarve has no service called " + s.BuiltIn; }
                rows.Add(r);
            }
            return rows;
        }

        /// <summary>
        /// The shop's own price of a services row, read only (owner, 2026-12-09: sandblast $151 a square foot, minimum $280;
        /// an etching in the design $350). It is set in Settings and only said in the quote note: DeepCarve's price wins. Pure.
        /// </summary>
        internal static string ShopInfo(string key, SbArt.Config c)
        {
            c = c ?? new SbArt.Config();
            string D(double v) => "$" + v.ToString("#,0.##", System.Globalization.CultureInfo.InvariantCulture);
            switch (key)
            {
                case "sandblast":
                    return "Shop rate (read only, Settings): " + D(c.SandblastRate) + " a square foot, minimum " + D(c.SandblastMin) +
                           " a piece; a piece with only a family name keeps the family name's price. Said in the quote note; DeepCarve's own price wins";
                case "etch-custom-corner":
                    return "Shop price (read only, Settings): " + D(c.CustomCornerPrice) + " a piece with an etching, a corner etching too (it replaces Corner Artwork). Said in the quote note; DeepCarve's own price wins";
                // owner, 2026-12-14 (band builder, answer 6): a sunk band by its running length
                case "band":
                    return "By the linear foot: each sunk band's running length (a wrapped band once, round every face it covers). Shop rate (read only, Settings): "
                           + (c.BandRate > 0 ? D(c.BandRate) + " a linear foot" : "not set") + ". Said in the quote note; DeepCarve's own price wins";
                case "band-shape":
                    return "By the linear foot: a band with Shape carved ticked in the Band window. Shop rate (read only, Settings): "
                           + (c.BandShapeRate > 0 ? D(c.BandShapeRate) + " a linear foot" : "not set") + ". Said in the quote note; DeepCarve's own price wins";
                default: return null;
            }
        }

        // ------------------------------------------------------------------ options (DeepCarve's names only)

        /// <summary>The DeepCarve names offered in the drop-down of one tab (finishes: only groups with a rate for the item type).</summary>
        internal static object Options(string tab, string itemType, Env env)
        {
            var copy = Copy(env);
            if (copy == null) return new { names = new object[0], noCopy = NoCopy, notSent = NotSentChoice };
            switch (tab)
            {
                case "colours":
                    return new
                    {
                        names = copy.Granites().Select(g => new { name = g.Name, supplierId = g.SupplierId, supplierName = g.SupplierName, label = g.Name + (g.SupplierName != null ? " (" + g.SupplierName + ")" : "") }).ToList(),
                        notSent = NotSentChoice
                    };
                case "finishes":
                    if (string.IsNullOrEmpty(itemType)) return new { names = copy.FinishTypeNames().Select(n => new { name = n, label = n }).ToList(), notSent = NotSentChoice };
                    var typeId = copy.ItemTypeId(itemType);
                    if (typeId == null) return new { names = new object[0], noCopy = "DeepCarve has no item type called " + itemType + " in the copy.", notSent = NotSentChoice };
                    return new { names = copy.FinishGroupNames(typeId).Select(n => new { name = n, label = n }).ToList(), notSent = NotSentChoice };
                case "services":
                    return new { names = copy.ServiceNames().Select(n => new { name = n, label = n }).ToList(), notSent = NotSentChoice };
                default: throw new ToolStop("The Pricing docker has no \"" + tab + "\" tab.");
            }
        }

        // ------------------------------------------------------------------ set and clear

        static PricingMap ForEdit(JObject args, Env env)
        {
            var map = PricingMap.Load(MapPath(env, true));
            var since = (string)args["since"];
            if (args["since"] != null && (since ?? "") != (map.Since ?? "")) throw new ToolStop(PricingMap.ChangedElsewhere);
            // a row whose DeepCarve id or name moved is saved with the new ones (review, 2026-12-09; E2.5), so the
            // "DeepCarve renamed this" flag goes once the change is saved
            try { Copy(env)?.RebindMap(map); } catch (Exception ex) { Log.Write("pricing: matches not checked against the price copy: " + ex.GetType().Name); }
            return map;
        }

        static object Set(JObject args, Env env)
        {
            string tab = (string)args["tab"], itemType = ((string)args["itemType"] ?? "").Trim(), key = ((string)args["key"] ?? "").Trim();
            bool notSent = (bool?)args["notSent"] == true;
            var dcName = ((string)args["dcName"] ?? "").Trim();
            if (key.Length == 0 || (tab != "colours" && tab != "finishes" && tab != "services")) throw new ToolStop("Pick a row first.");
            var copy = Copy(env);
            if (copy == null) throw new ToolStop(NoCopy);
            var row = new PricingMap.Row { Tab = tab, ItemType = tab == "finishes" ? itemType : null, Key = key, Name = ((string)args["name"] ?? "").Trim(), NotSent = notSent };
            if (!notSent)
            {
                // DeepCarve's names only (owner, 2026-12-09): a name the copy does not offer here is refused
                switch (tab)
                {
                    case "colours":
                        var supplierId = (string)args["dcSupplierId"];
                        var g = copy.Granites().FirstOrDefault(x => SbSiteBook.SameName(x.Name, dcName) && (supplierId == null || x.SupplierId == supplierId));
                        if (g == null) throw new ToolStop("DeepCarve has no granite called " + dcName + " in the copy.");
                        row.DcName = g.Name; row.DcSupplierId = g.SupplierId; row.DcSupplierName = g.SupplierName;
                        break;
                    case "finishes":
                        var names = itemType.Length == 0 ? copy.FinishTypeNames() : copy.FinishGroupNames(copy.ItemTypeId(itemType));
                        var n = names.FirstOrDefault(x => SbSiteBook.SameName(x, dcName));
                        if (n == null) throw new ToolStop(itemType.Length == 0 ? "DeepCarve has no finish type called " + dcName + "." : "DeepCarve has no " + itemType + " rate for " + dcName + ".");
                        row.DcName = n;
                        if (itemType.Length > 0) row.DcId = copy.FinishGroups(copy.ItemTypeId(itemType)).FirstOrDefault(x => SbSiteBook.SameName(x.Name, n))?.Id;
                        break;
                    default:
                        var s = copy.ServiceNames().FirstOrDefault(x => SbSiteBook.SameName(x, dcName));
                        if (s == null) throw new ToolStop("DeepCarve has no service called " + dcName + ".");
                        row.DcName = s;
                        break;
                }
            }
            var map = ForEdit(args, env);
            map.Set(row);
            var since = map.Save(env.Now());
            Log.Write("pricing: match set (" + tab + ")");
            return new { since };
        }

        static object Clear(JObject args, Env env)
        {
            var map = ForEdit(args, env);
            var cleared = map.Clear((string)args["tab"], ((string)args["itemType"] ?? "").Trim(), ((string)args["key"] ?? "").Trim());
            var since = cleared ? map.Save(env.Now()) : map.Since;
            return new { since, cleared };
        }
    }
}
