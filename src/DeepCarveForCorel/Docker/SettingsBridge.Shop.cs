using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    // SettingsBridge (see SettingsBridge.cs): the shop settings folder, and setting, resetting and describing the tool presets (folders, kinds, on/off).
    internal static partial class SettingsBridge
    {
        // ---------------------------------------------------------------- shop settings (one folder for the whole shop)
        // "shop.folder" (this PC only) is the folder; "shop.copy-to-shop" (toolSettings.set, value true) is the one-time
        // push of this PC's settings. Both answer with "shop": { folder, state, text, file } (state local / shared / offline).

        public const string ShopFolderKey = ToolSettings.ShopFolderKey, ShopPushKey = "shop.copy-to-shop";
        private const string ShapeBuilderFolderKey = "shapebuilder.folder";

        private static object ShopInfo()
        {
            try
            {
                var s = ToolSettings.ShopStatus();
                return new { folder = s.Folder ?? "", state = s.State, text = s.Text, file = s.File };
            }
            catch (Exception ex)
            {
                Log.Write("settings: shop settings state not read: " + ex.Message);
                return new { folder = ToolSettings.ShopFolder ?? "", state = "local", text = "Only on this PC", file = (string)null };
            }
        }

        private static object SetShopFolder(JToken v)
        {
            var typed = v == null || v.Type == JTokenType.Null ? "" : ((string)v ?? "").Trim().Trim('"').Trim();
            if (typed.Length == 0)
            {
                ToolSettings.ShopFolder = null;
                return new { key = ShopFolderKey, value = (object)"", shop = ShopInfo() };
            }
            var full = Proofs.LocalFiles.FullFolder(typed, out var problem);
            if (full == null) throw new ToolStop(problem);
            try
            {
                var own = System.IO.Path.GetFullPath(System.IO.Path.GetDirectoryName(ToolSettings.FilePath)).TrimEnd('\\');
                if (string.Equals(full.TrimEnd('\\'), own, StringComparison.OrdinalIgnoreCase))
                    throw new ToolStop("Choose a shared folder, not this PC's own DeepCarve settings folder.");
            }
            catch (ToolStop) { throw; }
            catch { /* this PC's folder name not worked out: nothing to compare with */ }
            SavableOrStop(full);
            ToolSettings.ShopFolder = typed;
            Log.Write("settings: shop settings folder set to " + full);
            return new { key = ShopFolderKey, value = (object)typed, shop = ShopInfo() };
        }

        /// <summary>A SettingDef of kind "folder" (e.g. "files.local-folder"): a whole folder name on this PC, another drive
        /// or a network location; "" or null = the default. The folder is made when it is not there yet.</summary>
        private static object SetFolderSetting(SettingDef def, JToken v)
        {
            var typed = v == null || v.Type == JTokenType.Null ? "" : ((string)v ?? "").Trim().Trim('"').Trim();
            if (typed.Length == 0)
            {
                ToolSettings.SetText(def.Key, null);
                return FolderAnswer(def, "", true);
            }
            var full = Proofs.LocalFiles.FullFolder(typed, out var problem);
            if (full == null) throw new ToolStop(problem);
            if (def.Key == MonuCadImport.FontsKey)
            {
                // the customer's own Monu-Cad Fonts folder is only read: never made, no file written there to test it
                if (MonuCadFontsState(full, out var why) != "readonly") throw new ToolStop(why);
                ToolSettings.SetText(def.Key, full);
                Log.Write("settings: " + def.Key + " set");
                return FolderAnswer(def, full, false);
            }
            SavableOrStop(full);
            ToolSettings.SetText(def.Key, full);
            Log.Write("settings: " + def.Key + " set");
            return FolderAnswer(def, full, false);
        }

        /// <summary>Makes the folder when needed and checks a file can be saved there, on another thread with a time limit
        /// (a slow or lost network folder never freezes CorelDRAW); stops with the reason in plain words when it can't.
        /// The same check and words as the proofs' Local documents folder (<see cref="Proofs.LocalFiles.CheckWritable"/>).</summary>
        private static void SavableOrStop(string full)
        {
            var bad = Proofs.LocalFiles.CheckWritable(full);
            if (bad != null) throw new ToolStop(bad);
            ExtrasSettings.SawReady(full);          // the word beside the row says Ready without looking again
        }

        // { key, value, isDefault, folderState, folderNote?, folderPath } (+ the DeepCarve Files word for the Local documents folder)
        private static Dictionary<string, object> FolderAnswer(SettingDef def, string value, bool isDefault)
        {
            var d = new Dictionary<string, object> { ["key"] = def.Key, ["value"] = value, ["isDefault"] = isDefault };
            if (def.Key == MonuCadImport.FontsKey) AddMonuCadFontsState(d, value.Length == 0 ? UsualFolder(def) : value);
            else AddFolderState(d, value.Length == 0 ? UsualFolder(def) : value, isDefault);
            if (def.Key == StorageSettings.LocalFolderKey) AddFilesApp(d);
            return d;
        }

        private static object CopyToShop()
        {
            int n = ToolSettings.CopyThisPcToShop();
            var note = n == 0 ? "Nothing to copy: the shop already has every setting this PC has saved. The shop's settings stay as they are."
                     : n == 1 ? "1 setting copied to the shop." : n + " settings copied to the shop.";
            return new { key = ShopPushKey, value = (object)n, note, shop = ShopInfo() };
        }

        /// <summary>toolSettings.set: { key, value } (a number, true/false or text, as the setting is).</summary>
        public static object Set(JObject payload)
        {
            SubscriptionLock.Require();   // a change to the tools needs an active DeepCarve subscription
            var key = (string)payload["key"];
            if (IsExtra(key)) return SetExtra(key, payload["value"]);
            var def = ToolCatalog.Setting(key) ?? throw new ToolStop("This setting is not known.");
            var kind = KindOf(def);
            var v = payload["value"];
            if (kind == "folder") return SetFolderSetting(def, v);
            if (kind == "colorRules") { var rows = EngravingByColor.Save(v); return new { key = def.Key, value = (object)rows, isDefault = rows.Count == 0 }; }
            if (kind == "list") return SetApprovalLines(def, v);
            if (v == null || v.Type == JTokenType.Null) throw new ToolStop("Enter a value for " + def.Label + ".");

            if (kind == "flag" || v.Type == JTokenType.Boolean)
            {
                bool on = On(v);
                // an on/off preset its tool keeps as the number 1 or 0 stays a number
                if (IsNumberSwitch(def)) ToolSettings.SetNumber(def.Key, on ? 1 : 0);
                else ToolSettings.SetFlag(def.Key, on);
                return new { key = def.Key, value = (object)on };
            }
            // "font" (owner, 2026-12-08): a font name picked from the installed fonts; kept as text like any text setting
            // (no Options, so no strict list: a font not installed here is still kept, the page says so)
            if (kind == "text" || kind == "choice" || kind == "font")
            {
                var text = ((string)v ?? "").Trim();
                var options = Options(def);
                if (options != null && options.Count > 0 && !options.Contains(text, StringComparer.OrdinalIgnoreCase))
                    throw new ToolStop(def.Label + ": choose one of " + string.Join(", ", options) + ".");
                ToolSettings.SetText(def.Key, text);
                return new { key = def.Key, value = (object)text };
            }
            double n;
            if (v.Type == JTokenType.Float || v.Type == JTokenType.Integer) n = (double)v;
            else if (Tools.LengthText.Parse((string)v) is double typed) n = typed;   // the one rule for typed numbers (owner Q4 / B36)
            else throw new ToolStop(def.Label + ": " + Tools.LengthText.Refusal);
            if (double.IsNaN(n) || double.IsInfinity(n)) throw new ToolStop(def.Label + ": " + Tools.LengthText.Refusal);
            if (n < def.Min || n > def.Max)
                throw new ToolStop(def.Label + " must be from " + ToolDialogs.Num(def.Min) + " to " + ToolDialogs.Num(def.Max) + (string.IsNullOrEmpty(def.Unit) ? "" : " " + def.Unit) + ".");
            ToolSettings.SetNumber(def.Key, n);
            if (def.Key == Blastable.MinKey) return new { key = def.Key, value = (object)n, isDefault = false, following = false };
            return new { key = def.Key, value = (object)n };
        }

        /// <summary>toolSettings.reset: { key } back to the tool's own default.</summary>
        public static object Reset(JObject payload)
        {
            SubscriptionLock.Require();
            if (IsExtra((string)payload["key"])) return ResetExtra((string)payload["key"]);
            var def = ToolCatalog.Setting((string)payload["key"]) ?? throw new ToolStop("This setting is not known.");
            var kind = KindOf(def);
            if (kind == "folder") return SetFolderSetting(def, null);
            if (def.Key == Blastable.MinKey)
            {
                // back to following the stencil stroke width (no value saved), as before it was ever set
                ToolSettings.SetText(def.Key, null);
                return new { key = def.Key, value = (object)Blastable.Min(), isDefault = true, following = true };
            }
            if (kind == "colorRules") { EngravingByColor.Reset(); return new { key = def.Key, value = (object)new JArray(), isDefault = true }; }
            if (kind == "list")
            {
                // nothing saved: the starting lines (Signature, Date)
                ToolSettings.Put(def.Key, null);
                return new { key = def.Key, value = (object)Proofs.ProofInfoBarSettings.Lines, isDefault = true };
            }
            if (IsNumberSwitch(def)) { ToolSettings.SetNumber(def.Key, def.Default != 0 ? 1 : 0); return new { key = def.Key, value = (object)(def.Default != 0) }; }
            if (kind == "flag") { ToolSettings.SetFlag(def.Key, def.Default != 0); return new { key = def.Key, value = (object)(def.Default != 0) }; }
            if (kind == "text" || kind == "choice" || kind == "font") { ToolSettings.SetText(def.Key, null); return new { key = def.Key, value = (object)TextValue(def) }; }
            ToolSettings.SetNumber(def.Key, def.Default);
            return new { key = def.Key, value = (object)def.Default };
        }

        private static Dictionary<string, object> Describe(SettingDef s)
        {
            var d = new Dictionary<string, object>();
            foreach (var f in typeof(SettingDef).GetFields(BindingFlags.Public | BindingFlags.Instance))
                Put(d, f.Name, f.FieldType, () => f.GetValue(s));
            foreach (var p in typeof(SettingDef).GetProperties(BindingFlags.Public | BindingFlags.Instance))
                if (p.CanRead && p.GetIndexParameters().Length == 0) Put(d, p.Name, p.PropertyType, () => p.GetValue(s, null));
            d["group"] = GroupName(s.Group);
            var kind = KindOf(s);
            d["kind"] = kind;
            if (IsNumberSwitch(s))
            {
                // shown as a switch: no unit, and no "1 = on, 0 = off" wording
                d["unit"] = "";
                if (s.Help != null)
                    d["help"] = System.Text.RegularExpressions.Regex.Replace(s.Help, @"\s*\(?\b1\s*=\s*on,?\s*0\s*=\s*off\b\.?\)?\.?", "").Trim();
                // read the same way every tool reads its switch (ToolSettings.Switch), so the page shows what the tool does
                d["value"] = ToolSettings.Switch(s.Key, s.Default != 0);
            }
            else if (kind == "folder")
            {
                var f = ToolSettings.Text(s.Key, "") ?? "";
                var usual = UsualFolder(s);
                bool isDefault = f.Trim().Length == 0 || SamePath(f, usual);
                d["value"] = f; d["isDefault"] = isDefault;
                if (s.Key == MonuCadImport.FontsKey) AddMonuCadFontsState(d, f.Trim().Length == 0 ? usual : f);
                else AddFolderState(d, f.Trim().Length == 0 ? usual : f, isDefault);
                if (s.Key == StorageSettings.LocalFolderKey) AddFilesApp(d);
            }
            else if (s.Key == Blastable.MinKey)
            {
                // until set it follows the stencil stroke width (Blastable.Min); Reset goes back to that
                bool following = !ToolSettings.HasSaved(s.Key);
                d["value"] = Blastable.Min();
                d["follows"] = "lines.stencil";
                d["following"] = following;
                d["isDefault"] = following;
            }
            else if (kind == "colorRules")
            {
                JArray rows;
                try { rows = EngravingByColor.RulesJson(); } catch { rows = new JArray(); }
                d["value"] = rows; d["isDefault"] = rows.Count == 0;
            }
            else if (kind == "list")
            {
                // the lines to sign: the list as the bar draws it, and the starting list (["Signature", "Date"])
                var lines = Proofs.ProofInfoBarSettings.Lines;
                var start = Proofs.ProofInfoBarSettings.StartLineList;
                d["value"] = lines; d["default"] = start; d["isDefault"] = lines.SequenceEqual(start);
                d.Remove("defaultText");
            }
            else if (kind == "flag") d["value"] = ToolSettings.Flag(s.Key, s.Default != 0);
            else if (kind == "text" || kind == "choice" || kind == "font") d["value"] = TextValue(s);
            else d["value"] = ToolSettings.Number(s.Key);
            return d;
        }

        // only plain values go to the page (never a delegate or a CorelDRAW object)
        private static void Put(Dictionary<string, object> d, string name, Type t, Func<object> get)
        {
            object v;
            try { v = get(); } catch { return; }
            var key = Camel(name);
            if (t == typeof(string) || t.IsPrimitive || t == typeof(decimal)) d[key] = v;
            else if (t.IsEnum) d[key] = v?.ToString();
            else if (Nullable.GetUnderlyingType(t) is Type u && (u.IsPrimitive || u.IsEnum)) d[key] = u.IsEnum ? v?.ToString() : v;
            else if (v is IEnumerable e && !(v is IDictionary))
            {
                var list = new List<object>();
                foreach (var x in e)
                {
                    if (x == null || x is string || x.GetType().IsPrimitive) list.Add(x);
                    else return;                       // not a plain list: left out
                }
                d[key] = list;
            }
        }

        private static string Camel(string name) => string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name.Substring(1);

        // ---------------------------------------------------------------- folders: the word beside them

        /// <summary>The folder a folder setting uses while it is empty.</summary>
        private static string UsualFolder(SettingDef s)
        {
            try
            {
                if (s.Key == StorageSettings.LocalFolderKey) return Proofs.LocalFiles.DefaultFolder;
                // the Fonts folder of a Monu-Cad install (a MONU-CAD folder on drive C or in Program Files), the one the import uses while the setting is empty
                if (s.Key == MonuCadImport.FontsKey) return global::MonuCad.FontLibrary.Find(null) ?? "";
                return s.DefaultText ?? "";
            }
            catch { return ""; }
        }

        private static bool SamePath(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
            try
            {
                return string.Equals(System.IO.Path.GetFullPath(Environment.ExpandEnvironmentVariables(a.Trim().Trim('"'))).TrimEnd('\\'),
                                     System.IO.Path.GetFullPath(Environment.ExpandEnvironmentVariables(b.Trim().Trim('"'))).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>
        /// The Monu-Cad fonts folder's word (round 10): "readonly" (Read only) when Mcfonts.lst is in it, else "missing" with
        /// the reason in plain words. Only looked at, never written to (the other folder rows test saving with a file), on
        /// another thread with a 2 s limit so a lost network folder never holds CorelDRAW up. Empty: no word.
        /// </summary>
        internal static string MonuCadFontsState(string full, out string note)
        {
            note = null;
            if (string.IsNullOrWhiteSpace(full)) return null;
            full = full.Trim().Trim('"');
            int r;
            try
            {
                var look = System.Threading.Tasks.Task.Run(() => !System.IO.Directory.Exists(full) ? 1 : MonuCadImport.IsFontsFolder(full) ? 0 : 2);
                r = look.Wait(2000) ? look.Result : 3;
            }
            catch { r = 3; }
            switch (r)
            {
                case 0: return "readonly";
                case 1: note = "This folder can't be found. Check the folder name and that the drive is connected, or choose another folder."; return "missing";
                case 2: note = "This is not a Monu-Cad Fonts folder (no Mcfonts.lst in it). Choose the Fonts folder inside your Monu-Cad folder."; return "missing";
                default: note = "This folder can't be reached right now. Check that the drive or network location is connected."; return "missing";
            }
        }

        private static void AddMonuCadFontsState(IDictionary<string, object> d, string path)
        {
            string full = (path ?? "").Trim();
            try { if (full.Length > 0) full = Environment.ExpandEnvironmentVariables(full.Trim('"')); } catch { }
            d["folderPath"] = full;
            var state = MonuCadFontsState(full, out var note);
            if (state != null) d["folderState"] = state;
            if (note != null) d["folderNote"] = note;
        }

        /// <summary>folderState ("ready", "missing", "cantsave", "readonly"), folderNote (what is wrong, plain words) and
        /// folderPath (the folder in use) of a folder row.</summary>
        private static void AddFolderState(IDictionary<string, object> d, string path, bool isDefault)
        {
            string full = path ?? "";
            try { if (full.Trim().Length > 0) full = Environment.ExpandEnvironmentVariables(full.Trim().Trim('"')); } catch { }
            d["folderPath"] = full;
            d["folderState"] = ExtrasSettings.FolderState(full, isDefault, false, out var note);
            if (note != null) d["folderNote"] = note;
        }

        /// <summary>
        /// The Local documents folder row also tells about DeepCarve Files, which uses the same folder unless it has its own
        /// (its files.json LocalFolder): filesFolder (the folder DeepCarve Files uses), filesOwnFolder (its own, or ""),
        /// filesFolderState / filesFolderWord ("Ready" / "Can't save here" / "Not found", the word DeepCarve Files shows),
        /// filesFolderNote, and filesKeeps (what DeepCarve Files keeps for itself).
        /// </summary>
        private static void AddFilesApp(IDictionary<string, object> d)
        {
            string own = "";
            try
            {
                var p = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(ToolSettings.FilePath), "files.json");
                if (System.IO.File.Exists(p))
                    own = ((string)(JObject.Parse(System.IO.File.ReadAllText(p))["LocalFolder"] as JValue) ?? "").Trim();
            }
            catch { own = ""; }
            string used;
            try { used = own.Length > 0 && Proofs.LocalFiles.FullFolder(own, out _) != null ? Proofs.LocalFiles.FullFolder(own, out _) : Proofs.LocalFiles.Folder; }
            catch { used = (string)d["folderPath"]; }
            var state = SamePath(used, d["folderPath"] as string) ? (string)d["folderState"] : ExtrasSettings.FolderState(used, own.Length == 0, false, out var _);
            var note = state == "ready" ? null : state == "cantsave"
                ? "DeepCarve Files can't save in this folder. Ask for permission to change files there, or choose another folder."
                : "DeepCarve Files can't find this folder. Check that the drive or network location is connected.";
            d["filesFolder"] = used;
            d["filesOwnFolder"] = own;
            d["filesFolderState"] = state;
            d["filesFolderWord"] = state == "ready" ? "Ready" : state == "cantsave" ? "Can't save here" : "Not found";
            if (note != null) d["filesFolderNote"] = note;
            d["filesKeeps"] = "DeepCarve Files keeps for itself: its own sign-in (it signs in apart from CorelDRAW), Keep this window on top, " +
                              "and where its window sits." + (own.Length > 0 ? " It has its own documents folder set: " + own + "." : "");
        }

        /// <summary>Kinds a setting named that are not known here (each written to the log once).</summary>
        private static readonly HashSet<string> UnknownKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>"number" (the usual), "flag" (on/off), "text", "choice" (one of Options) or "font" (a font name picked
        /// from the fonts installed on this PC; owner, 2026-12-08).</summary>
        private static string KindOf(SettingDef s)
        {
            if (IsNumberSwitch(s)) return "flag";
            // the Shape Builder folder is a folder (Choose folder…, the same checks and the word beside it), kept as text as always
            if (s != null && s.Key == ShapeBuilderFolderKey) return "folder";
            // the proof approval's lines to sign: a one-per-line list box, saved as a list (shop-wide, like every catalog setting)
            if (s != null && s.Key == Proofs.ProofInfoBarSettings.LinesKey) return "list";
            var k = s?.Kind?.Trim().ToLowerInvariant();
            switch (k)
            {
                case "flag": case "bool": case "boolean": case "switch": case "toggle": case "check": case "checkbox": return "flag";
                case "text": case "string": return "text";
                case "font": return "font";
                case "choice": case "select": case "list": case "option": case "options": return "choice";
                case "number": case "num": case "double": case "int": case "integer": return "number";
                case "folder": case "path": return "folder";
                case "colorrules": return "colorRules";
            }
            if (!string.IsNullOrEmpty(k)) lock (UnknownKinds) if (UnknownKinds.Add(k)) Log.Write("settings: " + s.Key + " has an unknown kind \"" + s.Kind + "\" (worked out from its value)");
            if (Options(s) is List<string> o && o.Count > 0) return "choice";
            // a value saved as true/false is a switch even when the setting does not say so
            var raw = ToolSettings.Get<JToken>(s.Key);
            if (raw != null && raw.Type == JTokenType.Boolean) return "flag";
            if (raw != null && raw.Type == JTokenType.String) return "text";
            return "number";
        }

        /// <summary>An on/off preset its tool keeps as the number 1 or 0 (SettingDef Unit "on/off").</summary>
        private static bool IsNumberSwitch(SettingDef s)
            => s != null && string.Equals((s.Unit ?? "").Trim(), "on/off", StringComparison.OrdinalIgnoreCase);

        private static bool On(JToken v)
        {
            if (v == null || v.Type == JTokenType.Null) throw new ToolStop("Choose on or off.");
            if (v.Type == JTokenType.Boolean) return (bool)v;
            if (v.Type == JTokenType.Integer || v.Type == JTokenType.Float) return (double)v != 0;
            return string.Equals(((string)v ?? "").Trim(), "true", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The proof approval's lines to sign: a JSON list or one-per-line text, saved as a list (ToolSettings.Put,
        /// like the shop's own engraving types; a catalog setting, so saved for the whole shop). Empty: no signature lines.</summary>
        private static object SetApprovalLines(SettingDef def, JToken v)
        {
            var names = v is JArray a ? a.Select(x => x?.ToString() ?? "").ToList()
                      : v == null || v.Type == JTokenType.Null ? new List<string>()
                      : ((string)v ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            names = names.Select(x => System.Text.RegularExpressions.Regex.Replace(x, @"\s+", " ").Trim()).Where(x => x.Length > 0).ToList();
            if (names.Count > 8) throw new ToolStop("Lines to sign: at most 8 lines.");
            if (names.Any(n => n.Length > 60)) throw new ToolStop("Lines to sign: keep each line to 60 letters or fewer.");
            ToolSettings.Put(def.Key, names);
            var now = Proofs.ProofInfoBarSettings.Lines;
            return new { key = def.Key, value = (object)now, isDefault = now.SequenceEqual(Proofs.ProofInfoBarSettings.StartLineList) };
        }
    }
}
