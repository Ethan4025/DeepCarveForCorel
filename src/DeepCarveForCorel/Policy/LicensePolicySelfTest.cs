using System;
using System.Collections.Generic;
using DeepCarve.Corel.Policy;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The license policy of this build (run by tools\check-build.ps1 in both editions; docs\Trial-Merge.md).
    /// Full: the Full policy, deciding nothing, so the tools open without a sign-in exactly as before, and no trial code
    ///       or deepcarve.design address is in this DLL at all.
    /// Trial: the Trial policy, deciding through the trial gate on a throw-away key (LicenseSelfTest.ThroughPolicy): active
    ///       -> open, expired / revoked -> locked, a confirmed sign-in -> open. Never calls a real website.
    /// </summary>
    internal static class LicensePolicySelfTest
    {
        public static string[] SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var policy = LicensePolicy.Current;
            var asm = typeof(LicensePolicy).Assembly;
#if DEEPCARVE_TRIAL
            Check(policy is TrialPolicy && policy.Name == "Trial", "a Trial build does not use the Trial policy");
            fails.AddRange(DeepCarve.Licensing.LicenseSelfTest.ThroughPolicy(() =>
            {
                var decided = policy.Decides(out var open, out _);
                return new[] { decided, open };
            }));
#else
            Check(policy is FullPolicy && policy.Name == "Full", "a Full build does not use the Full policy");
            Check(!policy.Decides(out var open, out var words) && open && words == null, "the Full policy decides");
            Check(!policy.Prompt(), "the Full policy shows a prompt");
            Check(asm.GetType("DeepCarve.Corel.Policy.TrialPolicy") == null, "a Full build carries the Trial policy");
            foreach (var t in SafeTypes(asm))
                if (t.Namespace == "DeepCarve.Licensing") { Check(false, "a Full build carries trial code: " + t.FullName); break; }
            Check(SubscriptionLock.Open(out _), "the Full edition locks the tools without a sign-in (it never did)");
#endif
            Releases(Check);
            return fails.ToArray();
        }

        // The release names of the two editions (Policy\ReleaseNames.cs): a Full build never takes a trial release, a
        // Trial build takes only trial releases, the restore of a Trial install asks for Full ones.
        private static void Releases(Action<bool, string> check)
        {
            var full = Updates.ReleaseNames.Full;
            var trial = Updates.ReleaseNames.Trial;
#if DEEPCARVE_TRIAL
            check(Updates.ReleaseNames.Current == trial, "a Trial build does not take trial releases");
#else
            check(Updates.ReleaseNames.Current == full, "a Full build does not take Full releases");
#endif
            check(full.IsTag("v0.1.12") && !full.IsTag("trial-v0.1.12") && !full.IsTag("vtrial0.1"), "Full release tags: wrong");
            check(trial.IsTag("trial-v0.1.12") && !trial.IsTag("v0.1.12") && !trial.IsTag("trial-0.1.12"), "trial release tags: wrong");
            check(trial.VersionOf("trial-v0.1.12") == "0.1.12" && full.VersionOf("v0.1.12") == "0.1.12", "release tag versions: wrong");
            string Rel(string tag, string exe, string info) =>
                "{\"tag_name\":\"" + tag + "\",\"prerelease\":true,\"draft\":false,\"assets\":[{\"id\":1,\"name\":\"" + exe + "\",\"size\":3},{\"id\":2,\"name\":\"" + info + "\",\"size\":200}]}";
            var list = "[" + string.Join(",",
                Rel("v0.1.20", full.SetupFile, full.InfoFile),
                Rel("trial-v0.1.30", trial.SetupFile, trial.InfoFile),
                Rel("trial-v0.1.31", full.SetupFile, full.InfoFile),     // a trial tag with Full files: neither takes it
                Rel("v0.1.40", trial.SetupFile, trial.InfoFile)) + "]";   // a Full tag with trial files: neither takes it
            check(Updates.GitHubReleaseSource.PickNewest(list, "beta", full) == "v0.1.20", "a Full build takes a trial release: " + Updates.GitHubReleaseSource.PickNewest(list, "beta", full));
            check(Updates.GitHubReleaseSource.PickNewest(list, "beta", trial) == "trial-v0.1.30", "a Trial build takes a Full release: " + Updates.GitHubReleaseSource.PickNewest(list, "beta", trial));
            check(Updates.GitHubReleaseSource.PickNewest(list, "beta") == Updates.GitHubReleaseSource.PickNewest(list, "beta", Updates.ReleaseNames.Current), "the update check does not take this build's own releases");
            string Info(string file) => "{\"version\":\"0.1.30\",\"channel\":\"beta\",\"file\":\"" + file + "\",\"sha256\":\"" + new string('a', 64) + "\",\"size\":3}";
            check(Updates.ReleaseInfo.Parse(Info(trial.SetupFile), trial, out _) != null && Updates.ReleaseInfo.Parse(Info(trial.SetupFile), full, out _) == null,
                "release-trial.json: a Full build reads it, or a Trial build does not");
            check(Updates.ReleaseInfo.Parse(Info(full.SetupFile), full, out _) != null && Updates.ReleaseInfo.Parse(Info(full.SetupFile), trial, out _) == null,
                "release.json: a Trial build reads it, or a Full build does not");
        }

        private static IEnumerable<Type> SafeTypes(System.Reflection.Assembly asm)
        {
            try { return asm.GetTypes(); }
            catch (System.Reflection.ReflectionTypeLoadException ex) { return Array.FindAll(ex.Types, t => t != null); }
        }
    }
}
