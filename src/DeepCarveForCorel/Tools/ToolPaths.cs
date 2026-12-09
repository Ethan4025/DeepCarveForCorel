using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The folders the tools read and write. Everything DeepCarve keeps goes under the DeepCarve folder
    /// (Documents\DeepCarve unless set otherwise), or under the Exports folder when that
    /// is set on its own. The folders are settings ("paths.*" in tools.json, see <see cref="Folders"/>);
    /// an empty setting means the default.
    /// </summary>
    public static class ToolPaths
    {
        /// <summary>One folder the person can choose.</summary>
        public sealed class FolderDef
        {
            /// <summary>Setting key, e.g. "paths.exports".</summary>
            public string Key;
            public string Label;
            public string Help;
            /// <summary>The first part of the sub-folder <see cref="Own"/> is asked for that lands here ("" = the DeepCarve folder itself).</summary>
            public string Sub;
            /// <summary>True for a folder that is only read from, never written to (none at present).</summary>
            public bool ReadOnly;
            /// <summary>The Settings page group it is shown in (one of the toolbar group names).</summary>
            public string Group;
        }

        /// <summary>The setting key of the DeepCarve folder (everything DeepCarve writes, unless set separately).</summary>
        public const string RootKey = "paths.deepcarve";

        /// <summary>Every folder setting, in the order the settings page shows them.</summary>
        public static readonly FolderDef[] Folders =
        {
            new FolderDef { Key = RootKey, Sub = "", Group = "Plot", Label = "DeepCarve folder",
                Help = "Where DeepCarve keeps new granites, paint palettes and exports (unless those have a folder of their own)." },
            new FolderDef { Key = "paths.exports", Sub = "Exports", Group = "Plot", Label = "Exports folder",
                Help = "PDF, Illustrator, plotter files and pictures go in folders here." },
        };

        private static string Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        /// <summary>Documents\DeepCarve: the DeepCarve folder when none is set.</summary>
        public static string DefaultRoot => Path.Combine(Documents, "DeepCarve");

        /// <summary>
        /// &lt;DeepCarve folder&gt;\&lt;sub&gt;, created if needed. Where DeepCarve writes. A sub-folder starting with
        /// Exports goes to that folder's own setting when it is set.
        /// </summary>
        public static string Own(string sub)
        {
            var p = OwnPath(sub);
            Directory.CreateDirectory(p);
            return p;
        }

        /// <summary>
        /// As <see cref="Own"/>, but the folder is NOT created: for folders that are only read (e.g. "Granite Textures"),
        /// so a missing one can be reported as not found.
        /// </summary>
        public static string OwnPath(string sub)
        {
            sub = (sub ?? "").TrimStart('\\', '/');
            string first = sub, rest = "";
            int cut = sub.IndexOfAny(new[] { '\\', '/' });
            if (cut >= 0) { first = sub.Substring(0, cut); rest = sub.Substring(cut + 1); }
            string p = null;
            foreach (var f in Folders)
            {
                if (f.ReadOnly || string.IsNullOrEmpty(f.Sub) || !f.Sub.Equals(first, StringComparison.OrdinalIgnoreCase)) continue;
                var set = Configured(f.Key);
                if (set != null) p = rest.Length == 0 ? set : Path.Combine(set, rest);
                break;
            }
            if (p == null)
            {
                var root = Configured(RootKey) ?? DefaultRoot;
                p = sub.Length == 0 ? root : Path.Combine(root, sub);
            }
            return p;
        }

        /// <summary>The folder a setting names now: the one set, or its default. Not created.</summary>
        public static string Folder(string key)
        {
            var set = Configured(key);
            if (set != null) return set;
            var def = Array.Find(Folders, f => f.Key == key);
            if (def == null) return null;
            var root = key == RootKey ? DefaultRoot : (Configured(RootKey) ?? DefaultRoot);
            return string.IsNullOrEmpty(def.Sub) ? root : Path.Combine(root, def.Sub);
        }

        /// <summary>True when the setting holds a folder of its own (not the default).</summary>
        public static bool IsSet(string key) => Configured(key) != null;

        /// <summary>
        /// Sets a folder (null or empty: back to the default). Returns null when it was saved, else what is
        /// wrong, in plain words. A writable folder is created; a read-only folder must exist.
        /// </summary>
        public static string SetFolder(string key, string path)
        {
            string before = null;
            if (key == RootKey) { try { before = Folder(RootKey); } catch { } }
            var error = SaveFolder(key, path);
            if (error == null)
            {
                if (before != null) RememberRoot(before);
                try { FoldersChanged?.Invoke(key); }
                catch (Exception ex) { Log.Write("tools: folder change not passed on: " + ex.Message); }
            }
            return error;
        }

        private const string FormerRootsKey = "paths.deepcarve-before";

        /// <summary>DeepCarve folders used before the setting was changed (newest first; the default folder is not
        /// listed). Order drawings, proofs and plot files saved there are still found.</summary>
        public static IReadOnlyList<string> FormerRoots
        {
            get
            {
                try { return (ToolSettings.Get<List<string>>(FormerRootsKey) ?? new List<string>()).Where(p => !string.IsNullOrWhiteSpace(p)).ToList(); }
                catch { return new List<string>(); }
            }
        }

        private static void RememberRoot(string before)
        {
            try
            {
                var now = Folder(RootKey);
                if (string.Equals(Norm(before), Norm(now), StringComparison.OrdinalIgnoreCase)) return;
                if (string.Equals(Norm(before), Norm(DefaultRoot), StringComparison.OrdinalIgnoreCase)) return;   // always checked
                var list = FormerRoots.Where(p => !string.Equals(Norm(p), Norm(before), StringComparison.OrdinalIgnoreCase)).ToList();
                list.Insert(0, before);
                if (list.Count > 20) list.RemoveRange(20, list.Count - 20);
                ToolSettings.Put(FormerRootsKey, list);
            }
            catch (Exception ex) { Log.Write("tools: former DeepCarve folder not kept: " + ex.Message); }
        }

        private static string Norm(string p)
        {
            try { return Path.GetFullPath(p).TrimEnd('\\', '/'); } catch { return (p ?? "").TrimEnd('\\', '/'); }
        }

        /// <summary>A folder setting was just saved (its key). The Tools docker maps its library address again.</summary>
        public static event Action<string> FoldersChanged;

        private static string SaveFolder(string key, string path)
        {
            var def = Array.Find(Folders, f => f.Key == key);
            if (def == null) return "There is no folder setting called " + key + ".";
            path = (path ?? "").Trim().Trim('"');
            if (path.Length == 0)
            {
                ToolSettings.SetText(key, null);
                return null;
            }
            path = Environment.ExpandEnvironmentVariables(path);
            if (!Path.IsPathRooted(path)) return "Type the whole folder, starting with the drive, for example C:\\Shop\\Exports.";
            string full;
            try { full = Path.GetFullPath(path); }
            catch { return "\"" + path + "\" is not a folder name."; }
            if (def.ReadOnly)
            {
                if (!Directory.Exists(full)) return "The folder " + full + " is not there.";
                ToolSettings.SetText(key, full);
                return null;
            }
            try { Directory.CreateDirectory(full); }
            catch (Exception ex) { return "The folder " + full + " could not be made: " + ex.Message; }
            ToolSettings.SetText(key, full);
            Log.Write("tools: folder " + key + " set");
            return null;
        }

        private static string Configured(string key)
        {
            var t = ToolSettings.Text(key);
            return string.IsNullOrWhiteSpace(t) ? null : t;
        }

        /// <summary>A file name in <paramref name="folder"/> that does not exist yet: name.ext, name-2.ext, ...</summary>
        public static string Free(string folder, string name, string ext)
        {
            foreach (var ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '-');
            if (string.IsNullOrWhiteSpace(name)) name = "Untitled";
            var p = Path.Combine(folder, name + ext);
            for (int i = 2; File.Exists(p); i++) p = Path.Combine(folder, name + "-" + i + ext);
            return p;
        }

        /// <summary>The drawing's name without extension, never cut short ("Untitled-1" stays "Untitled-1").</summary>
        public static string DocName(Document d)
        {
            string n = null;
            try { n = string.IsNullOrEmpty(d.FileName) ? d.Name : d.FileName; } catch { }
            if (string.IsNullOrEmpty(n)) return "Untitled";
            var ext = Path.GetExtension(n);
            return ext.Equals(".cdr", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 4) : n;
        }
    }
}
