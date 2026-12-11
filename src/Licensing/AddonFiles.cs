using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepCarve.Shared;

namespace DeepCarve.Licensing
{
    /// <summary>
    /// Taking the add-on's working files out after the trial, and putting them back after a sign-in (owner, 2026-12-11:
    /// "it will delete all files for the addon to run except a prompt for them in the deep carve workspace ... if they log
    /// in with a deep carve account we can redownload the files from the server").
    ///
    /// Only ever inside &lt;CorelDRAW&gt;\Programs64\Addons\DeepCarve (a folder named DeepCarve, inside one named Addons, that
    /// holds this licensing DLL and the locked workspace files). Never the user's drawings, CorelDRAW itself, the shop
    /// settings, the sign-in, the workspace files in the user's folder, or the licensed MLC fonts (Fonts\MLC, kept as the
    /// updates keep them). Runs only while CorelDRAW is closed (DeepCarveLicenseHelper.exe waits for it).
    /// </summary>
    public static class AddonFiles
    {
        /// <summary>Left in the add-on folder when the rest is removed: the prompt, the sign-in and CorelDRAW's add-on files.</summary>
        internal static readonly string[] KeptFiles =
        {
            "DeepCarveLicense.dll", "DeepCarveLicenseHelper.exe", "DeepCarveLicenseHelper.exe.config", "Newtonsoft.Json.dll",
            "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.Wpf.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll",
            "CorelDrw.addon", "DrawPE.addon", "AppUI.xslt", "UserUI.xslt", SetupInstall.InstalledList, LockedMarker,
        };
        internal static readonly string[] KeptFolders = { "Locked\\", "runtimes\\", SetupInstall.KeptFolder };

        /// <summary>In the add-on folder while it is locked.</summary>
        public const string LockedMarker = "DeepCarve locked.txt";
        /// <summary>The prompt's workspace files (shipped in the add-on folder's Locked\, put in place by a removal).</summary>
        public const string LockedFolder = "Locked";

        public sealed class Result
        {
            public int Removed { get; internal set; }
            /// <summary>Files that could not be taken out (in use); the next try takes them.</summary>
            public List<string> StillThere { get; } = new List<string>();
        }

        /// <summary>True when the add-on folder holds only the prompt.</summary>
        public static bool IsLocked(string addonFolder) => !string.IsNullOrEmpty(addonFolder) && File.Exists(Path.Combine(addonFolder, LockedMarker));

        public static bool IsKept(string rel)
        {
            rel = (rel ?? "").Replace('/', '\\').TrimStart('\\');
            if (KeptFolders.Any(f => rel.StartsWith(f, StringComparison.OrdinalIgnoreCase))) return true;
            return rel.IndexOf('\\') < 0 && KeptFiles.Any(f => string.Equals(f, rel, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Throws when <paramref name="addonFolder"/> is not an add-on folder this code may change.</summary>
        internal static string SafeFolder(string addonFolder)
        {
            if (string.IsNullOrWhiteSpace(addonFolder)) throw new InvalidOperationException("No add-on folder was given.");
            var full = Path.GetFullPath(addonFolder.Trim().Trim('"')).TrimEnd('\\');
            var parent = Path.GetDirectoryName(full);
            if (!string.Equals(Path.GetFileName(full), SetupInstall.AddonFolder, StringComparison.OrdinalIgnoreCase) ||
                parent == null || !string.Equals(Path.GetFileName(parent), "Addons", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Not a DeepCarve add-on folder: " + full);
            if (!File.Exists(Path.Combine(full, "DeepCarveLicense.dll")) || !File.Exists(Path.Combine(full, LockedFolder, "AppUI.xslt")))
                throw new InvalidOperationException("The add-on folder has no DeepCarve prompt files, so nothing is removed: " + full);
            if ((new DirectoryInfo(full).Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("The add-on folder is a link, so nothing is removed: " + full);
            return full;
        }

        /// <summary>
        /// Takes the working files out of the add-on folder and puts the prompt's workspace files (Locked\AppUI.xslt,
        /// Locked\UserUI.xslt) in place, so CorelDRAW shows only the "subscription needed" prompt. The config file is
        /// written first (with the shop settings copied), then each file is listed with its SHA-256 as it goes.
        /// </summary>
        public static Result Remove(string addonFolder, string licenseFolder, RestoreConfig config, DateTime nowUtc)
        {
            var root = SafeFolder(addonFolder) + "\\";
            config.AddonFolder = root.TrimEnd('\\');
            config.BackupSettings(licenseFolder);
            config.Save(licenseFolder, nowUtc);

            var r = new Result();
            var removed = new List<RestoreConfig.RemovedFile>(config.Removed);
            foreach (var file in Files(root))
            {
                var rel = file.Substring(root.Length);
                if (IsKept(rel)) continue;
                var entry = new RestoreConfig.RemovedFile { Path = rel };
                try
                {
                    entry.Size = new FileInfo(file).Length;
                    using (var s = File.OpenRead(file)) entry.Sha256 = VerifiedDownload.Sha256Hex(s);
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                    removed.RemoveAll(x => string.Equals(x.Path, rel, StringComparison.OrdinalIgnoreCase));
                    removed.Add(entry);
                    r.Removed++;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { r.StillThere.Add(rel); }
            }
            RemoveEmptyFolders(root);
            File.Copy(Path.Combine(root, LockedFolder, "AppUI.xslt"), Path.Combine(root, "AppUI.xslt"), true);
            var lockedUser = Path.Combine(root, LockedFolder, "UserUI.xslt");
            if (File.Exists(lockedUser)) File.Copy(lockedUser, Path.Combine(root, "UserUI.xslt"), true);
            File.WriteAllText(Path.Combine(root, LockedMarker),
                "DeepCarve's working files were taken out after the trial (" + SignedAnswer.Stamp(nowUtc) + "). " +
                "Sign in with an active DeepCarve account in the DeepCarve docker to get them back. The list is in restore.json.\r\n");
            config.Removed = removed;
            config.RemovedUtc = nowUtc;
            config.Save(licenseFolder, nowUtc);
            return r;
        }

        /// <summary>
        /// Puts DeepCarve back from a checked download (the release's setup program, read as the setups read it): every
        /// file or none (SetupInstall.Extract), then the files of an older version are taken out, the lock note goes,
        /// missing shop settings files come back from the copy, and the config says "subscription". Returns files written.
        /// </summary>
        internal static int Restore(string addonFolder, SetupPayload payload, string licenseFolder, RestoreConfig config, DateTime nowUtc)
        {
            var root = SafeFolder(addonFolder);
            var written = new List<string>();
            int n = SetupInstall.Extract(payload, SetupInstall.AddonFolder + "/", root, written, out _, requireHash: true);
            if (n == 0) throw new InvalidOperationException("The download holds no add-on files.");
            var stillThere = new List<string>();
            try { SetupInstall.RemoveOldFiles(root, written, stillThere); } catch { /* the new files are in */ }
            try { SetupInstall.WriteInstalledList(root, written.Concat(stillThere)); } catch { /* the next setup then removes nothing */ }
            try { File.Delete(Path.Combine(root, LockedMarker)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            config.RestoreSettings(licenseFolder);
            config.AddonFolder = root;
            config.Mode = RestoreConfig.ModeSubscription;
            config.Removed.Clear();
            config.RemovedUtc = null;
            config.Save(licenseFolder, nowUtc);
            return n;
        }

        // every file below root, not following links
        private static IEnumerable<string> Files(string root)
        {
            var stack = new Stack<string>();
            stack.Push(root.TrimEnd('\\'));
            while (stack.Count > 0)
            {
                var dir = stack.Pop();
                string[] files, dirs;
                try { files = Directory.GetFiles(dir); dirs = Directory.GetDirectories(dir); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { continue; }
                foreach (var f in files) yield return f;
                foreach (var d in dirs)
                {
                    try { if ((new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                    stack.Push(d);
                }
            }
        }

        private static void RemoveEmptyFolders(string root)
        {
            foreach (var d in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
            {
                try
                {
                    if ((new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            }
        }
    }
}
