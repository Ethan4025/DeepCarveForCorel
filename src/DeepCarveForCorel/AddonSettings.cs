using System;
using System.IO;
using Newtonsoft.Json;

namespace DeepCarve.Corel
{
    /// <summary>Settings kept on this PC (the Settings panel of the docker).</summary>
    public sealed class AddonSettings
    {
        public bool Autosave { get; set; } = true;          // save open order artboards on a timer
        public int AutosaveMinutes { get; set; } = 5;

        // Updates (owner, 2026-12-09: check the releases repo each time CorelDRAW opens; Updates\UpdateService.cs)
        public bool UpdatesCheckOnStart { get; set; } = true;   // Settings > Updates > About and updates
        public string UpdatesChannel { get; set; } = "beta";    // "beta" now; "stable" after the beta (approved releases only)
        public string UpdatesSource { get; set; } = "github";   // "github" now; "deepcarve" later (deepcarve.online)
        public string UpdatesLastCheckUtc { get; set; }         // ISO time of the last check, or null
        public string UpdatesLastResult { get; set; }           // its result in plain English
        public string UpdatesLogSeen { get; set; }              // the failed update.log already reported (its time), so it is told once

        private static AddonSettings _current;
        /// <summary>The one settings object of this CorelDRAW process, shared by every docker instance.</summary>
        public static AddonSettings Current => _current ?? (_current = Load());

        /// <summary>Raised after <see cref="Current"/> was changed and saved somewhere other than the main docker's own
        /// Settings page (a shop setup loaded in the Settings docker), so whoever runs the autosave timer can follow it.</summary>
        public static event Action<AddonSettings> Changed;

        internal static void NotifyChanged()
        {
            try { Changed?.Invoke(Current); }
            catch (Exception ex) { Log.Write("settings: autosave change not passed on: " + ex.Message); }
        }

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "settings.json");

        public AddonSettings Normalized()
        {
            if (AutosaveMinutes < 1) AutosaveMinutes = 1;
            if (AutosaveMinutes > 120) AutosaveMinutes = 120;
            if (UpdatesChannel != "beta" && UpdatesChannel != "stable") UpdatesChannel = "beta";
            if (UpdatesSource != "github" && UpdatesSource != "deepcarve") UpdatesSource = "github";
            return this;
        }

        public static AddonSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return (JsonConvert.DeserializeObject<AddonSettings>(File.ReadAllText(FilePath)) ?? new AddonSettings()).Normalized();
            }
            catch (Exception ex) { Log.Write("settings unreadable, using defaults: " + ex.Message); }
            return new AddonSettings();
        }

        public void Save()
        {
            Normalized();
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(this, Formatting.Indented));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
        }
    }
}
