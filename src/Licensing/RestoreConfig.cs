using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Licensing
{
    /// <summary>
    /// The config file that is always kept (owner, 2026-12-11: "we should always keep a config file so that if it does get
    /// deleted it can easily be restored"): restore.json in the license folder, written at every CorelDRAW start and again
    /// just before a removal. It says what was installed and where, the trial key, whether this PC runs on the trial or
    /// on a subscription, the files a removal took out, and where the copy of the shop settings is.
    ///
    /// The shop settings themselves (%LOCALAPPDATA%\DeepCarveForCorel\*.json) and the sign-in (the browser data folders
    /// there) are never removed; a copy of the settings files is kept in settings-backup\ beside this file, and put back
    /// after a restore when one is missing. No password, token, cookie or e-mail is ever written here.
    /// </summary>
    public sealed class RestoreConfig
    {
        public const string FileName = "restore.json";
        public const string BackupFolder = "settings-backup";
        public const string ModeTrial = "trial", ModeSubscription = "subscription";

        public string Mode { get; set; } = ModeTrial;
        public string Key { get; set; }
        public string AddonFolder { get; set; }
        public string Version { get; set; }
        /// <summary>Where the shop settings live (copied to <see cref="BackupFolder"/>).</summary>
        public string SettingsFolder { get; set; }
        public DateTime? SavedUtc { get; set; }
        public DateTime? RemovedUtc { get; set; }
        /// <summary>The files a removal took out: path inside the add-on folder, size and SHA-256.</summary>
        public List<RemovedFile> Removed { get; set; } = new List<RemovedFile>();

        public sealed class RemovedFile
        {
            public string Path { get; set; }
            public long Size { get; set; }
            public string Sha256 { get; set; }
        }

        public static RestoreConfig Load(string folder)
        {
            var o = SignedAnswer.ReadFile(System.IO.Path.Combine(folder, FileName));
            var c = new RestoreConfig();
            if (o == null) return c;
            c.Mode = SignedAnswer.Text(o["mode"]) == ModeSubscription ? ModeSubscription : ModeTrial;
            c.Key = SignedAnswer.Text(o["key"]);
            c.AddonFolder = SignedAnswer.Text(o["addonFolder"]);
            c.Version = SignedAnswer.Text(o["version"]);
            c.SettingsFolder = SignedAnswer.Text(o["settingsFolder"]);
            if (SignedAnswer.Time(o["savedUtc"], out var s)) c.SavedUtc = s;
            if (SignedAnswer.Time(o["removedUtc"], out var r)) c.RemovedUtc = r;
            if (o["removed"] is JArray files)
                foreach (var f in files.OfType<JObject>())
                    c.Removed.Add(new RemovedFile { Path = SignedAnswer.Text(f["path"]), Size = f["size"]?.Type == JTokenType.Integer ? (long)f["size"] : 0, Sha256 = SignedAnswer.Text(f["sha256"]) });
            return c;
        }

        public void Save(string folder, DateTime nowUtc)
        {
            SavedUtc = nowUtc;
            var o = new JObject
            {
                ["format"] = 1,
                ["mode"] = Mode,
                ["key"] = Key,
                ["addonFolder"] = AddonFolder,
                ["version"] = Version,
                ["settingsFolder"] = SettingsFolder,
                ["savedUtc"] = SignedAnswer.Stamp(nowUtc),
                ["removedUtc"] = RemovedUtc.HasValue ? SignedAnswer.Stamp(RemovedUtc.Value) : null,
                ["removed"] = new JArray(Removed.Select(f => new JObject { ["path"] = f.Path, ["size"] = f.Size, ["sha256"] = f.Sha256 })),
            };
            SignedAnswer.ReplaceFile(System.IO.Path.Combine(folder, FileName), o.ToString(Formatting.Indented));
        }

        /// <summary>Copies the shop settings files (the *.json at the top of <see cref="SettingsFolder"/>) to
        /// settings-backup\ in <paramref name="licenseFolder"/>. Returns how many.</summary>
        public int BackupSettings(string licenseFolder)
        {
            if (string.IsNullOrEmpty(SettingsFolder) || !Directory.Exists(SettingsFolder)) return 0;
            var to = System.IO.Path.Combine(licenseFolder, BackupFolder);
            Directory.CreateDirectory(to);
            int n = 0;
            foreach (var f in Directory.GetFiles(SettingsFolder, "*.json", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    if (new FileInfo(f).Length > 8 * 1024 * 1024) continue;
                    File.Copy(f, System.IO.Path.Combine(to, System.IO.Path.GetFileName(f)), true);
                    n++;
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            return n;
        }

        /// <summary>Puts back each kept settings file that is missing from <see cref="SettingsFolder"/> (one that is there
        /// is never overwritten). Returns how many.</summary>
        public int RestoreSettings(string licenseFolder)
        {
            var from = System.IO.Path.Combine(licenseFolder, BackupFolder);
            if (string.IsNullOrEmpty(SettingsFolder) || !Directory.Exists(from)) return 0;
            Directory.CreateDirectory(SettingsFolder);
            int n = 0;
            foreach (var f in Directory.GetFiles(from, "*.json", SearchOption.TopDirectoryOnly))
            {
                var dest = System.IO.Path.Combine(SettingsFolder, System.IO.Path.GetFileName(f));
                if (File.Exists(dest)) continue;
                try { File.Copy(f, dest, false); n++; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            return n;
        }
    }
}
