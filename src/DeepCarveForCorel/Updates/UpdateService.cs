using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Updates
{
    /// <summary>What the update note shows (owner, 2026-12-09: "Ask, install on close").</summary>
    internal sealed class UpdateState
    {
        public const string None = "none", Checking = "checking", Ready = "ready", Downloading = "downloading",
                            Waiting = "waiting", Error = "error", Off = "off";

        /// <summary>none, checking, ready, downloading, waiting, error or off.</summary>
        public string State { get; set; } = None;
        public string Version { get; set; }
        public string Notes { get; set; }
        /// <summary>A plain-English line for the note (an error, or why the last try did not work); never the key.</summary>
        public string Message { get; set; }
        public int Percent { get; set; }

        public UpdateState Copy() => (UpdateState)MemberwiseClone();
    }

    /// <summary>
    /// The update check and install (owner, 2026-12-09): "every time Corel opens it checks the repo to see if it needs to
    /// update, and if it does then it will fetch the needed files". Flow: "Ask, install on close".
    ///
    /// 1. <see cref="EnsureStarted"/>: once per CorelDRAW process, 25 s after start-up, in the background (never on
    ///    CorelDRAW's thread, never throws). Skipped when "Check for updates when CorelDRAW opens" is off or this copy has
    ///    no update source (<see cref="UpdatePolicy"/>: the built-in key, or none in a copy built without it).
    /// 2. A newer release: a small DeepCarve prompt shows by itself inside CorelDRAW (Docker\UpdatePrompt.cs, once per
    ///    CorelDRAW session per version, raised by <see cref="ReadyAtStart"/>), the DeepCarve window shows the same note,
    ///    and Settings > Updates has the Update button: "DeepCarve 0.1.x is ready." with Update, Later and What's new.
    ///    Later stores nothing, so the prompt comes back the next time CorelDRAW opens.
    /// 3. Update (<see cref="InstallAsync"/>): downloads DeepCarveSetup.exe into Documents\DeepCarve\Updates (never
    ///    %LOCALAPPDATA%: CorelDRAW is MSIX-virtualized and an installer outside its package would not see the file),
    ///    checks its size and SHA-256 against release.json, then starts it with one Windows admin prompt in its "wait for
    ///    CorelDRAW to close" mode (/waitpid /quiet /log). It installs after CorelDRAW is closed by the user: the add-on
    ///    never closes CorelDRAW and never touches the user's drawings or settings.
    /// </summary>
    internal static class UpdateService
    {
        private static int _started;
        private static readonly CancellationTokenSource Stop = new CancellationTokenSource();
        private static readonly object Gate = new object();
        private static UpdateState _state = new UpdateState();
        private static FoundRelease _found;
        private static IUpdateSource _foundBy;   // the source that found it: Update downloads through the same one
        private static int _checking;        // a check is running
        private static int _installing;      // a download and installer start is running (its own flag, so an Update
                                             // click while a check is finishing is never lost; owner, 2026-12-09)
        private static int _toasted;         // the Orders docker's one note per session

        internal static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(25);
        internal const string NotSetUpWords = "Updates are not set up on this copy.";
        internal const string UpToDateWords = "Up to date.";
        internal const string NoServerWords = "Could not reach the update server.";
        internal const string WrongBuildWords = "The downloaded update is not the DeepCarve this copy takes, so it was deleted and nothing was installed.";
        internal const string MismatchWords = "The downloaded update did not match its check code, so it was deleted and nothing was installed.";
        internal const string RefusedWords = "Windows did not give permission, so the update was not installed. Click Update to try again.";
        internal const string LastFailedWords = "The last update did not install. The previous version is still in place. See Documents\\DeepCarve\\Updates\\update.log.";
        internal const string NotFinishedWords = "The last update did not finish, and DeepCarve may not work until it does. Close CorelDRAW and run DeepCarveSetup.exe from Documents\\DeepCarve\\Updates again (see update.log there).";
        internal const string PostponedWords = "The last update was put off because Windows was shutting down or CorelDRAW was opened again. Nothing was changed. Click Update to try again.";
        internal const string CancelWords = "Cancel requested. The update will not install when you close CorelDRAW.";
        internal const string CancelFailedWords = "The update could not be cancelled, so it will still install when you close CorelDRAW.";
        /// <summary>What Settings says when the check failed: the source's own words when it gave some (the server was
        /// reached and said no, or asked to wait; Policy\UpdatePolicy.cs), else <see cref="NoServerWords"/>.</summary>
        internal static string CheckFailedWords(Exception ex) => (ex as UpdateCheckException)?.Words ?? NoServerWords;
        internal static string ReadyWords(string v) => "DeepCarve " + v + " is ready. Click Update to install it when you close CorelDRAW.";

        /// <summary>Raised (on a background thread) each time the note should change. Listeners post it on their own thread.</summary>
        public static event Action<UpdateState> StateChanged;

        /// <summary>Raised (on a background thread) when the check when CorelDRAW opens finds a newer release: the update
        /// prompt (Docker\UpdatePrompt.cs) asks the user. Not raised by Check now in Settings.</summary>
        public static event Action<UpdateState> ReadyAtStart;

        /// <summary>A copy of the state now.</summary>
        public static UpdateState Current { get { lock (Gate) return _state.Copy(); } }

        /// <summary>Documents\DeepCarve\Updates: the setup files, pending.json, cancel.flag, update.log and Backup.</summary>
        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DeepCarve", "Updates");
        public static string LogFile => Path.Combine(Folder, "update.log");
        private static string PendingFile => Path.Combine(Folder, "pending.json");
        private static string CancelFile => Path.Combine(Folder, "cancel.flag");

        // ------------------------------------------------------------------ start-up

        /// <summary>Once per CorelDRAW process: the check in the background, a little after start-up. Never blocks, never
        /// throws. Does nothing outside CorelDRAW (DeepCarve Files shares this DLL but never updates it).</summary>
        public static void EnsureStarted()
        {
            try
            {
                if (!InCorel()) return;
                DeepCarve.Corel.UpdatePrompt.Attach();   // on CorelDRAW's thread, the first time it is called from there
                if (Interlocked.Exchange(ref _started, 1) != 0) return;
                AppDomain.CurrentDomain.ProcessExit += (s, e) => { try { Stop.Cancel(); } catch { } };
                Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(StartDelay, Stop.Token).ConfigureAwait(false);
                        await StartupAsync().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { Log.Write("Updates: start-up check failed: " + ex.GetType().Name); }
                });
            }
            catch (Exception ex) { Log.Write("Updates: not started: " + ex.GetType().Name); }
        }

        private static bool InCorel()
        {
            try { using (var p = Process.GetCurrentProcess()) return string.Equals(p.ProcessName, "CorelDRW", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private static async Task StartupAsync()
        {
            // the update before this start failed: told once (the old version is still in place)
            string failed = LastLogFailure();
            if (failed != null) Set(new UpdateState { State = UpdateState.Error, Message = FailureWords(failed) });

            // an installer started earlier still waits for CorelDRAW to close (a second CorelDRAW window, for example)
            var pending = ReadPending();
            if (pending != null)
            {
                if (InstallerAlive(pending)) { Set(new UpdateState { State = UpdateState.Waiting, Version = pending.Version }); return; }
                TryDelete(PendingFile);
            }

            var settings = AddonSettings.Current;
            if (!settings.UpdatesCheckOnStart) { Log.Write("Updates: the check when CorelDRAW opens is off"); return; }
            await CheckAsync(true).ConfigureAwait(false);
        }

        // ------------------------------------------------------------------ the source

#if !DEEPCARVE_NO_UPDATE_KEY
        /// <summary>The source for this copy: none without a key; "github" now, "deepcarve" later (owner, 2026-12-09).
        /// Not compiled into a copy built without a key (DEEPCARVE_NO_UPDATE_KEY, src\Directory.Build.props).</summary>
        internal static IUpdateSource PickSource(string key, string sourceSetting)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (string.Equals(sourceSetting, "deepcarve", StringComparison.OrdinalIgnoreCase)) return new DeepCarveSource();
            return new GitHubReleaseSource(key, UpdateVersion.Current());
        }
#endif

        /// <summary>Updates can work in this copy (Policy\UpdatePolicy.cs).</summary>
        public static bool SetUp => UpdatePolicy.SetUp;

        // ------------------------------------------------------------------ checking

        /// <summary>Looks for a newer release. auto: the check when CorelDRAW opens (a failure stays quiet). Returns the
        /// plain-English result, which is also saved for Settings. Never throws.</summary>
        public static async Task<string> CheckAsync(bool auto)
        {
            var settings = AddonSettings.Current;
            IUpdateSource source;
            try { source = UpdatePolicy.Make(settings.UpdatesSource); }
            catch (Exception ex) { Log.Write("Updates: source not made: " + ex.GetType().Name); source = null; }
            if (source == null)
            {
                Log.Write("Updates: off (no key in this copy)");
                Set(new UpdateState { State = UpdateState.Off });
                Remember(NotSetUpWords);
                return NotSetUpWords;
            }
            var now = Current;
            if (now.State == UpdateState.Downloading || now.State == UpdateState.Waiting)
                return settings.UpdatesLastResult ?? ReadyWords(now.Version);
            if (Volatile.Read(ref _installing) != 0) return settings.UpdatesLastResult ?? ReadyWords(now.Version);
            if (Interlocked.Exchange(ref _checking, 1) != 0) return "Already checking.";
            var before = now;
            string result;
            try
            {
                if (before.State != UpdateState.Error) SetFromCheck(new UpdateState { State = UpdateState.Checking });
                var channel = settings.UpdatesChannel ?? "beta";
                Log.Write("Updates: checking " + channel + " from " + source.Name);
                var found = await source.FindNewestAsync(channel, Stop.Token).ConfigureAwait(false);
                var current = UpdateVersion.Current();
                if (found == null || UpdateVersion.Compare(found.Version, current) <= 0)
                {
                    Log.Write("Updates: up to date (" + current + ")");
                    lock (Gate) { _found = null; _foundBy = null; }
                    result = UpToDateWords;
                    SetFromCheck(before.State == UpdateState.Error ? before : new UpdateState());
                }
                else
                {
                    Log.Write("Updates: " + found.Version + " is ready");
                    lock (Gate) { _found = found; _foundBy = source; }
                    result = ReadyWords(found.Version);
                    var ready = new UpdateState
                    {
                        State = UpdateState.Ready, Version = found.Version, Notes = found.Info?.Notes ?? "",
                        // the last update failed: said under the new one
                        Message = before.State == UpdateState.Error ? before.Message : null
                    };
                    SetFromCheck(ready);
                    // the check when CorelDRAW opens: the prompt asks (owner, 2026-12-09: "Ask, install on close")
                    if (auto && Volatile.Read(ref _installing) == 0) Raise(ReadyAtStart, ready.Copy());
                }
            }
            catch (OperationCanceledException) when (Stop.IsCancellationRequested) { return NoServerWords; }
            catch (Exception ex)
            {
                // the HTTP status or the kind of exception only: never a header, never the key
                Log.Write("Updates: check failed: " + (ex is UpdateCheckException ? ex.Message : ex.GetType().Name));
                result = CheckFailedWords(ex);
                SetFromCheck(before.State == UpdateState.Error ? before : new UpdateState());
            }
            finally { Interlocked.Exchange(ref _checking, 0); }
            Remember(result);
            return result;
        }

        private static void Remember(string result)
        {
            try
            {
                lock (Gate)
                {
                    var s = AddonSettings.Current;
                    s.UpdatesLastCheckUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                    s.UpdatesLastResult = result;
                    s.Save();
                }
            }
            catch (Exception ex) { Log.Write("Updates: result not saved: " + ex.GetType().Name); }
        }

        // ------------------------------------------------------------------ the page's buttons

        /// <summary>The DeepCarve window's note: {type:"update", act:"install"|"later"|"notes"|"cancel"}.</summary>
        public static void PageAction(string act)
        {
            switch (act)
            {
                case "install": var _ = InstallAsync(); return;
                case "later": Later(); return;
                case "cancel": Cancel(); return;
                case "notes": return;   // the page opens the notes it already has
            }
        }

        /// <summary>Later: the note goes away until CorelDRAW opens again (nothing is stored).</summary>
        public static void Later()
        {
            var now = Current;
            if (now.State == UpdateState.Ready || now.State == UpdateState.Error) Set(new UpdateState());
        }

        /// <summary>Update: download, check, start the installer that waits for CorelDRAW to close. Never throws.</summary>
        public static async Task InstallAsync()
        {
            FoundRelease found;
            IUpdateSource foundBy;
            lock (Gate) { found = _found; foundBy = _foundBy; }
            if (found == null || found.Info == null) return;
            // a second Update (Settings, the prompt or the DeepCarve window) after the first finished: nothing again
            if (!UpdatePromptRules.MayInstall(Current.State)) return;
            if (Interlocked.Exchange(ref _installing, 1) != 0) return;
            try
            {
                var settings = AddonSettings.Current;
                var source = foundBy ?? UpdatePolicy.Make(settings.UpdatesSource);
                if (source == null) { Set(new UpdateState { State = UpdateState.Off }); return; }
                var ver = found.Version;
                Directory.CreateDirectory(Folder);
                await WaitForCancelledInstaller().ConfigureAwait(false);

                // 1. download, with the SHA-256 worked out as it comes, and 2. size and check code against release.json:
                // src\Shared\VerifiedDownload.cs (shared with setup since 2026-12-10). A file that does not match is
                // deleted there; a good one gets its own name
                var exe = Path.Combine(Folder, "DeepCarveSetup-" + ver + ".exe");
                Set(new UpdateState { State = UpdateState.Downloading, Version = ver, Notes = found.Info.Notes, Percent = 0 });
                var got = await DeepCarve.Shared.VerifiedDownload.RunAsync(source, found, exe,
                    pc => Set(new UpdateState { State = UpdateState.Downloading, Version = ver, Notes = found.Info.Notes, Percent = pc }),
                    Stop.Token).ConfigureAwait(false);
                if (!got.Ok)
                {
                    Log.Write("Updates: sha256 mismatch, file deleted");
                    Set(new UpdateState { State = UpdateState.Error, Version = ver, Message = MismatchWords });
                    return;
                }
                Log.Write("Updates: downloaded " + ver + " (" + got.Bytes + " bytes, sha256 ok)");
                // 2b. the build this copy takes (Policy\UpdatePolicy.cs): anything else is deleted, nothing is installed
                if (!UpdatePolicy.Accepts(exe))
                {
                    TryDelete(exe);
                    Log.Write("Updates: " + ver + " is not the build this copy takes, file deleted");
                    Set(new UpdateState { State = UpdateState.Error, Version = ver, Message = WrongBuildWords });
                    return;
                }

                // 3. older setups and an old cancel go
                foreach (var old in Directory.GetFiles(Folder, "DeepCarveSetup-*.exe"))
                    if (!string.Equals(old, exe, StringComparison.OrdinalIgnoreCase)) TryDelete(old);
                TryDelete(CancelFile);

                // 4. the installer, elevated by Windows itself (one prompt), outside CorelDRAW's package so it outlives it
                int corelPid;
                using (var me = Process.GetCurrentProcess()) corelPid = me.Id;
                int installerPid = 0;
                try
                {
                    installerPid = StartElevated(exe, DeepCarve.Shared.UpdateArgs.Build(corelPid, LogFile), Folder);
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
                {
                    Log.Write("Updates: admin permission refused");
                    Set(new UpdateState { State = UpdateState.Ready, Version = ver, Notes = found.Info.Notes, Message = RefusedWords });
                    return;
                }

                // 5. pending.json: the installer waits; the next CorelDRAW start knows it
                var pending = new JObject
                {
                    ["version"] = ver, ["pid"] = corelPid, ["installerPid"] = installerPid,
                    ["startedUtc"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
                };
                File.WriteAllText(PendingFile, pending.ToString(Formatting.Indented), new UTF8Encoding(false));
                Log.Write("Updates: installer started, waiting for CorelDRAW (pid " + corelPid + ")");
                Set(new UpdateState { State = UpdateState.Waiting, Version = ver, Notes = found.Info.Notes });
            }
            catch (OperationCanceledException) when (Stop.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Log.Write("Updates: download failed: " + (ex is UpdateCheckException ? ex.Message : ex.GetType().Name));
                Set(new UpdateState { State = UpdateState.Ready, Version = found.Version, Notes = found.Info.Notes,
                                      Message = "The update could not be downloaded. Nothing was installed. Click Update to try again." });
            }
            finally { Interlocked.Exchange(ref _installing, 0); }
        }

        /// <summary>Cancel update: the waiting installer sees cancel.flag and stops without installing.</summary>
        /// <remarks>
        /// The waiting installer cannot get past its last look for cancel.flag while any CorelDRAW runs, and this
        /// CorelDRAW is running while Cancel is clicked, so a written flag always stops it. Only a flag that could not be
        /// written lets the update go ahead, and then the note says so (owner, 2026-12-09: plain, honest words).
        /// </remarks>
        public static void Cancel()
        {
            bool written;
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(CancelFile, DateTime.UtcNow.ToString("s"));
                Log.Write("Updates: update cancelled");
                written = true;
            }
            catch (Exception ex) { Log.Write("Updates: cancel not written: " + ex.GetType().Name); written = false; }
            var now = Current;
            if (!written)
            {
                Set(new UpdateState { State = UpdateState.Waiting, Version = now.Version, Notes = now.Notes, Message = CancelFailedWords });
                return;
            }
            FoundRelease found;
            lock (Gate) found = _found;
            Set(found != null && found.Info != null
                ? new UpdateState { State = UpdateState.Ready, Version = found.Version, Notes = found.Info.Notes, Message = CancelWords }
                : new UpdateState { State = UpdateState.Error, Message = CancelWords });
        }

        /// <summary>After a Cancel, the old installer stops within 5 s; a new one must not start before (two at once).</summary>
        private static async Task WaitForCancelledInstaller()
        {
            var pending = ReadPending();
            if (pending == null) return;
            for (int i = 0; i < 24 && InstallerAlive(pending); i++) await Task.Delay(500, Stop.Token).ConfigureAwait(false);
            TryDelete(PendingFile);
        }

        // ------------------------------------------------------------------ Settings

        /// <summary>updates.status (Settings > Updates): { setUp, version, channel, checkOnStart, lastCheck, lastResult,
        /// state, available, notes, message, percent }.</summary>
        public static object Status()
        {
            var s = AddonSettings.Current;
            var now = Current;
            bool setUp = SetUp;
            string available = now.State == UpdateState.Ready || now.State == UpdateState.Downloading || now.State == UpdateState.Waiting ? now.Version : null;
            bool told = available != null || now.State == UpdateState.Error;
            return new
            {
                notes = available != null ? now.Notes ?? "" : "",
                message = told ? now.Message ?? "" : "",
                percent = now.Percent,
                setUp,
                version = UpdateVersion.Current(),
                channel = s.UpdatesChannel ?? "beta",
                checkOnStart = s.UpdatesCheckOnStart,
                lastCheck = s.UpdatesLastCheckUtc,
                lastResult = setUp ? s.UpdatesLastResult : NotSetUpWords,
                state = setUp ? now.State : UpdateState.Off,
                available
            };
        }

        /// <summary>updates.set { checkOnStart }.</summary>
        public static object SetOptions(JObject payload)
        {
            var on = payload?["checkOnStart"];
            if (on != null && on.Type == JTokenType.Boolean)
            {
                lock (Gate)
                {
                    var s = AddonSettings.Current;
                    s.UpdatesCheckOnStart = (bool)on;
                    s.Save();
                }
            }
            return Status();
        }

        /// <summary>The Orders docker's one note per session ("DeepCarve 0.1.x is ready. Update from Settings > Updates or the DeepCarve window.").</summary>
        internal static string ToastOnce(UpdateState s)
        {
            if (s == null || s.State != UpdateState.Ready || string.IsNullOrEmpty(s.Version)) return null;
            if (Interlocked.Exchange(ref _toasted, 1) != 0) return null;
            return "DeepCarve " + s.Version + " is ready. Update from Settings > Updates or the DeepCarve window.";
        }

        // ------------------------------------------------------------------ helpers

        // ------------------------------------------------------------------ the admin prompt

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private struct ShellExecuteInfo
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            public string lpVerb;
            public string lpFile;
            public string lpParameters;
            public string lpDirectory;
            public int nShow;
            public IntPtr hInstApp;
            public IntPtr lpIDList;
            public string lpClass;
            public IntPtr hkeyClass;
            public uint dwHotKey;
            public IntPtr hIconOrMonitor;
            public IntPtr hProcess;
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern bool ShellExecuteEx(ref ShellExecuteInfo info);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern int GetProcessId(IntPtr process);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        /// <summary>
        /// Starts the installer with "runas" (Windows' own admin prompt) owned by CorelDRAW's main window, so the prompt
        /// comes up in front of CorelDRAW and not behind it (owner, 2026-12-09: one admin prompt on Update). Returns the
        /// installer's process id (0 when Windows does not give it). Throws Win32Exception 1223 when the user says No.
        /// </summary>
        private static int StartElevated(string file, string arguments, string folder)
        {
            // owner, 2026-12-12: "the windows prompt shows up behind corel". The download runs in the background, so by the
            // time the installer starts CorelDRAW is often not the active window, and Windows then parks the admin prompt
            // behind it (a flashing taskbar button). So: on CorelDRAW's own window thread, bring CorelDRAW to the front
            // first and ask for the prompt from there, owned by the window that is in front
            var run = RunOnUi;
            if (run == null) return StartElevatedHere(file, arguments, folder);
            int pid = 0;
            Exception failed = null;
            run(() =>
            {
                try { pid = StartElevatedHere(file, arguments, folder); }
                catch (Exception ex) { failed = ex; }
            });
            if (failed != null) throw failed;
            return pid;
        }

        /// <summary>Runs an action on CorelDRAW's UI thread and waits (set by the DeepCarve docker). Null: run in place.</summary>
        internal static Action<Action> RunOnUi;

        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        /// <summary>
        /// The window the admin prompt belongs to, brought to the front: the window in front when it is CorelDRAW's (the
        /// update prompt or a docker), else CorelDRAW's main window, restored and made active. Zero when there is none.
        /// </summary>
        internal static IntPtr FrontOwner()
        {
            int mine;
            using (var me = Process.GetCurrentProcess()) mine = me.Id;
            var fg = GetForegroundWindow();
            if (fg != IntPtr.Zero && GetWindowThreadProcessId(fg, out var fgPid) != 0 && fgPid == (uint)mine) return fg;
            var main = Tools.ToolKit.MainWindow;
            if (main == IntPtr.Zero) { try { using (var me = Process.GetCurrentProcess()) main = me.MainWindowHandle; } catch { } }
            if (main == IntPtr.Zero) return IntPtr.Zero;
            try
            {
                if (IsIconic(main)) ShowWindow(main, 9);   // SW_RESTORE
                // Windows lets a program take the front only right after a key press: a lone Alt tap lifts that lock
                if (!SetForegroundWindow(main))
                {
                    keybd_event(0x12, 0, 0, UIntPtr.Zero);       // Alt down
                    keybd_event(0x12, 0, 0x2, UIntPtr.Zero);     // Alt up
                    SetForegroundWindow(main);
                }
            }
            catch { /* the prompt still comes, maybe behind */ }
            return main;
        }

        private static int StartElevatedHere(string file, string arguments, string folder)
        {
            const uint SEE_MASK_NOCLOSEPROCESS = 0x40, SEE_MASK_FLAG_NO_UI = 0x400;
            IntPtr owner = IntPtr.Zero;
            try { owner = FrontOwner(); } catch { /* no owner: the prompt still comes */ }
            var info = new ShellExecuteInfo
            {
                cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(ShellExecuteInfo)),
                fMask = SEE_MASK_NOCLOSEPROCESS | SEE_MASK_FLAG_NO_UI,
                hwnd = owner,
                lpVerb = "runas",
                lpFile = file,
                lpParameters = arguments,
                lpDirectory = folder,
                nShow = 0   // SW_HIDE: the update mode has no window
            };
            if (!ShellExecuteEx(ref info)) throw new Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
            if (info.hProcess == IntPtr.Zero) return 0;
            try { return GetProcessId(info.hProcess); }
            finally { CloseHandle(info.hProcess); }
        }

        /// <summary>A check's change of the note, dropped while Update is downloading or starting the installer (the
        /// check must not put the note back to "ready" or hide the download).</summary>
        private static void SetFromCheck(UpdateState s)
        {
            if (Volatile.Read(ref _installing) != 0) return;
            Set(s);
        }

        private static void Set(UpdateState s)
        {
            UpdateState copy;
            lock (Gate) { _state = s ?? new UpdateState(); copy = _state.Copy(); }
            Raise(StateChanged, copy);
        }

        /// <summary>Tells each listener (one that throws is logged and skipped).</summary>
        private static void Raise(Action<UpdateState> h, UpdateState copy)
        {
            if (h == null) return;
            foreach (Action<UpdateState> one in h.GetInvocationList())
            {
                try { one(copy); } catch (Exception ex) { Log.Write("Updates: note not passed on: " + ex.GetType().Name); }
            }
        }

        /// <summary>The downloaded file's size and SHA-256 are the ones release.json gives (pure, for the self-test).</summary>
        internal static bool Matches(long size, string sha256, ReleaseInfo info) => DeepCarve.Shared.VerifiedDownload.Matches(size, sha256, info);

        internal static string Sha256Hex(byte[] data) => DeepCarve.Shared.VerifiedDownload.Sha256Hex(data);

        /// <summary>The last line of update.log when it says the update failed, and it was not told yet; else null.</summary>
        private static string LastLogFailure()
        {
            try
            {
                if (!File.Exists(LogFile)) return null;
                var last = File.ReadAllLines(LogFile).Where(l => !string.IsNullOrWhiteSpace(l)).LastOrDefault();
                if (last == null || !IsFailureLine(last)) return null;
                lock (Gate)
                {
                    var s = AddonSettings.Current;
                    if (s.UpdatesLogSeen == last) return null;
                    s.UpdatesLogSeen = last;
                    s.Save();
                }
                Log.Write("Updates: the last update did not install (see update.log)");
                return last;
            }
            catch (Exception ex) { Log.Write("Updates: update.log not read: " + ex.GetType().Name); return null; }
        }

        /// <summary>A line of update.log ("2026-12-09T10:00:00  restored backup after error: ...") that ends a failed update.</summary>
        internal static bool IsFailureLine(string line)
        {
            var text = (line ?? "").Trim();
            int gap = text.IndexOf("  ", StringComparison.Ordinal);
            if (gap > 0) text = text.Substring(gap).Trim();
            return text.StartsWith("restored backup after error", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("error", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("gave up", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("postponed", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>What the note says about a failure line of update.log (pure, for the self-test). When the backup could
        /// not be put back the old version is NOT known to be in place, so the note must not say it is.</summary>
        internal static string FailureWords(string line)
        {
            var text = line ?? "";
            if (text.IndexOf("could not be put back", StringComparison.OrdinalIgnoreCase) >= 0) return NotFinishedWords;
            int gap = text.IndexOf("  ", StringComparison.Ordinal);
            var step = (gap > 0 ? text.Substring(gap) : text).Trim();
            if (step.StartsWith("postponed", StringComparison.OrdinalIgnoreCase)) return PostponedWords;
            return LastFailedWords;
        }

        private sealed class Pending { public string Version; public int Pid; public int InstallerPid; }

        private static Pending ReadPending()
        {
            try
            {
                if (!File.Exists(PendingFile)) return null;
                var o = JObject.Parse(File.ReadAllText(PendingFile));
                return new Pending { Version = (string)o["version"], Pid = (int?)o["pid"] ?? 0, InstallerPid = (int?)o["installerPid"] ?? 0 };
            }
            catch { return null; }
        }

        private static bool InstallerAlive(Pending p)
        {
            if (p == null || p.InstallerPid <= 0) return false;
            try
            {
                using (var proc = Process.GetProcessById(p.InstallerPid))
                {
                    if (!proc.ProcessName.StartsWith("DeepCarveSetup", StringComparison.OrdinalIgnoreCase)) return false;
                    try { return !proc.HasExited; } catch { return true; }   // an elevated process may refuse the question: it is there
                }
            }
            catch { return false; }   // gone
        }

        private static void TryDelete(string path)
        {
            try { if (path != null && File.Exists(path)) File.Delete(path); } catch { /* left for next time */ }
        }
    }
}
