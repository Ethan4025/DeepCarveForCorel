using System;

namespace DeepCarve.Corel.Policy
{
    /// <summary>
    /// The seam the docker and the web bridge use to reach the company shop-settings sync without naming an edition: both
    /// editions wire the handlers to CompanySyncService at the license policy's start inside CorelDRAW (FullPolicy.Start,
    /// TrialPolicy.Start; owner, 2026-12-15: "make sure the full and trial have the same features apart from licensing").
    /// Until then (DeepCarve Files, or a Trial whose gate did not start) the handlers stay null and every call is a no-op.
    /// The sign-in the docker raises OnSignedIn for is the deepcarve.online one in both editions (DockerUI, the
    /// connection's ConnectionChanged). Invokers never throw into their callers.
    /// </summary>
    internal static class CompanyConfigHook
    {
        /// <summary>Signed in: compare this PC's settings to the company copy, and offer to sync. Arg: post-to-page.</summary>
        internal static Action<Action<string>> SignedIn;
        /// <summary>A setting was saved on the page: maybe push this PC's setup up. Arg: the key that changed.</summary>
        internal static Action<string> SettingSaved;
        /// <summary>The page's answer "load the company settings". Arg: post-to-page.</summary>
        internal static Action<Action<string>> Apply;
        /// <summary>The page's answer "keep this computer's settings".</summary>
        internal static Action Decline;

        /// <summary>Runs a piece of work on the docker's UI thread and waits for it, so reading and writing the settings
        /// (owned by that thread) never races the tools. Set by the docker when it loads; a plain run when none is set.</summary>
        internal static Action<Action> RunOnUi;

        internal static void OnUi(Action work)
        {
            if (work == null) return;
            var run = RunOnUi;
            if (run != null) { try { run(work); return; } catch { } }
            work();
        }

        internal static void OnSignedIn(Action<string> postToPage) { try { SignedIn?.Invoke(postToPage); } catch { } }
        internal static void OnSettingSaved(string key) { try { SettingSaved?.Invoke(key); } catch { } }
        internal static void ApplyFromPrompt(Action<string> postToPage) { try { Apply?.Invoke(postToPage); } catch { } }
        internal static void DeclineFromPrompt() { try { Decline?.Invoke(); } catch { } }
    }
}
