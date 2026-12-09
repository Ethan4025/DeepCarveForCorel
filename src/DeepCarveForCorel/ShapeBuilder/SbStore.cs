using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// The Shape Builder's stored collections (docs\ShapeBuilder_Bridge.md 3.2), as JSON files in the shared folder
    /// (<see cref="ShapeBuilderTools.Folder"/>), one file per record so two PCs never overwrite each other's work:
    ///   types   &lt;folder&gt;\Shapes\&lt;id&gt;.json   custom shapes (tops, sides, corners, outlines, end profiles, edges, extras)
    ///   defs    &lt;folder&gt;\Lists\&lt;id&gt;.json    item type changes, finishing types, finishes, additions, engraving rules, color
    ///           changes, the shop's changes to standard shapes and the standard items it hides (Admin; Bridge 3.2)
    ///   rules   &lt;folder&gt;\Rules\&lt;id&gt;.json    the engraving rules, one file per rule (2026-12-07). The page still writes the
    ///           old single file (Lists\engrave-rules.json) as a copy of every rule, for PCs that run an older DeepCarve:
    ///           those list only Shapes and Lists, so they never see the Rules folder (ui\shapebuilder\sb-rules.js)
    /// The old saved designs (&lt;folder&gt;\Designs, the "assets" collection) are no longer kept or watched: the page stopped
    /// reading them 2026-12-06. Their files are left on disk as they are. There is no approval step and no price book here (DeepCarve is the only price book). Deleting moves the file to
    /// the Recycle Bin on a local drive, and into a Deleted folder beside it on a network folder (a share has no Recycle
    /// Bin). A record that cannot be read is skipped (and logged), never deleted. Another PC saving into the shared folder
    /// is noticed (<see cref="Changed"/>); a save of a record another PC changed after this page read it is refused
    /// (store.set "since").
    /// </summary>
    internal static class SbStore
    {
        private static readonly Dictionary<string, string> Folders = new Dictionary<string, string>
        {
            ["types"] = "Shapes", ["defs"] = "Lists", ["rules"] = "Rules"
        };
        private const int MaxBytes = 8 * 1024 * 1024;

        /// <summary>A collection changed on disk (another PC): its name ("types", "defs" or "rules"). Raised on a worker thread.</summary>
        public static event Action<string> Changed;

        private static FileSystemWatcher _watch;
        private static string _watched;

        private static string Coll(string coll)
        {
            var c = (coll ?? "").Trim().ToLowerInvariant();
            // still no price books here (owner, 2026-12-09): the weekly copy of DeepCarve's price lists is Pricing\PricingCopy, read
            // only, for the Pricing docker's names and the quote note; it never sets a price (docs\Pricing-Docker-Plan.md B3)
            if (c == "books") throw new ToolStop("Prices come from DeepCarve only: price books are not kept in the Shape Builder.");
            if (!Folders.ContainsKey(c)) throw new ToolStop("There is no store called \"" + coll + "\".");
            return c;
        }

        private static string CollectionFolder(string coll)
        {
            var c = Coll(coll);
            var root = ShapeBuilderTools.Folder;
            var dir = Path.Combine(root, Folders[c]);
            try { Directory.CreateDirectory(dir); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { throw NotWritable(root); }
            return dir;
        }

        private static ToolStop NotWritable(string folder)
            => new ToolStop("The Shape Builder folder cannot be written: " + folder + ". Choose another one in Settings.");

        /// <summary>A record id made safe as a file name: letters, digits and "-" only.</summary>
        public static string SafeId(string id)
        {
            var sb = new StringBuilder();
            foreach (var ch in (id ?? "").Trim()) sb.Append(ch < 128 && char.IsLetterOrDigit(ch) ? ch : '-');
            var r = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), "-{2,}", "-").Trim('-');
            if (r.Length == 0) throw new ToolStop("The record id \"" + id + "\" cannot be used as a file name.");
            return r.Length > 100 ? r.Substring(0, 100) : r;
        }

        private static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 12);

        // ------------------------------------------------------------------ the bridge actions

        /// <summary>store.list { coll } -> { folder, records: [{ id, ...data }] }</summary>
        public static object List(JObject args)
        {
            var dir = CollectionFolder((string)args["coll"]);
            CleanTmp(dir);
            var records = new List<JObject>();
            foreach (var f in Directory.GetFiles(dir, "*.json"))
            {
                var data = ReadFile(f) as JObject;
                if (data == null) continue;
                data["id"] = Path.GetFileNameWithoutExtension(f);
                if (data["status"] == null) data["status"] = "approved";
                records.Add(data);
            }
            return new { folder = ShapeBuilderTools.Folder, records };
        }

        /// <summary>The words of a save or delete refused while signed out or with no account type given (owner Q11, 2026-12-07).</summary>
        public const string NotAdmin = "Only a DeepCarve admin, or an account allowed to change pricing settings, can save shapes and lists in the Shape Builder. Sign in to DeepCarve first.";

        /// <summary>
        /// Every save and delete in the shared folder needs Admin rights, whatever the page shows (ShapeBuilderTools.Admin,
        /// owner Q11 2026-12-07: signed in with the DeepCarve account's role "admin", or an account allowed to change pricing
        /// settings). The switch on this PC no longer counts here (it only shows the developer window checks). Reading stays
        /// open to everyone. The refusal says which rule refused it.
        /// </summary>
        internal static void RequireAdmin()
        {
            if (ShapeBuilderTools.Admin) return;
            Log.Write("shape builder: a save to the shared folder was refused: no Admin rights (account role or pricing settings permission)");
            throw new ToolStop(ShapeBuilderTools.NotAdminText ?? NotAdmin);
        }

        /// <summary>The words of a save refused because another PC changed the record first (the page lists the folder again).</summary>
        public const string ChangedElsewhere = "Another PC changed this in the shared folder after this PC read it. The newest version is shown now. Make your change again.";

        /// <summary>
        /// store.set { coll, id | null, data, since? } -> { id }. Written beside the file first, then swapped in.
        /// since: the record's "updated" stamp as the page read it (0: the page had no such record). When the file on disk
        /// has another stamp, another PC saved it in between and the save is refused, so that PC's change is not lost.
        /// Without since (an older page) the save goes through as before.
        /// </summary>
        public static object Set(JObject args)
        {
            RequireAdmin();
            var dir = CollectionFolder((string)args["coll"]);
            var data = args["data"] as JObject;
            if (data == null) throw new ToolStop("There is nothing to save.");
            var given = (string)args["id"];
            var id = string.IsNullOrWhiteSpace(given) ? NewId() : SafeId(given);
            data = (JObject)data.DeepClone();
            data.Remove("id");
            data["status"] = "approved";   // no approval step: in use at once
            var text = data.ToString(Formatting.Indented);
            if (Encoding.UTF8.GetByteCount(text) > MaxBytes) throw new ToolStop("This record is too big to save (over 8 MB).");
            var f = Path.Combine(dir, id + ".json");
            var tmp = f + ".tmp";
            var since = args["since"];
            if (!string.IsNullOrWhiteSpace(given) && since != null && since.Type != JTokenType.Null && File.Exists(f))
            {
                var disk = ReadFile(f) as JObject;
                if (disk != null && Stamp(disk["updated"]) != Stamp(since))
                {
                    Log.Write("shape builder: a save was refused: another PC changed the record first (" + id + ")");
                    throw new ToolStop(ChangedElsewhere);
                }
            }
            Quiet(f); Quiet(tmp);
            try
            {
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                if (!File.Exists(f)) File.Move(tmp, f);
                else
                {
                    try { File.Replace(tmp, f, null); }
                    catch (IOException ex)
                    {
                        // some network shares (NAS) refuse File.Replace: copied over instead (the tmp file is complete first)
                        Log.Write("shape builder: replace refused, copied instead: " + ex.Message);
                        File.Copy(tmp, f, true);
                        TryDelete(tmp);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                TryDelete(tmp);
                Log.Write("shape builder: a record was not saved: " + ex.Message);
                throw NotWritable(ShapeBuilderTools.FolderText);
            }
            // the quiet window runs again from the end of the write (a slow share can take longer than the window)
            Quiet(f); Quiet(tmp);
            Log.Write("shape builder: saved a " + Coll((string)args["coll"]) + " record");
            return new { id };
        }

        /// <summary>
        /// store.del { coll, id } -> { deleted: true }: the file goes to the Recycle Bin on a local drive. On a network
        /// folder (a share or a mapped drive has no Recycle Bin, though Windows still reports the delete as done), or when
        /// the Recycle Bin is not reached, it is moved into a Deleted folder beside it instead, so it can be put back.
        /// </summary>
        public static object Delete(JObject args)
        {
            RequireAdmin();
            var dir = CollectionFolder((string)args["coll"]);
            var f = Path.Combine(dir, SafeId((string)args["id"]) + ".json");
            if (!File.Exists(f)) return new { deleted = true };
            Quiet(f);
            var where = "Recycle Bin";
            if (!LocalDrive(dir) || !ToRecycleBin(f))
            {
                var bin = Path.Combine(dir, "Deleted");
                try
                {
                    Directory.CreateDirectory(bin);
                    File.Move(f, ToolPaths.Free(bin, Path.GetFileNameWithoutExtension(f) + " " + DateTime.Now.ToString("yyyy-MM-dd HHmmss"), ".json"));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { throw NotWritable(ShapeBuilderTools.FolderText); }
                where = "Deleted folder";
            }
            Quiet(f);
            Log.Write("shape builder: a " + Coll((string)args["coll"]) + " record was deleted (" + where + ")");
            return new { deleted = true };
        }

        /// <summary>
        /// The folder is on a local fixed drive, where the Recycle Bin keeps a deleted file. A network share (\\server\...),
        /// a mapped network drive and a removable drive have no Recycle Bin: a delete there would be for good.
        /// </summary>
        internal static bool LocalDrive(string dir)
        {
            try
            {
                var full = Path.GetFullPath(dir);
                if (full.StartsWith(@"\\", StringComparison.Ordinal)) return false;
                var root = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(root)) return false;
                return new DriveInfo(root).DriveType == DriveType.Fixed;
            }
            catch { return false; }
        }

        /// <summary>A record's "updated" stamp (milliseconds) as a number; none, or not a number, is 0.</summary>
        private static double Stamp(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return 0;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) return (double)t;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return t is JValue v && double.TryParse(Convert.ToString(v.Value, inv), System.Globalization.NumberStyles.Float, inv, out var d) ? d : 0;
        }

        /// <summary>Half-written files (*.json.tmp) left by a save that was cut off, older than a day, are removed.</summary>
        private static void CleanTmp(string dir)
        {
            try
            {
                var cut = DateTime.UtcNow.AddDays(-1);
                foreach (var t in Directory.GetFiles(dir, "*.json.tmp"))
                    try { if (File.GetLastWriteTimeUtc(t) < cut) File.Delete(t); } catch { }
            }
            catch { }
        }

        private static JToken ReadFile(string f)
        {
            try
            {
                var info = new FileInfo(f);
                if (info.Length > MaxBytes) { Log.Write("shape builder: a stored record is too big to read: " + info.Name); return null; }
                return JToken.Parse(File.ReadAllText(f, Encoding.UTF8));
            }
            catch (Exception ex) { Log.Write("shape builder: a stored record could not be read (" + Path.GetFileName(f) + "): " + ex.Message); return null; }
        }

        private static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch { } }

        // ------------------------------------------------------------------ Recycle Bin

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        private static bool ToRecycleBin(string path)
        {
            try
            {
                const uint FO_DELETE = 3;
                const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_NOERRORUI = 0x400;
                var op = new SHFILEOPSTRUCT { wFunc = FO_DELETE, pFrom = path + "\0\0", fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI };
                return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted && !File.Exists(path);
            }
            catch (Exception ex) { Log.Write("shape builder: Recycle Bin not reached: " + ex.Message); return false; }
        }

        // ------------------------------------------------------------------ another PC changed the folder

        // our own saves are told to the page by the reply: the watcher stays quiet for a moment about the files this PC
        // just wrote (only those, so another PC's save in the same moment still comes through)
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, DateTime> QuietFiles = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, System.Threading.Timer> Pending = new Dictionary<string, System.Threading.Timer>();

        private static string Full(string path) { try { return Path.GetFullPath(path); } catch { return path; } }

        private static void Quiet(string file)
        {
            var now = DateTime.UtcNow;
            lock (Gate)
            {
                foreach (var k in QuietFiles.Where(p => p.Value < now).Select(p => p.Key).ToList()) QuietFiles.Remove(k);
                QuietFiles[Full(file)] = now.AddSeconds(2);
            }
        }

        /// <summary>
        /// Starts (or moves) the watcher on the shared folder. When it cannot start, or stops later (the network dropped,
        /// or too many changes at once filled its buffer), it is tried again every few seconds; once it runs again the
        /// pages list the folder again (<see cref="Changed"/> for types, defs and rules), since changes in between were not seen.
        /// </summary>
        public static void Watch()
        {
            bool back;
            lock (WatchGate)
            {
                FileSystemWatcher w = null;
                try
                {
                    var root = ShapeBuilderTools.Folder;
                    // the folder as set cannot be reached (a network drop): Folder gives the default folder for now.
                    // It is looked at again every few seconds, and once it is back the watcher moves to it.
                    _fallback = Standin(root);
                    if (_fallback) RetryLater();
                    if (_watch != null && string.Equals(_watched, root, StringComparison.OrdinalIgnoreCase)) return;
                    StopWatch();
                    w = new FileSystemWatcher(root, "*.json") { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
                    FileSystemEventHandler h = (s, e) => Raise(e.FullPath);
                    w.Changed += h; w.Created += h; w.Deleted += h;
                    w.Renamed += (s, e) => Raise(e.FullPath);
                    w.Error += (s, e) => Lost(s as FileSystemWatcher, e.GetException());
                    _watched = root;
                    w.EnableRaisingEvents = true;
                    _watch = w;
                }
                catch (Exception ex)
                {
                    try { w?.Dispose(); } catch { }
                    if (!_watchFailing) Log.Write("shape builder: the shared folder is not watched: " + ex.Message);
                    _watchFailing = true;
                    RetryLater();
                    return;
                }
                back = _watchFailing;
                _watchFailing = _fallback;   // on the stand-in folder: the pages list again once the folder as set is back
            }
            if (!back) return;
            Log.Write("shape builder: the shared folder is watched again");
            foreach (var c in Folders.Keys)
                try { Changed?.Invoke(c); } catch (Exception x) { Log.Write("shape builder: a folder change was not passed on: " + x.Message); }
        }

        private static readonly object WatchGate = new object();
        private static System.Threading.Timer _retry;
        private static bool _watchFailing;
        private static bool _fallback;   // watching the default folder because the folder as set was not reached

        /// <summary>The folder as set in Settings (expanded, full), or null when none is set or it is not a full path.</summary>
        private static string SetFolder()
        {
            try
            {
                var t = Environment.ExpandEnvironmentVariables((ShapeBuilderTools.FolderText ?? "").Trim().Trim('"'));
                return t.Length > 0 && Path.IsPathRooted(t) ? Path.GetFullPath(t) : null;
            }
            catch { return null; }
        }

        /// <summary>Folder gave another folder than the one set: the one set was not reached.</summary>
        private static bool Standin(string root)
        {
            var want = SetFolder();
            return want != null && !string.Equals(want.TrimEnd('\\'), (root ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        private static void StopWatch()
        {
            if (_watch == null) return;
            try { _watch.EnableRaisingEvents = false; _watch.Dispose(); } catch { }
            _watch = null;
        }

        private static void Lost(FileSystemWatcher w, Exception ex)
        {
            lock (WatchGate)
            {
                if (w == null || w != _watch) return;
                Log.Write("shape builder: the shared folder watch stopped: " + (ex?.Message ?? "no reason given"));
                StopWatch();
                _watchFailing = true;
                RetryLater();
            }
        }

        // called inside WatchGate
        private static void RetryLater()
        {
            if (_retry != null) return;
            _retry = new System.Threading.Timer(_ =>
            {
                lock (WatchGate) { _retry?.Dispose(); _retry = null; }
                // on the stand-in folder: Watch (which logs the folder as not usable) only once the folder as set is there again
                if (_fallback)
                {
                    var want = SetFolder();
                    bool there;
                    try { there = want == null || Directory.Exists(want); } catch { there = false; }
                    if (!there) { lock (WatchGate) RetryLater(); return; }
                }
                Watch();
            }, null, 5000, System.Threading.Timeout.Infinite);
        }

        private static void Raise(string path)
        {
            try
            {
                var rel = path.Substring(_watched.Length).TrimStart('\\');
                var parts = rel.Split('\\');
                if (parts.Length != 2) return;   // only <folder>\<collection>\<id>.json (not Deleted\...)
                var coll = Folders.FirstOrDefault(p => string.Equals(p.Value, parts[0], StringComparison.OrdinalIgnoreCase)).Key;
                if (coll == null) return;
                lock (Gate)
                {
                    if (QuietFiles.TryGetValue(Full(path), out var until) && DateTime.UtcNow < until) return;
                    // a save raises several events: the news goes once, half a second after the last of them,
                    // so the page lists the folder after the file is fully in place
                    if (Pending.TryGetValue(coll, out var t)) t.Change(500, System.Threading.Timeout.Infinite);
                    else Pending[coll] = new System.Threading.Timer(Fire, coll, 500, System.Threading.Timeout.Infinite);
                }
            }
            catch { }
        }

        private static void Fire(object state)
        {
            var coll = (string)state;
            lock (Gate)
            {
                if (Pending.TryGetValue(coll, out var t)) { t.Dispose(); Pending.Remove(coll); }
            }
            try { Changed?.Invoke(coll); }
            catch (Exception ex) { Log.Write("shape builder: a folder change was not passed on: " + ex.Message); }
        }
    }
}
