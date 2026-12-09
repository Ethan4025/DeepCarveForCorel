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

// The shop setup file (*.dcsetup): what a shop setup holds and where it goes (split out of ShopSetupFile.cs; see the
// notes at the top of that file). Compiled into the add-on and DeepCarveSetup.exe, as ShopSetupFile.cs is.

namespace DeepCarve.Shared
{
    /// <summary>A shop setup file as read (checked): what it holds and when it was saved.</summary>
    public sealed class ShopSetup
    {
        /// <summary>The file it was read from (null when parsed from text).</summary>
        public string Path { get; internal set; }
        /// <summary>The "format" number of the file (1 today).</summary>
        public int Format { get; internal set; }
        /// <summary>When it was saved (UTC); default(DateTime) when the file does not say.</summary>
        public DateTime Saved { get; internal set; }
        /// <summary>Which program wrote it (only shown).</summary>
        public string SavedWith { get; internal set; }
        /// <summary>The settings (tools.json keys), checked: unknown or refused names are already left out.</summary>
        public JObject Settings { get; internal set; } = new JObject();
        /// <summary>The add-on's order drawing autosave (settings.json): Autosave, AutosaveMinutes.</summary>
        public JObject Addon { get; internal set; } = new JObject();
        /// <summary>The design time tracker (the settings part of time.json): Enabled, IdleMinutes.</summary>
        public JObject TimeTracker { get; internal set; } = new JObject();
        /// <summary>DeepCarve Files' own two settings (files.json): KeepOnTop, LocalFolder.</summary>
        public JObject Files { get; internal set; } = new JObject();
        /// <summary>Shop data files (font sets, font groups, smallest size per font, granite color groups), by their name
        /// in <see cref="ShopSetupFile.ShopFileNames"/>.</summary>
        public JObject ShopFiles { get; internal set; } = new JObject();
        /// <summary>Entries of the file that were left out (unknown, not allowed, or a wrong kind of value).</summary>
        public int Ignored { get; internal set; }
        /// <summary>The allowed range of a setting as the program that saved the file knew it: key -> { min, max } or
        /// { choices: [...] } (optional; used where this program has no check of its own, i.e. DeepCarveSetup.exe).</summary>
        public JObject Ranges { get; internal set; } = new JObject();

        /// <summary>How many values it holds (every setting, the autosave, time tracker and DeepCarve Files values, the shop files).</summary>
        public int Count => Settings.Count + Addon.Count + TimeTracker.Count + Files.Count + ShopFiles.Count;

        /// <summary>The date it was saved, as words in this PC's time ("December 6, 2026"), or "".</summary>
        public string SavedText => Saved == default(DateTime) ? "" : ShopSetupFile.DateWords(Saved.ToLocalTime());

        /// <summary>What it holds, in plain words, e.g. "142 settings, the order drawing autosave and 2 shop files".</summary>
        public string Summary
        {
            get
            {
                var parts = new List<string> { ShopSetupFile.Plural(Settings.Count, "setting") };
                if (Addon.Count > 0) parts.Add("the order drawing autosave");
                if (TimeTracker.Count > 0) parts.Add("the design time tracker");
                if (Files.Count > 0) parts.Add("DeepCarve Files' settings");
                if (ShopFiles.Count > 0) parts.Add(ShopSetupFile.Plural(ShopFiles.Count, "shop file"));
                return ShopSetupFile.JoinWords(parts);
            }
        }
    }

    /// <summary>
    /// A place settings are kept: tools.json (one key per setting), settings.json, the settings part of time.json,
    /// files.json. Values are JSON; a null value given to <see cref="Apply"/> removes the name (back to its starting value).
    /// </summary>
    public interface IShopSetupStore
    {
        IEnumerable<string> Names();
        /// <summary>The value saved for a name, or null when none is.</summary>
        JToken Get(string name);
        /// <summary>Saves the changes together (null = remove). Throws with plain words when it can't.</summary>
        void Apply(IList<KeyValuePair<string, JToken>> changes);
    }

    /// <summary>Where a shop data file goes on this PC. <see cref="Shared"/>: in the shop settings folder (every PC uses
    /// it), so a copy already there is kept.</summary>
    public sealed class ShopSetupDataTarget
    {
        public string Path;
        public bool Shared;
        /// <summary>The folder the file goes under (the shop settings folder, or the DeepCarve folder). It must already
        /// be there: only the Lettering or Granite Fills folder under it is ever made, never the root itself.</summary>
        public string Root;
        /// <summary>The root can't be reached now (e.g. a network share that is offline): the file is not written.</summary>
        public bool CantReach;
        /// <summary>The root is DeepCarve's own usual folder on this PC (DeepCarve in Documents), which may be made if it
        /// is not there yet (as DeepCarve itself does the first time it saves something).</summary>
        public bool MayMakeRoot;
    }

    /// <summary>The settings of one Windows user: the stores, where shop data files go, and where backups are kept.</summary>
    public sealed class ShopSetupTargets
    {
        /// <summary>%LOCALAPPDATA%\DeepCarveForCorel (backups are made in it, next to the settings).</summary>
        public string SettingsFolder;
        public IShopSetupStore Tools, Addon, TimeTracker, Files;
        /// <summary>Shop data file name -> where it goes. The second argument gives a setting's value as it will be once
        /// the shop setup is applied (the shop settings folder may come with it).</summary>
        public Func<string, Func<string, JToken>, ShopSetupDataTarget> ShopFile;
        /// <summary>Whole files copied into each backup folder as they were (only for a person to look at).</summary>
        public List<string> CopyIntoBackup = new List<string>();
        /// <summary>Optional check of one setting's value (null = fine, else the reason): the add-on checks ranges.
        /// Without one, the ranges written in the file are used.</summary>
        public Func<string, JToken, string> CheckSetting;
        /// <summary>True when <see cref="Tools"/> is this PC's own tools.json only (setup's plain store). A backup then
        /// says so, and is put back through <see cref="ToolsPcOnly"/>, never into the shop settings file.</summary>
        public bool ToolsArePcOnly;
        /// <summary>This PC's own tools.json only (never the shop settings file): used to put back a backup that holds
        /// this PC's own values (one DeepCarveSetup.exe made). Null: the same as <see cref="Tools"/> when
        /// <see cref="ToolsArePcOnly"/>, else such a backup's tool settings are not put back.</summary>
        public IShopSetupStore ToolsPcOnly;

        /// <summary>The settings files of the Windows user running this program (used by DeepCarveSetup.exe).</summary>
        public static ShopSetupTargets ForCurrentUser()
            => ForUser(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                       Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

        /// <summary>The settings files under a LocalAppData folder (and the default DeepCarve folder under a Documents
        /// folder): plain file stores. Tests point this at copies in %TEMP%.</summary>
        public static ShopSetupTargets ForUser(string localAppData, string documents)
        {
            var folder = System.IO.Path.Combine(localAppData, "DeepCarveForCorel");
            var tools = new ShopSetupFileStore(System.IO.Path.Combine(folder, "tools.json"), null, null, null);
            var t = new ShopSetupTargets
            {
                SettingsFolder = folder,
                Tools = tools,
                ToolsArePcOnly = true,
                ToolsPcOnly = tools,
                Addon = new ShopSetupFileStore(System.IO.Path.Combine(folder, "settings.json"), null, ShopSetupFile.AddonNames, null),
                TimeTracker = new ShopSetupFileStore(System.IO.Path.Combine(folder, "time", "time.json"), "Settings", ShopSetupFile.TimeNames,
                                                     "DeepCarveForCorel.TimeStore"),
                Files = new ShopSetupFileStore(System.IO.Path.Combine(folder, "files.json"), null, ShopSetupFile.FilesNames, null),
            };
            t.ShopFile = (name, after) => ShopSetupFile.DefaultShopFileTarget(name, after, documents);
            t.CopyIntoBackup.Add(System.IO.Path.Combine(folder, "tools.json"));
            t.CopyIntoBackup.Add(System.IO.Path.Combine(folder, "settings.json"));
            t.CopyIntoBackup.Add(System.IO.Path.Combine(folder, "files.json"));
            return t;
        }
    }
}
