using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeepCarve.Setup
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // The part that needs administrator rights: started again by the window below, elevated.
            if (args.Length == 3 && args[0] == "--copy") return Installer.CopyAddon(args[1], args[2]);
            // The update mode (owner, 2026-12-09: "Ask, install on close"): started by the add-on, elevated, with
            // /waitpid <CorelDRAW> /quiet /log <update.log>. No window: it waits for CorelDRAW to close, then installs.
            var update = DeepCarve.Shared.UpdateArgs.Parse(args);
            if (update.WaitPid > 0 && update.Quiet) return QuietUpdate.Run(update);
            PayloadAssemblies.Hook();   // before any code that reads a shop setup file is loaded
            return Run(args);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int Run(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // A shop setup file (*.dcsetup) given on the command line, or lying next to this program
            Application.Run(new SetupForm(ShopSetupStep.Find(args)));
            return 0;
        }
    }

    /// <summary>What setup does. Nothing here shows a window.</summary>
    internal static class Installer
    {
        public const string AddonFolder = "DeepCarve";
        private const string Payload = "payload.zip";

        /// <summary>The CorelDRAW 2026 folder (the one that holds Programs64), or null.</summary>
        public static string FindCorel()
        {
            var tries = new System.Collections.Generic.List<string>();
            try
            {
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = hklm.OpenSubKey(@"SOFTWARE\Corel\Setup\CorelDRAW Graphics Suite 2026"))
                {
                    var d = k?.GetValue("Destination") as string;
                    if (!string.IsNullOrWhiteSpace(d)) tries.Add(d);
                }
            }
            catch { /* fall back to the usual place */ }
            tries.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                   @"Corel\CorelDRAW Graphics Suite\27"));
            return tries.Select(Clean).FirstOrDefault(IsCorel);
        }

        public static string Clean(string folder) => (folder ?? "").Trim().Trim('"').TrimEnd('\\', '/');

        public static bool IsCorel(string folder)
            => !string.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder, "Programs64", "CorelDRW.exe"));

        public static string AddonsDir(string corel) => Path.Combine(corel, "Programs64", "Addons");

        public static bool CorelRunning()
        {
            try { return Process.GetProcessesByName("CorelDRW").Length > 0; } catch { return false; }
        }

        /// <summary>DeepCarve Files runs from the add-on folder and keeps its files open while it runs.</summary>
        public static bool FilesRunning()
        {
            try { return Process.GetProcessesByName("DeepCarveFiles").Length > 0; } catch { return false; }
        }

        public static bool IsAdmin()
        {
            using (var id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }

        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WTSQuerySessionInformation(IntPtr server, int session, int infoClass, out IntPtr buffer, out int bytes);
        [DllImport("wtsapi32.dll")]
        private static extern void WTSFreeMemory(IntPtr memory);

        /// <summary>The Windows user signed in at this desktop (not the account setup was elevated to), or null.</summary>
        public static string SessionUser()
        {
            try
            {
                const int currentSession = -1, userName = 5;
                if (!WTSQuerySessionInformation(IntPtr.Zero, currentSession, userName, out var buffer, out _)) return null;
                try { var name = Marshal.PtrToStringUni(buffer); return string.IsNullOrWhiteSpace(name) ? null : name; }
                finally { WTSFreeMemory(buffer); }
            }
            catch { return null; }
        }

        /// <summary>Setup runs under another account than the one signed in (Run as administrator with
        /// another user's password): that account's workspace folder is not the user's.</summary>
        public static bool OtherAccount(out string signedIn)
        {
            signedIn = SessionUser();
            return signedIn != null && !string.Equals(signedIn, Environment.UserName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The version of the Microsoft WebView2 runtime the docker draws with, or null.</summary>
        public static string WebView2Version()
        {
            const string client = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
            var places = new[]
            {
                Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\" + client),
                Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\" + client),
                Tuple.Create(RegistryHive.CurrentUser, RegistryView.Default, @"Software\" + client),
            };
            foreach (var p in places)
            {
                try
                {
                    using (var root = RegistryKey.OpenBaseKey(p.Item1, p.Item2))
                    using (var k = root.OpenSubKey(p.Item3))
                    {
                        var v = k?.GetValue("pv") as string;
                        if (!string.IsNullOrWhiteSpace(v) && v != "0.0.0.0") return v;
                    }
                }
                catch { /* try the next place */ }
            }
            return null;
        }

        internal static ZipArchive OpenPayload()
        {
            CheckPayload();
            var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Payload);
            if (s == null) throw new InvalidOperationException("This setup program holds no files to install (payload.zip is missing from it).");
            return new ZipArchive(s, ZipArchiveMode.Read);
        }

        internal const string DamagedWords = "The installer is damaged. Download it again.";

        /// <summary>The update mode (/quiet) refuses a payload without its check code; the window only notes it.</summary>
        internal static bool RequirePayloadHash;
        /// <summary>Why the check code was not compared (interactive mode only), or null.</summary>
        internal static string PayloadNote;
        private static bool _payloadChecked;

        /// <summary>
        /// payload.zip against payload.sha256 (both inside this program, written by tools\make-setup.ps1; owner,
        /// 2026-12-09). Checked once; a mismatch refuses with <see cref="DamagedWords"/>.
        /// </summary>
        internal static void CheckPayload()
        {
            if (_payloadChecked) return;
            var asm = Assembly.GetExecutingAssembly();
            string want = null;
            using (var h = asm.GetManifestResourceStream("payload.sha256"))
                if (h != null) using (var r = new StreamReader(h)) want = r.ReadToEnd().Trim().Split(' ', '\t', '\r', '\n')[0].ToLowerInvariant();
            if (string.IsNullOrEmpty(want))
            {
                if (RequirePayloadHash) throw new InvalidOperationException(DamagedWords + " (it has no check code)");
                PayloadNote = "This setup has no check code for its files (an older build); installing anyway.";
                _payloadChecked = true;
                return;
            }
            string got;
            using (var s = asm.GetManifestResourceStream(Payload))
            {
                if (s == null) throw new InvalidOperationException("This setup program holds no files to install (payload.zip is missing from it).");
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    got = string.Concat(sha.ComputeHash(s).Select(b => b.ToString("x2")));
            }
            if (got != want) throw new InvalidOperationException(DamagedWords);
            _payloadChecked = true;
        }

        /// <summary>Writes the payload's entries under <paramref name="prefix"/> into <paramref name="target"/>;
        /// <paramref name="written"/>: each file written, as a path inside the target ("ui\index.html").</summary>
        /// <remarks>
        /// All or nothing: each file that is there already is copied to a backup folder (in the user's temp folder, never
        /// in Addons, where CorelDRAW would see it) before it is overwritten. When any file cannot be written (an antivirus
        /// scan, a preview pane holding it), the files written so far are put back as they were and new ones are taken
        /// out, so the add-on is never half one version and half another; when even that fails, the message says the
        /// add-on is partly updated and Install must be run again.
        /// </remarks>
        /// <summary>The last <see cref="Extract"/> failed and put every file back as it was (the update mode then leaves
        /// the add-on folder alone; owner, 2026-12-09).</summary>
        internal static bool ExtractRolledBack;

        internal static int Extract(string prefix, string target, System.Collections.Generic.List<string> written)
        {
            ExtractRolledBack = false;
            var root = Path.GetFullPath(target).TrimEnd('\\') + "\\";
            var backup = Path.Combine(Path.GetTempPath(), "DeepCarveSetup-backup-" + Guid.NewGuid().ToString("N"));
            // each file touched: where it is, and its backup (null: it was not there before)
            var touched = new System.Collections.Generic.List<(string Dest, string Saved)>();
            int n = 0;
            string current = null;
            try
            {
                using (var zip = OpenPayload())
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
                ExtractRolledBack = notBack == 0;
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

        /// <summary>
        /// Takes out the files an earlier setup installed (they are on its <see cref="InstalledList"/>) that this version no
        /// longer has. Only files on that list, and only inside the add-on folder: a file the shop put there itself, or one
        /// installed before there was a list, is never touched. Folders left empty by it are taken out too. Returns how
        /// many files were taken out; one that can't be (in use) stays, and is still listed for the next setup.
        /// </summary>
        internal static int RemoveOldFiles(string target, System.Collections.Generic.ICollection<string> nowInstalled, System.Collections.Generic.List<string> stillThere)
        {
            var root = Path.GetFullPath(target).TrimEnd('\\') + "\\";
            var listFile = Path.Combine(root, InstalledList);
            if (!File.Exists(listFile)) return 0;
            var now = new System.Collections.Generic.HashSet<string>(nowInstalled, StringComparer.OrdinalIgnoreCase) { InstalledList };
            int removed = 0;
            string[] old;
            try { old = File.ReadAllLines(listFile); } catch { return 0; }
            foreach (var line in old)
            {
                var rel = (line ?? "").Trim().Replace('/', '\\');
                if (rel.Length == 0 || now.Contains(rel) || Path.IsPathRooted(rel) || rel.Contains(":")) continue;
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
        internal static void WriteInstalledList(string target, System.Collections.Generic.IEnumerable<string> files)
        {
            var path = Path.Combine(target, InstalledList);
            var lines = files.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
        }

        /// <summary>
        /// Copies the add-on into CorelDRAW's Addons folder. Runs elevated, as its own process; what happened
        /// is written to <paramref name="resultFile"/> ("ok 22", "ok 22|3" when 3 files of an older version were taken
        /// out, or "error ...") for the window to read.
        /// </summary>
        public static int CopyAddon(string corel, string resultFile)
        {
            try
            {
                corel = Clean(corel);
                if (!IsCorel(corel)) throw new InvalidOperationException("CorelDRAW 2026 was not found in " + corel + ".");
                if (CorelRunning()) throw new InvalidOperationException("CorelDRAW is running. Close it, then install again.");
                if (FilesRunning()) throw new InvalidOperationException("DeepCarve Files is running. Close it, then install again.");
                var target = Path.Combine(AddonsDir(corel), AddonFolder);
                Directory.CreateDirectory(target);
                var written = new System.Collections.Generic.List<string>();
                var n = Extract(AddonFolder + "/", target, written);
                if (n == 0) throw new InvalidOperationException("This setup program holds no add-on files.");
                // files of an older version that this one no longer has (only those an earlier setup listed)
                int removed = 0;
                var stillThere = new System.Collections.Generic.List<string>();
                try { removed = RemoveOldFiles(target, written, stillThere); } catch { /* the new files are in: still installed */ }
                try { WriteInstalledList(target, written.Concat(stillThere)); } catch { /* the next setup then removes nothing */ }
                File.WriteAllText(resultFile, "ok " + n + (removed > 0 ? "|" + removed : ""));
                return 0;
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(resultFile, "error " + ex.Message); } catch { /* the exit code still says it failed */ }
                return 1;
            }
        }

        /// <summary>Starts this program again with administrator rights for <see cref="CopyAddon"/> and waits.</summary>
        public static string CopyAddonElevated(string corel)
        {
            var result = Path.Combine(Path.GetTempPath(), "DeepCarveSetup-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                if (IsAdmin()) CopyAddon(corel, result);
                else
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = Application.ExecutablePath,
                        Arguments = "--copy \"" + Clean(corel) + "\" \"" + result + "\"",
                        Verb = "runas",
                        UseShellExecute = true
                    };
                    try
                    {
                        using (var p = Process.Start(psi)) p.WaitForExit();
                    }
                    catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
                    {
                        throw new InvalidOperationException("Administrator rights were not given, so the add-on was not installed.");
                    }
                }
                var text = File.Exists(result) ? File.ReadAllText(result).Trim() : "";
                if (text.StartsWith("ok ")) return text.Substring(3);
                throw new InvalidOperationException(text.StartsWith("error ") ? text.Substring(6)
                    : "The add-on was not installed: the copy did not report back.");
            }
            finally { try { File.Delete(result); } catch { } }
        }

        private static Encoding OemEncoding()
        {
            try { return Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
            catch { return Encoding.Default; }
        }

        /// <summary>Desktop and Start menu shortcuts to DeepCarve Files, for the signed-in Windows user.</summary>
        public static int AddFilesShortcuts(string corel)
        {
            var dir = Path.Combine(AddonsDir(corel), AddonFolder);
            var exe = Path.Combine(dir, "DeepCarveFiles.exe");
            if (!File.Exists(exe)) throw new FileNotFoundException("DeepCarveFiles.exe was not found in " + dir + ".");
            var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is not available on this PC.");
            object shell = Activator.CreateInstance(shellType);
            int made = 0;
            try
            {
                foreach (var folder in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs })
                {
                    var where = Environment.GetFolderPath(folder);
                    if (string.IsNullOrEmpty(where)) continue;
                    Directory.CreateDirectory(where);
                    object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell,
                                                         new object[] { Path.Combine(where, "DeepCarve Files.lnk") });
                    try
                    {
                        var t = link.GetType();
                        t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { exe });
                        t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { dir });
                        // the DeepCarve wave mark built into DeepCarveFiles.exe (src\DeepCarveFiles\app.ico), named outright
                        t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { exe + ",0" });
                        t.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "DeepCarve orders and files" });
                        t.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
                        made++;
                    }
                    finally { Marshal.ReleaseComObject(link); }
                }
            }
            finally { Marshal.ReleaseComObject(shell); }
            return made;
        }

        public static string WorkspaceFile()
            => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                            @"Corel\CorelDRAW Graphics Suite 2026\Draw\Workspace\DeepCarve.cdws");

        /// <summary>
        /// Makes the DeepCarve workspace for the signed-in Windows user (or brings an existing one up to
        /// date, keeping its layout), with the script the add-on's own tools use. Returns what the script said.
        /// </summary>
        public static string MakeWorkspace(string corel, out bool ok)
        {
            var temp = Path.Combine(Path.GetTempPath(), "DeepCarveSetup-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(temp);
                var script = Path.Combine(temp, "make-workspace.ps1");
                using (var zip = OpenPayload())
                {
                    var e = zip.GetEntry("make-workspace.ps1");
                    if (e == null) throw new InvalidOperationException("This setup program holds no workspace script.");
                    e.ExtractToFile(script, true);
                }
                var update = File.Exists(WorkspaceFile());
                var psi = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                    Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script + "\"" +
                                (update ? " -Update" : "") +
                                " -AddonsDir \"" + AddonsDir(Clean(corel)) + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    // Windows PowerShell writes redirected text in the console (OEM) code page
                    StandardOutputEncoding = OemEncoding(),
                    StandardErrorEncoding = OemEncoding()
                };
                using (var p = Process.Start(psi))
                {
                    var err = p.StandardError.ReadToEndAsync();
                    var output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit();
                    ok = p.ExitCode == 0;
                    var text = (output + (ok ? "" : Environment.NewLine + err.Result)).Trim();
                    return text.Length > 0 ? text : (ok ? "Done." : "The workspace script failed (exit code " + p.ExitCode + ").");
                }
            }
            finally { try { Directory.Delete(temp, true); } catch { } }
        }
    }

    /// <summary>The setup window: where CorelDRAW is, one Install button, and what happened.</summary>
    internal sealed class SetupForm : Form
    {
        private static readonly Color Navy = Color.FromArgb(0x17, 0x3C, 0x79);
        private readonly TextBox _folder = new TextBox();
        private readonly Button _browse = new Button();
        private readonly CheckBox _workspace = new CheckBox();
        private readonly CheckBox _shortcut = new CheckBox();
        private readonly CheckBox _fonts = new CheckBox();
        private readonly int _fontCount = FontInstaller.CountInPayload();
        private readonly CheckBox _shopSetup = new CheckBox();
        private readonly ShopSetupStep _shop;   // null when no shop setup file came with setup
        private readonly Button _install = new Button();
        private readonly TextBox _log = new TextBox();

        public SetupForm(ShopSetupStep shop = null)
        {
            _shop = shop;
            Text = "DeepCarve for CorelDRAW Setup";
            Font = new Font("Segoe UI", 10f);
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterScreen;
            // Sizes are for 96 dpi; Windows Forms scales them to this screen. Every row sizes itself to its
            // text, so nothing can overlap whatever the screen scaling or text size is.
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(680, shop != null ? 800 : 720);
            MinimumSize = new Size(560, 620);

            var gray = Color.FromArgb(0x4b, 0x55, 0x63);
            var title = new Label
            {
                Text = "DeepCarve for CorelDRAW",
                Font = new Font("Segoe UI Semibold", 16f),
                ForeColor = Navy, AutoSize = true, Margin = new Padding(0, 0, 0, 6)
            };
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            var sub = new Label
            {
                Text = "Installs DeepCarve into CorelDRAW 2026 on this PC, with the DeepCarve Files program. Version " + version.ToString(3) + ".",
                ForeColor = gray, AutoSize = true, Margin = new Padding(0, 0, 0, 24)
            };
            var where = new Label
            {
                Text = "CorelDRAW folder", Font = new Font("Segoe UI Semibold", 10f),
                AutoSize = true, Margin = new Padding(0, 0, 0, 6)
            };

            _folder.Dock = DockStyle.Fill;
            _folder.Margin = new Padding(0, 3, 10, 0);
            _folder.Text = Installer.FindCorel() ?? "";
            _browse.Text = "Browse…";
            _browse.AutoSize = true;
            _browse.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _browse.Padding = new Padding(12, 3, 12, 3);
            _browse.Margin = new Padding(0);
            _browse.Click += (s, e) =>
            {
                using (var d = new FolderBrowserDialog { Description = "Choose the CorelDRAW Graphics Suite folder (the one that holds Programs64)." })
                    if (d.ShowDialog(this) == DialogResult.OK) _folder.Text = d.SelectedPath;
            };
            var folderRow = new TableLayoutPanel
            {
                ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 20)
            };
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            folderRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            folderRow.Controls.Add(_folder, 0, 0);
            folderRow.Controls.Add(_browse, 1, 0);

            _workspace.Text = "Also add the DeepCarve workspace";
            _workspace.Checked = true;
            _workspace.AutoSize = true;
            _workspace.Margin = new Padding(0, 0, 0, 2);
            var workspaceHint = new Label
            {
                Text = "Adds the DeepCarve menu and the DeepCarve Tools toolbar, and docks the DeepCarve Orders docker on the right, for this Windows user.",
                ForeColor = gray, AutoSize = true, Margin = new Padding(20, 0, 0, 14)
            };
            _shortcut.Text = "Add DeepCarve Files shortcuts";
            _shortcut.Checked = true;
            _shortcut.AutoSize = true;
            _shortcut.Margin = new Padding(0, 0, 0, 2);
            var shortcutHint = new Label
            {
                Text = "Puts DeepCarve Files (orders and files in a window that can stay on top) on the desktop and in the Start menu, for this Windows user.",
                ForeColor = gray, AutoSize = true, Margin = new Padding(20, 0, 0, 14)
            };
            _fonts.Text = "Install the MLC monument fonts";
            _fonts.Checked = _fontCount > 0;
            _fonts.Enabled = _fontCount > 0;
            _fonts.AutoSize = true;
            _fonts.Margin = new Padding(0, 0, 0, 2);
            var fontsHint = new Label
            {
                Text = _fontCount > 0
                    ? "Adds the " + _fontCount + " licensed MLC lettering fonts for this Windows user. No administrator rights needed; fonts already on this PC are skipped."
                    : "This setup program was built without the MLC fonts.",
                ForeColor = gray, AutoSize = true, Margin = new Padding(20, 0, 0, 24)
            };

            // The shop's settings, from the shop setup file of the company download (only shown when one came with setup)
            Label shopHint = null;
            if (_shop != null)
            {
                fontsHint.Margin = new Padding(20, 0, 0, 14);
                _shopSetup.Text = "Apply the shop setup";
                // several shop setup files next to setup and none named on the command line: picked on purpose only
                _shopSetup.Checked = _shop.Ready && (_shop.Others == 0 || _shop.Named);
                _shopSetup.Enabled = _shop.Ready;
                _shopSetup.AutoSize = true;
                _shopSetup.Margin = new Padding(0, 0, 0, 2);
                shopHint = new Label
                {
                    Text = _shop.Ready
                        ? "Sets up DeepCarve with your shop's settings from " + _shop.FileName +
                          (_shop.SavedText.Length > 0 ? " (saved " + _shop.SavedText + ")" : "") + ", for this Windows user" +
                          (_shop.Summary.Length > 0 ? ": " + _shop.Summary.TrimEnd('.') : "") + ". " +
                          "The settings in the file replace yours; settings not in it are kept. Your settings from before are saved first, so they can be put back." +
                          (_shop.Others > 0 && !_shop.Named ? " Several shop setup files are next to setup: tick to use " + _shop.FileName + "." : "")
                        : _shop.FileName + " can't be used: " + _shop.Problem,
                    ForeColor = _shop.Ready ? gray : Color.FromArgb(0xB4, 0x23, 0x18),
                    AutoSize = true, Margin = new Padding(20, 0, 0, 24)
                };
            }

            _install.Text = "Install";
            _install.AutoSize = true;
            _install.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _install.Padding = new Padding(28, 7, 28, 7);
            _install.Margin = new Padding(0, 0, 0, 24);
            _install.FlatStyle = FlatStyle.Flat;
            _install.FlatAppearance.BorderSize = 0;
            _install.BackColor = Navy;
            _install.ForeColor = Color.White;
            _install.Font = new Font("Segoe UI Semibold", 10.5f);
            _install.Click += async (s, e) => await InstallAsync();
            AcceptButton = _install;

            var progress = new Label
            {
                Text = "Progress", Font = new Font("Segoe UI Semibold", 10f),
                AutoSize = true, Margin = new Padding(0, 0, 0, 6)
            };
            _log.Multiline = true;
            _log.ReadOnly = true;
            _log.TabStop = false;
            _log.ScrollBars = ScrollBars.Vertical;
            _log.BackColor = Color.FromArgb(0xF6, 0xF7, 0xF9);
            _log.BorderStyle = BorderStyle.FixedSingle;
            _log.Dock = DockStyle.Fill;
            _log.Margin = new Padding(0);

            var page = new TableLayoutPanel
            {
                ColumnCount = 1, Dock = DockStyle.Fill, Padding = new Padding(28, 24, 28, 28), BackColor = Color.White
            };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            var list = new System.Collections.Generic.List<Control> { title, sub, where, folderRow, _workspace, workspaceHint, _shortcut, shortcutHint, _fonts, fontsHint };
            if (shopHint != null) { list.Add(_shopSetup); list.Add(shopHint); }
            list.AddRange(new Control[] { _install, progress, _log });
            var rows = list.ToArray();
            page.RowCount = rows.Length;
            for (int i = 0; i < rows.Length; i++)
            {
                page.RowStyles.Add(rows[i] == _log ? new RowStyle(SizeType.Percent, 100f) : new RowStyle(SizeType.AutoSize));
                page.Controls.Add(rows[i], 0, i);
            }
            Controls.Add(page);
            ResumeLayout(false);
            PerformLayout();
            ActiveControl = _install;

            if (_folder.Text.Length == 0)
                Say("CorelDRAW 2026 was not found in its usual place. Choose its folder with Browse.");
            else Say("Close CorelDRAW, then press Install. Windows will ask for administrator rights.");
            if (_shop != null && _shop.Ready)
                Say("Shop setup found: " + _shop.FileName + (_shop.SavedText.Length > 0 ? ", saved " + _shop.SavedText : "") +
                    ". It is applied after the add-on is installed." +
                    (_shop.Others > 0 ? " (" + _shop.Others + " older shop setup file" + (_shop.Others == 1 ? " is" : "s are") + " next to setup and not used.)" : ""));
            else if (_shop != null)
                Say("A shop setup file came with setup, but it can't be used: " + _shop.Problem);
        }

        private void Say(string line)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Say), line); return; }
            _log.AppendText(line.Replace("\r\n", "\n").Replace("\n", Environment.NewLine) + Environment.NewLine);
        }

        private async Task InstallAsync()
        {
            var corel = Installer.Clean(_folder.Text);
            var withWorkspace = _workspace.Checked;
            var withShortcut = _shortcut.Checked;
            var withFonts = _fonts.Checked && _fontCount > 0;
            var withSetup = _shop != null && _shop.Ready && _shopSetup.Checked;
            _log.Clear();
            if (!Installer.IsCorel(corel))
            {
                Say("CorelDRAW 2026 was not found in that folder. It should hold Programs64\\CorelDRW.exe.");
                return;
            }
            if (Installer.CorelRunning())
            {
                Say("CorelDRAW is running. Save your work, close it, then press Install again.");
                return;
            }
            if (Installer.FilesRunning())
            {
                Say("DeepCarve Files is running. Close it, then press Install again.");
                return;
            }
            // setup's own files, against their check code (owner, 2026-12-09)
            try { Installer.CheckPayload(); }
            catch (Exception ex) { Say(ex.Message); return; }
            if (Installer.PayloadNote != null) Say(Installer.PayloadNote);
            _install.Enabled =_browse.Enabled = _folder.Enabled = _workspace.Enabled = _shortcut.Enabled = _fonts.Enabled = _shopSetup.Enabled = false;
            try
            {
                bool failed = false, fontsReady = false, setupApplied = false;
                await Task.Run(() =>
                {
                    bool addonOk = false;
                    try
                    {
                        var parts = Installer.CopyAddonElevated(corel).Split('|');
                        Say("Add-on installed: " + parts[0] + " files in " + Path.Combine(Installer.AddonsDir(corel), Installer.AddonFolder));
                        if (parts.Length > 1)
                            Say("Taken out: " + parts[1] + (parts[1] == "1" ? " file" : " files") + " of an older version that this version no longer uses.");
                        addonOk = true;
                    }
                    catch (Exception ex) { failed = true; Say("Not installed. " + ex.Message); }

                    if (addonOk)
                    {
                        var wv = Installer.WebView2Version();
                        Say(wv != null ? "Microsoft WebView2 runtime: " + wv
                                       : "Microsoft WebView2 runtime was not found. The docker stays empty without it: install the \"Evergreen\" runtime from Microsoft, then start CorelDRAW again.");
                    }

                    // The Geist fonts the proofs use (the proofs fall back to Arial without them): always, with the add-on.
                    var withGeist = addonOk && FontInstaller.CountInPayload(FontInstaller.GeistFolder) > 0;

                    // Fonts are per user and need no administrator rights: they go on even when the add-on copy failed.
                    if (!(addonOk && (withWorkspace || withShortcut || withSetup || withGeist)) && !withFonts) return;
                    if (Installer.OtherAccount(out var signedIn))
                    {
                        if (!(withWorkspace || withShortcut || withSetup || withFonts))
                        {
                            // only the Geist fonts were left to add: a note, not a problem (proofs use Arial until they are added)
                            Say("The Geist fonts for the proofs were not added: setup is running as " + Environment.UserName + ", but " + signedIn +
                                " is signed in. Proofs use Arial until they are added; start setup by double-clicking it (not Run as administrator) to add them.");
                            return;
                        }
                        failed = true;
                        Say("");
                        Say((withSetup ? "The shop setup, workspace, shortcuts and fonts were not added" : "The workspace, shortcuts and fonts were not added") +
                            ": setup is running as " + Environment.UserName + ", but " + signedIn +
                            " is signed in, and they belong to one Windows user." + (addonOk ? " The add-on itself is installed." : "") + " " +
                            "To add them for " + signedIn + ", start setup by double-clicking it (not Run as administrator) and press Install again.");
                        return;
                    }
                    if (withFonts)
                    {
                        try
                        {
                            var r = FontInstaller.InstallFromPayload(Say);
                            Say(r + (r.Installed > 0 ? " New fonts are in " + FontInstaller.UserFontsDir() + "." : ""));
                            if (r.Failed > 0) failed = true; else fontsReady = true;
                        }
                        catch (Exception ex) { failed = true; Say("The MLC fonts were not installed. " + ex.Message); }
                    }
                    if (withGeist)
                    {
                        // Geist (SIL Open Font License, OFL.txt in Fonts\Geist of the add-on folder). Not a setup problem
                        // when it fails: the proofs use Arial instead.
                        try
                        {
                            var g = FontInstaller.InstallFromPayload(FontInstaller.GeistFolder, "Geist fonts for the proofs", Say);
                            Say(g.ToString());
                            if (g.Failed > 0) Say("Proofs use Arial until these are added.");
                        }
                        catch (Exception ex) { Say("The Geist fonts for the proofs were not installed (proofs use Arial instead). " + ex.Message); }
                    }
                    if (!addonOk) return;   // the shop setup, workspace and shortcuts need the add-on files
                    if (withSetup)
                    {
                        // The shop's settings for this Windows user: a dated backup of the settings first, then the merge
                        // (values in the file win, settings not in it are kept), the same code as Settings > Load shop setup.
                        try
                        {
                            var backup = _shop.Apply();
                            setupApplied = true;
                            Say("Shop setup applied for " + Environment.UserName + " from " + _shop.FileName +
                                (_shop.SavedText.Length > 0 ? " (saved " + _shop.SavedText + ")" : "") + "." +
                                (_shop.Summary.Length > 0 ? " " + _shop.Summary.TrimEnd('.') + "." : ""));
                            if (_shop.AppliedText.Length > 0) Say(_shop.AppliedText);
                            if (_shop.ShopFolderNote.Length > 0) Say(_shop.ShopFolderNote);
                            if (!string.IsNullOrEmpty(backup))
                                Say("Your settings from before are saved in " + backup + ". To go back to them: Settings > Shop > Put back the settings from before.");
                        }
                        catch (Exception ex) { failed = true; Say("The shop setup was not applied. " + ex.Message); }
                    }
                    if (withShortcut)
                    {
                        try
                        {
                            Installer.AddFilesShortcuts(corel);
                            Say("DeepCarve Files: shortcuts added to the desktop and the Start menu of " + Environment.UserName + ".");
                        }
                        catch (Exception ex) { failed = true; Say("The DeepCarve Files shortcuts were not added. " + ex.Message); }
                    }
                    if (!withWorkspace) return;
                    try
                    {
                        Say("");
                        Say("DeepCarve workspace for the Windows user " + Environment.UserName + ":");
                        var text = Installer.MakeWorkspace(corel, out var ok);
                        Say(text);
                        if (!ok) { failed = true; Say("The add-on itself is installed; only the workspace was not added."); }
                    }
                    catch (Exception ex) { failed = true; Say("The workspace was not added. " + ex.Message); }
                });
                Say("");
                Say(failed ? "Setup finished with a problem (see above)."
                           : "Setup finished. Start CorelDRAW: the docker is under Window > Dockers > DeepCarve Orders" +
                             (withWorkspace ? ", and the layout, with the DeepCarve menu after Help, under Window > Workspace > DeepCarve." : ".") +
                             (withShortcut ? " DeepCarve Files starts from its desktop shortcut and does not need CorelDRAW to be open." : "") +
                             (withFonts && fontsReady ? " The MLC fonts are ready in CorelDRAW's font list." : "") +
                             (setupApplied ? " " + SetupAppliedWords() : ""));
                if (failed && fontsReady) Say("The MLC fonts are installed and ready in CorelDRAW's font list.");
                if (failed && setupApplied) Say(SetupAppliedWords());
            }
            finally
            {
                _install.Enabled = _browse.Enabled = _folder.Enabled = _workspace.Enabled = _shortcut.Enabled = true;
                _fonts.Enabled = _fontCount > 0;
                _shopSetup.Enabled = _shop != null && _shop.Ready;
            }
        }

        private string SetupAppliedWords()
            => _shop.SavedText.Length > 0 ? "The shop setup from " + _shop.SavedText + " was applied." : "The shop setup was applied.";
    }
}
