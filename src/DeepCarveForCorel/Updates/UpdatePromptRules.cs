using System;
using System.Collections.Generic;

namespace DeepCarve.Corel.Updates
{
    /// <summary>
    /// When the update prompt (Docker\UpdatePrompt.cs) shows (owner, 2026-12-09: "Ask, install on close" on every
    /// CorelDRAW start). Pure, so the self-test (UpdateSelfTest) checks it:
    /// - only for a release found by the check when CorelDRAW opens (Check now in Settings has its own Update button);
    /// - once per CorelDRAW session per version (one instance of this class lives as long as CorelDRAW);
    /// - Later stores nothing: the next CorelDRAW start (a new instance) asks again;
    /// - never while CorelDRAW shows a dialog of its own (its main window is disabled) or is minimized.
    /// </summary>
    internal sealed class UpdatePromptRules
    {
        private readonly HashSet<string> _shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The prompt is wanted for this state: ready, from the start-up check, and not shown for this version yet.</summary>
        public bool Want(string state, string version, bool atStart)
            => atStart && state == UpdateState.Ready && !string.IsNullOrWhiteSpace(version) && !_shown.Contains(Key(version));

        /// <summary>The prompt was shown for this version (in this CorelDRAW session).</summary>
        public void Shown(string version) { if (!string.IsNullOrWhiteSpace(version)) _shown.Add(Key(version)); }

        /// <summary>Later: nothing is stored and nothing else changes (the DeepCarve window's note and Settings still offer
        /// Update). Returns true when the prompt may come back in this session (never: once per session per version).</summary>
        public bool Later(string version) { Shown(version); return false; }

        /// <summary>CorelDRAW is free for the prompt: its main window is known, enabled (no CorelDRAW dialog open) and not minimized.</summary>
        public static bool CorelFree(bool known, bool enabled, bool minimized) => known && enabled && !minimized;

        /// <summary>The prompt still matches the update now (the user may have clicked Update in the DeepCarve window meanwhile).</summary>
        public static bool StillReady(string state, string version, string promptVersion)
            => state == UpdateState.Ready && string.Equals(Key(version), Key(promptVersion), StringComparison.OrdinalIgnoreCase);

        /// <summary>A check is running (Check now in Settings passes through "checking" before "ready" again): the prompt
        /// neither closes nor gives up, it waits for the result.</summary>
        public static bool Passing(string state) => state == UpdateState.Checking;

        /// <summary>Update may start a download only from "ready" (or after an error), never again while one downloads
        /// or an installer already waits for CorelDRAW to close (a second click in another place).</summary>
        public static bool MayInstall(string state) => state == UpdateState.Ready || state == UpdateState.Error;

        private static string Key(string version)
        {
            var v = (version ?? "").Trim();
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) v = v.Substring(1);
            return v;
        }
    }
}
