using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The shop-wide copy of the design tools' settings: "&lt;shop folder&gt;\DeepCarve shop settings.json", in a folder
    /// (often a network share) everyone in the organization points "Shop settings folder" at.
    ///
    /// Only <see cref="ToolSettings"/> calls this class, always inside its lock (it is not thread-safe on its own).
    ///  - The shop file is read again when its time stamp changes (checked at most every 2 s; every 30 s while the
    ///    folder can't be reached), and always just before a save (a network share may report an old time stamp for a
    ///    few seconds after another PC saved), so a change made on another PC shows here without a restart.
    ///  - "Is the folder there" is asked on another thread and waited for at most 1.5 s, so a network share that went
    ///    away does not freeze CorelDRAW.
    ///  - Each good copy read is kept on this PC in %LOCALAPPDATA%\DeepCarveForCorel\tools.shop-cache.json. While the
    ///    folder can't be reached the cached copy is used (logged once), and values saved meanwhile wait in the cache
    ///    ("pending") until the folder is back, then are written to the shop file. A pending value is written only if
    ///    the shop's value is still the one this PC saw when it was saved; when another PC changed it meanwhile, the
    ///    shop's newer value is kept (logged).
    ///  - A shop file that is there but can't be read (edited by hand, half copied) is never written over: values
    ///    saved meanwhile wait on this PC, as while the folder can't be reached.
    ///  - A cached copy is used only until the shop file is looked at: when the file was removed, every value comes
    ///    from this PC again.
    ///  - The shop file is written whole: to a temp file beside it, then swapped in (File.Replace).
    ///  - A value of JSON null in the shop file means "back to the tool's own default" for everyone.
    /// </summary>
    internal static class ShopSettings
    {
        public const string FileName = "DeepCarve shop settings.json";

        public static readonly string CachePath = Path.Combine(
            Path.GetDirectoryName(ToolSettings.FilePath) ?? "", "tools.shop-cache.json");

        private static string _folder;          // the folder the values below belong to
        private static JObject _data;           // the shop values (last good copy)
        private static JObject _pending;        // values saved while the folder could not be reached
        private static JObject _pendingBase;    // per pending key: { had, v } = the shop value seen when it was saved
        private static DateTime _stamp;         // the shop file's LastWriteTimeUtc when it was read
        private static int _checkedAt;          // Environment.TickCount of the last look at the file
        private static bool _checked;
        private static bool _offline, _loggedOffline, _loggedBad;
        private static bool _bad;               // the shop file is there but can't be read: nothing is written over it
        private static bool _confirmed;         // the copy in use was checked against the shop file (not just the cache)
        private static bool _cached;            // the copy in use came from this PC's cache of this folder
        private static Task<bool> _probe;       // the last "is the folder there" look

        public static string PathIn(string folder) => Path.Combine(folder, FileName);

        /// <summary>The shop values for this folder (never null), read again when the file changed.</summary>
        public static JObject Values(string folder)
        {
            Use(folder);
            Refresh(false);
            return _data ?? (_data = new JObject());
        }

        /// <summary>True while the folder could not be reached at the last look, or its file could not be read (the
        /// cached copy is in use and values saved meanwhile wait on this PC).</summary>
        public static bool Offline(string folder)
        {
            Use(folder);
            Refresh(false);
            return _offline || _bad;
        }

        /// <summary>True when the shop file is there but could not be read at the last look.</summary>
        public static bool Unreadable(string folder) => Same(folder, _folder) && _bad;

        /// <summary>True when the last look (within 30 s) found the folder unreachable; does not look again.</summary>
        public static bool KnownOffline(string folder) => Same(folder, _folder) && _offline;

        /// <summary>Saves one value (JSON null = the default) for everyone. False: the folder can't be reached (or its
        /// file can't be read); the value is kept on this PC and written to the shop file when it can be.</summary>
        public static bool Write(string folder, string key, JToken value)
        {
            Use(folder);
            Refresh(true);                                       // the latest copy: other PCs' changes are kept
            if (_data == null) _data = new JObject();
            var seen = _data[key];
            seen = seen?.DeepClone();
            _data[key] = value ?? JValue.CreateNull();
            if (!_offline && !_bad)
            {
                try { WriteShop(_data); return true; }
                catch (Exception ex) { GoOffline("not saved to the shop folder: " + ex.Message); }
            }
            if (_pending == null) _pending = new JObject();
            if (_pendingBase == null) _pendingBase = new JObject();
            // the first value seen is kept: it is what the shop had before this PC's changes while away
            // (none when this PC never saw the shop's values: then the value is written as saved)
            if (_pending[key] == null && (_confirmed || _cached))
                _pendingBase[key] = seen == null ? new JObject { ["had"] = false } : new JObject { ["had"] = true, ["v"] = seen };
            _pending[key] = value ?? JValue.CreateNull();
            WriteCache();
            return false;
        }

        /// <summary>Saves several values (JSON null = the default) for everyone in one write, as <see cref="Write"/> does
        /// one (a shop setup loaded on the Settings page). False: kept on this PC until the shop file can be written.</summary>
        public static bool WriteMany(string folder, JObject values)
        {
            if (values == null || values.Count == 0) return true;
            Use(folder);
            Refresh(true);
            if (_data == null) _data = new JObject();
            var seen = new Dictionary<string, JToken>();
            foreach (var p in values.Properties())
            {
                seen[p.Name] = _data[p.Name]?.DeepClone();
                _data[p.Name] = p.Value ?? JValue.CreateNull();
            }
            if (!_offline && !_bad)
            {
                try { WriteShop(_data); return true; }
                catch (Exception ex) { GoOffline("not saved to the shop folder: " + ex.Message); }
            }
            if (_pending == null) _pending = new JObject();
            if (_pendingBase == null) _pendingBase = new JObject();
            foreach (var p in values.Properties())
            {
                if (_pending[p.Name] == null && (_confirmed || _cached))
                    _pendingBase[p.Name] = seen[p.Name] == null ? new JObject { ["had"] = false } : new JObject { ["had"] = true, ["v"] = seen[p.Name] };
                _pending[p.Name] = p.Value ?? JValue.CreateNull();
            }
            WriteCache();
            return false;
        }

        /// <summary>Writes the values given into the shop file (the copy of this PC's settings), but only where the
        /// shop has no value yet: a value the shop already has is never replaced. <paramref name="copied"/> = how many
        /// were written. Returns null when done, else the reason in plain words.</summary>
        public static string WriteAll(string folder, JObject values, out int copied)
        {
            copied = 0;
            Use(folder);
            Refresh(true);
            if (_offline) return "The shared folder can't be reached. Nothing was copied.";
            if (_bad) return "The shop settings file can't be read (it may have been changed by hand). Nothing was copied.";
            var next = _data == null ? new JObject() : (JObject)_data.DeepClone();
            int n = 0;
            foreach (var p in values.Properties())
            {
                var have = next[p.Name];
                if (have != null && have.Type != JTokenType.Null) continue;
                next[p.Name] = p.Value.DeepClone(); n++;
            }
            if (n == 0) return null;
            try { WriteShop(next); _data = next; copied = n; return null; }
            catch (Exception ex)
            {
                Log.Write("shop settings: copy to the shop folder failed: " + ex.Message);
                return "The settings could not be written to the shared folder: " + ex.Message;
            }
        }

        // ---------------------------------------------------------------- reading

        private static bool Same(string a, string b) => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);

        /// <summary>Another folder: start from its cached copy (if the cache is of that folder). Values saved while
        /// the old folder could not be reached are carried to the new one (often the same share by another name), so
        /// they are not lost.</summary>
        private static void Use(string folder)
        {
            if (_folder != null && Same(folder, _folder)) return;
            var carry = _folder != null && _pending != null && _pending.Count > 0 ? _pending : null;
            _folder = folder; _data = null; _pending = null; _pendingBase = null; _stamp = default(DateTime);
            _checked = false; _offline = false; _loggedOffline = false; _loggedBad = false; _bad = false; _confirmed = false; _cached = false;
            try
            {
                if (File.Exists(CachePath))
                {
                    var c = JObject.Parse(File.ReadAllText(CachePath));
                    if (Same((string)c["folder"], folder))
                    {
                        _data = c["settings"] as JObject;
                        _cached = _data != null;
                        _pending = c["pending"] as JObject;
                        _pendingBase = c["pendingBase"] as JObject;
                        if (_pending != null && _pending.Count == 0) _pending = null;
                    }
                }
            }
            catch (Exception ex) { Log.Write("shop settings: local copy unreadable: " + ex.Message); }
            if (carry != null)
            {
                // the new folder's values were never seen, so these are written as saved (no "seen" value)
                if (_pending == null) _pending = new JObject();
                foreach (var p in carry.Properties()) { _pending[p.Name] = p.Value.DeepClone(); _pendingBase?.Remove(p.Name); }
                Log.Write("shop settings: " + carry.Count + " value(s) saved while the old shop folder could not be reached will be written to " + folder);
                WriteCache();
            }
        }

        /// <summary>Is the folder there? Asked on another thread and waited for at most 1.5 s: a network share that
        /// went away can take 20 s or more to answer, and this runs on CorelDRAW's own thread. Not answering in time
        /// throws an IOException. Also used by <see cref="ToolSettings.ShopFile"/>.</summary>
        internal static bool Reachable(string folder)
        {
            var last = _probe;
            if (last != null && !last.IsCompleted) throw new IOException("the folder " + folder + " is not answering");
            var t = Task.Run(() => Directory.Exists(folder));
            _probe = t;
            if (!t.Wait(1500)) throw new IOException("the folder " + folder + " is not answering");
            return t.Result;
        }

        private static void Refresh(bool force)
        {
            int now = Environment.TickCount;
            int wait = _offline ? 30000 : 2000;
            if (!force && _checked && unchecked(now - _checkedAt) >= 0 && unchecked(now - _checkedAt) < wait) return;
            _checked = true; _checkedAt = now;
            var path = PathIn(_folder);
            try
            {
                if (!Reachable(_folder)) throw new DirectoryNotFoundException("the folder " + _folder + " was not found");
                if (File.Exists(path))
                {
                    var st = File.GetLastWriteTimeUtc(path);
                    if (force || _data == null || st != _stamp || _offline || _bad || !_confirmed)
                    {
                        JObject read;
                        try
                        {
                            var text = ReadShared(path);
                            if (string.IsNullOrWhiteSpace(text)) throw new JsonReaderException("the file is empty");
                            read = JObject.Parse(text);
                        }
                        catch (JsonException ex)
                        {
                            // half-written by another PC, or edited by hand: keep the copy we have, write nothing over
                            // the file (values saved meanwhile wait on this PC) and look again later
                            if (!_loggedBad) { Log.Write("shop settings: " + path + " can't be read; the last copy is used and nothing is saved to it until it is fixed: " + ex.Message); _loggedBad = true; }
                            if (_data == null) _data = new JObject();
                            _bad = true;
                            Online();
                            return;
                        }
                        if (_bad) Log.Write("shop settings: " + path + " can be read again");
                        _data = read; _stamp = st; _loggedBad = false; _bad = false; _confirmed = true;
                        WriteCache();
                    }
                }
                else if (_data == null || _stamp != default(DateTime) || _offline || _bad || !_confirmed)
                {
                    // no shop file yet (or it was removed): every value comes from this PC until one is saved
                    _data = new JObject(); _stamp = default(DateTime); _bad = false; _confirmed = true;
                    WriteCache();
                }
                Online();
                if (_pending != null && _pending.Count > 0) FlushPending();
            }
            catch (Exception ex) { GoOffline("the shop folder can't be reached, the last copy is used: " + ex.Message); }
        }

        private static void Online()
        {
            if (!_offline) return;
            _offline = false; _loggedOffline = false;
            Log.Write("shop settings: the shop folder can be reached again");
        }

        private static void GoOffline(string why)
        {
            _offline = true;
            if (_data == null) _data = new JObject();
            if (!_loggedOffline) { Log.Write("shop settings: " + why); _loggedOffline = true; }
        }

        private static void FlushPending()
        {
            try
            {
                int n = 0;
                foreach (var p in _pending.Properties())
                {
                    // another PC changed this value since this PC saw it: the shop's newer value is kept
                    var b = _pendingBase?[p.Name] as JObject;
                    if (b != null)
                    {
                        var now = _data[p.Name];
                        bool had = (bool?)b["had"] ?? false;
                        bool same = had ? now != null && JToken.DeepEquals(now, b["v"]) : now == null;
                        if (!same)
                        {
                            Log.Write("shop settings: " + p.Name + " was changed on another PC while this PC was away; the shop's value is kept and this PC's (" + p.Value.ToString(Formatting.None) + ") is dropped");
                            continue;
                        }
                    }
                    _data[p.Name] = p.Value.DeepClone(); n++;
                }
                if (n > 0) WriteShop(_data);
                Log.Write("shop settings: " + n + " of " + _pending.Count + " value(s) saved while away were written to the shop folder");
                _pending = null; _pendingBase = null;
                WriteCache();
            }
            catch (Exception ex) { GoOffline("values saved while away not written yet: " + ex.Message); }
        }

        private static string ReadShared(string path)
        {
            for (int i = 0; ; i++)
            {
                try
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var r = new StreamReader(fs)) return r.ReadToEnd();
                }
                catch (IOException) when (i < 2) { Thread.Sleep(80); }   // being swapped in by another PC
            }
        }

        // ---------------------------------------------------------------- writing

        private static void WriteShop(JObject data)
        {
            var path = PathIn(_folder);
            var tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                File.WriteAllText(tmp, data.ToString(Formatting.Indented));
                for (int i = 0; ; i++)
                {
                    try
                    {
                        if (File.Exists(path))
                        {
                            try { File.Replace(tmp, path, null, true); }
                            catch (PlatformNotSupportedException) { File.Copy(tmp, path, true); File.Delete(tmp); }
                        }
                        else File.Move(tmp, path);
                        break;
                    }
                    catch (IOException) when (i < 3) { Thread.Sleep(100); }     // another PC is saving at this moment
                }
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            try { _stamp = File.GetLastWriteTimeUtc(path); } catch { _stamp = default(DateTime); }
            _checked = true; _checkedAt = Environment.TickCount; _confirmed = true;
            WriteCache();
        }

        /// <summary>The last good copy, on this PC: { folder, saved, settings, pending, pendingBase }.</summary>
        private static void WriteCache()
        {
            try
            {
                var c = new JObject
                {
                    ["folder"] = _folder,
                    ["saved"] = DateTime.Now.ToString("s"),
                    ["settings"] = _data ?? new JObject()
                };
                if (_pending != null && _pending.Count > 0)
                {
                    c["pending"] = _pending;
                    if (_pendingBase != null && _pendingBase.Count > 0) c["pendingBase"] = _pendingBase;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(CachePath));
                var tmp = CachePath + ".tmp";
                File.WriteAllText(tmp, c.ToString(Formatting.Indented));
                if (File.Exists(CachePath)) File.Replace(tmp, CachePath, null); else File.Move(tmp, CachePath);
            }
            catch (Exception ex) { Log.Write("shop settings: local copy not saved: " + ex.Message); }
        }

        /// <summary>Copies of shop data files (<see cref="ToolSettings.ShopFile"/>) that failed, logged once each.</summary>
        internal static readonly HashSet<string> LoggedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The shop setup file (*.dcsetup) in the add-on: Settings docker > Shop > Save shop setup… / Load shop setup… / Put
    /// back the settings from before (SettingsBridge). The reading, checking, backup and merge are the shared code of
    /// src\Shared\ShopSetupFile.cs (DeepCarveSetup.exe uses the same file); here are the add-on's own stores, so a
    /// loaded value is saved the way the Settings page saves it: whole-shop settings into the shop settings file when a
    /// shop folder is set (one write), the rest into this PC's tools.json; the order drawing autosave through
    /// <see cref="AddonSettings"/>; the time tracker's two settings through the running tracker; DeepCarve Files' two
    /// settings in files.json. Backups go next to the settings (%LOCALAPPDATA%\DeepCarveForCorel).
    /// </summary>
    internal static class ShopSetup
    {
        /// <summary>This PC's settings as targets of a shop setup.</summary>
        public static DeepCarve.Shared.ShopSetupTargets Targets()
        {
            var folder = Path.GetDirectoryName(ToolSettings.FilePath);
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var t = new DeepCarve.Shared.ShopSetupTargets
            {
                SettingsFolder = folder,
                Tools = Tools,
                // a backup DeepCarveSetup made holds this PC's own tools.json values: put back there only
                ToolsPcOnly = new LocalToolsStore(),
                Addon = new AddonStore(),
                TimeTracker = new TimeTrackerStore(),
                Files = FilesStore(),
                CheckSetting = Check,
            };
            t.ShopFile = (name, after) =>
            {
                var target = DeepCarve.Shared.ShopSetupFile.DefaultShopFileTarget(name, after, docs);
                if (target == null || !target.Shared) return target;
                // a shop folder that can't be reached now: its shop files are not written, and nothing is waited for
                // longer than 1.5 s (a share that went away can take tens of seconds to answer on CorelDRAW's thread)
                var shop = ((string)(after("shop.folder") as JValue) ?? "").Trim();
                var now = ToolSettings.ShopStatus();
                bool sameAsNow = string.Equals(shop, (ToolSettings.ShopFolder ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
                if (sameAsNow && now.State == "offline") { target.CantReach = true; return target; }
                bool there;
                try { there = ShopSettings.Reachable(shop); } catch (IOException) { there = false; }
                if (!there) target.CantReach = true;
                return target;
            };
            t.CopyIntoBackup.Add(ToolSettings.FilePath);
            t.CopyIntoBackup.Add(Path.Combine(folder, "settings.json"));
            t.CopyIntoBackup.Add(Path.Combine(folder, "files.json"));
            return t;
        }

        private static readonly ToolsStore Tools = new ToolsStore();

        private static DeepCarve.Shared.ShopSetupFileStore FilesStore()
            => new DeepCarve.Shared.ShopSetupFileStore(Path.Combine(Path.GetDirectoryName(ToolSettings.FilePath), "files.json"), null,
                                                       DeepCarve.Shared.ShopSetupFile.FilesNames, null);

        /// <summary>This PC's setup now (every setting and tool starting value in use, the shop's where it has one), the same
        /// <see cref="DeepCarve.Shared.ShopSetupFile.Source"/> that <see cref="Save"/> and the company sync both write.</summary>
        private static DeepCarve.Shared.ShopSetupFile.Source BuildSource()
        {
            // only keys this version still uses: a removed tool's old value (Weed border margin, paths.artwork ...) stays out
            var settings = ToolSettings.SavedKeys().Where(ToolSettings.IsKnownKey)
                                       .Select(k => new { k, v = ToolSettings.Effective(k) }).Where(x => x.v != null)
                                       .ToDictionary(x => x.k, x => x.v, StringComparer.Ordinal);
            // every other setting is at its starting value here: written as JSON null, so the PC that loads the file goes
            // back to the starting value too (and then matches the shop setup). Not the shop folder or this-PC-only settings.
            foreach (var k in ToolCatalog.Settings.Select(d => d.Key).Concat(ToolSettings.SharedExtraKeys))
            {
                if (string.IsNullOrEmpty(k) || k == ToolSettings.ShopFolderKey || ToolSettings.PerPcKeys.Contains(k) || settings.ContainsKey(k)) continue;
                settings[k] = JValue.CreateNull();
            }
            return new DeepCarve.Shared.ShopSetupFile.Source
            {
                Settings = settings,
                Addon = new AddonStore(),
                TimeTracker = new TimeTrackerStore(),
                Files = FilesStore(),
                ShopFile = InUse,
                Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                MoreProfileFolders = OwnFolders(),
                Ranges = RangeOf,
                SavedWith = "DeepCarve for CorelDRAW " + Version()
            };
        }

        /// <summary>Saves this PC's setup (every setting and tool starting value in use now, the shop's where it has one).</summary>
        public static DeepCarve.Shared.ShopSetupFile.Saved Save(string path)
        {
            var r = DeepCarve.Shared.ShopSetupFile.Save(BuildSource(), path, DateTime.UtcNow);
            Log.Write("shop setup: saved (" + r.Count + " values, " + r.LeftOutFolders.Count + " folders inside the profile left out)");
            return r;
        }

        /// <summary>This PC's setup now as the .dcsetup bytes, with no file written and no dialog: the company sync's push
        /// (CompanySyncService) sends exactly these. <paramref name="count"/> is how many values it holds.</summary>
        public static byte[] CurrentBytes(out int count)
        {
            var json = DeepCarve.Shared.ShopSetupFile.Build(BuildSource(), DateTime.UtcNow, out _, out count).ToString(Newtonsoft.Json.Formatting.Indented);
            return new System.Text.UTF8Encoding(false).GetBytes(json);
        }

        // the person's own folders that may sit outside the profile (Documents or Desktop moved, OneDrive): left out too
        private static List<string> OwnFolders()
        {
            var list = new List<string>();
            foreach (var f in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.Desktop,
                                      Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
            {
                try { var p = Environment.GetFolderPath(f); if (!string.IsNullOrWhiteSpace(p)) list.Add(p); } catch { }
            }
            foreach (var v in new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" })
            {
                try { var p = Environment.GetEnvironmentVariable(v); if (!string.IsNullOrWhiteSpace(p)) list.Add(p); } catch { }
            }
            return list;
        }

        // a setting's allowed range, written beside the values so DeepCarveSetup.exe checks them the same way
        private static JToken RangeOf(string key)
        {
            var def = ToolCatalog.Setting(key);
            if (def == null) return null;
            var kind = (def.Kind ?? "").Trim().ToLowerInvariant();
            if ((kind == "" || kind == "number") && !string.Equals((def.Unit ?? "").Trim(), "on/off", StringComparison.OrdinalIgnoreCase))
                return new JObject { ["min"] = def.Min, ["max"] = def.Max };
            if (kind == "choice" && def.Options != null && def.Options.Length > 0) return new JObject { ["choices"] = new JArray(def.Options) };
            return null;
        }

        /// <summary>How many of a shop setup's settings would be saved in the shop settings file (whole shop) now.</summary>
        public static int ShopWide(DeepCarve.Shared.ShopSetup s)
        {
            if (s == null || ToolSettings.ShopFolder == null) return 0;
            if (s.Settings[ToolSettings.ShopFolderKey] != null &&
                !DeepCarve.Shared.ShopSetupFile.SameValue(s.Settings[ToolSettings.ShopFolderKey], ToolSettings.Effective(ToolSettings.ShopFolderKey))) return 0;
            int n = 0;
            foreach (var p in s.Settings.Properties())
                if (ToolSettings.IsSharedKey(p.Name) && !DeepCarve.Shared.ShopSetupFile.SameValue(ToolSettings.Effective(p.Name), p.Value)) n++;
            return n;
        }

        /// <summary>Applies a shop setup (backup first). <paramref name="toShop"/>: values saved for the whole shop.</summary>
        public static DeepCarve.Shared.ShopSetupFile.Applied Apply(DeepCarve.Shared.ShopSetup s, out int toShop)
        {
            Tools.ToShop = 0;
            var r = DeepCarve.Shared.ShopSetupFile.Apply(s, Targets(), DateTime.Now);
            toShop = Tools.ToShop;
            Log.Write("shop setup: applied " + r.Changes + " values (" + toShop + " for the whole shop); backup in " + r.BackupFolder);
            return r;
        }

        public static DeepCarve.Shared.ShopSetupFile.Backup LatestBackup() => DeepCarve.Shared.ShopSetupFile.LatestBackup(Targets());

        public static string Undo(out int restored)
        {
            var t = Targets();
            var b = DeepCarve.Shared.ShopSetupFile.LatestBackup(t) ?? throw new ToolStop("There are no settings from before a shop setup to put back.");
            restored = b.Count;
            var words = DeepCarve.Shared.ShopSetupFile.Undo(b, t);
            Log.Write("shop setup: settings from before put back (" + b.Folder + ")");
            return words;
        }

        /// <summary>The tools\check-build.ps1 self-test (temp copies only; never this PC's settings).</summary>
        internal static List<string> SelfTest()
        {
            var fails = DeepCarve.Shared.ShopSetupFile.SelfTest();
            // T10: a removed tool's old value is not saved in a shop setup; tool starting values and remembered values are
            foreach (var k in new[] { "plot|weed-margin", "plot|inscription-margin", "paths|artwork", "paths|inserts" }.Select(x => x.Replace('|', '.')))
                if (ToolSettings.IsKnownKey(k)) fails.Add("shop setup: the removed " + k + " would still be saved");
            foreach (var k in new[] { "plot.mark-length", "lettering.engrave-extras", "shapes.vase-thickness", "panels.space-across.mode", "lettering.group-min.roman" })
                if (!ToolSettings.IsKnownKey(k)) fails.Add("shop setup: " + k + " would be left out");
            return fails;
        }

        // a loaded value of a setting with a range, or a choice, must fit it (else it is left out)
        private static string Check(string key, JToken v)
        {
            var def = ToolCatalog.Setting(key);
            if (def == null || v == null) return null;
            var kind = (def.Kind ?? "").Trim().ToLowerInvariant();
            if ((v.Type == JTokenType.Integer || v.Type == JTokenType.Float) && (kind == "" || kind == "number") &&
                !string.Equals((def.Unit ?? "").Trim(), "on/off", StringComparison.OrdinalIgnoreCase))
            {
                double n = (double)v;
                if (double.IsNaN(n) || n < def.Min || n > def.Max) return def.Label + " must be from " + ToolDialogs.Num(def.Min) + " to " + ToolDialogs.Num(def.Max) + ".";
            }
            if (v.Type == JTokenType.String && kind == "choice" && def.Options != null && def.Options.Length > 0 &&
                !def.Options.Contains(((string)v ?? "").Trim(), StringComparer.OrdinalIgnoreCase))
                return def.Label + ": not one of the choices.";
            return null;
        }

        // the shop data file in use now (the shop folder's copy when there is one, else this PC's), or null
        private static string InUse(string name)
        {
            var rel = name.Replace('/', '\\');
            try
            {
                var shop = ToolSettings.ShopFolder;
                if (shop != null && ToolSettings.ShopStatus().State != "offline")
                {
                    var p = Path.Combine(shop, rel);
                    if (File.Exists(p)) return p;
                }
                var local = ToolPaths.OwnPath(rel);
                return File.Exists(local) ? local : null;
            }
            catch { return null; }
        }

        private static string Version()
        {
            try { return System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? ""; } catch { return ""; }
        }

        /// <summary>tools.json and the shop settings file, through ToolSettings (values in use; saved where each belongs).</summary>
        private sealed class ToolsStore : DeepCarve.Shared.IShopSetupStore
        {
            public int ToShop;
            public IEnumerable<string> Names() => ToolSettings.SavedKeys();
            public JToken Get(string name) => ToolSettings.Effective(name);
            public void Apply(IList<KeyValuePair<string, JToken>> changes)
            {
                ToolSettings.ApplyValues(changes, out int n);
                ToShop += n;
            }
        }

        /// <summary>This PC's own tools.json only (never the shop settings file): to put back a backup setup made.</summary>
        private sealed class LocalToolsStore : DeepCarve.Shared.IShopSetupStore
        {
            public IEnumerable<string> Names() => ToolSettings.LocalKeys();
            public JToken Get(string name) => ToolSettings.LocalValue(name);
            public void Apply(IList<KeyValuePair<string, JToken>> changes) => ToolSettings.ApplyLocalValues(changes);
        }

        /// <summary>The order drawing autosave (settings.json), through the add-on's one settings object.</summary>
        private sealed class AddonStore : DeepCarve.Shared.IShopSetupStore
        {
            public IEnumerable<string> Names() => DeepCarve.Shared.ShopSetupFile.AddonNames;
            public JToken Get(string name)
            {
                var s = AddonSettings.Current;
                return name == "Autosave" ? new JValue(s.Autosave) : name == "AutosaveMinutes" ? new JValue(s.AutosaveMinutes) : null;
            }
            public void Apply(IList<KeyValuePair<string, JToken>> changes)
            {
                var s = AddonSettings.Current;
                bool on = s.Autosave; int min = s.AutosaveMinutes;
                foreach (var c in changes)
                {
                    if (c.Key == "Autosave") s.Autosave = c.Value == null ? true : (bool)c.Value;
                    else if (c.Key == "AutosaveMinutes") s.AutosaveMinutes = c.Value == null ? 5 : (int)Math.Round((double)c.Value);
                }
                try { s.Save(); }
                catch { s.Autosave = on; s.AutosaveMinutes = min; throw; }
                AddonSettings.NotifyChanged();
            }
        }

        /// <summary>The design time tracker's two settings (time.json "Settings"), through the running tracker when there is one.</summary>
        private sealed class TimeTrackerStore : DeepCarve.Shared.IShopSetupStore
        {
            public IEnumerable<string> Names() => DeepCarve.Shared.ShopSetupFile.TimeNames;
            public JToken Get(string name)
            {
                var s = Orders.TimeStore.Load().Settings ?? new Orders.TimeSettings();
                return name == "Enabled" ? new JValue(s.Enabled) : name == "IdleMinutes" ? new JValue(s.IdleMinutes) : null;
            }
            public void Apply(IList<KeyValuePair<string, JToken>> changes)
            {
                bool? on = null; int? idle = null;
                foreach (var c in changes)
                {
                    if (c.Key == "Enabled") on = c.Value == null ? true : (bool)c.Value;
                    else if (c.Key == "IdleMinutes") idle = c.Value == null ? 5 : (int)Math.Round((double)c.Value);
                }
                try { Orders.OrderTimer.SetSettings(on, idle); }
                catch
                {
                    // the tracker is not running (no order drawing yet): the file only
                    Orders.TimeStore.Update(f =>
                    {
                        if (on.HasValue) f.Settings.Enabled = on.Value;
                        if (idle.HasValue) f.Settings.IdleMinutes = idle.Value;
                    });
                }
            }
        }
    }
}
