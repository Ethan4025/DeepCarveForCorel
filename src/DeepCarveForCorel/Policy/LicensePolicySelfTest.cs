using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Updates;
using DeepCarve.Corel.Policy;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The license policy of this build (run by tools\check-build.ps1 in both editions; docs\Trial-Merge.md).
    /// Full: the Full policy, deciding nothing, so the tools open without a sign-in exactly as before, and no trial code
    ///       is in this DLL at all. Its install identity (design library, company sync) is the deepcarve.online sign-in.
    /// Both: the company sync's identity is the policy's (owner, 2026-12-15), and the sync is compiled in.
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
            // the company identity through the gate on the same throw-away keys: none without the trial public key, the
            // kept trial key (never an online key) once one is activated
            int asked = 0; bool noKeyNone = false, keyed = false, onlineSent = false;
            fails.AddRange(DeepCarve.Licensing.LicenseSelfTest.ThroughPolicy(() =>
            {
                var decided = policy.Decides(out var open, out _);
                var has = policy.CompanyIdentity(out var ck, out var cm);
                if (asked++ == 0) noKeyNone = !has && ck == null;
                if (has && !string.IsNullOrEmpty(ck) && !string.IsNullOrEmpty(cm)) keyed = true;
                if (OnlineKey.Is(ck)) onlineSent = true;
                return new[] { decided, open };
            }));
            Check(noKeyNone, "the Trial policy gives a company identity without the trial public key");
            Check(keyed, "the Trial policy gives no company identity for an activated trial key");
            Check(!onlineSent, "the Trial policy sends the sign-in instead of the trial key to the company sync");
            NoKey(asm, Check);
#else
            Check(policy is FullPolicy && policy.Name == "Full", "a Full build does not use the Full policy");
            Check(!policy.Decides(out var open, out var words) && open && words == null, "the Full policy decides");
            Check(!policy.Prompt(), "the Full policy shows a prompt");
            Check(asm.GetType("DeepCarve.Corel.Policy.TrialPolicy") == null, "a Full build carries the Trial policy");
            foreach (var t in SafeTypes(asm))
                if (t.Namespace == "DeepCarve.Licensing") { Check(false, "a Full build carries trial code: " + t.FullName); break; }
            Check(SubscriptionLock.Open(out _), "the Full edition locks the tools without a sign-in (it never did)");
            // the company sync identity is the deepcarve.online sign-in, exactly as the design library (owner, 2026-12-15)
            var hasCompany = policy.CompanyIdentity(out var companyKey, out var companyPc);
            var hasLibrary = policy.LibraryIdentity(out var libraryKey, out var libraryPc);
            Check(hasCompany == hasLibrary && (!hasCompany || (OnlineKey.Is(companyKey) && OnlineKey.Stable(companyKey) == OnlineKey.Stable(libraryKey) && companyPc == libraryPc)),
                  "the Full policy's company identity is not its deepcarve.online sign-in");
            Check(hasCompany || (companyKey == null && companyPc == null), "the Full policy gives half a company identity when not signed in");
            Check(AddonRuntime.Session != null || !hasCompany, "the Full policy gives a company identity with no sign-in");
            Check(asm.GetType("DeepCarve.Corel.Updates.UpdateKey") != null && asm.GetType("DeepCarve.Corel.Updates.GitHubReleaseSource") != null
                  && asm.GetType("DeepCarve.Corel.Updates.SiteUpdateSource") == null, "a Full build lost its releases-repo update code, or carries the Trial update source");
#endif
            Check(asm.GetType("DeepCarve.Corel.Policy.CompanySyncService") != null && asm.GetType("DeepCarve.Shared.CompanySetupClient") != null,
                  "this build does not carry the company shop-settings sync (both editions do, owner, 2026-12-15)");
            Check(OnlineKey.Make("123", "tok") == "online 123 tok", "the online key is not \"online <organization id> <token>\"");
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
#if !DEEPCARVE_NO_UPDATE_KEY
            check(Updates.GitHubReleaseSource.PickNewest(list, "beta", full) == "v0.1.20", "a Full build takes a trial release: " + Updates.GitHubReleaseSource.PickNewest(list, "beta", full));
            check(Updates.GitHubReleaseSource.PickNewest(list, "beta", trial) == "trial-v0.1.30", "a Trial build takes a Full release: " + Updates.GitHubReleaseSource.PickNewest(list, "beta", trial));
            check(Updates.GitHubReleaseSource.PickNewest(list, "beta") == Updates.GitHubReleaseSource.PickNewest(list, "beta", Updates.ReleaseNames.Current), "the update check does not take this build's own releases");
#endif
            string Info(string file) => "{\"version\":\"0.1.30\",\"channel\":\"beta\",\"file\":\"" + file + "\",\"sha256\":\"" + new string('a', 64) + "\",\"size\":3}";
            check(Updates.ReleaseInfo.Parse(Info(trial.SetupFile), trial, out _) != null && Updates.ReleaseInfo.Parse(Info(trial.SetupFile), full, out _) == null,
                "release-trial.json: a Full build reads it, or a Trial build does not");
            check(Updates.ReleaseInfo.Parse(Info(full.SetupFile), full, out _) != null && Updates.ReleaseInfo.Parse(Info(full.SetupFile), trial, out _) == null,
                "release.json: a Trial build reads it, or a Full build does not");
        }

#if DEEPCARVE_TRIAL
        // The Trial edition carries no GitHub key (owner, 2026-12-12): no key-reading code, no GitHub source, no key
        // resource in DeepCarve.dll or DeepCarveLicense.dll; its updates come from deepcarve.design (Policy\UpdatePolicy.cs).
        private static void NoKey(System.Reflection.Assembly asm, Action<bool, string> check)
        {
            var license = typeof(DeepCarve.Licensing.TrialUpdates).Assembly;
            foreach (var a in new[] { asm, license })
            {
                var name = a.GetName().Name;
                check(a.GetType("DeepCarve.Corel.Updates.UpdateKey") == null, "a Trial " + name + " carries the key reader (UpdateKey)");
                check(a.GetType("DeepCarve.Corel.Updates.GitHubReleaseSource") == null, "a Trial " + name + " carries the GitHub source");
                foreach (var t in SafeTypes(a))
                    if (t.Name == "UpdateKey" || t.Name == "GitHubReleaseSource") { check(false, "a Trial " + name + " carries " + t.FullName); break; }
                check(Array.IndexOf(a.GetManifestResourceNames(), string.Join(".", "DeepCarve", "update", "key")) < 0, "a Trial " + name + " carries the update key resource");
            }
            check(asm.GetType("DeepCarve.Corel.Updates.UpdateService")?.GetMethod("PickSource",
                      System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) == null,
                  "a Trial build can still pick the GitHub source");
            var made = Updates.UpdatePolicy.Make("github");
            check(made == null && !DeepCarve.Licensing.TrialUpdates.HasKey || made is Updates.SiteUpdateSource,
                  "a Trial build's updates do not come from download.deepcarve.design");
            check(Updates.UpdatePolicy.SetUp == DeepCarve.Licensing.TrialUpdates.HasKey, "a Trial build is set up for updates without a trial key");

            // the source on made-up answers (no network): newer -> the link; null -> nothing; expired -> no download
            FoundRelease Find(DeepCarve.Licensing.TrialUpdateAnswer answer, out Exception error)
            {
                error = null;
                var s = new Updates.SiteUpdateSource(c => Task.FromResult(answer), null);
                try { return s.FindNewestAsync("beta", CancellationToken.None).GetAwaiter().GetResult(); }
                catch (Exception ex) { error = ex; return null; }
            }
            var sha = new string('a', 64);
            var f = Find(new DeepCarve.Licensing.TrialUpdateAnswer { Kind = DeepCarve.Licensing.TrialUpdateKind.Newer, Url = "https://objects.githubusercontent.com/DeepCarveSetup-Trial.exe", Sha256 = sha, Size = 10, Version = "0.1.99" }, out var e1);
            check(e1 == null && f != null && f.Version == "0.1.99" && f.Info.Sha256 == sha && f.Info.Size == 10, "a newer Trial build from download.deepcarve.design is not found");
            f = Find(new DeepCarve.Licensing.TrialUpdateAnswer { Kind = DeepCarve.Licensing.TrialUpdateKind.UpToDate }, out var e2);
            check(f == null && e2 == null, "download null from download.deepcarve.design is not \"up to date\"");
            f = Find(new DeepCarve.Licensing.TrialUpdateAnswer { Kind = DeepCarve.Licensing.TrialUpdateKind.Ended, Status = 403, Error = "expired" }, out var e3);
            check(f == null && e3 is UpdateCheckException, "403 expired from download.deepcarve.design gives a download");
            f = Find(new DeepCarve.Licensing.TrialUpdateAnswer { Kind = DeepCarve.Licensing.TrialUpdateKind.Waiting, RetryAfter = 60 }, out var e4);
            check(f == null && e4 is UpdateCheckException, "a wait asked by download.deepcarve.design gives a download");
            f = Find(new DeepCarve.Licensing.TrialUpdateAnswer { Kind = DeepCarve.Licensing.TrialUpdateKind.NoAnswer }, out var e5);
            check(f == null && e5 is System.Net.Http.HttpRequestException, "no answer from download.deepcarve.design is not \"could not reach\"");

            // what Settings says (UpdateService.CheckFailedWords): only no answer / a server error is "could not reach"
            string Said(DeepCarve.Licensing.TrialUpdateAnswer answer) { Find(answer, out var e); return e == null ? null : UpdateService.CheckFailedWords(e); }
            DeepCarve.Licensing.TrialUpdateAnswer A(DeepCarve.Licensing.TrialUpdateKind k, int status = 0, string error = null, int? retry = null)
                => new DeepCarve.Licensing.TrialUpdateAnswer { Kind = k, Status = status, Error = error, RetryAfter = retry };
            check(Said(A(DeepCarve.Licensing.TrialUpdateKind.Ended, 403, "expired")) == Updates.SiteUpdateSource.EndedWords, "403 expired says \"could not reach the update server\"");
            check(Said(A(DeepCarve.Licensing.TrialUpdateKind.Ended, 403, "revoked")) == Updates.SiteUpdateSource.RevokedWords, "403 revoked does not say the key is no longer active");
            check(Said(A(DeepCarve.Licensing.TrialUpdateKind.TooManyComputers, 403, "too_many_computers")) == Updates.SiteUpdateSource.TooManyComputersWords, "403 too_many_computers says \"could not reach\"");
            check(Said(A(DeepCarve.Licensing.TrialUpdateKind.UnknownKey, 404, "unknown_key")) == Updates.SiteUpdateSource.UnknownKeyWords, "404 unknown_key says \"could not reach\"");
            check(Said(A(DeepCarve.Licensing.TrialUpdateKind.BadAnswer, 404)) == Updates.SiteUpdateSource.BadAnswerWords, "a 404 page (no route yet) says \"could not reach\"");
            // owner, 2026-12-12: 403 not_available -> no download, "No update is available for this install." (nothing removed)
            f = Find(A(DeepCarve.Licensing.TrialUpdateKind.NotAvailable, 403, "not_available"), out var e6);
            check(f == null && e6 is UpdateCheckException && UpdateService.CheckFailedWords(e6) == "No update is available for this install.", "403 not_available gives a download or other words");
            check(Said(A(DeepCarve.Licensing.TrialUpdateKind.NotActivated, 403, "not_activated")) == Updates.SiteUpdateSource.NotActivatedWords
                  && Said(A(DeepCarve.Licensing.TrialUpdateKind.BadRequest, 400, "bad_request")) == Updates.SiteUpdateSource.BadRequestWords, "not_activated / bad_request lost their words");
            var held = Said(A(DeepCarve.Licensing.TrialUpdateKind.SlowDown, 429, null, 3600));
            check(held != null && held.StartsWith("The update server asked DeepCarve to wait") && held != UpdateService.NoServerWords, "429 says \"could not reach\": " + held);
            check((Said(A(DeepCarve.Licensing.TrialUpdateKind.Waiting, 0, null, 60)) ?? "").StartsWith("The update server asked DeepCarve to wait"), "a wait still running says \"could not reach\"");
            check(Updates.SiteUpdateSource.HeldWords(90, new DateTime(2026, 12, 12, 14, 0, 0)).EndsWith("after Dec 12, 2:01 PM."), "the wait's end time is wrong: " + Updates.SiteUpdateSource.HeldWords(90, new DateTime(2026, 12, 12, 14, 0, 0)));
            check(Said(A(DeepCarve.Licensing.TrialUpdateKind.NoAnswer)) == UpdateService.NoServerWords && Said(A(DeepCarve.Licensing.TrialUpdateKind.ServerError, 500, "server_error")) == UpdateService.NoServerWords,
                  "no answer / 500 no longer says \"could not reach the update server\"");
            check(UpdateService.CheckFailedWords(new UpdateCheckException("HTTP 404")) == UpdateService.NoServerWords, "a plain check failure lost \"could not reach\"");
        }
#endif

        private static IEnumerable<Type> SafeTypes(System.Reflection.Assembly asm)
        {
            try { return asm.GetTypes(); }
            catch (System.Reflection.ReflectionTypeLoadException ex) { return Array.FindAll(ex.Types, t => t != null); }
        }
    }
}
