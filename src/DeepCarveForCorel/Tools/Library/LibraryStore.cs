using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The shop library's files (owner, 2026-12-09: the shop library lives in its own folder). No CorelDRAW here, so
    /// <see cref="LibrarySelfTest"/> checks it on a temporary folder. Layout:
    /// <code>
    /// &lt;library&gt;\Monuments\&lt;folder&gt;\&lt;number&gt;.cdr | .json | .png
    /// &lt;library&gt;\Emblems\&lt;folder&gt;\&lt;number&gt;.cdr | .json | .png
    /// &lt;library&gt;\&lt;kind&gt;\&lt;folder&gt;\Old versions\&lt;number&gt; v&lt;n&gt;.*   (kept on re-save, never listed)
    /// &lt;library&gt;\Deleted\&lt;kind&gt;\&lt;folder&gt;\...                    (delete moves here, never listed)
    /// </code>
    /// The library folder is the setting "Shop library folder" (<see cref="FolderKey"/>, on each PC); empty means
    /// &lt;DeepCarve folder&gt;\Library, the folder that already holds Etchings (which the library never lists).
    /// </summary>
    internal static class LibraryStore
    {
        /// <summary>The setting: the shop library folder on this PC (empty: &lt;DeepCarve folder&gt;\Library).</summary>
        internal const string FolderKey = "library.folder";

        internal const string OldVersions = "Old versions", Deleted = "Deleted";

        /// <summary>The files of one design, in the order they are written.</summary>
        internal static readonly string[] Extensions = { ".cdr", ".png", ".json" };

        /// <summary>Made-up starting folders (owner, 2026-12-09: the owner will adjust them in Explorer).</summary>
        internal static readonly string[] StartMonuments =
            { "Uprights", "Slants", "Flats", "Bevels", "Benches", "Companions", "Singles", "Infants", "Cremation", "Monu-Cad" };
        internal static readonly string[] StartEmblems =
            { "Religious", "Floral", "Military", "Hobbies", "Animals", "Borders & Panels", "Patriotic", "Monu-Cad" };

        /// <summary>The longest design number kept as a file name.</summary>
        internal const int MaxName = 80;

        // ------------------------------------------------------------------ where

        /// <summary>The shop library folder as set (environment variables expanded), else &lt;DeepCarve folder&gt;\Library.
        /// Not created or checked here.</summary>
        internal static string Root
        {
            get
            {
                string set = "";
                try { set = (ToolSettings.Text(FolderKey) ?? "").Trim().Trim('"'); } catch { }
                if (set.Length > 0)
                {
                    try { return Environment.ExpandEnvironmentVariables(set); } catch { return set; }
                }
                return DefaultRoot;
            }
        }

        /// <summary>The words when the library folder is missing or not answering.</summary>
        internal static string CantReach(string root) => "Can't reach the shop library folder: " + root + ".";

        /// <summary>The default library folder on this PC: &lt;DeepCarve folder&gt;\Library.</summary>
        internal static string DefaultRoot => ToolPaths.OwnPath("Library");

        /// <summary>
        /// The library folder is there, or it is the default folder on this PC and can be made. Asked on another thread and
        /// waited for at most 1.5 s, like the shop settings folder, because a network share that went away can take many
        /// seconds to answer on CorelDRAW's thread. Throws <see cref="ToolStop"/> with <see cref="CantReach"/> otherwise.
        /// A folder typed in the setting is never made here: a typo would quietly start a new, empty library (review fix;
        /// owner, 2026-12-09: the shop library lives in its own folder).
        /// </summary>
        internal static void MustReach(string root)
        {
            string def = null;
            try { def = DefaultRoot; } catch { }
            MustReach(root, def);
        }

        /// <summary><see cref="MustReach(string)"/> with the default folder given (the self-test uses a temporary one).</summary>
        internal static void MustReach(string root, string defaultRoot)
        {
            bool isDefault = SamePath(root, defaultRoot), ok = false;
            try
            {
                var t = Task.Run(() =>
                {
                    if (Directory.Exists(root)) return true;
                    if (!isDefault) return false;
                    // only the default folder is made the first time, and only when the folder above it is there
                    var parent = Path.GetDirectoryName(root.TrimEnd('\\', '/'));
                    if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) return false;
                    Directory.CreateDirectory(root);
                    return true;
                });
                ok = t.Wait(1500) && t.Result;
            }
            catch { ok = false; }
            if (!ok)
                throw new ToolStop(CantReach(root) + (isDefault ? "" : " Check the \"Shop library folder\" setting, or make the folder in Explorer."));
        }

        private static bool SamePath(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>The folder Monu-Cad items are kept in (in Monuments and in Emblems).</summary>
        internal const string MonuCadFolder = "Monu-Cad";

        /// <summary>True for the Monu-Cad folder: everything in it is shop only (owner, 2026-12-09), whatever its details say.</summary>
        internal static bool IsMonuCadFolder(string folder) => string.Equals((folder ?? "").Trim(), MonuCadFolder, StringComparison.OrdinalIgnoreCase);

        /// <summary>Marks an item kept in the Monu-Cad folder shop only (never synced). Returns the item.</summary>
        internal static LibraryItem ShopOnlyByFolder(LibraryItem it)
        {
            if (it != null && IsMonuCadFolder(it.Folder))
            {
                it.ShopOnly = true;
                if (it.Sync == null) it.Sync = new LibraryItem.SyncState();
                it.Sync.Allowed = false;
            }
            return it;
        }

        /// <summary>
        /// True when the library holds design <paramref name="number"/> of this kind as shop only (its details say so, or it
        /// lies in the Monu-Cad folder). A placed design saved again keeps the mark this way even when its Monu-Cad tags were
        /// lost by ungrouping, combining or welding (review fix; owner, 2026-12-09: Monu-Cad items are for the shop only).
        /// </summary>
        internal static bool IsShopOnly(string root, string kind, string number)
        {
            if (string.IsNullOrWhiteSpace(number)) return false;
            kind = kind == LibraryItem.Emblem ? LibraryItem.Emblem : LibraryItem.Monument;
            foreach (var f in Folders(root, kind))
            {
                var probe = new LibraryItem { Kind = kind, Folder = f, Number = number };
                var json = FileOf(root, probe, ".json");
                if (!File.Exists(json) && !File.Exists(FileOf(root, probe, ".cdr"))) continue;
                if (IsMonuCadFolder(f)) return true;
                var it = Read(json);
                if (it != null && it.ShopOnly) return true;
            }
            return false;
        }

        /// <summary>&lt;root&gt;\Monuments or &lt;root&gt;\Emblems.</summary>
        internal static string KindDir(string root, string kind) => Path.Combine(root, LibraryItem.KindFolder(kind));

        /// <summary>The folder a design of this kind is kept in.</summary>
        internal static string FolderDir(string root, string kind, string folder) => Path.Combine(KindDir(root, kind), folder ?? "");

        /// <summary>
        /// Makes the starting folders of a kind only when its Monuments or Emblems folder is not there yet, so a folder the
        /// owner removes stays removed. True when they were made.
        /// </summary>
        internal static bool EnsureStarting(string root)
        {
            bool made = false;
            foreach (var kind in new[] { LibraryItem.Monument, LibraryItem.Emblem })
            {
                var dir = KindDir(root, kind);
                if (Directory.Exists(dir)) continue;
                Directory.CreateDirectory(dir);
                foreach (var f in kind == LibraryItem.Emblem ? StartEmblems : StartMonuments) Directory.CreateDirectory(Path.Combine(dir, f));
                made = true;
            }
            return made;
        }

        /// <summary>The folders of a kind, in name order (never Old versions or Deleted).</summary>
        internal static List<string> Folders(string root, string kind)
        {
            var dir = KindDir(root, kind);
            if (!Directory.Exists(dir)) return new List<string>();
            return Directory.GetDirectories(dir).Select(Path.GetFileName)
                .Where(n => !n.Equals(OldVersions, StringComparison.OrdinalIgnoreCase) && !n.Equals(Deleted, StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ------------------------------------------------------------------ names

        private static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        /// <summary>
        /// A design number made safe as a Windows file name: \ / : * ? " &lt; &gt; | and control characters become "-",
        /// spaces and dots trimmed from the ends, at most <see cref="MaxName"/> characters, a name Windows keeps for
        /// devices (CON, NUL, COM1...) gets a "-" after it. Empty when nothing is left.
        /// </summary>
        internal static string SafeName(string number)
        {
            var sb = new StringBuilder();
            foreach (var c in number ?? "")
                sb.Append(c < 32 || "\\/:*?\"<>|".IndexOf(c) >= 0 ? '-' : c);
            var s = sb.ToString().Trim().Trim('.', ' ');
            if (s.Length > MaxName) s = s.Substring(0, MaxName).TrimEnd('.', ' ');
            if (s.Length == 0) return "";
            var stem = s.Split('.')[0];
            if (Reserved.Contains(stem)) s = stem + "-" + s.Substring(stem.Length);
            return s;
        }

        /// <summary>The name of a kept old version: "&lt;number&gt; v&lt;n&gt;".</summary>
        internal static string OldVersionName(string number, int version) => number + " v" + version;

        /// <summary>The design number for the save form: the Monu-Cad file's name, else the drawing's file name, else empty
        /// (owner, 2026-12-09: design numbers are the current files' names until the owner sends the real ones).</summary>
        internal static string SuggestNumber(string monuCadName, string documentName)
        {
            var mc = (monuCadName ?? "").Trim();
            if (mc.Length > 0) return Path.GetFileNameWithoutExtension(mc) is string a && a.Length > 0 ? a : mc;
            var doc = (documentName ?? "").Trim();
            if (doc.Length == 0 || doc.StartsWith("Untitled", StringComparison.OrdinalIgnoreCase)) return "";
            var stem = Path.GetFileNameWithoutExtension(doc);
            return string.IsNullOrEmpty(stem) ? doc : stem;
        }

        /// <summary>A comma list of tags as a clean list (trimmed, no empties, each once).</summary>
        internal static List<string> Tags(string text) =>
            (text ?? "").Split(',', ';').Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // ------------------------------------------------------------------ details

        /// <summary>&lt;folder&gt;\&lt;number&gt;&lt;ext&gt;.</summary>
        internal static string FileOf(string root, LibraryItem it, string ext) => Path.Combine(FolderDir(root, it.Kind, it.Folder), it.Number + ext);

        /// <summary>The details file, or null when it is missing or not readable.</summary>
        internal static LibraryItem Read(string jsonPath)
        {
            try { return File.Exists(jsonPath) ? LibraryItem.FromJson(File.ReadAllText(jsonPath)) : null; }
            catch (Exception ex) { Log.Write("library: details not read (" + jsonPath + "): " + ex.Message); return null; }
        }

        /// <summary>Writes a details file (a temporary file first, then swapped in).</summary>
        internal static void Write(LibraryItem it, string jsonPath)
        {
            var tmp = jsonPath + ".tmp";
            File.WriteAllText(tmp, it.ToJson(), new UTF8Encoding(false));
            if (File.Exists(jsonPath)) File.Replace(tmp, jsonPath, null); else File.Move(tmp, jsonPath);
        }

        /// <summary>
        /// The details of a re-save from the old ones: one version more, the sync state kept, and shop only sticky (owner,
        /// 2026-12-09: Monu-Cad items are for the shop only; nothing clears the mark). A shop-only item never may sync.
        /// </summary>
        internal static void Merge(LibraryItem now, LibraryItem old)
        {
            if (old != null)
            {
                now.Version = Math.Max(1, old.Version) + 1;
                now.ShopOnly |= old.ShopOnly;
                now.Sync = new LibraryItem.SyncState
                {
                    Allowed = old.Sync?.Allowed ?? true,
                    SyncedVersion = old.Sync?.SyncedVersion ?? 0
                };
            }
            if (now.ShopOnly) now.Sync.Allowed = false;
        }

        /// <summary>Every design of a kind (from the details files), in folder then number order. A folder name limits it.</summary>
        internal static List<LibraryItem> List(string root, string kind, string folder = null)
        {
            var list = new List<LibraryItem>();
            foreach (var f in Folders(root, kind))
            {
                if (folder != null && !f.Equals(folder, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var j in Directory.GetFiles(FolderDir(root, kind, f), "*.json"))
                {
                    if (j.EndsWith(".saving.json", StringComparison.OrdinalIgnoreCase)) continue;
                    var it = Read(j);
                    if (it == null) continue;
                    it.Kind = kind;
                    it.Folder = f;
                    it.Number = Path.GetFileNameWithoutExtension(j);
                    list.Add(ShopOnlyByFolder(it));
                }
            }
            return list.OrderBy(i => i.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Number, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// The details of one listed design asked for by the Library tab (kind, folder, number), or null. Only a folder the
        /// library lists and a number that is already a safe file name are taken, so the page can never point outside the
        /// library (no "..", no slashes, never Old versions or Deleted).
        /// </summary>
        internal static LibraryItem Find(string root, string kind, string folder, string number)
        {
            kind = kind == LibraryItem.Emblem ? LibraryItem.Emblem : LibraryItem.Monument;
            number = number ?? "";
            if (number.Length == 0 || SafeName(number) != number || number.IndexOfAny(new[] { '\\', '/' }) >= 0 || number.StartsWith(".", StringComparison.Ordinal)) return null;
            var f = Folders(root, kind).FirstOrDefault(x => x.Equals(folder ?? "", StringComparison.OrdinalIgnoreCase));
            if (f == null) return null;
            var probe = new LibraryItem { Kind = kind, Folder = f, Number = number };
            var it = Read(FileOf(root, probe, ".json"));
            if (it == null)
            {
                if (!File.Exists(FileOf(root, probe, ".cdr"))) return null;
                it = probe;
            }
            it.Kind = kind;
            it.Folder = f;
            it.Number = number;
            return ShopOnlyByFolder(it);
        }

        /// <summary>A design's thumbnail as a "data:image/png;base64,..." text, or null when it has none (kept small: a
        /// thumbnail over 2 MB is not sent).</summary>
        internal static string ThumbData(string root, LibraryItem it)
        {
            if (it == null) return null;
            var png = FileOf(root, it, ".png");
            try
            {
                var fi = new FileInfo(png);
                if (!fi.Exists || fi.Length == 0 || fi.Length > 2 * 1024 * 1024) return null;
                return "data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(png));
            }
            catch (Exception ex) { Log.Write("library: thumbnail not read (" + png + "): " + ex.Message); return null; }
        }

        // ------------------------------------------------------------------ saving, old versions, deleting

        /// <summary>Where a file of a save is written first, beside its final name: "&lt;number&gt;.saving&lt;ext&gt;".</summary>
        internal static string SavingFile(string root, LibraryItem it, string ext) => FileOf(root, it, ".saving" + ext);

        /// <summary>
        /// Puts the files written by a save in place (<see cref="SavingFile"/>): the design's current files, if any, move to
        /// Old versions as "&lt;number&gt; v&lt;old version&gt;" first. A file the save did not write is left out. When a move
        /// fails (a file locked by antivirus or the network), every file already moved goes back where it was, so the design
        /// is still listed as it was before the save (review fix).
        /// </summary>
        internal static void Commit(string root, LibraryItem it, int oldVersion) => Commit(root, it, oldVersion, null);

        /// <summary><see cref="Commit(string, LibraryItem, int)"/>; <paramref name="beforeMove"/> runs before each new file
        /// is moved in (the self-test uses it to make a move fail).</summary>
        internal static void Commit(string root, LibraryItem it, int oldVersion, Action<string> beforeMove)
        {
            var dir = FolderDir(root, it.Kind, it.Folder);
            var kept = new List<(string From, string To)>();
            var placed = new List<(string Saving, string Final)>();
            try
            {
                if (Extensions.Any(e => File.Exists(Path.Combine(dir, it.Number + e)))) kept = KeepOld(dir, it.Number, Math.Max(1, oldVersion));
                foreach (var e in Extensions)
                {
                    var from = SavingFile(root, it, e);
                    if (!File.Exists(from)) continue;
                    var to = Path.Combine(dir, it.Number + e);
                    beforeMove?.Invoke(to);
                    File.Move(from, to);
                    placed.Add((from, to));
                }
            }
            catch
            {
                // put everything back: the new files to their .saving names, the old files out of Old versions
                foreach (var p in placed) { try { if (!File.Exists(p.Saving)) File.Move(p.Final, p.Saving); } catch (Exception ex) { Log.Write("library: new file not moved back: " + ex.Message); } }
                foreach (var k in kept) { try { if (!File.Exists(k.From)) File.Move(k.To, k.From); } catch (Exception ex) { Log.Write("library: old file not moved back: " + ex.Message); } }
                throw;
            }
        }

        /// <summary>Removes the files a save left half written.</summary>
        internal static void DropSaving(string root, LibraryItem it)
        {
            foreach (var e in Extensions) { try { var f = SavingFile(root, it, e); if (File.Exists(f)) File.Delete(f); } catch { } }
        }

        /// <summary>Moves a design's files into the folder's Old versions folder as "&lt;number&gt; v&lt;version&gt;" (a free
        /// name when that is taken) and returns the moves made. When one move fails, the moves made are undone first.</summary>
        internal static List<(string From, string To)> KeepOld(string dir, string number, int version)
        {
            var old = Path.Combine(dir, OldVersions);
            Directory.CreateDirectory(old);
            var stem = Free(old, OldVersionName(number, version));
            var moved = new List<(string From, string To)>();
            try
            {
                foreach (var e in Extensions)
                {
                    var f = Path.Combine(dir, number + e);
                    if (!File.Exists(f)) continue;
                    var to = Path.Combine(old, stem + e);
                    File.Move(f, to);
                    moved.Add((f, to));
                }
            }
            catch
            {
                foreach (var m in moved) { try { if (!File.Exists(m.From)) File.Move(m.To, m.From); } catch { } }
                throw;
            }
            return moved;
        }

        /// <summary>Moves a design's files to &lt;root&gt;\Deleted\&lt;kind&gt;\&lt;folder&gt; (a free name when taken). Never listed.</summary>
        internal static string Delete(string root, LibraryItem it)
        {
            var src = FolderDir(root, it.Kind, it.Folder);
            var to = Path.Combine(root, Deleted, LibraryItem.KindFolder(it.Kind), it.Folder ?? "");
            Directory.CreateDirectory(to);
            var stem = Free(to, it.Number);
            int moved = 0;
            foreach (var e in Extensions)
            {
                var f = Path.Combine(src, it.Number + e);
                if (File.Exists(f)) { File.Move(f, Path.Combine(to, stem + e)); moved++; }
            }
            return moved > 0 ? Path.Combine(to, stem) : null;
        }

        // a stem with none of the design's files taken in dir: stem, else "stem (2)", "stem (3)" ...
        private static string Free(string dir, string stem)
        {
            bool Taken(string s) => Extensions.Any(e => File.Exists(Path.Combine(dir, s + e)));
            if (!Taken(stem)) return stem;
            for (int n = 2; n < 10000; n++)
            {
                var s = stem + " (" + n + ")";
                if (!Taken(s)) return s;
            }
            return stem + " " + Guid.NewGuid().ToString("N").Substring(0, 8);
        }
    }
}
