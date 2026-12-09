using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The on/off and folder settings of the design tools (the number presets are SettingDefs). For the one
    /// Settings page: <see cref="All"/> lists them with their values, <see cref="Set"/> saves one.
    ///   kind "flag":   value is a bool
    ///   kind "folder": value is the folder now in use (a path); "isDefault" tells whether it is the default;
    ///                  saving "" puts the default back. "readOnly" folders are only read.
    /// </summary>
    public static class ExtrasSettings
    {
        public sealed class Item
        {
            public string Key;
            /// <summary>The settings group it belongs with: "Granite", "Plot", "Arrange"... (always one of the toolbar group names)</summary>
            public string Group;
            public string Label;
            public string Help;
            /// <summary>"flag" or "folder".</summary>
            public string Kind;
            public object Value;
            public object Default;
            public bool IsDefault;
            public bool ReadOnly;
            /// <summary>Folders only: "ready", "missing", "cantsave" or "readonly" (<see cref="FolderState"/>), the
            /// words that go with a problem, and the folder in use now.</summary>
            public string FolderState, FolderNote, FolderPath;
        }

        /// <summary>
        /// How a folder is doing, for the Settings page's word beside it: "ready" (DeepCarve can save there; also a usual
        /// folder that is not made yet, since it is made the first time something is saved), "missing" (a folder that
        /// was set is not there or can't be reached), "cantsave" (there, but nothing can be saved in it), "readonly"
        /// (only read). Asked on another thread and waited for at most 2 s, so a network folder that went away does not
        /// freeze CorelDRAW. Nothing is made or left behind (the test file is removed).
        /// </summary>
        /// <remarks>A result is kept for about 30 s (<paramref name="fresh"/>: look again now, e.g. right after a folder
        /// is chosen). <see cref="Prefetch"/> looks at many folders at once within one 2 s wait, so listing every folder
        /// of the Settings docker never waits more than about 2 s in all.</remarks>
        public static string FolderState(string folder, bool isDefault, bool readOnly, out string note, bool fresh = false)
        {
            note = null;
            if (readOnly) return "readonly";
            if (string.IsNullOrWhiteSpace(folder)) return isDefault ? "ready" : "missing";
            int r;
            if (fresh || !Cached(folder, out r))
            {
                var look = StartLook(folder);
                try { r = look.Wait(2000) ? look.Result : 3; } catch { r = 3; }
            }
            return StateOf(r, isDefault, out note);
        }

        /// <summary>Starts looking at every folder given at once and waits at most 2 s for all of them together; a folder
        /// not answered by then counts as "can't be reached right now" (and is looked at again later). The answers are
        /// kept for <see cref="FolderState"/>.</summary>
        public static void Prefetch(IEnumerable<string> folders)
        {
            var looks = new Dictionary<string, System.Threading.Tasks.Task<int>>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in folders ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(f)) continue;
                var k = CacheKey(f);
                if (looks.ContainsKey(k) || Cached(f, out _)) continue;
                looks[k] = StartLook(f);
            }
            if (looks.Count == 0) return;
            try { System.Threading.Tasks.Task.WaitAll(looks.Values.ToArray(), 2000); } catch { /* each answer is read below */ }
            foreach (var kv in looks)
                Keep(kv.Key, kv.Value.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? kv.Value.Result : 3);
        }

        // ---- the folder answers, kept for 30 s: 0 ready, 1 not there, 2 can't save, 3 not answering
        private static readonly Dictionary<string, KeyValuePair<int, int>> Looked = new Dictionary<string, KeyValuePair<int, int>>(StringComparer.OrdinalIgnoreCase);
        private const int KeepMs = 30000;

        private static string CacheKey(string folder)
        {
            var f = folder.Trim().Trim('"');
            try { f = Environment.ExpandEnvironmentVariables(f); f = System.IO.Path.GetFullPath(f); } catch { }
            return f.TrimEnd('\\', '/');
        }

        private static bool Cached(string folder, out int r)
        {
            r = 3;
            lock (Looked)
            {
                if (!Looked.TryGetValue(CacheKey(folder), out var e)) return false;
                if (unchecked(Environment.TickCount - e.Value) > KeepMs) return false;
                r = e.Key;
                return true;
            }
        }

        private static void Keep(string folder, int r)
        {
            lock (Looked) Looked[CacheKey(folder)] = new KeyValuePair<int, int>(r, Environment.TickCount);
        }

        /// <summary>A folder just checked elsewhere (a file was saved there): kept as "ready" like a look of its own.</summary>
        public static void SawReady(string folder) { if (!string.IsNullOrWhiteSpace(folder)) Keep(folder, 0); }

        private static System.Threading.Tasks.Task<int> StartLook(string folder)
        {
            var t = System.Threading.Tasks.Task.Run(() =>
            {
                if (!System.IO.Directory.Exists(folder)) return 1;
                var probe = System.IO.Path.Combine(folder, ".deepcarve-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
                try { System.IO.File.WriteAllText(probe, ""); System.IO.File.Delete(probe); return 0; }
                catch { try { if (System.IO.File.Exists(probe)) System.IO.File.Delete(probe); } catch { } return 2; }
            });
            // kept when it answers, even after the wait is over (the next look then has the real answer)
            t.ContinueWith(x => Keep(folder, x.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? x.Result : 3));
            return t;
        }

        private static string StateOf(int r, bool isDefault, out string note)
        {
            note = null;
            switch (r)
            {
                case 0: return "ready";
                case 1:
                    if (isDefault) return "ready";                  // the usual folder is made the first time something is saved
                    note = "This folder can't be found. Check the folder name and that the drive or network location is connected, or choose another folder.";
                    return "missing";
                case 2:
                    note = "DeepCarve can't save in this folder. Ask for permission to change files there, or choose another folder.";
                    return "cantsave";
                default:
                    note = "This folder can't be reached right now. Check that the drive or network location is connected.";
                    return "missing";
            }
        }

        private sealed class Flag
        {
            public string Key, Group, Label, Help;
            public bool Default;
        }

        private static readonly Flag[] Flags =
        {
            new Flag { Key = FillsAuto.ZoomKey, Group = "Arrange", Default = true, Label = "Zoom to the page when a drawing opens",
                       Help = "Every drawing opens showing its whole page." },
            // read by Tools\Arrange\ArrangePages.cs (on when not saved); it had no control until the design B Settings docker
            new Flag { Key = ArrangePages.DateNewPagesKey, Group = "Arrange", Default = true, Label = "Name page 1 of a new drawing with today's date",
                       Help = "A new drawing's first page is named with today's date. Off keeps CorelDRAW's own page name." },
            new Flag { Key = PlotExport.ShrinkKey, Group = "Plot", Default = false, Label = "PDF: shrink big artwork to the page",
                       Help = "When the artwork is bigger than the page, the PDF shows it scaled down onto the page. Off: the PDF page is made big enough instead. Your drawing is never changed." },
            new Flag { Key = PlotExport.AskEmptyKey, Group = "Plot", Default = true, Label = "PDF: ask before exporting the whole page",
                       Help = "With something selected, Export a PDF exports only the selection. With nothing selected it asks first." },
            new Flag { Key = PlotExport.CurvesKey, Group = "Plot", Default = true, Label = "PDF: text as curves",
                       Help = "The PDF looks right on computers without the fonts." },
        };

        /// <summary>Every on/off and folder setting with its current value.</summary>
        public static List<Item> All(bool folderStates = true)
        {
            var list = Flags.Select(f => new Item
            {
                Key = f.Key, Group = f.Group, Label = f.Label, Help = f.Help, Kind = "flag",
                Value = ToolSettings.Flag(f.Key, f.Default), Default = f.Default, IsDefault = ToolSettings.Flag(f.Key, f.Default) == f.Default
            }).ToList();
            if (folderStates) Prefetch(ToolPaths.Folders.Where(f => !f.ReadOnly).Select(f => ToolPaths.Folder(f.Key)));
            foreach (var f in ToolPaths.Folders)
            {
                var path = ToolPaths.Folder(f.Key) ?? "";
                bool isDefault = !ToolPaths.IsSet(f.Key);
                string note = null;
                var state = folderStates ? FolderState(path, isDefault, f.ReadOnly, out note) : null;
                list.Add(new Item
                {
                    Key = f.Key, Group = f.Group ?? "Plot", Label = f.Label, Help = f.Help, Kind = "folder", ReadOnly = f.ReadOnly,
                    Value = path, Default = "", IsDefault = isDefault, FolderState = state, FolderNote = note, FolderPath = path
                });
            }
            return list;
        }

        /// <summary>Whether this key is one of these settings.</summary>
        public static bool Has(string key) => Flags.Any(f => f.Key == key) || ToolPaths.Folders.Any(f => f.Key == key);

        /// <summary>Saves one setting. Returns null when saved, else what is wrong (plain words, for the page to show).</summary>
        public static string Set(string key, object value)
        {
            var flag = Flags.FirstOrDefault(f => f.Key == key);
            if (flag != null)
            {
                bool on;
                if (value is bool b) on = b;
                else if (value != null && bool.TryParse(Convert.ToString(value), out var p)) on = p;
                else return "Choose on or off.";
                ToolSettings.SetFlag(key, on);
                return null;
            }
            if (ToolPaths.Folders.Any(f => f.Key == key)) return ToolPaths.SetFolder(key, value == null ? null : Convert.ToString(value));
            return "There is no setting called " + key + ".";
        }
    }
}
