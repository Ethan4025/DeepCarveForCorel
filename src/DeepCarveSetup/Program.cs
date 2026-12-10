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
            var mode = DeepCarve.Shared.SetupMode.Of(args);
            // The part that needs administrator rights: started again by the window below, elevated. The small setup
            // (2026-12-10) also names the checked download and its check code: "--copy <corel> <result> <file> <sha256>".
            if (mode == DeepCarve.Shared.SetupModeKind.Copy)
                return args.Length == 5 ? Installer.CopyAddon(args[1], args[2], args[3], args[4]) : Installer.CopyAddon(args[1], args[2]);
            // The update mode (owner, 2026-12-09: "Ask, install on close"): started by the add-on, elevated, with
            // /waitpid <CorelDRAW> /quiet /log <update.log>. No window: it waits for CorelDRAW to close, then installs.
            // Never a sign-in here (SetupMode.NeedsSignIn): the add-on's updates must keep working as they are.
            if (mode == DeepCarve.Shared.SetupModeKind.QuietUpdate) return QuietUpdate.Run(DeepCarve.Shared.UpdateArgs.Parse(args));
            PayloadAssemblies.Hook();   // before any code that reads a shop setup file (or shows the sign-in) is loaded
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
        public const string AddonFolder = DeepCarve.Shared.SetupInstall.AddonFolder;

        /// <summary>
        /// The files to install. The full setup carries them (payload.zip inside this program). The small setup from the
        /// website carries none: null until the DeepCarve sign-in is confirmed and the download is checked
        /// (src\Shared\SetupFlow.cs), then the files inside that download.
        /// </summary>
        internal static DeepCarve.Shared.SetupPayload Payload = DeepCarve.Shared.SetupPayload.FromAssembly(Assembly.GetExecutingAssembly());
        /// <summary>This program carries its own files (the full setup): no sign-in, no download.</summary>
        internal static readonly bool HasOwnFiles = Payload != null;
        /// <summary>The small setup's checked download and its SHA-256, for the copy step (null in the full setup).</summary>
        internal static string DownloadFile, DownloadSha256;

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

        // the folder rules and the copy itself: src\Shared\SetupPayload.cs (moved there 2026-12-10 for the self-test)
        public static string Clean(string folder) => DeepCarve.Shared.SetupInstall.Clean(folder);

        public static bool IsCorel(string folder) => DeepCarve.Shared.SetupInstall.IsCorel(folder);

        public static string AddonsDir(string corel) => DeepCarve.Shared.SetupInstall.AddonsDir(corel);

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
            if (Payload == null) throw new InvalidOperationException(DeepCarve.Shared.SetupPayload.NoFilesWords);
            return Payload.Open(RequirePayloadHash);
        }

        internal const string DamagedWords = DeepCarve.Shared.SetupPayload.DamagedWords;

        /// <summary>The update mode (/quiet) refuses a payload without its check code; the window only notes it.</summary>
        internal static bool RequirePayloadHash;
        /// <summary>Why the check code was not compared (interactive mode only), or null.</summary>
        internal static string PayloadNote => Payload?.Note;

        /// <summary>
        /// payload.zip against payload.sha256 (both written by tools\make-setup.ps1; owner, 2026-12-09). Checked once; a
        /// mismatch refuses with <see cref="DamagedWords"/>.
        /// </summary>
        internal static void CheckPayload()
        {
            if (Payload == null) throw new InvalidOperationException(DeepCarve.Shared.SetupPayload.NoFilesWords);
            Payload.Check(RequirePayloadHash);
        }

        /// <summary>The last <see cref="Extract"/> failed and put every file back as it was (the update mode then leaves
        /// the add-on folder alone; owner, 2026-12-09).</summary>
        internal static bool ExtractRolledBack;

        /// <summary>Writes the payload's entries under <paramref name="prefix"/> into <paramref name="target"/>, all or
        /// nothing (src\Shared\SetupPayload.cs); <paramref name="written"/>: each file written, as a path inside the target.</summary>
        internal static int Extract(string prefix, string target, System.Collections.Generic.List<string> written)
        {
            // ExtractRolledBack is set by the call, also when it throws
            return DeepCarve.Shared.SetupInstall.Extract(Payload, prefix, target, written, out ExtractRolledBack, RequirePayloadHash);
        }

        /// <summary>The list of files this setup put in the add-on folder (one path inside the folder per line), read by
        /// the next setup to take out the files a newer version no longer has.</summary>
        public const string InstalledList = DeepCarve.Shared.SetupInstall.InstalledList;

        /// <summary>Takes out the files an earlier setup installed that this version no longer has (src\Shared\SetupPayload.cs).</summary>
        internal static int RemoveOldFiles(string target, System.Collections.Generic.ICollection<string> nowInstalled, System.Collections.Generic.List<string> stillThere)
            => DeepCarve.Shared.SetupInstall.RemoveOldFiles(target, nowInstalled, stillThere);

        /// <summary>Writes the <see cref="InstalledList"/> of this setup (plus files of an older one that could not be taken out).</summary>
        internal static void WriteInstalledList(string target, System.Collections.Generic.IEnumerable<string> files)
            => DeepCarve.Shared.SetupInstall.WriteInstalledList(target, files);

        internal const string CorelRunningWords = "CorelDRAW is running. Close it, then install again.";
        internal const string FilesRunningWords = "DeepCarve Files is running. Close it, then install again.";

        /// <summary>Why the add-on's files can't be copied now (CorelDRAW or DeepCarve Files holds them), or null.</summary>
        private static string Busy() => CorelRunning() ? CorelRunningWords : FilesRunning() ? FilesRunningWords : null;

        /// <summary>
        /// Copies the add-on into CorelDRAW's Addons folder. Runs elevated, as its own process; what happened
        /// is written to <paramref name="resultFile"/> ("ok 22", "ok 22|3" when 3 files of an older version were taken
        /// out, or "error ...") for the window to read.
        /// </summary>
        public static int CopyAddon(string corel, string resultFile)
        {
            try
            {
                File.WriteAllText(resultFile, "ok " + DeepCarve.Shared.SetupInstall.InstallAddon(Payload, corel, Busy));
                return 0;
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(resultFile, "error " + ex.Message); } catch { /* the exit code still says it failed */ }
                return 1;
            }
        }

        /// <summary>
        /// The small setup's copy step: the files come out of the download named by the window. The download is
        /// compared with <paramref name="sha256"/> again here and held so it can't be changed while it is read, so what
        /// is copied with administrator rights is exactly what was checked after the download.
        /// </summary>
        public static int CopyAddon(string corel, string resultFile, string downloadFile, string sha256)
        {
            try
            {
                if (sha256 == null || sha256.Length != 64 || !sha256.All(Uri.IsHexDigit)) throw new InvalidOperationException(DamagedWords);
                Payload = DeepCarve.Shared.SetupPayload.FromSetupFile(downloadFile, sha256);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(resultFile, "error " + (ex is InvalidOperationException ? ex.Message : "The download could not be read. " + ex.Message)); } catch { }
                return 1;
            }
            return CopyAddon(corel, resultFile);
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
                        Arguments = "--copy \"" + Clean(corel) + "\" \"" + result + "\"" +
                                    (DownloadFile != null ? " \"" + DownloadFile + "\" " + DownloadSha256 : ""),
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
            var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is not available on this PC.");
            object shell = Activator.CreateInstance(shellType);
            try
            {
                var folders = new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs }.Select(Environment.GetFolderPath);
                // which folders and which program: src\Shared\SetupPayload.cs; the shortcut itself is written here
                return DeepCarve.Shared.SetupInstall.FilesShortcuts(corel, folders, (file, exe, dir) =>
                {
                    object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { file });
                    try
                    {
                        var t = link.GetType();
                        t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { exe });
                        t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { dir });
                        // the DeepCarve wave mark built into DeepCarveFiles.exe (src\DeepCarveFiles\app.ico), named outright
                        t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { exe + ",0" });
                        t.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "DeepCarve orders and files" });
                        t.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
                    }
                    finally { Marshal.ReleaseComObject(link); }
                });
            }
            finally { Marshal.ReleaseComObject(shell); }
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
        private int _fontCount = FontInstaller.CountInPayload();   // 0 in the small setup until its download is in
        private Label _fontsHint;
        // The small setup from the website (no add-on files inside, 2026-12-10): the DeepCarve sign-in comes first, then
        // the download; Install works once that is checked. The full setup has its files and goes straight to Install.
        private readonly bool _web = !Installer.HasOwnFiles;
        private bool _ready;                 // the small setup's files are downloaded and checked
        private bool _busy;
        private string _version;             // the DeepCarve version that was downloaded
        private string _askedFor;            // the CorelDRAW folder for which "Install anyway" was asked (InstalledBuild)
        private readonly Label _steps = new Label();
        private readonly ProgressBar _bar = new ProgressBar();
        private readonly string[] _stepNames = { "Sign in to DeepCarve", "Checking your sign-in", "Downloading DeepCarve", "Checking the download", "Installing" };
        private int _stepNow = -1;           // the row that is being worked on (5: all done)
        private string _stepNote = "";       // what the row being worked on says ("now", "43%", "stopped")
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
            ClientSize = new Size(680, (shop != null ? 800 : 720) + (_web ? 150 : 0));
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
                Text = _web
                    ? "Sign in to DeepCarve. Setup then downloads the newest DeepCarve and installs it into CorelDRAW 2026 on this PC, with the DeepCarve Files program. Setup version " + version.ToString(3) + "."
                    : "Installs DeepCarve into CorelDRAW 2026 on this PC, with the DeepCarve Files program. Version " + version.ToString(3) + ".",
                ForeColor = gray, AutoSize = true, Margin = new Padding(0, 0, 0, _web ? 14 : 24)
            };
            // the small setup's steps, each with its state, and the download so far
            _steps.AutoSize = true;
            _steps.Margin = new Padding(0, 0, 0, 8);
            _bar.Dock = DockStyle.Fill;
            _bar.Height = 10;
            _bar.Margin = new Padding(0, 0, 0, 22);
            _bar.Minimum = 0; _bar.Maximum = 100;
            ShowSteps();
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
            // the small setup does not know yet whether its download carries the fonts: ticked until it does (FontsKnown)
            _fonts.Checked = _web || _fontCount > 0;
            _fonts.Enabled = _web || _fontCount > 0;
            _fonts.AutoSize = true;
            _fonts.Margin = new Padding(0, 0, 0, 2);
            var fontsHint = _fontsHint = new Label
            {
                Text = _web ? "Adds the licensed MLC lettering fonts for this Windows user, when the DeepCarve that is downloaded comes with them. No administrator rights needed; fonts already on this PC are skipped."
                    : FontsHintText(),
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

            _install.Text = _web ? "Sign in" : "Install";
            _install.AutoSize = true;
            _install.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _install.Padding = new Padding(28, 7, 28, 7);
            _install.Margin = new Padding(0, 0, 0, 24);
            _install.FlatStyle = FlatStyle.Flat;
            _install.FlatAppearance.BorderSize = 0;
            _install.BackColor = Navy;
            _install.ForeColor = Color.White;
            _install.Font = new Font("Segoe UI Semibold", 10.5f);
            _install.Click += async (s, e) =>
            {
                if (_web && !_ready) await GateAsync(); else await InstallAsync();
            };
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
            var list = new System.Collections.Generic.List<Control> { title, sub };
            if (_web) { list.Add(_steps); list.Add(_bar); }
            list.AddRange(new Control[] { where, folderRow, _workspace, workspaceHint, _shortcut, shortcutHint, _fonts, fontsHint });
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
            else if (!_web) Say("Close CorelDRAW, then press Install. Windows will ask for administrator rights.");
            if (_web) Say("Sign in to DeepCarve in the window that opens. Nothing is downloaded before DeepCarve confirms the sign-in.");
            if (_shop != null && _shop.Ready)
                Say("Shop setup found: " + _shop.FileName + (_shop.SavedText.Length > 0 ? ", saved " + _shop.SavedText : "") +
                    ". It is applied after the add-on is installed." +
                    (_shop.Others > 0 ? " (" + _shop.Others + " older shop setup file" + (_shop.Others == 1 ? " is" : "s are") + " next to setup and not used.)" : ""));
            else if (_shop != null)
                Say("A shop setup file came with setup, but it can't be used: " + _shop.Problem);
        }

        private string FontsHintText()
            => _fontCount > 0
                ? "Adds the " + _fontCount + " licensed MLC lettering fonts for this Windows user. No administrator rights needed; fonts already on this PC are skipped."
                : (_web ? "This DeepCarve download comes without the MLC fonts. " : "This setup program was built without the MLC fonts. ") + KeptFontsWords;

        /// <summary>Said when the files come without the MLC fonts (releases since 2026-12-10: the owner left them out of
        /// what the website setup downloads). Honest about the one way to get them today.</summary>
        internal const string KeptFontsWords =
            "MLC fonts already on this PC stay as they are. To add them to a PC that has none, ask DeepCarve for the setup that carries them.";

        /// <summary>The finish screen's line about the MLC fonts when these files have none.</summary>
        internal const string NoMlcFontsWords =
            "The MLC monument fonts do not come with this DeepCarve. " + KeptFontsWords +
            " DeepCarve works with any font installed in Windows; a lettering tool whose font is missing says which one.";

        // ---- the small setup: sign in, check, download, check (src\Shared\SetupFlow.cs), shown as steps ----

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // the sign-in window opens by itself (owner, 2026-12-10: "they would run it. It would open a login window")
            if (_web) BeginInvoke(new Action(async () => await GateAsync()));
        }

        /// <summary>The rows of <see cref="_steps"/>: done above the one being worked on, that one with its note.</summary>
        private void ShowSteps()
        {
            var lines = new string[_stepNames.Length];
            for (int i = 0; i < lines.Length; i++)
                lines[i] = (i + 1) + ".  " + _stepNames[i] + (i < _stepNow ? ":  done" : i == _stepNow && _stepNote.Length > 0 ? ":  " + _stepNote : "");
            _steps.Text = string.Join(Environment.NewLine, lines);
        }

        private void Step(int row, string note, int? percent = null)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => Step(row, note, percent))); return; }
            _stepNow = row; _stepNote = note ?? "";
            if (percent != null) _bar.Value = Math.Max(0, Math.Min(100, percent.Value));
            ShowSteps();
        }

        private static int Row(DeepCarve.Shared.SetupStep step)
        {
            switch (step)
            {
                case DeepCarve.Shared.SetupStep.SignIn: return 0;
                case DeepCarve.Shared.SetupStep.Checking: return 1;
                case DeepCarve.Shared.SetupStep.Finding:
                case DeepCarve.Shared.SetupStep.Downloading: return 2;
                case DeepCarve.Shared.SetupStep.Verifying: return 3;
                default: return 4;
            }
        }

        /// <summary>
        /// Sign in, DeepCarve confirms it, then the download and its check. Only after all of it Install works. A sign-in
        /// that is closed or refused stops here: nothing was downloaded, and the button tries again.
        /// </summary>
        private async Task GateAsync()
        {
            if (_busy || _ready) return;
            _busy = true;
            _install.Enabled = false;
            try
            {
                var flow = new DeepCarve.Shared.SetupFlow
                {
                    Http = WebSetup.Http,
                    Folder = WebSetup.DownloadFolder(),
                    Channel = WebSetup.Channel,
                    SignIn = cancel => SignInForm.AskAsync(this),
                    Source = WebSetup.Source,
                    Tell = (step, line) =>
                    {
                        if (step == DeepCarve.Shared.SetupStep.Downloading) BeginInvoke(new Action(() => { _stepNames[2] = line; }));
                        if (step == DeepCarve.Shared.SetupStep.Ready) return;
                        Step(Row(step), step == DeepCarve.Shared.SetupStep.SignIn ? "in the window that opened"
                                      : step == DeepCarve.Shared.SetupStep.Finding ? "looking for the newest version" : "now");
                        if (step != DeepCarve.Shared.SetupStep.SignIn) Say(line + ".");
                    },
                    Percent = pc => Step(2, pc + "%", pc)
                };
                var r = await flow.RunAsync(System.Threading.CancellationToken.None);
                if (!r.Ok)
                {
                    Step(Row(r.Step), "stopped");
                    Say(r.Message);
                    _install.Text = r.Step == DeepCarve.Shared.SetupStep.SignIn || r.Step == DeepCarve.Shared.SetupStep.Checking ? "Sign in" : "Try again";
                    return;
                }
                Installer.Payload = r.Payload;
                Installer.DownloadFile = r.File;
                Installer.DownloadSha256 = r.Sha256;
                _version = r.Version;
                _ready = true;
                Step(4, "press Install", 100);
                // now it is known whether this DeepCarve comes with the MLC fonts
                _fontCount = FontInstaller.CountInPayload();
                _fonts.Enabled = _fontCount > 0;
                if (_fontCount == 0) _fonts.Checked = false;
                _fontsHint.Text = FontsHintText();
                if (Installer.PayloadNote != null) Say(Installer.PayloadNote);
                Say("DeepCarve " + r.Version + " is downloaded and checked." + (r.Notes.Length > 0 ? " What's new: " + r.Notes : ""));
                // what this PC has now, so nobody puts an older or another build over it without knowing (2026-12-10)
                var has = DeepCarve.Shared.InstalledBuild.Look(_folder.Text, Installer.Payload, r.Version);
                if (has.Words.Length > 0) Say(has.Words);
                Say("The sign-in is kept for DeepCarve Files on this PC. CorelDRAW asks for it once more, in the DeepCarve Orders docker.");
                Say("Close CorelDRAW and DeepCarve Files, then press Install. Windows will ask for administrator rights.");
                _install.Text = "Install";
            }
            catch (Exception ex)
            {
                Step(Math.Max(0, _stepNow), "stopped");
                Say("Setup stopped. " + ex.Message);
                _install.Text = "Try again";
            }
            finally
            {
                _busy = false;
                _install.Enabled = true;
            }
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
            // never closed by setup: the person closes them and presses Try again
            if (Installer.CorelRunning())
            {
                Say("CorelDRAW is running. Save your work and close it, then press Try again. Setup never closes it for you.");
                _install.Text = "Try again";
                return;
            }
            if (Installer.FilesRunning())
            {
                Say("DeepCarve Files is running. Close it, then press Try again. Setup never closes it for you.");
                _install.Text = "Try again";
                return;
            }
            // the small setup: a newer DeepCarve, or another build with the same number, is on this PC. Said, and asked
            // once more, before the published one goes over it (2026-12-10).
            if (_web)
            {
                var has = DeepCarve.Shared.InstalledBuild.Look(corel, Installer.Payload, _version);
                if (has.AskFirst && !string.Equals(_askedFor, corel, StringComparison.OrdinalIgnoreCase))
                {
                    _askedFor = corel;
                    Say(has.Words);
                    _install.Text = "Install anyway";
                    return;
                }
            }
            if (_web) Step(4, "now");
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
                if (_web) Step(failed ? 4 : 5, failed ? "stopped" : "");
                _install.Text = failed ? "Try again" : "Install";
                Say(failed ? "Setup finished with a problem (see above). Close what may be using DeepCarve's files, then press Try again."
                           : (_web && _version != null ? "DeepCarve " + _version + " is installed. " : "Setup finished. ") + "Start CorelDRAW: the docker is under Window > Dockers > DeepCarve Orders" +
                             (withWorkspace ? ", and the layout, with the DeepCarve menu after Help, under Window > Workspace > DeepCarve." : ".") +
                             (withShortcut ? " DeepCarve Files starts from its desktop shortcut and does not need CorelDRAW to be open." : "") +
                             (withFonts && fontsReady ? " The MLC fonts are ready in CorelDRAW's font list." : "") +
                             (setupApplied ? " " + SetupAppliedWords() : ""));
                if (failed && fontsReady) Say("The MLC fonts are installed and ready in CorelDRAW's font list.");
                // a release without the MLC fonts (2026-12-10): said, with the way to get them; fonts on this PC are kept
                if (_fontCount == 0) Say(NoMlcFontsWords);
                if (failed && setupApplied) Say(SetupAppliedWords());
                // a CorelDRAW or DeepCarve Files that is open (started meanwhile, or by another Windows user of this PC)
                // still runs the version from before: said, never closed
                if (!failed) Say(Installer.CorelRunning() || Installer.FilesRunning()
                    ? "CorelDRAW or DeepCarve Files is open now: close it and start it again to use this version."
                    : "If CorelDRAW or DeepCarve Files is open on this PC, close it and start it again to use this version.");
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
