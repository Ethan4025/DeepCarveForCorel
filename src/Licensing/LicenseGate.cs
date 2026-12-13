using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace DeepCarve.Licensing
{
    /// <summary>What the add-on hands the gate at start (src\DeepCarveForCorel\Trial\TrialHooks.cs).</summary>
    public sealed class GateHost
    {
        /// <summary>&lt;CorelDRAW&gt;\Programs64\Addons\DeepCarve.</summary>
        public string AddonFolder { get; set; }
        public string AppVersion { get; set; }
        public string CorelVersion { get; set; }
        /// <summary>Where the shop settings are (%LOCALAPPDATA%\DeepCarveForCorel): copied into the config's backup.</summary>
        public string SettingsFolder { get; set; }
        public Action<string> Log { get; set; }
        /// <summary>Runs on CorelDRAW's window thread (prompts are shown there).</summary>
        public Action<Action> OnUi { get; set; }
    }

    /// <summary>
    /// The trial gate (the Trial edition only; docs\trial-key.md, docs\Trial-Merge.md). The one place that says whether
    /// the DeepCarve tools may run: the 30-day trial key OR a deepcarve.online sign-in; after the 30 days only the sign-in.
    /// When neither is there for good, the working files are removed once CorelDRAW is closed, leaving the prompt.
    ///
    /// Switched on in code (<see cref="Enforced"/>) and live only with the trial public key built in (<see cref="IsOn"/>):
    /// a build without the key locks nothing, removes nothing and calls nothing (as Subscription.cs does). The key comes
    /// from the website: `npm run key:public` in the deepcarve-design folder prints the modulus and exponent.
    /// </summary>
    public static class LicenseGate
    {
        // ---- THE SWITCH (code only; never a setting). The public key itself is in TrialPublicKey.cs (one place, shared
        // with the registration setup). -----------------------------------------------------------------------------
        public const bool Enforced = true;

        public static bool HasKey => TrialPublicKey.HasKey;
        public static bool IsOn => Enforced && HasKey;

        /// <summary>Documents\DeepCarve\License: the kept answers, the config file and the settings copy. In Documents (not
        /// AppData) because CorelDRAW runs as a packaged app and the helper that removes and restores runs outside it.</summary>
        public static string Folder => _testFolder ?? TrialStore.DefaultFolder;

        /// <summary>
        /// The kept trial key and this machine's id, for the company shop-settings sync (CompanySyncService -> the
        /// download.deepcarve.design company endpoints, which find the organization from the key). False when the gate is
        /// off or no key is kept yet, so the sync simply does nothing. Never logs or returns the key anywhere else.
        /// </summary>
        public static bool TrialIdentity(out string key, out string machineId)
        {
            key = null; machineId = null;
            if (!IsOn) return false;
            try { var e = Engine; key = e.Trial.KeptKey(); machineId = e.MachineId; }
            catch { return false; }
            return !string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(machineId);
        }

        /// <summary>Raised when the decision may have changed (a key activated, a check-in, a sign-in).</summary>
        public static event EventHandler Changed;

        private static LicenseEngine _engine;
        private static GateHost _host;
        private static Timer _timer;
        private static int _started, _removalStarted, _promptShown;
        private static GateDecision _last;
        private static long _lastTicks;

        internal static LicenseEngine Engine
        {
            get
            {
                if (_engine != null) return _engine;
                var e = new LicenseEngine(Folder, null, TrialPublicKey.Modulus, TrialPublicKey.Exponent, MachineId.Current(), new TrialClient(TrialClient.MakeHttp()))
                { MachineName = SafeMachineName() };
                Interlocked.CompareExchange(ref _engine, e, null);
                return _engine;
            }
        }

        /// <summary>
        /// May the tools run now? Always true while the gate is off. A short cache (a few seconds): every tool run asks.
        /// <paramref name="words"/>: the plain message when not.
        /// </summary>
        public static bool Allowed(out string words)
        {
            words = null;
            if (!IsOn) return true;
            var d = Current();
            words = d.Words;
            return d.Open;
        }

        /// <summary>The decision now (cached for a few seconds).</summary>
        public static GateDecision Current()
        {
            if (!IsOn) return new GateDecision { State = GateState.Off };
            var now = DateTime.UtcNow.Ticks;
            var last = _last;
            if (last != null && now - Interlocked.Read(ref _lastTicks) < TimeSpan.FromSeconds(3).Ticks) return last;
            GateDecision d;
            try { d = Engine.Decide(); }
            catch (Exception ex) { d = new GateDecision { State = GateState.NeedsKey, Words = LicenseWords.NeedsKey, Why = "the check failed: " + ex.GetType().Name }; }
            bool changed = last != null && (last.State != d.State);
            _last = d;
            Interlocked.Exchange(ref _lastTicks, now);
            if (changed) { Log("license: " + d.State + (d.Why == null ? "" : " (" + d.Why + ")")); Raise(); }
            return d;
        }

        /// <summary>
        /// At CorelDRAW start (once per run): writes the config file, checks the key in (every start: the website logs
        /// when the tool is opened), then every 6 hours; asks for the key on the first run; and, when the trial is over
        /// for good, has the working files removed once CorelDRAW is closed.
        /// </summary>
        public static void Start(GateHost host)
        {
            if (!IsOn || host == null || Interlocked.Exchange(ref _started, 1) == 1) return;
            _host = host;
            var e = Engine;
            e.AppVersion = host.AppVersion;
            e.CorelVersion = host.CorelVersion;
            Task.Run(async () =>
            {
                try { e.SaveConfig(host.AddonFolder, host.AppVersion, host.SettingsFolder); }
                catch (Exception ex) { Log("license: the config file was not written: " + ex.GetType().Name); }
                try { await e.CheckInAsync(force: true, CancellationToken.None).ConfigureAwait(false); }
                catch (Exception ex) { Log("license: check-in failed: " + ex.GetType().Name); }
                Fresh();
                AfterDecision(first: true);
            });
            _timer = new Timer(async _ =>
            {
                try { if (await e.CheckInAsync(force: false, CancellationToken.None).ConfigureAwait(false) != null) { Fresh(); AfterDecision(false); } }
                catch (Exception ex) { Log("license: check-in failed: " + ex.GetType().Name); }
            }, null, TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30));
        }

        /// <summary>The add-on's deepcarve.online sign-in changed (DeepCarveSession.Changed).</summary>
        public static void SessionChanged(bool signedIn)
        {
            if (!IsOn) return;
            try { if (signedIn) Engine.SignedIn(); else Engine.SignedOut(); }
            catch (Exception ex) { Log("license: sign-in not noted: " + ex.GetType().Name); }
            Fresh();
            Current();
        }

        /// <summary>Types a key in: null when the trial is on, else the plain words.</summary>
        public static async Task<string> ActivateAsync(string typed)
        {
            var words = await Engine.ActivateAsync(typed, CancellationToken.None).ConfigureAwait(false);
            Fresh();
            Current();
            Raise();
            return words;
        }

        /// <summary>
        /// The prompt for a locked tool run: the key prompt (or the sign-in prompt when the trial is over). True when the
        /// gate is on and locked (the caller stops the tool).
        /// </summary>
        public static bool PromptIfLocked()
        {
            if (!IsOn) return false;
            var d = Current();
            if (d.Open) return false;
            Show(d);
            return true;
        }

        // after the first check of a run: the key prompt on the first run, the removal when the trial is over
        private static void AfterDecision(bool first)
        {
            var d = Current();
            if (d.RemoveFiles) StartRemoval();
            if (first && !d.Open && Interlocked.Exchange(ref _promptShown, 1) == 0) Show(d);
        }

        private static void Show(GateDecision d)
        {
            var ui = _host?.OnUi;
            Action show = () =>
            {
                try { KeyPrompt.ShowFor(d); }
                catch (Exception ex) { Log("license: prompt not shown: " + ex.Message); }
            };
            if (ui != null) ui(show); else show();
        }

        /// <summary>
        /// Has DeepCarveLicenseHelper.exe remove the working files once this CorelDRAW is closed (once per run). The
        /// helper runs from a copy in the temp folder, so nothing it needs is in the folder it changes.
        /// </summary>
        internal static void StartRemoval()
        {
            var folder = _host?.AddonFolder;
            if (string.IsNullOrEmpty(folder) || AddonFiles.IsLocked(folder)) return;
            if (Interlocked.Exchange(ref _removalStarted, 1) == 1) return;
            try
            {
                Helper.Start(folder, "--remove", "\"" + folder + "\"");
                Log("license: the trial is over; DeepCarve's working files are removed once CorelDRAW is closed");
            }
            catch (Exception ex) { Log("license: the removal was not started: " + ex.Message); Interlocked.Exchange(ref _removalStarted, 0); }
        }

        /// <summary>The add-on folder this code runs from (the folder of DeepCarveLicense.dll).</summary>
        public static string OwnFolder => Path.GetDirectoryName(typeof(LicenseGate).Assembly.Location);

        internal static void SignedInByRestore() { try { Engine.SignedIn(); } catch { } Fresh(); Raise(); }

        private static void Fresh() { _last = null; Interlocked.Exchange(ref _lastTicks, 0); }

        // ---- self-tests only (LicenseSelfTest.ThroughPolicy): the static gate on a throw-away key, a temp folder and a
        // made-up website, so the add-on's policy is tested as it runs. Never called by the add-on itself.
        private static string _testFolder;

        internal static void UseForTest(LicenseEngine engine, string modulus, string exponent)
        {
            _testFolder = engine?.Folder;
            _engine = engine;
            TrialPublicKey.UseForTest(modulus, exponent);
            Fresh();
        }

        internal static void EndTest()
        {
            _engine = null;
            _testFolder = null;
            TrialPublicKey.UseForTest(null, null);
            Fresh();
        }

        internal static void RefreshForTest() => Fresh();

        internal static void Log(string line)
        {
            try { _host?.Log?.Invoke(line); } catch { }
            try
            {
                Directory.CreateDirectory(Folder);
                File.AppendAllText(Path.Combine(Folder, "license.log"), SignedAnswer.Stamp(DateTime.UtcNow) + " " + line + Environment.NewLine);
            }
            catch { /* only a note */ }
        }

        private static void Raise() { try { Changed?.Invoke(null, EventArgs.Empty); } catch { } }

        private static string SafeMachineName() { try { return Environment.MachineName; } catch { return null; } }

        /// <summary>Starting the helper (DeepCarveLicenseHelper.exe) from a temp copy, waiting for this CorelDRAW.</summary>
        internal static class Helper
        {
            public const string Exe = "DeepCarveLicenseHelper.exe";
            private static readonly string[] Parts = { Exe, Exe + ".config", "DeepCarveLicense.dll", "Newtonsoft.Json.dll" };

            public static void Start(string addonFolder, string verb, string args)
            {
                var from = OwnFolder;
                if (!File.Exists(Path.Combine(from, Exe))) from = addonFolder;
                var dir = Path.Combine(Path.GetTempPath(), "DeepCarveLicense-" + Guid.NewGuid().ToString("N").Substring(0, 12));
                Directory.CreateDirectory(dir);
                foreach (var p in Parts)
                {
                    var src = Path.Combine(from, p);
                    if (File.Exists(src)) File.Copy(src, Path.Combine(dir, p), true);
                }
                if (!File.Exists(Path.Combine(dir, Exe))) throw new FileNotFoundException(Exe + " was not found in " + from + ".");
                var psi = new ProcessStartInfo(Path.Combine(dir, Exe),
                    "--waitpid " + Process.GetCurrentProcess().Id + " --license \"" + Folder + "\" " + verb + " " + args)
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir };
                Process.Start(psi)?.Dispose();
            }
        }
    }
}
