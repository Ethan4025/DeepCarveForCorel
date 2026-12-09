using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The one Settings page (main docker, ui\app.js) reads and changes the design tools' presets and the granite
    /// library options here. It uses the same code as the DeepCarve Tools docker (ToolCatalog / ToolSettings and the
    /// Granite panel), so a value changed in either place is the same value.
    /// Every SettingDef is listed generically: its public fields go to the page as they are (camelCase), so a field
    /// another group adds (Kind, Options, Section ...) arrives without a change here.
    /// Shop settings: toolSettings.list also answers "shop" (where the settings are kept); the Settings page sets the
    /// per-PC "shop.folder" and the one-time "shop.copy-to-shop" through toolSettings.set (see ToolSettings for the files).
    /// The other parts: SettingsBridge.Setup.cs (the shop setup file), SettingsBridge.Shop.cs (the shop settings folder and
    /// the tool presets), SettingsBridge.ToolValues.cs (values of the DeepCarve Tools tabs) and SettingsBridge.Granite.cs.
    /// </summary>
    internal static partial class SettingsBridge
    {
        /// <summary>The settings groups, in the order of the DeepCarve Tools toolbar.</summary>
        public static readonly string[] GroupOrder = Tools.ToolCatalog.Groups;

        /// <summary>A group's name as the shop sees it (older names of the toolbar's drop-downs are mapped by
        /// <see cref="Tools.ToolCatalog.GroupName"/>; no group is "Other").</summary>
        public static string GroupName(string group)
            => string.IsNullOrEmpty(group) ? "Other" : Tools.ToolCatalog.GroupName(group);

        // ---------------------------------------------------------------- tool presets

        /// <summary>toolSettings.list: { groups: [...], settings: [{ key, group, label, help, unit, min, max, default, value, kind?, options?, section? ... }] }</summary>
        public static object List()
        {
            PrefetchFolders();
            var settings = ToolCatalog.Settings.Select(Describe).ToList();
            settings.AddRange(Extra());
            var groups = GroupOrder.Concat(ExtraGroups).ToList();
            foreach (var s in settings)
            {
                var g = (string)s["group"];
                if (!groups.Contains(g)) groups.Add(g);
                // the DeepCarve Settings docker's section (and sub-heading) and whether it is kept on this PC only
                var key = s.TryGetValue("key", out var k) ? k as string : null;
                SettingSections.Of(key, g, s.TryGetValue("section", out var own) ? own as string : null, out var sec, out var sub);
                s["section"] = sec;
                if (sub != null) s["sub"] = sub;
                s["perPc"] = PerPc(key);
            }
            object engraving = null;
            try { engraving = EngravingByColor.Meta(); } catch (Exception ex) { Log.Write("settings: engraving types not read: " + ex.Message); }
            return new { groups, settings, shop = ShopInfo(), sections = SettingSections.List(), engraving, shopSetup = ShopSetupInfo(),
                         updates = Updates.UpdateService.Status() };   // About and updates (owner, 2026-12-09)
        }

        /// <summary>Every folder the list shows a word for is looked at together first (one 2 s wait in all, answers kept
        /// for 30 s), so a network folder that went away does not hold CorelDRAW up once per folder.</summary>
        private static void PrefetchFolders()
        {
            var paths = new List<string>();
            try
            {
                foreach (var s in ToolCatalog.Settings)
                {
                    if (KindOf(s) != "folder") continue;
                    if (s.Key == MonuCadImport.FontsKey) continue;    // only read: never tested with a file (its own look, 2 s)
                    var f = (ToolSettings.Text(s.Key, "") ?? "").Trim();
                    paths.Add(f.Length == 0 ? UsualFolder(s) : f);
                }
                foreach (var f in ToolPaths.Folders) if (!f.ReadOnly) paths.Add(ToolPaths.Folder(f.Key));
                try { paths.Add(Proofs.LocalFiles.Folder); } catch { }
                ExtrasSettings.Prefetch(paths);
            }
            catch (Exception ex) { Log.Write("settings: folders not looked at ahead: " + ex.Message); }
        }

        /// <summary>True for a setting kept on this PC only, even when a shop folder is set: every setting that is not a
        /// registered SettingDef (folders, the Extras on/off settings, the time tracker...) and the registered per-PC keys.
        /// Not the shop's own engraving types (<see cref="ToolSettings.SharedExtraKeys"/>): saved for the whole shop.</summary>
        private static bool PerPc(string key)
        {
            if (string.IsNullOrEmpty(key) || key == ShopPushKey) return false;
            if (ToolSettings.SharedExtraKeys.Contains(key)) return false;
            if (key == ShopFolderKey || ToolSettings.PerPcKeys.Contains(key)) return true;
            return ToolCatalog.Setting(key) == null;
        }

        // ---------------------------------------------------------------- settings that are not tool presets
        // The proof info bar, the shop's own engraving types, the time tracker, and the on/off and folder settings
        // of Tools\Extras (ExtrasSettings). Each reaches the page like a preset: { key, group, label, help, kind, value, default }.

        private static readonly string[] ExtraGroups = { "Proofs", "Time tracker", "Orders" };
        private const string TimeOnKey = "time.on", TimeIdleKey = "time.idle";
        /// <summary>"Send change requests to DeepCarve" (round 7, batch cr): this PC only, off by default, listed and turned on
        /// for an Admin DeepCarve account only (Connection\OrderChange.cs).</summary>
        private const string ChangeKey = Connection.OrderChange.SettingKey;

        private static bool IsExtra(string key) =>
            key != null && (key == ShopFolderKey || key == ShopPushKey || key == Proofs.ProofInfoBar.SettingKey || key == EngravingTypes.ExtrasKey || key == TimeOnKey || key == TimeIdleKey ||
                            key == ChangeKey || ExtrasSettings.Has(key) || IsToolValue(key));

        private static Dictionary<string, object> Item(string key, string group, string label, string help, string kind, object value, object dflt)
            => new Dictionary<string, object> { ["key"] = key, ["group"] = group, ["label"] = label, ["help"] = help, ["kind"] = kind,
                                                ["value"] = value, ["default"] = dflt, ["unit"] = "" };

        private static List<Dictionary<string, object>> Extra()
        {
            var list = new List<Dictionary<string, object>>();
            try
            {
                list.Add(Item(Proofs.ProofInfoBar.SettingKey, "Proofs", "Add info bar to proofs",
                    "Each proof saved from CorelDRAW gets a frame with the order, family name, pieces, granite, engraving types, version and designer. Preview it from the proof screen.",
                    "flag", Proofs.ProofInfoBar.Enabled, 1));
                var extras = EngravingTypes.Extras;
                var types = Item(EngravingTypes.ExtrasKey, "Lettering", "The shop's own engraving types",
                    "Listed in Set engraving type after the built-in types. They name the engraving only: the letters' look does not change.",
                    "list", extras, new List<string>());
                types["builtIn"] = EngravingTypes.Known;
                types["isDefault"] = extras.Count == 0;
                // saved for the whole shop since 2026-12-06 (it stayed on each PC before): say so beside it
                types["wholeShop"] = true;
                types["wholeShopNote"] = "Whole shop: a change here changes the list on every PC.";
                list.Add(types);
            }
            catch (Exception ex) { Log.Write("settings: proof and engraving settings not read: " + ex.Message); }
            try
            {
                // shown to an Admin account (the DeepCarve account decides, as for the Shape Builder's Admin tools), and to any
                // account while it is on, so whoever is signed in on this PC can see it and turn it off (round 7, batch cr review)
                if (ShapeBuilder.ShapeBuilderTools.Admin || Connection.OrderChange.SendOn())
                    list.Add(Item(ChangeKey, "Orders", "Send change requests to DeepCarve",
                        "Off: Request Change copies the change request and opens the order's Change Request page in DeepCarve, and sends nothing. On: the add-on sends it itself (only an Admin can turn it on; this PC only).",
                        "flag", Connection.OrderChange.SendOn(), 0));
            }
            catch (Exception ex) { Log.Write("settings: change request setting not read: " + ex.GetType().Name); }
            try { list.AddRange(ToolValues()); }
            catch (Exception ex) { Log.Write("settings: lettering and panel tool values not read: " + ex.Message); }
            var t = TimerSettings();
            if (t != null)
            {
                list.Add(Item(TimeOnKey, "Time tracker", "Track design time",
                    "Counts the time spent on each order's drawing, first design and revisions apart. It starts once work is done on the order's drawing, not when it opens.",
                    "flag", (bool?)t["enabled"] ?? true, 1));
                var idle = Item(TimeIdleKey, "Time tracker", "Stop after no work for",
                    "The timer pauses when nothing is done on the order for this long.", "number", (double?)t["idleMinutes"] ?? 5, 5);
                idle["unit"] = "min"; idle["min"] = 1; idle["max"] = 60;
                list.Add(idle);
            }
            try
            {
                foreach (var x in ExtrasSettings.All())
                {
                    var d = Item(x.Key, GroupName(x.Group), x.Label, x.Help, x.Kind, x.Value,
                                 x.Kind == "flag" ? (object)((x.Default as bool?) == true ? 1 : 0) : x.Default);
                    d["isDefault"] = x.IsDefault;
                    d["readOnly"] = x.ReadOnly;
                    if (x.Kind == "folder")
                    {
                        if (x.FolderState != null) d["folderState"] = x.FolderState;
                        if (x.FolderNote != null) d["folderNote"] = x.FolderNote;
                        if (x.FolderPath != null) d["folderPath"] = x.FolderPath;
                    }
                    list.Add(d);
                }
            }
            catch (Exception ex) { Log.Write("settings: folder and on/off settings not read: " + ex.Message); }
            return list;
        }

        private static JObject TimerSettings()
        {
            try { return JObject.FromObject(Orders.OrderTimer.GetSettings()); }
            catch { return null; }              // the tracker is not running (no CorelDRAW)
        }

        private static object SetExtra(string key, JToken v)
        {
            if (key == ShopFolderKey) return SetShopFolder(v);
            if (key == ShopPushKey) return CopyToShop();
            if (IsToolValue(key)) return SetToolValue(key, v);
            if (key == Proofs.ProofInfoBar.SettingKey)
            {
                Proofs.ProofInfoBar.Enabled = On(v);
                return new { key, value = (object)Proofs.ProofInfoBar.Enabled };
            }
            if (key == EngravingTypes.ExtrasKey)
            {
                var names = v is JArray a ? a.Select(x => (string)x ?? "").ToList()
                          : ((string)v ?? "").Split(new[] { '\n', ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                if (names.Any(n => n.Trim().Length > 60)) throw new ToolStop("Keep each engraving type to 60 letters or fewer.");
                EngravingTypes.Extras = names;
                var now = EngravingTypes.Extras;
                return new { key, value = (object)now, isDefault = now.Count == 0 };
            }
            if (key == ChangeKey)
            {
                bool on = On(v);
                // only an Admin account may turn it on; anyone may turn it off
                if (on && !ShapeBuilder.ShapeBuilderTools.Admin) throw new ToolStop("Only a DeepCarve Admin account can turn on Send change requests to DeepCarve.");
                ToolSettings.SetSwitch(ChangeKey, on);
                Log.Write("settings: sending change requests to DeepCarve turned " + (on ? "on" : "off") + " on this PC");
                var now = Connection.OrderChange.SendOn();
                return new { key, value = (object)now, isDefault = !now };
            }
            if (key == TimeOnKey)
            {
                var r = JObject.FromObject(Orders.OrderTimer.SetSettings(On(v), null));
                return new { key, value = (object)((bool?)r["enabled"] ?? true) };
            }
            if (key == TimeIdleKey)
            {
                double n;
                if (v == null || v.Type == JTokenType.Null ||
                    !double.TryParse(v.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n))
                    throw new ToolStop("Stop after no work for: type a number of minutes.");
                int m = (int)Math.Round(n);
                if (m < 1 || m > 60) throw new ToolStop("Stop after no work for must be from 1 to 60 min.");
                var r = JObject.FromObject(Orders.OrderTimer.SetSettings(null, m));
                return new { key, value = (object)((int?)r["idleMinutes"] ?? m) };
            }
            // Tools\Extras: on/off settings and folders
            var item = ExtrasSettings.All(false).FirstOrDefault(x => x.Key == key) ?? throw new ToolStop("This setting is not known.");
            object value;
            if (item.Kind == "flag") value = On(v);
            else value = v == null || v.Type == JTokenType.Null ? null : ((string)v ?? "").Trim();
            if (value is string sv && sv.Length == 0) value = null;
            var err = ExtrasSettings.Set(key, value);
            if (err != null) throw new ToolStop(err);
            var after = ExtrasSettings.All().FirstOrDefault(x => x.Key == key);
            return ExtraAnswer(key, after, false);
        }

        private static object ResetExtra(string key)
        {
            if (key == ShopFolderKey) return SetShopFolder(null);
            if (key == ShopPushKey) throw new ToolStop("This setting is not known.");
            if (IsToolValue(key)) return ResetToolValue(key);
            if (key == Proofs.ProofInfoBar.SettingKey) return SetExtra(key, true);
            if (key == EngravingTypes.ExtrasKey) return SetExtra(key, new JArray());
            if (key == TimeOnKey) return SetExtra(key, true);
            if (key == TimeIdleKey) return SetExtra(key, 5);
            if (key == ChangeKey) return SetExtra(key, false);
            var item = ExtrasSettings.All(false).FirstOrDefault(x => x.Key == key) ?? throw new ToolStop("This setting is not known.");
            if (item.Kind == "flag") return SetExtra(key, (item.Default as bool?) == true);
            var err = ExtrasSettings.Set(key, null);          // a folder: back to where DeepCarve puts it by itself
            if (err != null) throw new ToolStop(err);
            var after = ExtrasSettings.All().FirstOrDefault(x => x.Key == key);
            return ExtraAnswer(key, after, true);
        }

        // { key, value, isDefault } (+ folderState, folderNote, folderPath for a folder)
        private static Dictionary<string, object> ExtraAnswer(string key, ExtrasSettings.Item after, bool isDefaultIfUnknown)
        {
            var d = new Dictionary<string, object> { ["key"] = key, ["value"] = after?.Value, ["isDefault"] = after?.IsDefault ?? isDefaultIfUnknown };
            if (after != null && after.Kind == "folder")
            {
                if (after.FolderState != null) d["folderState"] = after.FolderState;
                if (after.FolderNote != null) d["folderNote"] = after.FolderNote;
                if (after.FolderPath != null) d["folderPath"] = after.FolderPath;
            }
            return d;
        }

        private static List<string> Options(SettingDef s)
        {
            return s?.Options?.Where(x => x != null).ToList();
        }

        private static string TextValue(SettingDef s)
        {
            var fallback = s.DefaultText;
            if (fallback == null) { var o = Options(s); if (o != null && o.Count > 0) fallback = o[0]; }
            return ToolSettings.Text(s.Key, fallback ?? "");
        }
    }
}
