using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Settings about where files are kept that belong to no tool group. "files.local-folder": the folder DeepCarve Files
    /// keeps the user's own documents in on this PC (a local drive, another drive or a network location). Per PC
    /// (<see cref="ToolSettings.PerPcKeys"/>), kept in this PC's tools.json as text; empty = Documents\DeepCarve\Files.
    /// Used by Proofs\LocalFiles.cs (a copy of every saved proof and plot file, by order and piece); DeepCarve Files reads
    /// the same key when its own setting (files.json) is empty.
    /// </summary>
    internal static class StorageSettings
    {
        public const string LocalFolderKey = "files.local-folder";

        internal static IEnumerable<ToolDef> Tools() { yield break; }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = LocalFolderKey, Group = "Plot", Section = "files", Kind = "folder", Unit = "", DefaultText = "",
                Label = "Local documents folder",
                Help = "Every proof and plot file you save is also kept here, in a folder for each order and piece. A proof DeepCarve does not take " +
                       "yet stays here and shows Saved here only. A folder on this drive, another drive or a network location. " +
                       @"Empty: Documents\DeepCarve\Files. DeepCarve Files uses this folder too unless it has its own. Set on each PC."
            };
        }
    }
}
