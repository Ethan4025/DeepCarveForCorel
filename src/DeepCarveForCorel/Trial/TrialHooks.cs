using System;
using System.Diagnostics;
using System.IO;
using DeepCarve.Licensing;

namespace DeepCarve.Corel.Trial
{
    /// <summary>
    /// Branch convention-trial only (docs\Trial-Merge.md): the one file of DeepCarve.dll that talks to the trial gate
    /// (DeepCarveLicense.dll, src\Licensing). The feature code calls only these three methods, each from one marked line
    /// (AddonRuntime.EnsureStarted, SubscriptionLock.Open, SubscriptionLock.Check). While the gate is off (no trial
    /// public key built in) every one of them does nothing and the add-on behaves as on main.
    /// </summary>
    internal static class TrialHooks
    {
        private static bool _started;

        /// <summary>At the add-on's start inside CorelDRAW: config file, check-in, first-run key prompt, removal.</summary>
        public static void Start()
        {
            if (!LicenseGate.IsOn || _started) return;
            _started = true;
            try
            {
                var ui = System.Windows.Application.Current?.Dispatcher;
                LicenseGate.Start(new GateHost
                {
                    AddonFolder = Path.GetDirectoryName(typeof(TrialHooks).Assembly.Location),
                    AppVersion = Updates.UpdateVersion.Current(),
                    CorelVersion = CorelVersion(),
                    SettingsFolder = DeepCarve.Shared.Subscription.Folder,
                    Log = Log.Write,
                    OnUi = a => { if (ui != null) ui.BeginInvoke(a); else a(); },
                });
                var session = AddonRuntime.Session;
                if (session != null)
                {
                    session.Changed += (s, e) => LicenseGate.SessionChanged(session.IsSignedIn);
                    if (session.IsSignedIn) LicenseGate.SessionChanged(true);
                }
            }
            catch (Exception ex) { Log.Write("license: the trial gate did not start: " + ex.GetType().Name + ": " + ex.Message); }
        }

        /// <summary>
        /// True when the gate decides (it is on): <paramref name="open"/> says whether the tools may run and
        /// <paramref name="words"/> what to show when not. False: the gate is off, the add-on's own check decides.
        /// </summary>
        public static bool Decides(out bool open, out string words)
        {
            open = true; words = null;
            if (!LicenseGate.IsOn) return false;
            open = LicenseGate.Allowed(out words);
            return true;
        }

        /// <summary>For a locked tool run: shows the key / sign-in prompt. True when it did (the caller stops).</summary>
        public static bool Prompt()
        {
            try { return LicenseGate.PromptIfLocked(); }
            catch (Exception ex) { Log.Write("license: prompt failed: " + ex.Message); return false; }
        }

        private static string CorelVersion()
        {
            try { return Process.GetCurrentProcess().MainModule?.FileVersionInfo.FileVersion; } catch { return null; }
        }
    }
}
