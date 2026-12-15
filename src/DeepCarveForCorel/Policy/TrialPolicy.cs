#if DEEPCARVE_TRIAL
using System;
using System.Diagnostics;
using System.IO;
using DeepCarve.Licensing;

namespace DeepCarve.Corel.Policy
{
    /// <summary>
    /// The Trial edition's policy (docs\Trial-Merge.md): the only file of DeepCarve.dll that talks to the trial gate
    /// (DeepCarveLicense.dll, src\Licensing). Compiled only with DEEPCARVE_TRIAL (src\Directory.Build.props). The trial
    /// public key is built in (2026-12-11), so the gate is on and decides; only a build with that key emptied would
    /// decide nothing and behave as the Full edition.
    /// </summary>
    internal sealed class TrialPolicy : ILicensePolicy
    {
        private bool _started;

        public string Name => "Trial";

        /// <summary>At the add-on's start, inside CorelDRAW only (DeepCarve Files loads the same DLL: no check-in, no
        /// prompt and no removal from there): config file, check-in, first-run key prompt, removal.</summary>
        public void Start()
        {
            if (!LicenseGate.IsOn || _started || !InCorel()) return;
            _started = true;
            try
            {
                var ui = System.Windows.Application.Current?.Dispatcher;
                LicenseGate.Start(new GateHost
                {
                    AddonFolder = Path.GetDirectoryName(typeof(TrialPolicy).Assembly.Location),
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
                // the company shop-settings sync (compare at sign-in, push on save), the same in both editions; its marks
                // were kept in the gate's folder before the Full edition had the sync too, so they are carried over once
                // (owner, 2026-12-15)
                CompanySyncService.Register(LicenseGate.Folder);
            }
            catch (Exception ex) { Log.Write("license: the trial gate did not start: " + ex.GetType().Name + ": " + ex.Message); }
        }

        public bool Decides(out bool open, out string words)
        {
            open = true; words = null;
            if (!LicenseGate.IsOn) return false;
            open = LicenseGate.Allowed(out words);
            return true;
        }

        public bool Prompt()
        {
            try { return LicenseGate.PromptIfLocked(); }
            catch (Exception ex) { Log.Write("license: prompt failed: " + ex.Message); return false; }
        }

        private Action _changed;
        private bool _hooked;
        private readonly object _gate = new object();

        public event Action Changed
        {
            add
            {
                lock (_gate)
                {
                    if (!_hooked) { _hooked = true; LicenseGate.Changed += (s, e) => _changed?.Invoke(); }
                    _changed += value;
                }
            }
            remove { lock (_gate) _changed -= value; }
        }

        // the trial key; while also signed in to deepcarve.online, that sign-in with the trial key on the end, so
        // deepcarve.design moves this user from DeepCarve Demo to their real organization (owner, 2026-12-14)
        public bool LibraryIdentity(out string key, out string machineId)
        {
            if (!TrialUpdates.Identity(out key, out machineId)) return false;
            try { if (Tools.OnlineKey.Current(out var org, out var token)) key = Tools.OnlineKey.WithOwnKey(org, token, key); }
            catch { }
            return true;
        }

        // the company shop-settings sync: the trial key, as before the Full edition had the sync (owner, 2026-12-15)
        public bool CompanyIdentity(out string key, out string machineId)
        {
            try { return LicenseGate.TrialIdentity(out key, out machineId); }
            catch { key = null; machineId = null; return false; }
        }

        private static bool InCorel()
        {
            try { using (var p = Process.GetCurrentProcess()) return string.Equals(p.ProcessName, "CorelDRW", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private static string CorelVersion()
        {
            try { return Process.GetCurrentProcess().MainModule?.FileVersionInfo.FileVersion; } catch { return null; }
        }
    }
}
#endif
