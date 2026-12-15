using System;

namespace DeepCarve.Corel.Policy
{
    /// <summary>
    /// "May this install run?" (docs\Trial-Merge.md, "Two editions on main"). The one interface the add-on asks; the
    /// feature code never asks anything else and never names an edition. Two policies, chosen when the add-on is built
    /// (src\Directory.Build.props, DeepCarveEdition):
    ///   FullPolicy   (Full, the default)  decides nothing: the add-on's own subscription check (Shared\Subscription.cs,
    ///                                     through Tools\SubscriptionLock.cs) works exactly as it always did;
    ///   TrialPolicy  (Trial)              the 30-day trial gate (src\Licensing, DeepCarveLicense.dll).
    /// Everything here is called only through Tools\SubscriptionLock.cs and AddonRuntime.EnsureStarted.
    /// </summary>
    internal interface ILicensePolicy
    {
        /// <summary>"Full" or "Trial", for the log and the self-tests.</summary>
        string Name { get; }

        /// <summary>At the add-on's start (every program that loads DeepCarve.dll calls it; a policy that needs
        /// CorelDRAW checks for it itself). Never throws.</summary>
        void Start();

        /// <summary>
        /// True when this policy makes the decision: <paramref name="open"/> says whether the tools may run and
        /// <paramref name="words"/> what to show when not. False: the add-on's own subscription check decides.
        /// </summary>
        bool Decides(out bool open, out string words);

        /// <summary>For a locked tool run: shows this policy's own prompt. True when it did (the caller stops).</summary>
        bool Prompt();

        /// <summary>Raised when this policy's decision may have changed (the pages refresh their "locked" note).</summary>
        event Action Changed;

        /// <summary>The key and PC id this install shows deepcarve.design so it gets its own shop's design library
        /// (Tools\Fills\DesignLibrarySync.cs). False: none (the library then has DeepCarve's stock items only). Never throws.</summary>
        bool LibraryIdentity(out string key, out string machineId);

        /// <summary>The key and PC id this install shows deepcarve.design for the company shop-settings sync
        /// (Policy\CompanySyncService.cs: push on a shop-wide save, compare at sign-in). The sync itself is the same in
        /// both editions (owner, 2026-12-15: "make sure the full and trial have the same features apart from licensing");
        /// only who the install is belongs to the policy. False: none (the sync then does nothing). Never throws.</summary>
        bool CompanyIdentity(out string key, out string machineId);
    }

    /// <summary>The policy of this build (src\Directory.Build.props, DeepCarveEdition).</summary>
    internal static class LicensePolicy
    {
#if DEEPCARVE_TRIAL
        public static readonly ILicensePolicy Current = new TrialPolicy();
#else
        public static readonly ILicensePolicy Current = new FullPolicy();
#endif
    }

    /// <summary>
    /// The Full edition: decides nothing and prompts nothing. The add-on behaves exactly as it did before there were two
    /// editions, plus the features both editions share that need to know who the install is: the design library and the
    /// company shop-settings sync, both through the deepcarve.online sign-in (owner, 2026-12-15).
    /// </summary>
    internal sealed class FullPolicy : ILicensePolicy
    {
        public string Name => "Full";
        // the company shop-settings sync, wired as the Trial wires it at its start, inside CorelDRAW only (owner,
        // 2026-12-15): only hooks the docker and the web bridge call; nothing is asked of a website until someone signs
        // in or saves a shop-wide setting. DeepCarve Files loads the same DLL and does not sync.
        public void Start()
        {
            try { if (InCorel()) CompanySyncService.Register(); }
            catch (Exception ex) { Log.Write("company sync: not started: " + ex.Message); }
        }

        private static bool InCorel()
        {
            try { using (var p = System.Diagnostics.Process.GetCurrentProcess()) return string.Equals(p.ProcessName, "CorelDRW", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }
        public bool Decides(out bool open, out string words) { open = true; words = null; return false; }
        public bool Prompt() => false;
        public event Action Changed { add { } remove { } }
        // the deepcarve.online sign-in (owner, 2026-12-13: "you can use the deepcarve.online api to do it"): key =
        // "online <organization id> <token>"; deepcarve.design checks the token with deepcarve.online and finds the
        // organization linked to that id. Not signed in: none (stock library only).
        public bool LibraryIdentity(out string key, out string machineId) => OnlineIdentity(out key, out machineId);

        // the company sync proves the same sign-in the same way (owner, 2026-12-15): X-DC-Key "online <organization id>
        // <token>", X-DC-Machine this PC's id; deepcarve.design takes the company whose online link is that organization
        public bool CompanyIdentity(out string key, out string machineId) => OnlineIdentity(out key, out machineId);

        private static bool OnlineIdentity(out string key, out string machineId)
        {
            key = null; machineId = null;
            try
            {
                if (!Tools.OnlineKey.Current(out var org, out var token)) return false;
                machineId = Tools.PcId.Value;
                if (machineId == null) return false;
                key = Tools.OnlineKey.Make(org, token);
                return true;
            }
            catch { key = null; machineId = null; return false; }
        }
    }
}
