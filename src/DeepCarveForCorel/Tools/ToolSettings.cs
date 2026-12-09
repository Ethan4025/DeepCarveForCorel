using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The design tools' settings and remembered values. Keys are "group.name" (e.g. "lines.blastable"). Numbers are
    /// inches unless the setting says otherwise. A value is written only when the user saves it; until then the tool's
    /// default applies.
    ///
    /// Where values live:
    ///  - %LOCALAPPDATA%\DeepCarveForCorel\tools.json (<see cref="FilePath"/>): this PC. Holds the remembered values
    ///    (<see cref="Get{T}"/>/<see cref="Put"/> of keys that are not settings: window sizes, last choices, favourites),
    ///    the "Shop settings folder" itself (<see cref="ShopFolderKey"/>, never shared), and every setting while no
    ///    shop folder is set.
    ///  - &lt;Shop settings folder&gt;\DeepCarve shop settings.json (<see cref="ShopSettings"/>): when a shop folder is
    ///    set, every REGISTERED setting (a key of <see cref="ToolCatalog.Settings"/>) is saved there for everyone who uses
    ///    that folder. Reading: the shop value, else this PC's tools.json value, else the setting's default. A shop value
    ///    of null means "the default" for everyone (a Reset). Not shared: the <see cref="PerPcKeys"/> (paths and "this
    ///    PC" switches), and values a tool's dialog remembers (<see cref="RememberNumber"/> ..., this PC only).
    ///  - %LOCALAPPDATA%\DeepCarveForCorel\tools.shop-cache.json: the last good copy of the shop file, used while the
    ///    folder can't be reached (and values saved meanwhile, written to the shop file when it is back).
    ///  - Shop data files of other features (font-sets.json, font-groups.json, font-minimums.json ...) go under the shop
    ///    folder through <see cref="ShopFile"/>.
    /// </summary>
    public static class ToolSettings
    {
        public static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "tools.json");

        /// <summary>The per-PC "Shop settings folder" (kept in this PC's tools.json, never in the shop file).</summary>
        public const string ShopFolderKey = "shop.folder";

        private static readonly object Gate = new object();
        private static JObject _data;

        private static JObject Data
        {
            get
            {
                if (_data != null) return _data;
                try { _data = File.Exists(FilePath) ? JObject.Parse(File.ReadAllText(FilePath)) : new JObject(); }
                catch (Exception ex) { Log.Write("tools: settings unreadable, defaults used: " + ex.Message); _data = new JObject(); }
                return _data;
            }
        }

        /// <summary>True when the last save of this PC's tools.json failed (a caller that must know, e.g. a quote link, checks it).</summary>
        internal static bool LastSaveFailed { get; private set; }

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, Data.ToString(Formatting.Indented));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                LastSaveFailed = false;
            }
            catch (Exception ex) { LastSaveFailed = true; Log.Write("tools: settings not saved: " + ex.Message); }
        }

        // ---------------------------------------------------------------- where a key is read from and saved to

        private static HashSet<string> _registered;
        private static bool _listing;

        /// <summary>
        /// Registered settings that belong to one PC and are never shared through the shop folder: a path on this PC,
        /// or a switch that is about this PC ("this PC shows ..."). Saved in and read from this PC's tools.json only.
        /// </summary>
        public static readonly HashSet<string> PerPcKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "shapebuilder.folder",      // a folder on this PC (Documents\DeepCarve\Shape Builder by default)
            "shapebuilder.admin",       // this PC shows the developer DeepCarve window checks (no Shape Builder rights since Q11)
            "files.local-folder",       // DeepCarve Files' local documents folder on this PC (StorageSettings)
            "library.monucad-fonts",    // the customer's own Monu-Cad Fonts folder on this PC (LibraryTools; only read)
            "library.folder",           // the shop library folder as this PC reaches it (LibraryStore; owner, 2026-12-09)
            "lettering.role-date-format", // this PC's date format for Names and dates and Format dates (round 11, owner answer 4)
            // the 3D face pictures' safety switches, turned off on THIS PC when CorelDRAW closed in one of their steps (Proof3DSteps)
            "proof3d.safe-carve", "proof3d.safe-copy-outline", "proof3d.safe-auto-art", "proof3d.safe-shadow-pass", "proof3d.safe-art",
        };

        /// <summary>
        /// Settings that are not SettingDefs but are shared through the shop folder like them (saved for the whole shop):
        /// "lettering.engrave-extras", the shop's own engraving types (Settings > Engraving), which the shared
        /// "Engraving by fill color" table and Set engraving type use. Until 2026-12-06 it stayed on each PC; a PC's own
        /// list is still read while the shop file has none, and "Copy this PC's settings to the shop" copies it.
        /// </summary>
        public static readonly HashSet<string> SharedExtraKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "lettering.engrave-extras",
        };

        /// <summary>True for a setting saved for the whole shop (in the shop settings file when a shop folder is set):
        /// every registered setting but the per-PC ones, and <see cref="SharedExtraKeys"/>.</summary>
        public static bool IsSharedKey(string key) => IsShared(key);

        /// <summary>A registered setting (shared through the shop folder when one is set).</summary>
        private static bool IsShared(string key)
        {
            if (string.IsNullOrEmpty(key) || key == ShopFolderKey || PerPcKeys.Contains(key)) return false;
            if (SharedExtraKeys.Contains(key)) return true;
            var reg = _registered;
            if (reg == null)
            {
                if (_listing) return false;                 // asked while the catalog is being listed: this PC for now
                _listing = true;
                try
                {
                    reg = new HashSet<string>(ToolCatalog.Settings.Select(s => s.Key).Where(k => !string.IsNullOrEmpty(k)), StringComparer.Ordinal);
                    reg.UnionWith(SharedExtraKeys);
                    reg.Remove(ShopFolderKey);
                    _registered = reg;
                }
                catch (Exception ex) { Log.Write("tools: settings list not read: " + ex.Message); return false; }
                finally { _listing = false; }
            }
            return reg.Contains(key);
        }

        private static string FolderNoLock()
        {
            var t = Data[ShopFolderKey];
            var f = t != null && t.Type == JTokenType.String ? ((string)t ?? "").Trim() : "";
            if (f.Length == 0) return null;
            try { f = Environment.ExpandEnvironmentVariables(f); } catch { }
            if (!(f.Length == 3 && f[1] == ':')) f = f.TrimEnd('\\', '/');      // "S:\" stays as it is
            return f.Length == 0 ? null : f;
        }

        /// <summary>The value saved for a key: the shop's (when a shop folder is set and it has one), else this PC's. Call inside the lock.</summary>
        private static JToken Read(string key)
        {
            if (key != ShopFolderKey && !PerPcKeys.Contains(key))
            {
                var folder = FolderNoLock();
                if (folder != null)
                {
                    // the shop file only holds registered settings; a key put there by hand that is not one is ignored
                    // once the list of settings is known (it is never listed from inside this lock)
                    var reg = _registered;
                    var t = reg == null || reg.Contains(key) || SharedExtraKeys.Contains(key) ? ShopSettings.Values(folder)[key] : null;
                    if (t != null) return t;
                }
            }
            return Data[key];
        }

        /// <summary>Saves a value (null = remove / back to the default) where the key belongs.</summary>
        private static void Write(string key, JToken value)
        {
            bool shared = IsShared(key);                   // outside the lock: may list the catalog
            lock (Gate)
            {
                var folder = shared ? FolderNoLock() : null;
                if (folder != null)
                {
                    ShopSettings.Write(folder, key, value ?? JValue.CreateNull());
                    // tools.json is saved too (unchanged), so whatever watches it (e.g. the snapping caption) still sees a save
                    Save();
                    return;
                }
                if (value == null) Data.Remove(key); else Data[key] = value;
                Save();
            }
        }

        // ---------------------------------------------------------------- the API every tool uses

        /// <summary>A number (a registered setting's default when none was saved and no default is given).</summary>
        public static double Number(string key, double? fallback = null)
        {
            lock (Gate)
            {
                var t = Read(key);
                if (t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer)) return t.Value<double>();
            }
            if (fallback.HasValue) return fallback.Value;
            var def = ToolCatalog.Setting(key);
            return def == null ? 0 : def.Default;
        }

        public static void SetNumber(string key, double value) => Write(key, value);

        public static string Text(string key, string fallback = null)
        {
            lock (Gate) { var t = Read(key); return t != null && t.Type == JTokenType.String ? (string)t : fallback; }
        }

        public static void SetText(string key, string value) => Write(key, value == null ? null : new JValue(value));

        public static bool Flag(string key, bool fallback)
        {
            lock (Gate) { var t = Read(key); return t != null && t.Type == JTokenType.Boolean ? (bool)t : fallback; }
        }

        public static void SetFlag(string key, bool value) => Write(key, value);

        /// <summary>
        /// An on/off setting. It is saved one of two ways: true/false (the Settings page's switch, a panel's switch) or
        /// the number 1/0 (an "on/off" preset, a tool's dialog); both are read here. A number is on from 0.5 up. Nothing
        /// saved (or something else saved): <paramref name="fallback"/>. Every on/off reader uses this (E35, 2026-12-06).
        /// </summary>
        public static bool Switch(string key, bool fallback)
        {
            lock (Gate)
            {
                var t = Read(key);
                if (t != null && t.Type == JTokenType.Boolean) return (bool)t;
                if (t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float)) return t.Value<double>() >= 0.5;
            }
            return fallback;
        }

        /// <summary>Saves an on/off setting the way it is already saved: true/false when it is saved so now, else 1/0.</summary>
        public static void SetSwitch(string key, bool on)
        {
            if (SavedAsFlag(key)) SetFlag(key, on); else SetNumber(key, on ? 1 : 0);
        }

        /// <summary>Remembers a dialog's on/off choice on this PC only (<see cref="RememberFlag"/>), the way it is
        /// already saved (true/false or 1/0, as <see cref="SetSwitch"/>).</summary>
        public static void RememberSwitch(string key, bool on)
        {
            if (SavedAsFlag(key)) RememberFlag(key, on); else RememberNumber(key, on ? 1 : 0);
        }

        private static bool SavedAsFlag(string key)
        {
            lock (Gate) { var t = Read(key); return t != null && t.Type == JTokenType.Boolean; }
        }

        // ---------------------------------------------------------------- remembered values (this PC only)
        //
        // A tool's dialog that remembers what was typed last time uses these, not SetNumber/SetText/SetFlag: the value
        // is kept in this PC's tools.json only, never in the shop file, so one person's choice for one job does not
        // change the shop-wide setting for everyone. Reading is as always: the shop's value when it has one (set on the
        // Settings page), else this PC's remembered value, else the default. With no shop folder this is the same as
        // the Set... calls. Only the Settings page saves shop values.

        public static void RememberNumber(string key, double value) => WriteLocal(key, value);

        public static void RememberText(string key, string value) => WriteLocal(key, value == null ? null : new JValue(value));

        public static void RememberFlag(string key, bool value) => WriteLocal(key, value);

        private static void WriteLocal(string key, JToken value)
        {
            if (string.IsNullOrEmpty(key) || key == ShopFolderKey) return;
            lock (Gate)
            {
                var had = Data[key];
                if (value == null ? had == null : had != null && JToken.DeepEquals(had, value)) return;   // unchanged: no save
                if (value == null) Data.Remove(key); else Data[key] = value;
                Save();
            }
        }

        /// <summary>Any object kept as JSON (e.g. a panel's saved defaults, a list of favourites).</summary>
        public static T Get<T>(string key) where T : class
        {
            lock (Gate)
            {
                var t = Read(key);
                try { return t == null || t.Type == JTokenType.Null ? null : t.ToObject<T>(); } catch { return null; }
            }
        }

        public static void Put(string key, object value) => Write(key, value == null ? null : JToken.FromObject(value));

        // ---------------------------------------------------------------- the shop setup file (ShopSetup, Tools\ShopSettings.cs)

        /// <summary>Every key with a value now: this PC's tools.json, and the shop's shared values when a shop folder is set.</summary>
        internal static List<string> SavedKeys()
        {
            lock (Gate)
            {
                var keys = new List<string>(Data.Properties().Select(p => p.Name));
                var folder = FolderNoLock();
                if (folder != null)
                    foreach (var p in ShopSettings.Values(folder).Properties())
                        if (!keys.Contains(p.Name) && (_registered == null || _registered.Contains(p.Name) || SharedExtraKeys.Contains(p.Name))) keys.Add(p.Name);
                return keys;
            }
        }

        /// <summary>The value in use for a key (the shop's when it has one, else this PC's); null when none is saved or
        /// the shop's value is "the default" (JSON null).</summary>
        internal static JToken Effective(string key)
        {
            lock (Gate)
            {
                var t = Read(key);
                return t == null || t.Type == JTokenType.Null ? null : t.DeepClone();
            }
        }

        /// <summary>True for a key this version still uses: a registered setting, a <see cref="SharedExtraKeys"/> or
        /// <see cref="PerPcKeys"/> key, or a key the add-on's own code names (a tool's starting value or a remembered
        /// value). A key left behind by a removed tool (plot.weed-margin, paths.artwork ...) is not: "Save shop setup"
        /// leaves it out (T10, 2026-12-06).</summary>
        internal static bool IsKnownKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (key == ShopFolderKey || PerPcKeys.Contains(key) || SharedExtraKeys.Contains(key) || IsShared(key)) return true;
            var names = CodeKeys();
            if (names.Count == 0 || names.Contains(key)) return true;           // the code could not be read: as before, kept
            // keys made from a prefix the code names ("lettering.group-min." + group, "panels.space-across" + ".mode");
            // a bare group ("plot.") is not a prefix
            int dot = key.IndexOf('.');
            for (int i = key.Length - 1; i > dot + 1; i--)
            {
                if ((key[i] == '.' || key[i] == '-') && names.Contains(key.Substring(0, i + 1))) return true;
                if (key[i] == '.' && names.Contains(key.Substring(0, i))) return true;
            }
            return false;
        }

        private static HashSet<string> _codeKeys;
        private static readonly System.Text.RegularExpressions.Regex CodeKeyShape =
            new System.Text.RegularExpressions.Regex(@"^[a-z][a-z0-9]*\.[A-Za-z0-9._-]*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>Every "group.name" text the add-on's code holds (constants are copied into the code where they are
        /// used, so this finds the keys of every tool and dialog). Read once from the add-on's own DLL.</summary>
        private static HashSet<string> CodeKeys()
        {
            var have = _codeKeys;
            if (have != null) return have;
            var set = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                var asm = typeof(ToolSettings).Assembly;
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (System.Reflection.ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }
                const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly;
                foreach (var t in types)
                {
                    System.Reflection.MethodBase[] methods;
                    try { methods = t.GetMethods(all).Cast<System.Reflection.MethodBase>().Concat(t.GetConstructors(all)).ToArray(); }
                    catch { continue; }
                    var tn = t.FullName ?? "";
                    bool testType = tn.IndexOf("SelfTest", StringComparison.Ordinal) >= 0 || tn.IndexOf("LiveTest", StringComparison.Ordinal) >= 0;
                    foreach (var m in methods)
                    {
                        // self-tests hold sample keys (old ones too): not keys the add-on uses
                        if (testType || m.Name.IndexOf("SelfTest", StringComparison.Ordinal) >= 0 || m.Name.IndexOf("LiveTest", StringComparison.Ordinal) >= 0) continue;
                        byte[] il;
                        try { il = m.GetMethodBody()?.GetILAsByteArray(); } catch { il = null; }
                        if (il == null) continue;
                        for (int i = 0; i + 4 < il.Length; i++)
                        {
                            if (il[i] != 0x72 || il[i + 4] != 0x70) continue;           // ldstr, a token of the string heap
                            string s;
                            try { s = m.Module.ResolveString(BitConverter.ToInt32(il, i + 1)); } catch { continue; }
                            if (s != null && s.Length <= 100 && CodeKeyShape.IsMatch(s)) set.Add(s);
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("tools: the add-on's own keys not read: " + ex.Message); }
            _codeKeys = set;
            return set;
        }

        /// <summary>True when a shop folder is set and its file has a value for this key (it wins over this PC's).</summary>
        internal static bool ShopHas(string key)
        {
            if (!IsShared(key)) return false;
            lock (Gate)
            {
                var folder = FolderNoLock();
                if (folder == null) return false;
                var t = ShopSettings.Values(folder)[key];
                return t != null && t.Type != JTokenType.Null;
            }
        }

        /// <summary>True when the key has a value saved (in the shop file or this PC's), i.e. it is not at the tool's own start.</summary>
        internal static bool HasSaved(string key) => Effective(key) != null;

        /// <summary>
        /// Saves many values at once, each where it belongs, as the Settings page would (null = back to the default):
        /// whole-shop settings into the shop file in one write when a shop folder is set, the rest into this PC's
        /// tools.json in one save. When the changes set another shop folder, the whole-shop values stay on this PC
        /// (the new folder's own values win, as for a PC that joins the shop). <paramref name="toShop"/>: how many went
        /// to the shop file.
        /// </summary>
        internal static void ApplyValues(IList<KeyValuePair<string, JToken>> changes, out int toShop)
        {
            toShop = 0;
            if (changes == null || changes.Count == 0) return;
            var shared = new HashSet<string>(changes.Select(c => c.Key).Where(IsShared), StringComparer.Ordinal);   // outside the lock: may list the catalog
            lock (Gate)
            {
                var before = FolderNoLock();
                bool newFolder = changes.Any(c => c.Key == ShopFolderKey);
                var shop = new JObject();
                foreach (var c in changes)
                {
                    if (string.IsNullOrEmpty(c.Key) || c.Key == ShopPushKeyName) continue;
                    var v = c.Value == null || c.Value.Type == JTokenType.Null ? null : c.Value.DeepClone();
                    if (before != null && !newFolder && shared.Contains(c.Key)) { shop[c.Key] = v ?? JValue.CreateNull(); continue; }
                    if (v == null) Data.Remove(c.Key); else Data[c.Key] = v;
                }
                if (shop.Count > 0) { ShopSettings.WriteMany(before, shop); toShop = shop.Count; }
                Save();
            }
        }

        /// <summary>This PC's own saved value for a key (tools.json only, never the shop file); null when none.</summary>
        internal static JToken LocalValue(string key)
        {
            lock (Gate)
            {
                var t = string.IsNullOrEmpty(key) ? null : Data[key];
                return t == null || t.Type == JTokenType.Null ? null : t.DeepClone();
            }
        }

        /// <summary>Every key saved in this PC's own tools.json.</summary>
        internal static List<string> LocalKeys()
        {
            lock (Gate) return Data.Properties().Select(p => p.Name).ToList();
        }

        /// <summary>
        /// Saves values into this PC's own tools.json only (null = remove), never into the shop settings file. Used to put
        /// back a backup DeepCarveSetup made (it holds this PC's own tools.json values), so putting it back can never
        /// change the shop's settings for every PC.
        /// </summary>
        internal static void ApplyLocalValues(IList<KeyValuePair<string, JToken>> changes)
        {
            if (changes == null || changes.Count == 0) return;
            lock (Gate)
            {
                foreach (var c in changes)
                {
                    if (string.IsNullOrEmpty(c.Key) || c.Key == ShopPushKeyName) continue;
                    if (c.Value == null || c.Value.Type == JTokenType.Null) Data.Remove(c.Key); else Data[c.Key] = c.Value.DeepClone();
                }
                Save();
            }
        }

        private const string ShopPushKeyName = "shop.copy-to-shop";

        // ---------------------------------------------------------------- the shop folder

        /// <summary>The "Shop settings folder" of this PC (null when the settings stay on this PC). Setting it saves
        /// it in this PC's tools.json only; "" or null = settings stay on this PC.</summary>
        public static string ShopFolder
        {
            get { lock (Gate) return FolderNoLock(); }
            set
            {
                var v = (value ?? "").Trim();
                lock (Gate)
                {
                    if (v.Length == 0) Data.Remove(ShopFolderKey); else Data[ShopFolderKey] = v;
                    Save();
                }
            }
        }

        /// <summary>The shop file (null when no shop folder is set).</summary>
        public static string ShopSettingsPath
        {
            get { var f = ShopFolder; return f == null ? null : ShopSettings.PathIn(f); }
        }

        /// <summary>Where the settings are: state "local" (only on this PC), "shared" (in the shop folder) or "offline"
        /// (shop folder can't be reached: the last copy is used), with the words the Settings page shows.</summary>
        public static ShopState ShopStatus()
        {
            lock (Gate)
            {
                var folder = FolderNoLock();
                if (folder == null) return new ShopState { State = "local", Text = "Only on this PC", Folder = "" };
                bool off = ShopSettings.Offline(folder);
                bool bad = off && ShopSettings.Unreadable(folder);
                return new ShopState
                {
                    State = off ? "offline" : "shared",
                    Text = bad ? "Shop settings file can't be read: using the last copy. Changes wait on this PC."
                         : off ? "Shared folder can't be reached: using the last copy" : "Shared with everyone who uses this folder",
                    Folder = folder,
                    File = ShopSettings.PathIn(folder)
                };
            }
        }

        public sealed class ShopState
        {
            public string State, Text, Folder, File;
        }

        /// <summary>The push of this PC's settings: every registered setting saved on this PC (tools.json) that the shop
        /// file has no value for yet is written there. A value the shop already has is never replaced (this PC's copy
        /// may be from before the shop folder was set). Returns how many were copied; a plain message (ToolStop) when
        /// it can't.</summary>
        public static int CopyThisPcToShop()
        {
            var keys = ToolCatalog.Settings.Select(s => s.Key).Where(k => !string.IsNullOrEmpty(k) && k != ShopFolderKey && !PerPcKeys.Contains(k))
                                  .Concat(SharedExtraKeys).Distinct().ToList();
            lock (Gate)
            {
                var folder = FolderNoLock();
                if (folder == null) throw new ToolStop("Choose the shop settings folder first.");
                var values = new JObject();
                foreach (var k in keys)
                {
                    var t = Data[k];
                    if (t != null) values[k] = t.DeepClone();
                }
                if (values.Count == 0) return 0;
                var err = ShopSettings.WriteAll(folder, values, out int copied);
                if (err != null) throw new ToolStop(err);
                if (copied > 0) Save();                     // tools.json watchers see a save
                return copied;
            }
        }

        /// <summary>
        /// A data file other features share shop-wide (e.g. "font-sets.json"): the path under the shop folder when one
        /// is set (its folders are created; when the shop copy does not exist yet but <paramref name="localPath"/> does,
        /// the local file is copied there once), else <paramref name="localPath"/>. While the shop folder can't be
        /// reached, <paramref name="localPath"/> is returned (logged once per file) for reading; with
        /// <paramref name="forEdit"/> (the file is about to be changed) a plain message (ToolStop) says it can't be
        /// changed now, since a change made to this PC's copy would never reach the shop.
        /// </summary>
        public static string ShopFile(string relativePath, string localPath, bool forEdit = false)
        {
            if (string.IsNullOrWhiteSpace(relativePath)) return localPath;
            string folder;
            const string Away = "The shop folder can't be reached, so the shop's copy of this file can't be changed now. Try again when the network drive is back.";
            lock (Gate)
            {
                folder = FolderNoLock();
                if (folder == null) return localPath;
                if (ShopSettings.KnownOffline(folder)) { if (forEdit) throw new ToolStop(Away); return localPath; }
            }
            var rel = relativePath.Trim().TrimStart('\\', '/');
            if (Path.IsPathRooted(rel)) rel = Path.GetFileName(rel);
            try
            {
                var full = Path.GetFullPath(Path.Combine(folder, rel));
                var root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) full = Path.Combine(folder, Path.GetFileName(rel));
                // asked with the 1.5 s guard first: a share that went away since the last look would freeze CorelDRAW
                if (!ShopSettings.Reachable(folder)) throw new DirectoryNotFoundException("the folder " + folder + " was not found");
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                if (!File.Exists(full) && !string.IsNullOrEmpty(localPath) && File.Exists(localPath))
                {
                    try { File.Copy(localPath, full, false); Log.Write("shop settings: " + rel + " copied from this PC to the shop folder"); }
                    catch (IOException) when (File.Exists(full)) { /* another PC copied it at the same moment */ }
                }
                return full;
            }
            catch (Exception ex)
            {
                if (forEdit) { Log.Write("shop settings: " + rel + " not changed, the shop folder can't be reached: " + ex.Message); throw new ToolStop(Away); }
                lock (Gate)
                    if (ShopSettings.LoggedFiles.Add(rel)) Log.Write("shop settings: " + rel + " used from this PC, the shop folder can't be reached: " + ex.Message);
                return localPath;
            }
        }
    }
}
