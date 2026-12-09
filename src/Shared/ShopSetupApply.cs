using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// The shop setup file (*.dcsetup): applying one (backup first) and putting the settings from before back (split out
// of ShopSetupFile.cs; see the notes at the top of that file). Compiled into the add-on and DeepCarveSetup.exe, as
// ShopSetupFile.cs is.

namespace DeepCarve.Shared
{
    public static partial class ShopSetupFile
    {
        // ---------------------------------------------------------------- applying one (backup first)

        /// <summary>What applying did.</summary>
        public sealed class Applied
        {
            public int Changes, ShopFilesKept, Refused;
            /// <summary>The backup of the settings from before (a folder next to the settings); null when nothing
            /// changed (no backup is made then).</summary>
            public string BackupFolder;
            /// <summary>Shop files that were not written (their folder can't be reached, or writing failed).</summary>
            public List<string> ShopFilesNotWritten = new List<string>();
            /// <summary>Parts left out because this PC's file for them can't be read.</summary>
            public List<string> Skipped = new List<string>();
            public string Text;
        }

        /// <summary>Applies a shop setup for the Windows user running this program (DeepCarveSetup.exe): backup first, then
        /// the merge. Returns the backup folder (null when nothing needed to change). Throws with plain words when it
        /// could not be applied.</summary>
        public static string Apply(ShopSetup s) => Apply(s, ShopSetupTargets.ForCurrentUser(), DateTime.Now).BackupFolder;

        /// <summary>
        /// Applies a shop setup: a dated backup of every value it changes is saved first (next to the settings, with a
        /// copy of the settings files as they were), then the values in the file replace the ones here; settings not in
        /// the file are kept. When nothing would change, nothing is written and no backup is made. When a settings step
        /// fails, what was already changed is put back and the reason is thrown. A shop file that can't be written is
        /// only left out (counted), so one folder that can't be reached does not throw away all the other settings.
        /// </summary>
        public static Applied Apply(ShopSetup s, ShopSetupTargets t, DateTime now)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            var plan = Plan(s, t);
            var a = new Applied
            {
                ShopFilesKept = plan.KeptShopFiles.Count, Refused = plan.Refused.Count,
                ShopFilesNotWritten = plan.NotWritten.Select(x => x.Key).ToList(), Skipped = plan.Skipped.Select(x => x.Key).ToList()
            };
            string backup = null;
            if (plan.Changes > 0)
            {
                backup = MakeBackup(s, t, plan, now);
                try
                {
                    if (plan.Tools.Count > 0) t.Tools.Apply(plan.Tools);
                    if (plan.Addon.Count > 0) t.Addon?.Apply(plan.Addon);
                    if (plan.Time.Count > 0) t.TimeTracker?.Apply(plan.Time);
                    if (plan.Files.Count > 0) t.Files?.Apply(plan.Files);
                }
                catch (Exception ex)
                {
                    try { PutBack(backup, t); } catch { /* the backup folder stays for a person to use */ }
                    throw new IOException("The shop setup could not be applied, so the settings were put back as they were: " + ex.Message, ex);
                }
                foreach (var f in plan.ShopFiles)
                {
                    var where = plan.ShopFileTargets[f.Key];
                    try
                    {
                        // the root (shop folder or DeepCarve folder) must be there: only the folder under it is made
                        if (string.IsNullOrEmpty(where.Root) || (!where.MayMakeRoot && !Directory.Exists(where.Root))) throw new IOException("the folder can't be reached");
                        var full = System.IO.Path.GetFullPath(where.Path);
                        var root = System.IO.Path.GetFullPath(where.Root).TrimEnd('\\', '/') + "\\";
                        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException("not inside its folder");
                        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full));
                        WriteText(full, f.Value.ToString(Formatting.Indented));
                    }
                    catch (Exception) { a.ShopFilesNotWritten.Add(f.Key); plan.NotWritten.Add(new KeyValuePair<string, string>(f.Key, NotReached)); }
                }
            }
            a.Changes = plan.Changes - plan.ShopFiles.Count(f => a.ShopFilesNotWritten.Contains(f.Key));
            a.BackupFolder = backup;
            var w = new StringBuilder(s.SavedText.Length > 0 ? "The shop setup from " + s.SavedText + " was applied" : "The shop setup was applied");
            w.Append(a.Changes == 0 ? ": nothing needed to change." : ": " + Plural(a.Changes, "value") + " changed.");
            if (backup != null) w.Append(" The settings from before were saved, so they can be put back.");
            AppendLeftOut(w, plan);
            a.Text = w.ToString();
            return a;
        }

        private static string MakeBackup(ShopSetup s, ShopSetupTargets t, Planned plan, DateTime now)
        {
            var root = t.SettingsFolder ?? throw new IOException("The settings folder is not known.");
            Directory.CreateDirectory(root);
            var name = BackupPrefix + now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
            var folder = System.IO.Path.Combine(root, name);
            for (int i = 2; Directory.Exists(folder); i++) folder = System.IO.Path.Combine(root, name + " (" + i + ")");
            Directory.CreateDirectory(folder);
            foreach (var f in t.CopyIntoBackup ?? new List<string>())
            {
                try { if (File.Exists(f)) File.Copy(f, System.IO.Path.Combine(folder, System.IO.Path.GetFileName(f)), false); } catch { /* the values below are the backup */ }
            }
            var info = new JObject
            {
                ["type"] = BackupType,
                ["made"] = now.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                ["setupSaved"] = s.Saved == default(DateTime) ? null : s.Saved.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                // "pc": the tool values are this PC's own tools.json values (setup); "inUse": the values in use (the add-on)
                ["toolsWhere"] = t.ToolsArePcOnly ? "pc" : "inUse",
                ["tools"] = Before(t.Tools, plan.Tools),
                ["addon"] = Before(t.Addon, plan.Addon),
                ["timeTracker"] = Before(t.TimeTracker, plan.Time),
                ["files"] = Before(t.Files, plan.Files),
            };
            var data = new JArray();
            int n = 0;
            foreach (var f in plan.ShopFiles)
            {
                var where = plan.ShopFileTargets[f.Key];
                var e = new JObject { ["name"] = f.Key, ["path"] = where.Path, ["had"] = File.Exists(where.Path) };
                if (File.Exists(where.Path))
                {
                    var copy = "shop file " + (++n) + ".json";
                    File.Copy(where.Path, System.IO.Path.Combine(folder, copy), false);
                    e["copy"] = copy;
                }
                e["wrote"] = f.Value.ToString(Formatting.Indented);
                data.Add(e);
            }
            info["shopFiles"] = data;
            WriteText(System.IO.Path.Combine(folder, BackupInfoFile), info.ToString(Formatting.Indented));
            return folder;
        }

        // the values before: { name: { had: true, v: value } | { had: false } }
        private static JObject Before(IShopSetupStore store, List<KeyValuePair<string, JToken>> changes)
        {
            var o = new JObject();
            foreach (var c in changes)
            {
                var v = SafeGet(store, c.Key);
                o[c.Key] = v == null ? new JObject { ["had"] = false } : new JObject { ["had"] = true, ["v"] = v.DeepClone() };
            }
            return o;
        }

        // ---------------------------------------------------------------- putting the settings from before back

        /// <summary>A backup made before a shop setup was applied.</summary>
        public sealed class Backup
        {
            public string Folder;
            public DateTime Made;           // local time
            public DateTime SetupSaved;     // UTC; default when not known
            public int Count;
            public string Text;
        }

        /// <summary>The newest backup that was not put back yet and holds something (null when there is none). A backup
        /// that can't be read, or holds nothing, is passed over, so an older real one is still found.</summary>
        public static Backup LatestBackup(ShopSetupTargets t)
        {
            DirectoryInfo[] dirs;
            try
            {
                if (t?.SettingsFolder == null || !Directory.Exists(t.SettingsFolder)) return null;
                dirs = new DirectoryInfo(t.SettingsFolder).GetDirectories(BackupPrefix + "*");
            }
            catch { return null; }
            foreach (var dir in dirs.OrderByDescending(d => d.Name, StringComparer.Ordinal))
            {
                try
                {
                    var b = ReadBackup(dir.FullName);
                    if (b != null && b.Count > 0) return b;
                }
                catch { /* a damaged backup: look at the next one */ }
            }
            return null;
        }

        private static Backup ReadBackup(string folder)
        {
            var file = System.IO.Path.Combine(folder, BackupInfoFile);
            if (!File.Exists(file) || new FileInfo(file).Length > 4 * MaxBytes) return null;
            JObject o;
            try { o = ParseJson(File.ReadAllText(file)) as JObject; } catch { return null; }
            if (o == null || (string)(o["type"] as JValue) != BackupType || o["putBack"] != null) return null;
            var b = new Backup { Folder = folder };
            if (DateTime.TryParse((string)(o["made"] as JValue), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var made))
                b.Made = DateTime.SpecifyKind(made, DateTimeKind.Utc).ToLocalTime();
            if (DateTime.TryParse((string)(o["setupSaved"] as JValue), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var ss))
                b.SetupSaved = DateTime.SpecifyKind(ss, DateTimeKind.Utc);
            foreach (var part in new[] { "tools", "addon", "timeTracker", "files" }) b.Count += (o[part] as JObject)?.Count ?? 0;
            b.Count += (o["shopFiles"] as JArray)?.Count ?? 0;
            b.Text = "Settings from before the shop setup was loaded " + (b.Made == default(DateTime) ? "" : "on " + DateWords(b.Made) + " at " +
                     b.Made.ToString("h:mm tt", Us)) + (b.Count > 0 ? " (" + Plural(b.Count, "value") + ")" : "") + ".";
            return b;
        }

        /// <summary>Puts back the values a backup holds (only those: settings changed since in other ways are kept), and
        /// marks the backup as used. Returns plain words.</summary>
        public static string Undo(Backup b, ShopSetupTargets t)
        {
            if (b == null || string.IsNullOrEmpty(b.Folder)) throw new IOException("There are no settings from before a shop setup to put back.");
            int n = PutBack(b.Folder, t);
            try
            {
                var file = System.IO.Path.Combine(b.Folder, BackupInfoFile);
                var o = (JObject)ParseJson(File.ReadAllText(file));
                o["putBack"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
                WriteText(file, o.ToString(Formatting.Indented));
            }
            catch { /* the values are back; the backup could be offered again, which does no harm */ }
            return n == 0 ? "The settings from before the shop setup were already in place." : "The settings from before the shop setup were put back (" + Plural(n, "value") + ").";
        }

        private static int PutBack(string folder, ShopSetupTargets t)
        {
            var file = System.IO.Path.Combine(folder, BackupInfoFile);
            var o = ParseJson(File.ReadAllText(file)) as JObject;
            if (o == null || (string)(o["type"] as JValue) != BackupType) throw new IOException("The backup can't be read.");
            int n = 0;
            // a backup setup made holds this PC's own tools.json values: put back there only, never into the shop file
            var tools = (string)(o["toolsWhere"] as JValue) == "pc" ? (t.ToolsPcOnly ?? (t.ToolsArePcOnly ? t.Tools : null)) : t.Tools;
            n += Restore(o["tools"] as JObject, tools, IsSetupKeyOrShopFolder);
            n += Restore(o["addon"] as JObject, t.Addon, k => AddonNames.Contains(k));
            n += Restore(o["timeTracker"] as JObject, t.TimeTracker, k => TimeNames.Contains(k));
            n += Restore(o["files"] as JObject, t.Files, k => FilesNames.Contains(k));
            foreach (var e in (o["shopFiles"] as JArray ?? new JArray()).OfType<JObject>())
            {
                var name = ShopFileNames.FirstOrDefault(x => x == (string)(e["name"] as JValue));
                var path = (string)(e["path"] as JValue);
                if (name == null || string.IsNullOrEmpty(path)) continue;
                // only the file this shop setup wrote: the path must end with the shop file's own name
                if (!path.Replace('/', '\\').EndsWith("\\" + name.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    if ((bool?)e["had"] == true)
                    {
                        var copy = System.IO.Path.Combine(folder, System.IO.Path.GetFileName((string)(e["copy"] as JValue) ?? ""));
                        if (File.Exists(copy)) { File.Copy(copy, path, true); n++; }
                    }
                    else if (File.Exists(path) && File.ReadAllText(path) == (string)(e["wrote"] as JValue)) { File.Delete(path); n++; }   // unchanged since: removed again
                }
                catch { /* that file stays as it is */ }
            }
            return n;
        }

        private static bool IsSetupKeyOrShopFolder(string k) => IsSetupKey(k);

        private static int Restore(JObject before, IShopSetupStore store, Func<string, bool> allowed)
        {
            if (before == null || store == null) return 0;
            var changes = new List<KeyValuePair<string, JToken>>();
            foreach (var p in before.Properties())
            {
                if (!allowed(p.Name) || !(p.Value is JObject b)) continue;
                var v = (bool?)b["had"] == true ? b["v"] : null;
                if (!SameValue(SafeGet(store, p.Name), v)) changes.Add(new KeyValuePair<string, JToken>(p.Name, v));
            }
            if (changes.Count > 0) store.Apply(changes);
            return changes.Count;
        }
    }
}
