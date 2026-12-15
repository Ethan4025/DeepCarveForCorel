using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Shared;

namespace DeepCarve.Corel.Policy
{
    /// <summary>
    /// The company shop-settings sync in the add-on (owner, 2026-12-12; both editions since 2026-12-15: "make sure the
    /// full and trial have the same features apart from licensing"). The install's organization keeps one shared
    /// whole-shop .dcsetup on deepcarve.design:
    ///   - on a shop-wide setting save, this PC's whole setup is pushed up and overwrites the company copy (last save wins);
    ///   - at sign-in, the company file's sha256 is compared to what this PC last synced, and when they differ the user is
    ///     asked ("Sync settings?") and, on yes, the company copy is downloaded and applied (a backup is taken first).
    /// The decision, the per-PC marks and the apply are <see cref="CompanySync"/> (shared, tested); the HTTP is
    /// <see cref="CompanySetupClient"/> (src\Shared, both editions). Who the install is belongs to the license policy
    /// (<see cref="ILicensePolicy.CompanyIdentity"/>: the Trial's trial key, the Full edition's deepcarve.online sign-in);
    /// this is only the add-on glue: the identity, the live settings, and posting to the page. Nothing here logs or keeps
    /// the key. The per-PC marks are in the edition-neutral settings folder (%LOCALAPPDATA%\DeepCarveForCorel, the
    /// sign-in's; Subscription.Folder), carried over once from where the Trial kept them (Register).
    /// </summary>
    internal static class CompanySyncService
    {
        private static readonly HttpClient Http = CompanySetupClient.MakeHttp();
        private static readonly CompanySetupClient Client = new CompanySetupClient(Http);
        private static readonly object Lock = new object();
        private static readonly TimeSpan PushWait = TimeSpan.FromSeconds(2);

        private static int _signInBusy;          // 0/1: one sign-in compare at a time
        private static int _pushBusy;            // 0/1: one push at a time (a save during a push re-arms the timer)
        private static string _pendingSha;       // the company version now being offered (null = nothing offered)
        private static Timer _pushTimer;
        private static int _registered;

        private static string Folder => Subscription.Folder;

        /// <summary>Who this install is to the company endpoints (the license policy's answer). Never throws.</summary>
        private static bool Identity(out string key, out string machineId)
        {
            try { return LicensePolicy.Current.CompanyIdentity(out key, out machineId) && !string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(machineId); }
            catch { key = null; machineId = null; return false; }
        }

        /// <summary>Wires the docker/web-bridge seam to this service (once), at the policy's start (FullPolicy.Start,
        /// TrialPolicy.Start). <paramref name="oldMarksFolder"/>: where an earlier build kept this PC's marks (the Trial's
        /// Documents\DeepCarve\License), carried over once so an existing user is not asked again.</summary>
        public static void Register(string oldMarksFolder = null)
        {
            if (Interlocked.Exchange(ref _registered, 1) == 1) return;
            if (!string.IsNullOrEmpty(oldMarksFolder) && CompanySync.AdoptMarks(Folder, oldMarksFolder))
                Log.Write("company sync: this PC's sync marks were carried over to the settings folder");
            CompanyConfigHook.SignedIn = OnSignedIn;
            CompanyConfigHook.SettingSaved = key => { if (Tools.ToolSettings.IsSharedKey(key)) OnShopSettingSaved(); };
            CompanyConfigHook.Apply = ApplyFromPrompt;
            CompanyConfigHook.Decline = DeclineFromPrompt;
        }

        // ---- sign-in: compare, and ask when the company copy differs -------------------------------------------------

        /// <summary>At sign-in: compare this PC to the company copy, and post the "Sync settings?" prompt when they differ.
        /// Runs on a background task; never throws into the caller.</summary>
        public static void OnSignedIn(Action<string> postToPage)
        {
            if (postToPage == null) return;
            if (!Identity(out _, out _)) return;
            if (Interlocked.Exchange(ref _signInBusy, 1) == 1) return;
            Task.Run(async () =>
            {
                try { await CompareAsync(postToPage).ConfigureAwait(false); }
                catch (Exception ex) { Log.Write("company sync: sign-in compare failed: " + ex.Message); }
                finally { Interlocked.Exchange(ref _signInBusy, 0); }
            });
        }

        private static async Task CompareAsync(Action<string> postToPage)
        {
            if (!Identity(out var key, out var machine)) return;
            var info = await Client.InfoAsync(key, machine, CancellationToken.None).ConfigureAwait(false);
            if (info.Kind != CompanyKind.Ok || !info.HasSetup)
            {
                // no company file yet, or the key/company could not be checked right now: leave settings alone
                lock (Lock) _pendingSha = null;
                return;
            }
            var decision = CompanySync.Decide(info.Sha256, Folder);
            if (decision != CompanySync.Decision.AskToSync)
            {
                lock (Lock) _pendingSha = null;
                return;
            }
            lock (Lock) _pendingSha = (info.Sha256 ?? "").Trim().ToLowerInvariant();
            postToPage(WebBridge.CompanySyncPrompt(info.CompanyName, info.SavedBy, info.SavedAt));
            Log.Write("company sync: the company settings differ from this PC; asked to sync");
        }

        // ---- the user's answer to the prompt --------------------------------------------------------------------------

        /// <summary>"Load company settings": download the company copy and apply it (a backup is taken first).</summary>
        public static void ApplyFromPrompt(Action<string> postToPage)
        {
            string sha;
            lock (Lock) sha = _pendingSha;
            if (string.IsNullOrEmpty(sha)) return;
            Task.Run(async () =>
            {
                try
                {
                    if (!Identity(out var key, out var machine)) return;
                    var blob = await Client.GetAsync(key, machine, CancellationToken.None).ConfigureAwait(false);
                    if (blob.Kind != CompanyKind.Ok || blob.Bytes == null)
                    {
                        postToPage?.Invoke(WebBridge.NoteEvent("The company settings could not be loaded just now. Nothing changed."));
                        return;
                    }
                    // verify against the version the user was shown (sha), not the server's own header: a company change
                    // between the compare and this click is refused, not silently applied. The apply reads and writes the
                    // settings, so it runs on the UI thread that owns them (same as the Settings page's Apply).
                    CompanySync.Outcome outcome = null;
                    CompanyConfigHook.OnUi(() => outcome = CompanySync.Apply(blob.Bytes, sha, Folder, s => Tools.ShopSetup.Apply(s, out _)));
                    if (outcome == null) return;
                    lock (Lock) { if (string.Equals(_pendingSha, sha, StringComparison.Ordinal)) _pendingSha = null; }
                    Log.Write("company sync: apply " + (outcome.Applied ? "ok" : "no") + (outcome.Failed ? " (" + outcome.Message + ")" : ""));
                    postToPage?.Invoke(WebBridge.NoteEvent(outcome.Message ?? "Your settings were synced to your company's."));
                }
                catch (Exception ex)
                {
                    Log.Write("company sync: apply failed: " + ex.Message);
                    postToPage?.Invoke(WebBridge.NoteEvent("The company settings could not be applied. Nothing changed."));
                }
            });
        }

        /// <summary>"Not now": remember this version so the same one is not asked again (a later change asks afresh).</summary>
        public static void DeclineFromPrompt()
        {
            string sha;
            lock (Lock) { sha = _pendingSha; _pendingSha = null; }
            if (string.IsNullOrEmpty(sha)) return;
            try { CompanySync.RememberDeclined(Folder, sha); }
            catch (Exception ex) { Log.Write("company sync: decline not saved: " + ex.Message); }
        }

        // ---- save: push this PC's setup up (debounced) ----------------------------------------------------------------

        /// <summary>A shop-wide setting was saved on the page: push this PC's whole setup to the company copy, after a short
        /// pause so a run of edits becomes one push.</summary>
        public static void OnShopSettingSaved()
        {
            if (!Identity(out _, out _)) return;
            lock (Lock)
            {
                if (_pushTimer == null) _pushTimer = new Timer(_ => PushNow(), null, Timeout.Infinite, Timeout.Infinite);
                try { _pushTimer.Change(PushWait, Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { }
            }
        }

        private static void PushNow()
        {
            // one push at a time: a save that lands while a PUT is in flight re-arms the timer instead of racing it, so
            // the company copy and the applied-mark can never end up from two PUTs crossing on the wire.
            if (Interlocked.Exchange(ref _pushBusy, 1) == 1)
            {
                lock (Lock) { try { _pushTimer?.Change(PushWait, Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { } }
                return;
            }
            Task.Run(async () =>
            {
                try
                {
                    if (!Identity(out var key, out var machine)) return;
                    // build this PC's whole setup on the UI thread that owns the settings, so the snapshot is consistent
                    byte[] bytes = null;
                    int count = 0;
                    CompanyConfigHook.OnUi(() =>
                    {
                        try { bytes = Tools.ShopSetup.CurrentBytes(out count); }
                        catch (Exception ex) { Log.Write("company sync: this PC's setup not built: " + ex.Message); }
                    });
                    if (bytes == null || bytes.Length == 0 || bytes.Length > CompanySetupClient.MaxBytes)
                    {
                        Log.Write("company sync: setup not pushed (size " + (bytes?.Length ?? 0) + ")");
                        return;
                    }
                    var info = await Client.PutAsync(key, machine, bytes, ShopSetupFile.DefaultFileName, count, CancellationToken.None).ConfigureAwait(false);
                    if (info.Kind == CompanyKind.Ok && !string.IsNullOrEmpty(info.Sha256))
                    {
                        CompanySync.RememberApplied(Folder, info.Sha256);
                        Log.Write("company sync: pushed this PC's setup to the company (" + count + " values)");
                    }
                    else Log.Write("company sync: push not kept (" + info.Kind + ")");
                }
                catch (Exception ex) { Log.Write("company sync: push failed: " + ex.Message); }
                finally { Interlocked.Exchange(ref _pushBusy, 0); }
            });
        }
    }
}
