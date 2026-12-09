using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    // SettingsBridge (see SettingsBridge.cs): the shop setup file (.dcsetup) - save, load, apply, undo.
    internal static partial class SettingsBridge
    {
        // ---------------------------------------------------------------- the shop setup file (.dcsetup)
        // settings.shopSetup.save / load / apply / undo (SettingsDocker shows the file windows). The reading, checking,
        // backup and merge are src\Shared\ShopSetupFile.cs (the same code as DeepCarveSetup.exe), through Tools\ShopSettings.cs ShopSetup.

        // the shop setup loaded and shown (token -> the checked file as read then): Apply uses exactly what the person saw
        private static readonly Dictionary<string, DeepCarve.Shared.ShopSetup> SetupTokens = new Dictionary<string, DeepCarve.Shared.ShopSetup>(StringComparer.Ordinal);

        // DeepCarve Files keeps its settings in memory and saves them when its window closes, which would undo what a shop
        // setup writes into files.json: it must be closed first
        private static bool FilesAppRunning()
        {
            try
            {
                if (System.Threading.Mutex.TryOpenExisting("DeepCarveFiles.OneWindow", out var m)) { m.Dispose(); return true; }
            }
            catch (UnauthorizedAccessException) { return true; }
            catch { }
            return false;
        }

        // true when the newest backup holds DeepCarve Files values
        private static bool BackupHasFiles()
        {
            try
            {
                var b = ShopSetup.LatestBackup();
                if (b == null) return false;
                var o = DeepCarve.Shared.ShopSetupFile.ParseJson(System.IO.File.ReadAllText(System.IO.Path.Combine(b.Folder, "backup.json"))) as JObject;
                return (o?["files"] as JObject)?.Count > 0;
            }
            catch { return false; }
        }

        /// <summary>toolSettings.list "shopSetup": { backupDate (local "yyyy-MM-ddTHH:mm:ss", or null when there is no backup), backupNote }.</summary>
        private static object ShopSetupInfo()
        {
            try
            {
                var b = ShopSetup.LatestBackup();
                if (b == null) return new { backupDate = (string)null, backupNote = (string)null };
                var note = (b.SetupSaved != default(DateTime) ? "It was made before the shop setup from " + DeepCarve.Shared.ShopSetupFile.DateWords(b.SetupSaved.ToLocalTime()) + " was loaded. " : "") +
                           (b.Count > 0 ? "It holds the " + DeepCarve.Shared.ShopSetupFile.Plural(b.Count, "value") + " that shop setup changed." : "");
                return new { backupDate = b.Made == default(DateTime) ? null : b.Made.ToString("yyyy-MM-dd'T'HH:mm:ss"), backupNote = note.Trim() };
            }
            catch (Exception ex)
            {
                Log.Write("settings: shop setup backups not read: " + ex.Message);
                return new { backupDate = (string)null, backupNote = (string)null };
            }
        }

        /// <summary>settings.shopSetup.save (a file chosen): { path, file, count, date, leftOut, note }.</summary>
        public static object SaveShopSetup(string path)
        {
            DeepCarve.Shared.ShopSetupFile.Saved r;
            try { r = ShopSetup.Save(path); }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                throw new ToolStop("The shop setup could not be saved: " + ex.Message);
            }
            string note = null;
            if (r.LeftOutFolders.Count > 0)
                note = "Left out: " + string.Join(", ", r.LeftOutFolders.Select(LabelOf)) + ". Those settings keep their usual folder on another PC.";
            return new { path = r.Path, file = System.IO.Path.GetFileName(r.Path), count = r.Count, date = DateTime.Now.ToString("yyyy-MM-dd"),
                         leftOut = r.LeftOutFolders.Count, note };
        }

        /// <summary>settings.shopSetup.load (a file chosen): reads and checks it and says what it would change, changing
        /// nothing: { token, file, date, count, changes, shopWide, notes }. A file that is not a shop setup: a plain message.</summary>
        public static object LoadShopSetup(string path)
        {
            var s = DeepCarve.Shared.ShopSetupFile.Read(path, out var error);
            if (s == null) throw new ToolStop(System.IO.Path.GetFileName(path) + " can't be loaded: " + (error ?? "it is not a DeepCarve shop setup."));
            var p = DeepCarve.Shared.ShopSetupFile.Compare(s, ShopSetup.Targets());
            var notes = new List<string>();
            var also = new List<string>();
            if (s.Addon.Count > 0) also.Add("saving order drawings automatically");
            if (s.TimeTracker.Count > 0) also.Add("the design time tracker");
            if (s.Files.Count > 0) also.Add("DeepCarve Files' settings");
            if (s.ShopFiles.Count > 0) also.Add(DeepCarve.Shared.ShopSetupFile.Plural(s.ShopFiles.Count, "shop file") + " (font sets, font groups, granite color groups)");
            if (also.Count > 0) notes.Add("Counted in these: " + DeepCarve.Shared.ShopSetupFile.JoinWords(also) + ".");
            if (p.ShopFilesKept > 0)
                notes.Add(DeepCarve.Shared.ShopSetupFile.Plural(p.ShopFilesKept, "shop file") + " (font sets, font groups, granite color groups) " +
                          (p.ShopFilesKept == 1 ? "is" : "are") + " kept as the shop settings folder has " + (p.ShopFilesKept == 1 ? "it" : "them") + " now.");
            if (p.Refused > 0)
                notes.Add(DeepCarve.Shared.ShopSetupFile.Plural(p.Refused, "value") + (p.Refused == 1 ? " is" : " are") + " outside the allowed range and left out.");
            if (s.Ignored > 0)
                notes.Add(DeepCarve.Shared.ShopSetupFile.Plural(s.Ignored, "entry", "entries") + " DeepCarve does not use " + (s.Ignored == 1 ? "is" : "are") + " ignored.");
            if (p.BackToStart > 0)
                notes.Add(DeepCarve.Shared.ShopSetupFile.Plural(p.BackToStart, "setting") + " " + (p.BackToStart == 1 ? "goes" : "go") + " back to the starting value, as on the PC that saved it.");
            if (p.ShopFilesNotWritten > 0)
                notes.Add(DeepCarve.Shared.ShopSetupFile.Plural(p.ShopFilesNotWritten, "shop file") + " " + (p.ShopFilesNotWritten == 1 ? "is" : "are") +
                          " not written: the shop folder can't be reached, or it is not a folder this PC uses.");
            foreach (var sk in p.Skipped)
                notes.Add(char.ToUpperInvariant(sk[0]) + sk.Substring(1) + " " + (sk.EndsWith("settings") ? "are" : "is") + " left out: that settings file on this PC can't be read.");
            if (s.Files.Count > 0 && FilesAppRunning())
                notes.Add("DeepCarve Files is open: close it before you apply, so it keeps the settings from the shop setup.");
            var newFolder = s.Settings[ToolSettings.ShopFolderKey] as JValue;
            if (newFolder != null && !DeepCarve.Shared.ShopSetupFile.SameValue(newFolder, ToolSettings.Effective(ToolSettings.ShopFolderKey)))
                notes.Add("It sets the shop settings folder to " + ((string)newFolder ?? "") + ": settings that folder already has are used from it.");
            var token = Guid.NewGuid().ToString("N");
            lock (SetupTokens) { SetupTokens.Clear(); SetupTokens[token] = s; }
            return new
            {
                token, file = System.IO.Path.GetFileName(path),
                date = s.Saved == default(DateTime) ? null : s.Saved.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                count = s.Count, changes = p.Changes, shopWide = ShopSetup.ShopWide(s), notes
            };
        }

        /// <summary>settings.shopSetup.apply { token }: applies the file loaded (backup first): { applied, date, backupDate, note }.</summary>
        public static object ApplyShopSetup(JObject payload)
        {
            SubscriptionLock.Require();   // the setup DeepCarve sends at sign-in is applied by the sign-in code, not here
            var token = (string)payload["token"] ?? "";
            DeepCarve.Shared.ShopSetup s;
            lock (SetupTokens) { if (!SetupTokens.TryGetValue(token, out s)) throw new ToolStop("Load the shop setup again, then apply it."); }
            if (s.Files.Count > 0 && FilesAppRunning())
                throw new ToolStop("Close DeepCarve Files first, then apply the shop setup again. Nothing was changed.");
            lock (SetupTokens) SetupTokens.Remove(token);
            DeepCarve.Shared.ShopSetupFile.Applied r;
            int toShop;
            try { r = ShopSetup.Apply(s, out toShop); }
            catch (ToolStop) { throw; }
            catch (Exception ex) { throw new ToolStop(ex.Message); }
            var notes = new List<string>();
            if (toShop > 0) notes.Add(DeepCarve.Shared.ShopSetupFile.Plural(toShop, "setting") + " marked Whole shop " + (toShop == 1 ? "was" : "were") + " saved in the shop settings folder, for every PC of the shop.");
            if (r.ShopFilesKept > 0) notes.Add("The shop settings folder kept its own copy of " + DeepCarve.Shared.ShopSetupFile.Plural(r.ShopFilesKept, "shop file") + ".");
            if (s.Addon.Count > 0) notes.Add("A change to saving order drawings automatically is used from the next order drawing.");
            if (s.Files.Count > 0) notes.Add("DeepCarve Files uses its settings from the shop setup the next time it starts.");
            if (r.ShopFilesNotWritten.Count > 0)
                notes.Add(DeepCarve.Shared.ShopSetupFile.Plural(r.ShopFilesNotWritten.Count, "shop file") + " " + (r.ShopFilesNotWritten.Count == 1 ? "was" : "were") +
                          " not written: the shop folder can't be reached, or it is not a folder this PC uses.");
            foreach (var sk in r.Skipped)
                notes.Add(char.ToUpperInvariant(sk[0]) + sk.Substring(1) + " " + (sk.EndsWith("settings") ? "were" : "was") + " left out: that settings file on this PC can't be read.");
            var b = r.BackupFolder == null ? null : ShopSetup.LatestBackup();
            return new
            {
                applied = r.Changes,
                date = s.Saved == default(DateTime) ? null : s.Saved.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                backupDate = b == null || b.Made == default(DateTime) ? null : b.Made.ToString("yyyy-MM-dd'T'HH:mm:ss"),
                backup = r.BackupFolder != null,
                note = notes.Count == 0 ? null : string.Join(" ", notes)
            };
        }

        /// <summary>settings.shopSetup.undo: puts back the settings from before the last shop setup: { restored, note }.</summary>
        public static object UndoShopSetup()
        {
            SubscriptionLock.Require();
            string words;
            int n;
            if (BackupHasFiles() && FilesAppRunning())
                throw new ToolStop("Close DeepCarve Files first, then put back the settings from before again. Nothing was changed.");
            try { words = ShopSetup.Undo(out n); }
            catch (ToolStop) { throw; }
            catch (Exception ex) { throw new ToolStop("The settings from before could not be put back: " + ex.Message); }
            return new { restored = n, note = words.StartsWith("The settings from before the shop setup were already") ? words : null };
        }

        private static string LabelOf(string key)
        {
            try
            {
                var def = ToolCatalog.Setting(key);
                if (def != null && !string.IsNullOrEmpty(def.Label)) return def.Label;
                var x = ExtrasSettings.All(false).FirstOrDefault(i => i.Key == key);
                if (x != null) return x.Label;
            }
            catch { }
            switch (key)
            {
                case "files.LocalFolder": return "DeepCarve Files' own documents folder";
                default: return key;
            }
        }
    }
}
