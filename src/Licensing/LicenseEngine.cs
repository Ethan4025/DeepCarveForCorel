using System;
using System.Threading;
using System.Threading.Tasks;

namespace DeepCarve.Licensing
{
    public enum GateState
    {
        /// <summary>The gate is switched off in this build (no trial public key): nothing locked, nothing removed.</summary>
        Off,
        /// <summary>The trial runs.</summary>
        Trial,
        /// <summary>A deepcarve.online sign-in (an active subscriber) is confirmed.</summary>
        Subscription,
        /// <summary>No key yet: ask for it (or a sign-in). Nothing removed.</summary>
        NeedsKey,
        /// <summary>On a subscription, not confirmed lately: sign in again. Nothing removed.</summary>
        NeedsSignIn,
        /// <summary>The trial answer ran out without a check-in: connect to the internet. Nothing removed.</summary>
        Offline,
        /// <summary>The PC clock was set back, or was well ahead when the kept answer came in. Nothing removed.</summary>
        ClockBack,
        /// <summary>The trial is over (or the key stopped, or the subscription ended) and nothing else lets the tools run:
        /// the working files are removed once CorelDRAW is closed.</summary>
        Ended,
    }

    public sealed class GateDecision
    {
        public GateState State { get; internal set; }
        public bool Open => State == GateState.Off || State == GateState.Trial || State == GateState.Subscription;
        public bool RemoveFiles => State == GateState.Ended;
        /// <summary>The plain message for the person (null when open).</summary>
        public string Words { get; internal set; }
        /// <summary>A short reason, for the log.</summary>
        public string Why { get; internal set; }
        /// <summary>When the trial ends, while it runs.</summary>
        public DateTime? TrialEnds { get; internal set; }
    }

    /// <summary>
    /// The trial gate's parts and its one decision, with every outside thing given in (folder, clock, public key, PC id,
    /// the website client), so the self-test runs it against a temp folder, its own clock and a made-up website.
    /// </summary>
    internal sealed class LicenseEngine
    {
        public static readonly TimeSpan CheckInEvery = TimeSpan.FromHours(6);

        public string Folder { get; }
        public TrialStore Trial { get; }
        public SubscriptionMark Mark { get; }
        public TrialClient Client { get; }
        public string MachineId { get; }
        private readonly Func<DateTime> _now;

        public string MachineName { get; set; }
        public string AppVersion { get; set; }
        public string CorelVersion { get; set; }

        public LicenseEngine(string folder, Func<DateTime> utcNow, string modulus, string exponent, string machineId, TrialClient client)
        {
            Folder = folder;
            _now = utcNow ?? (() => DateTime.UtcNow);
            MachineId = machineId;
            Trial = new TrialStore(folder, _now, modulus, exponent, machineId);
            Mark = new SubscriptionMark(folder, _now);
            Client = client;
        }

        public DateTime Now => DateTime.SpecifyKind(_now(), DateTimeKind.Utc);

        public RestoreConfig Config() => RestoreConfig.Load(Folder);

        /// <summary>
        /// May the DeepCarve tools be used now? Either the trial key OR a deepcarve.online sign-in; after the 30 days only
        /// the sign-in. Once this PC switched to a subscription (a sign-in, or a restore) the trial no longer counts.
        /// </summary>
        public GateDecision Decide()
        {
            var sub = Mark.Evaluate();
            if (sub == SubscriptionKind.Confirmed) return new GateDecision { State = GateState.Subscription };
            var mode = Config().Mode;
            if (mode == RestoreConfig.ModeSubscription)
            {
                if (sub == SubscriptionKind.Lapsed) return Locked(GateState.Ended, LicenseWords.Ended, "the deepcarve.online sign-in ended");
                return Locked(GateState.NeedsSignIn, LicenseWords.NeedsSignIn, "the deepcarve.online sign-in was not confirmed lately");
            }
            var t = Trial.Evaluate();
            switch (t.Kind)
            {
                case TrialKind.Active: return new GateDecision { State = GateState.Trial, TrialEnds = t.Answer.Ends };
                case TrialKind.Ended: return Locked(GateState.Ended, LicenseWords.Ended, t.Why);
                case TrialKind.Offline: return Locked(GateState.Offline, LicenseWords.Offline, t.Why);
                case TrialKind.ClockBack: return Locked(GateState.ClockBack, LicenseWords.ClockBack, t.Why);
                case TrialKind.ClockAhead: return Locked(GateState.ClockBack, LicenseWords.ClockAhead, t.Why);   // a lock only
                default: return Locked(GateState.NeedsKey, LicenseWords.NeedsKey, t.Why);
            }
        }

        private static GateDecision Locked(GateState s, string words, string why) => new GateDecision { State = s, Words = words, Why = why };

        /// <summary>
        /// The key typed into the prompt: sent to deepcarve.design, and the signed answer kept when good. Returns null when
        /// the trial is on, else the plain words to show.
        /// </summary>
        public async Task<string> ActivateAsync(string typed, CancellationToken cancel)
        {
            var key = TrialKey.Normalize(typed);
            if (key == null) return LicenseWords.NotAKey;
            var r = await Client.ActivateAsync(key, MachineId, MachineName, AppVersion, CorelVersion, cancel).ConfigureAwait(false);
            if (r.Kind == ActivateKind.Ok)
            {
                Trial.KeepKey(key);
                var a = Trial.Accept(r.SignedJson, key, out var why);
                if (a == null) return LicenseWords.BadAnswer + " (" + why + ")";
                SaveKey(key);
                return null;
            }
            if (r.Kind == ActivateKind.Expired || r.Kind == ActivateKind.Revoked)
            {
                Trial.KeepKey(key);
                Trial.NoteServer(r.Kind == ActivateKind.Expired ? "expired" : "revoked");
                SaveKey(key);
            }
            return TrialClient.Words(r.Kind);
        }

        /// <summary>
        /// Checks the kept key in with deepcarve.design (at every CorelDRAW start, and every 6 hours while it is open; never
        /// on a tool run). A new answer is kept; "expired"/"revoked" ends the trial on this PC; anything else keeps the
        /// kept answer until it runs out. <paramref name="force"/>: even when it was checked in less than 6 hours ago.
        /// </summary>
        public async Task<ActivateKind?> CheckInAsync(bool force, CancellationToken cancel)
        {
            if (Config().Mode == RestoreConfig.ModeSubscription) return null;
            var key = Trial.KeptKey();
            if (key == null) return null;
            if (!force && !Trial.NeedsCheckIn(CheckInEvery)) return null;
            // the website said slow_down with a retryAfter: not before then, not even the check-in at CorelDRAW's start
            if (Trial.HeldBack()) return null;
            var r = await Client.ActivateAsync(key, MachineId, MachineName, AppVersion, CorelVersion, cancel).ConfigureAwait(false);
            switch (r.Kind)
            {
                case ActivateKind.Ok:
                    if (Trial.Accept(r.SignedJson, key, out _) == null) Trial.NoteAsked();
                    break;
                case ActivateKind.SlowDown: Trial.NoteAsked(r.RetryAfter.HasValue ? TimeSpan.FromSeconds(r.RetryAfter.Value) : (TimeSpan?)null); break;
                case ActivateKind.Expired: Trial.NoteServer("expired"); break;
                case ActivateKind.Revoked: Trial.NoteServer("revoked"); break;
                default: Trial.NoteAsked(); break;
            }
            return r.Kind;
        }

        /// <summary>deepcarve.online confirmed a sign-in (an active subscriber): the tools open, and from now on this PC
        /// runs on the subscription only.</summary>
        public void SignedIn()
        {
            Mark.Confirm();
            var c = Config();
            if (c.Mode != RestoreConfig.ModeSubscription) { c.Mode = RestoreConfig.ModeSubscription; c.Save(Folder, Now); }
        }

        /// <summary>A sign-in check reached deepcarve.online and it said signed out.</summary>
        public void SignedOut() => Mark.SignedOut();

        /// <summary>Writes the config file with what is installed now (at every start), and copies the shop settings.</summary>
        public void SaveConfig(string addonFolder, string version, string settingsFolder)
        {
            var c = Config();
            if (!string.IsNullOrEmpty(addonFolder) && !AddonFiles.IsLocked(addonFolder)) c.AddonFolder = addonFolder;
            if (!string.IsNullOrEmpty(version)) c.Version = version;
            if (!string.IsNullOrEmpty(settingsFolder)) c.SettingsFolder = settingsFolder;
            c.Key = Trial.KeptKey() ?? c.Key;
            c.BackupSettings(Folder);
            c.Save(Folder, Now);
        }

        private void SaveKey(string key)
        {
            var c = Config();
            c.Key = key;
            c.Save(Folder, Now);
        }
    }
}
