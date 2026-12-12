using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using DeepCarve.Corel.Updates;

namespace DeepCarve.Shared
{
    /// <summary>
    /// The files a setup installs: payload.zip (every add-on file under "DeepCarve/", and make-workspace.ps1) with its
    /// SHA-256 check code payload.sha256, both written by tools\make-setup.ps1. They are inside the full setup program
    /// (DeepCarveSetup-Full.exe, the DeepCarveSetup.exe of each release). The small setup from the website carries none:
    /// after the DeepCarve sign-in it downloads a release's DeepCarveSetup.exe and reads the same two files out of it
    /// (<see cref="FromSetupFile"/>, 2026-12-10). The downloaded program is only read as bytes: it is never started
    /// and never loaded.
    /// </summary>
    internal sealed class SetupPayload
    {
        public const string ZipName = "payload.zip";
        public const string HashName = "payload.sha256";
        public const string DamagedWords = "The installer is damaged. Download it again.";
        public const string NoFilesWords = "This setup program holds no files to install (payload.zip is missing from it).";

        private readonly Func<Stream> _open;
        private readonly string _want;      // the check code that came with the zip, or null
        private bool _checked;

        /// <summary>Why the check code was not compared (an older build without one), or null.</summary>
        public string Note { get; private set; }

        public SetupPayload(Func<Stream> openZip, string sha256)
        {
            _open = openZip ?? throw new ArgumentNullException(nameof(openZip));
            var want = (sha256 ?? "").Trim().Split(' ', '\t', '\r', '\n')[0].ToLowerInvariant();
            _want = want.Length == 0 ? null : want;
        }

        /// <summary>The payload inside <paramref name="asm"/> (a setup program), or null when it carries none.</summary>
        public static SetupPayload FromAssembly(Assembly asm)
        {
            if (asm == null || asm.GetManifestResourceInfo(ZipName) == null) return null;
            string want = null;
            using (var h = asm.GetManifestResourceStream(HashName))
                if (h != null) using (var r = new StreamReader(h)) want = r.ReadToEnd();
            return new SetupPayload(() => asm.GetManifestResourceStream(ZipName), want);
        }

        public const string NotSetupWords = "The download is not a DeepCarve setup program with its files inside. Nothing was installed.";
        private const long MaxSetupBytes = 400L * 1024 * 1024;

        /// <summary>
        /// The payload inside a downloaded DeepCarveSetup.exe. The file is read into memory once; with
        /// <paramref name="sha256"/> those bytes are compared with that check code first (the part of setup that runs
        /// with administrator rights does this, so it installs exactly the bytes that were checked after the download,
        /// whatever happens to the file afterwards). The program is looked into, never started and never loaded.
        /// </summary>
        public static SetupPayload FromSetupFile(string path, string sha256 = null)
        {
            if (new FileInfo(path).Length > MaxSetupBytes) throw new InvalidOperationException(NotSetupWords);
            var bytes = File.ReadAllBytes(path);
            if (sha256 != null && !string.Equals(VerifiedDownload.Sha256Hex(bytes), sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(DamagedWords);
            return FromSetupBytes(bytes) ?? throw new InvalidOperationException(NotSetupWords);
        }

        /// <summary>
        /// Finds payload.zip (and payload.sha256) among the files built into a setup program, given as its bytes; null
        /// when it is not such a program. The files a .NET program carries lie one after the other in its resources
        /// part, each as a 4-byte length and its content: the zip is the one that starts as a zip does, its check code the
        /// one that is 64 hexadecimal characters. Finding them this way needs no loading of the program; a wrong pick
        /// could not pass, since the zip is then checked against that check code (<see cref="Check"/>).
        /// </summary>
        internal static SetupPayload FromSetupBytes(byte[] exe)
        {
            int zipAt = -1, zipLength = 0;
            string want = null;
            foreach (var r in SetupProgramFiles(exe))
            {
                int at = r.Item1, length = r.Item2;
                if (zipAt < 0 && length > 22 && exe[at] == (byte)'P' && exe[at + 1] == (byte)'K' && exe[at + 2] == 3 && exe[at + 3] == 4) { zipAt = at; zipLength = length; }
                else if (want == null && length >= 64 && length <= 80)
                {
                    var text = Encoding.ASCII.GetString(exe, at, length).Trim();
                    if (text.Length == 64 && text.All(Uri.IsHexDigit)) want = text;
                }
            }
            if (zipAt < 0) return null;
            int from = zipAt, count = zipLength;
            return new SetupPayload(() => new MemoryStream(exe, from, count, false), want);
        }

        /// <summary>Where each file built into a .NET program lies in its bytes: (start, length). Empty when the bytes
        /// are not a .NET program, or its resources part does not read cleanly from start to end.</summary>
        internal static List<Tuple<int, int>> SetupProgramFiles(byte[] exe)
        {
            var found = new List<Tuple<int, int>>();
            try
            {
                if (exe == null || exe.Length < 0x200 || exe[0] != 'M' || exe[1] != 'Z') return found;
                int pe = BitConverter.ToInt32(exe, 0x3C);
                if (pe <= 0 || pe > exe.Length - 0x108 || exe[pe] != 'P' || exe[pe + 1] != 'E' || exe[pe + 2] != 0 || exe[pe + 3] != 0) return found;
                int sections = BitConverter.ToUInt16(exe, pe + 6), optSize = BitConverter.ToUInt16(exe, pe + 20), opt = pe + 24;
                int magic = BitConverter.ToUInt16(exe, opt);
                int dirs = magic == 0x20b ? opt + 112 : magic == 0x10b ? opt + 96 : -1;   // 64-bit or 32-bit program
                if (dirs < 0) return found;
                int table = opt + optSize;
                // an address inside the loaded program -> its place in the file
                Func<uint, uint, int> place = (rva, size) =>
                {
                    for (int i = 0; i < sections; i++)
                    {
                        int s = table + i * 40;
                        if (s + 40 > exe.Length) return -1;
                        uint va = BitConverter.ToUInt32(exe, s + 12), raw = BitConverter.ToUInt32(exe, s + 16), ptr = BitConverter.ToUInt32(exe, s + 20);
                        if (rva >= va && (ulong)rva + size <= (ulong)va + raw && (ulong)ptr + (rva - va) + size <= (ulong)exe.Length) return (int)(ptr + (rva - va));
                    }
                    return -1;
                };
                // the .NET header (the 15th entry of the program's directory list), then its resources part
                uint clrRva = BitConverter.ToUInt32(exe, dirs + 14 * 8);
                int clr = clrRva == 0 ? -1 : place(clrRva, 72);
                if (clr < 0) return found;
                uint resRva = BitConverter.ToUInt32(exe, clr + 24), resSize = BitConverter.ToUInt32(exe, clr + 28);
                int res = resRva == 0 || resSize == 0 ? -1 : place(resRva, resSize);
                if (res < 0) return found;
                long at = 0;
                while (at + 4 <= resSize)
                {
                    uint length = BitConverter.ToUInt32(exe, (int)(res + at));
                    if (at + 4 + length > resSize) { found.Clear(); return found; }   // does not read cleanly: not trusted
                    found.Add(Tuple.Create((int)(res + at + 4), (int)length));
                    at = (at + 4 + length + 7) & ~7L;                                  // each file starts on a multiple of 8
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is OverflowException || ex is IndexOutOfRangeException) { found.Clear(); }
            return found;
        }

        /// <summary>A payload.zip lying in a folder (the self-test's stand-in for a downloaded setup).</summary>
        public static SetupPayload FromZipFile(string path, string sha256 = null)
            => new SetupPayload(() => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read), sha256);

        /// <summary>
        /// payload.zip against its check code (owner, 2026-12-09). Checked once; a mismatch refuses with
        /// <see cref="DamagedWords"/>. Without a check code: refused when <paramref name="requireHash"/> (the update
        /// mode), else noted in <see cref="Note"/>.
        /// </summary>
        public void Check(bool requireHash)
        {
            if (_checked) return;
            if (_want == null)
            {
                if (requireHash) throw new InvalidOperationException(DamagedWords + " (it has no check code)");
                Note = "This setup has no check code for its files (an older build); installing anyway.";
                _checked = true;
                return;
            }
            string got;
            using (var s = _open())
            {
                if (s == null) throw new InvalidOperationException(NoFilesWords);
                got = VerifiedDownload.Sha256Hex(s);
            }
            if (got != _want) throw new InvalidOperationException(DamagedWords);
            _checked = true;
        }

        /// <summary>True when the zip (after <see cref="Check"/>) holds the file <paramref name="entry"/> ("DeepCarve/x.dll").</summary>
        public bool Has(string entry)
        {
            using (var zip = Open())
                foreach (var e in zip.Entries)
                    if (string.Equals(e.FullName.Replace('\\', '/'), entry, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>The zip, after <see cref="Check"/>.</summary>
        public ZipArchive Open(bool requireHash = false)
        {
            Check(requireHash);
            var s = _open();
            if (s == null) throw new InvalidOperationException(NoFilesWords);
            return new ZipArchive(s, ZipArchiveMode.Read);
        }
    }

    /// <summary>
    /// Putting a payload's add-on files into a folder, all or nothing, and taking out the files an older version left.
    /// Setup's own code until 2026-12-10 (src\DeepCarveSetup\Program.cs), moved here unchanged so the self-test in
    /// tools\check-build.ps1 can run it against temp folders. Nothing here shows a window, asks Windows for rights or
    /// looks at running programs: the caller gives the folders.
    /// </summary>
    internal static class SetupInstall
    {
        public const string AddonFolder = "DeepCarve";
        public const string FilesExe = "DeepCarveFiles.exe";
        public const string FilesLink = "DeepCarve Files.lnk";

        public static string Clean(string folder) => (folder ?? "").Trim().Trim('"').TrimEnd('\\', '/');

        public static bool IsCorel(string folder)
            => !string.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder, "Programs64", "CorelDRW.exe"));

        public static string AddonsDir(string corel) => Path.Combine(corel, "Programs64", "Addons");

        /// <summary>Where the add-on and DeepCarve Files go: &lt;CorelDRAW&gt;\Programs64\Addons\DeepCarve.</summary>
        public static string AddonTarget(string corel) => Path.Combine(AddonsDir(corel), AddonFolder);

        /// <summary>Writes the payload's entries under <paramref name="prefix"/> into <paramref name="target"/>;
        /// <paramref name="written"/>: each file written, as a path inside the target ("ui\index.html").
        /// <paramref name="rolledBack"/>: it failed and put every file back as it was.</summary>
        /// <remarks>
        /// All or nothing: each file that is there already is copied to a backup folder (in the user's temp folder, never
        /// in Addons, where CorelDRAW would see it) before it is overwritten. When any file cannot be written (an antivirus
        /// scan, a preview pane holding it), the files written so far are put back as they were and new ones are taken
        /// out, so the add-on is never half one version and half another; when even that fails, the message says the
        /// add-on is partly updated and Install must be run again.
        /// </remarks>
        public static int Extract(SetupPayload payload, string prefix, string target, List<string> written, out bool rolledBack, bool requireHash = false)
        {
            rolledBack = false;
            if (payload == null) throw new InvalidOperationException(SetupPayload.NoFilesWords);
            var root = Path.GetFullPath(target).TrimEnd('\\') + "\\";
            var backup = Path.Combine(Path.GetTempPath(), "DeepCarveSetup-backup-" + Guid.NewGuid().ToString("N"));
            // each file touched: where it is, and its backup (null: it was not there before)
            var touched = new List<(string Dest, string Saved)>();
            int n = 0;
            string current = null;
            try
            {
                using (var zip = payload.Open(requireHash))
                {
                    foreach (var e in zip.Entries)
                    {
                        var name = e.FullName.Replace('\\', '/');
                        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || name.EndsWith("/")) continue;
                        var dest = Path.GetFullPath(Path.Combine(root, name.Substring(prefix.Length).Replace('/', '\\')));
                        if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;   // never outside the target
                        current = dest.Substring(root.Length);
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        string saved = null;
                        if (File.Exists(dest))
                        {
                            saved = Path.Combine(backup, current);
                            Directory.CreateDirectory(Path.GetDirectoryName(saved));
                            File.Copy(dest, saved, true);
                        }
                        touched.Add((dest, saved));
                        e.ExtractToFile(dest, true);
                        written?.Add(current);
                        n++;
                    }
                }
            }
            catch (Exception ex)
            {
                // put back what was written, newest first
                int notBack = 0;
                for (int i = touched.Count - 1; i >= 0; i--)
                {
                    var (dest, saved) = touched[i];
                    try
                    {
                        if (saved != null) File.Copy(saved, dest, true);
                        else if (File.Exists(dest)) File.Delete(dest);
                    }
                    catch { notBack++; }
                }
                written?.Clear();
                var why = (current == null ? "" : current + ": ") + ex.Message;
                rolledBack = notBack == 0;
                if (notBack == 0)
                {
                    try { if (Directory.Exists(backup)) Directory.Delete(backup, true); } catch { /* only a temp folder */ }
                    throw new InvalidOperationException("A file of the add-on could not be written (" + why + "). The add-on was put back as it was. Close what may be using it, then install again.", ex);
                }
                // the backup stays so nothing more is lost
                throw new InvalidOperationException("A file of the add-on could not be written (" + why + "), and " + notBack + (notBack == 1 ? " file" : " files") +
                    " could not be put back, so the add-on is partly updated. Install again before you start CorelDRAW. The old files are in " + backup + ".", ex);
            }
            try { if (Directory.Exists(backup)) Directory.Delete(backup, true); } catch { /* only a temp folder */ }
            return n;
        }

        /// <summary>The list of files this setup put in the add-on folder (one path inside the folder per line), read by
        /// the next setup to take out the files a newer version no longer has.</summary>
        public const string InstalledList = "DeepCarve installed files.txt";

        /// <summary>Files in this folder of the add-on folder are never taken out by a later setup or update (the MLC fonts).</summary>
        public const string KeptFolder = "Fonts\\MLC\\";

        /// <summary>A path inside the add-on folder ("Fonts\MLC\x.ttf") that <see cref="RemoveOldFiles"/> leaves alone.</summary>
        public static bool IsKept(string rel)
            => (rel ?? "").Replace('/', '\\').TrimStart('\\').StartsWith(KeptFolder, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Takes out the files an earlier setup installed (they are on its <see cref="InstalledList"/>) that this version no
        /// longer has. Only files on that list, and only inside the add-on folder: a file the shop put there itself, or one
        /// installed before there was a list, is never touched. Folders left empty by it are taken out too. Returns how
        /// many files were taken out; one that can't be (in use) stays, and is still listed for the next setup.
        /// The MLC monument fonts an earlier setup put in Fonts\MLC (<see cref="KeptFolder"/>) always stay, and stay listed:
        /// releases come without them since 2026-12-10 (owner: the website setup does not download them), and the shop's
        /// licensed copy, or a font Windows was told to use from there, must never go with an update.
        /// </summary>
        public static int RemoveOldFiles(string target, ICollection<string> nowInstalled, List<string> stillThere)
        {
            var root = Path.GetFullPath(target).TrimEnd('\\') + "\\";
            var listFile = Path.Combine(root, InstalledList);
            if (!File.Exists(listFile)) return 0;
            var now = new HashSet<string>(nowInstalled, StringComparer.OrdinalIgnoreCase) { InstalledList };
            int removed = 0;
            string[] old;
            try { old = File.ReadAllLines(listFile); } catch { return 0; }
            foreach (var line in old)
            {
                var rel = (line ?? "").Trim().Replace('/', '\\');
                if (rel.Length == 0 || now.Contains(rel) || Path.IsPathRooted(rel) || rel.Contains(":")) continue;
                if (IsKept(rel)) { stillThere?.Add(rel); continue; }
                string full;
                try { full = Path.GetFullPath(Path.Combine(root, rel)); } catch { continue; }
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || full.Length <= root.Length) continue;   // never outside the add-on folder
                if (!File.Exists(full)) continue;
                try { File.Delete(full); removed++; }
                catch { stillThere?.Add(full.Substring(root.Length)); continue; }
                // its folder, and the folders above it inside the add-on folder, when nothing is left in them
                try
                {
                    for (var dir = Path.GetDirectoryName(full); dir != null && dir.Length > root.Length - 1 && dir.StartsWith(root, StringComparison.OrdinalIgnoreCase);
                         dir = Path.GetDirectoryName(dir))
                    {
                        if (Directory.EnumerateFileSystemEntries(dir).Any()) break;
                        Directory.Delete(dir);
                    }
                }
                catch { /* an empty folder left behind does no harm */ }
            }
            return removed;
        }

        /// <summary>Writes the <see cref="InstalledList"/> of this setup (plus files of an older one that could not be taken out).</summary>
        public static void WriteInstalledList(string target, IEnumerable<string> files)
        {
            var path = Path.Combine(target, InstalledList);
            var lines = files.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
        }

        /// <summary>
        /// The add-on and DeepCarve Files (they share one folder) into &lt;<paramref name="corel"/>&gt;\Programs64\Addons\DeepCarve:
        /// every file or none, then the files of an older version that this one no longer has are taken out and the list of
        /// installed files is written. <paramref name="busy"/> says in plain words why nothing may be copied now (CorelDRAW
        /// or DeepCarve Files is running), or null. Returns "22" (files written), or "22|3" when 3 old files were taken
        /// out. Throws with a plain message; then the folder is as it was.
        /// </summary>
        public static string InstallAddon(SetupPayload payload, string corel, Func<string> busy = null)
        {
            corel = Clean(corel);
            if (!IsCorel(corel)) throw new InvalidOperationException("CorelDRAW 2026 was not found in " + corel + ".");
            var why = busy?.Invoke();
            if (!string.IsNullOrEmpty(why)) throw new InvalidOperationException(why);
            var target = AddonTarget(corel);
            Directory.CreateDirectory(target);
            var written = new List<string>();
            var n = Extract(payload, AddonFolder + "/", target, written, out _);
            if (n == 0) throw new InvalidOperationException("This setup program holds no add-on files.");
            // files of an older version that this one no longer has (only those an earlier setup listed)
            int removed = 0;
            var stillThere = new List<string>();
            try { removed = RemoveOldFiles(target, written, stillThere); } catch { /* the new files are in: still installed */ }
            try { WriteInstalledList(target, written.Concat(stillThere)); } catch { /* the next setup then removes nothing */ }
            return n + (removed > 0 ? "|" + removed : "");
        }

        /// <summary>
        /// The DeepCarve Files shortcuts ("DeepCarve Files.lnk" to DeepCarveFiles.exe in the add-on folder) in each of
        /// <paramref name="folders"/> (the desktop and the Start menu of the Windows user). <paramref name="make"/> writes
        /// one shortcut: (the .lnk file, the program, its folder). Returns how many were made.
        /// </summary>
        public static int FilesShortcuts(string corel, IEnumerable<string> folders, Action<string, string, string> make)
        {
            var dir = AddonTarget(Clean(corel));
            var exe = Path.Combine(dir, FilesExe);
            if (!File.Exists(exe)) throw new FileNotFoundException("DeepCarveFiles.exe was not found in " + dir + ".");
            int made = 0;
            foreach (var where in folders)
            {
                if (string.IsNullOrEmpty(where)) continue;
                Directory.CreateDirectory(where);
                make(Path.Combine(where, FilesLink), exe, dir);
                made++;
            }
            return made;
        }
    }

    /// <summary>
    /// What is in the add-on folder now, against the download (2026-12-10). The small setup always brings the newest
    /// published release and used to copy it over whatever was there: on a PC with a newer DeepCarve, or with a test
    /// build that carries the same number, the last line still read "DeepCarve 0.1.10 is installed" while newer work was
    /// gone. Now setup looks first, says what it found, and asks once more before it puts an older or another build
    /// over the one that is there. Only reads: the installed DeepCarve.dll's version and bytes.
    /// </summary>
    internal static class InstalledBuild
    {
        public enum Kind
        {
            /// <summary>No DeepCarve in that folder.</summary>
            None,
            /// <summary>An older DeepCarve (or one whose version can't be read): the download updates it.</summary>
            Older,
            /// <summary>The very same DeepCarve.dll as in the download.</summary>
            Same,
            /// <summary>The same version number, but not the same file (a test build, for example).</summary>
            OtherBuild,
            /// <summary>A higher version number than the download's.</summary>
            Newer
        }

        public sealed class Found
        {
            public Kind Kind { get; set; }
            /// <summary>The installed version ("0.1.10"), or "" when it can't be read.</summary>
            public string Version { get; set; } = "";
            /// <summary>Plain words for the window, or "" when there is nothing to say.</summary>
            public string Words { get; set; } = "";
            /// <summary>Installing would put an older or another build over the one that is there: ask once more first.</summary>
            public bool AskFirst => Kind == Kind.Newer || Kind == Kind.OtherBuild;
        }

        public const string MainFile = "DeepCarve.dll";

        /// <summary>The version Windows shows for a program file ("0.1.10+abc"), or null.</summary>
        public static string FileVersion(string path)
        {
            try { return System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductVersion; }
            catch { return null; }
        }

        /// <summary>
        /// Looks at &lt;<paramref name="corel"/>&gt;\Programs64\Addons\DeepCarve\DeepCarve.dll. <paramref name="versionOf"/>
        /// reads a file's version (<see cref="FileVersion"/> when null; the self-test gives its own). Never throws: what
        /// can't be read counts as not there or not the same.
        /// </summary>
        public static Found Look(string corel, SetupPayload payload, string downloadVersion, Func<string, string> versionOf = null)
        {
            var none = new Found { Kind = Kind.None };
            try
            {
                var dll = Path.Combine(SetupInstall.AddonTarget(SetupInstall.Clean(corel)), MainFile);
                if (!File.Exists(dll)) return none;
                var down = UpdateVersion.Clean(downloadVersion);
                string raw = null;
                try { raw = (versionOf ?? FileVersion)(dll); } catch { /* counts as unreadable */ }
                var have = UpdateVersion.IsVersion(raw) ? UpdateVersion.Clean(raw) : "";
                if (SameFile(dll, payload))
                    return new Found { Kind = Kind.Same, Version = have, Words = "This PC already has this DeepCarve " + down + ". Install puts the same files in again." };
                if (have.Length == 0)
                    return new Found { Kind = Kind.Older, Words = "This PC has a DeepCarve already (setup can't read its version). Install replaces it with DeepCarve " + down + "." };
                int c = UpdateVersion.Compare(have, down);
                if (c < 0)
                    return new Found { Kind = Kind.Older, Version = have, Words = "This PC has DeepCarve " + have + ". Install updates it to " + down + "." };
                if (c > 0)
                    return new Found
                    {
                        Kind = Kind.Newer, Version = have,
                        Words = "This PC has DeepCarve " + have + ", which is newer than this download (" + down + "). Installing puts the older " + down +
                                " back. Press Install anyway to do that, or close setup to keep " + have + "."
                    };
                return new Found
                {
                    Kind = Kind.OtherBuild, Version = have,
                    Words = "This PC has a DeepCarve " + have + " that is not the same build as this download (a test build, for example). Installing replaces it with the published " +
                            down + ". Press Install anyway to do that, or close setup to keep what is there."
                };
            }
            catch { return none; }
        }

        /// <summary>True when the installed DeepCarve.dll is byte for byte the one in the download.</summary>
        private static bool SameFile(string dll, SetupPayload payload)
        {
            if (payload == null) return false;
            try
            {
                string have, want;
                // CorelDRAW may have it loaded: reading beside it is fine
                using (var f = new FileStream(dll, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    have = VerifiedDownload.Sha256Hex(f);
                using (var zip = payload.Open())
                {
                    var entry = zip.GetEntry(SetupInstall.AddonFolder + "/" + MainFile);
                    if (entry == null) return false;
                    using (var s = entry.Open()) want = VerifiedDownload.Sha256Hex(s);
                }
                return have == want;
            }
            catch { return false; }
        }
    }
}
