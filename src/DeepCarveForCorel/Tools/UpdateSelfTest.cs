using System;
using System.Collections.Generic;
using System.Text;
using DeepCarve.Corel.Updates;
using DeepCarve.Shared;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The update checker's self-test (owner, 2026-12-09): version compare, release.json, the SHA-256 check, picking the
    /// newest release, choosing the source, the built-in key and setup's command line. No network, no file read or
    /// written, no key (a made-up one only). Run by tools\check-build.ps1.
    /// </summary>
    internal static class UpdateSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            const string AbcSha = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
            // the release names this build takes (Policy\ReleaseNames.cs), so the same test runs in every build
            var names = ReleaseNames.Current;
            string Tag(string version) => names.TagPrefix + version;
            try
            {
                // version compare
                Check(UpdateVersion.Compare("0.1.10", "0.1.9") > 0, "0.1.10 is newer than 0.1.9");
                Check(UpdateVersion.Compare("0.1.9", "0.1.10") < 0, "0.1.9 is older than 0.1.10");
                Check(UpdateVersion.Compare("v0.1.2", "0.1.2") == 0 && UpdateVersion.Compare("0.1.2", "0.1.2+abc") == 0, "v0.1.2 = 0.1.2 = 0.1.2+abc");
                Check(UpdateVersion.Compare("0.1", "0.1.0") == 0, "0.1 = 0.1.0");
                Check(UpdateVersion.Compare("0.1.2-beta", "0.1.2") == 0, "the part after - is ignored");
                Check(UpdateVersion.IsVersion("v0.1.2") && !UpdateVersion.IsVersion("latest") && !UpdateVersion.IsVersion(""), "what a version is");

                // release.json
                string Json(string sha = AbcSha, string file = null, string size = "3", string version = "\"0.1.3\"")
                    => "{\"version\":" + version + ",\"channel\":\"beta\",\"file\":\"" + (file ?? names.SetupFile) + "\"" + (sha == null ? "" : ",\"sha256\":\"" + sha + "\"") +
                       ",\"size\":" + size + ",\"date\":\"2026-12-09T12:00:00Z\",\"notes\":\"Fixes.\"}";
                var good = ReleaseInfo.Parse(Json(), out var err);
                Check(good != null && err == null && good.Version == "0.1.3" && good.Size == 3 && good.Sha256 == AbcSha && good.Notes == "Fixes." && good.Channel == "beta",
                      "a good release.json is read (" + err + ")");
                Check(ReleaseInfo.Parse(Json(sha: null), out err) == null && err != null, "release.json without sha256 is refused");
                Check(ReleaseInfo.Parse(Json(sha: AbcSha.Substring(1)), out err) == null, "a sha256 of the wrong length is refused");
                Check(ReleaseInfo.Parse(Json(file: "Other.exe"), out err) == null, "release.json for another file is refused");
                Check(ReleaseInfo.Parse(Json(size: "0"), out err) == null, "release.json without a size is refused");
                Check(ReleaseInfo.Parse(Json(version: "null"), out err) == null, "release.json without a version is refused");
                Check(ReleaseInfo.Parse("not json", out err) == null, "unreadable release.json is refused");

                // the SHA-256 check
                Check(UpdateService.Sha256Hex(Encoding.ASCII.GetBytes("abc")) == AbcSha, "SHA-256 of abc");
                Check(UpdateService.Matches(3, AbcSha, good), "the right size and check code match");
                Check(!UpdateService.Matches(4, AbcSha, good), "a wrong size is refused");
                Check(!UpdateService.Matches(3, AbcSha.Replace('b', 'c'), good), "a wrong check code is refused");
                Check(UpdateService.Matches(3, AbcSha.ToUpperInvariant(), good), "the check code in capitals still matches");

                // picking the newest release
                string Rel(string tag, bool pre, bool draft = false, bool exe = true, bool info = true)
                    => "{\"tag_name\":\"" + tag + "\",\"prerelease\":" + (pre ? "true" : "false") + ",\"draft\":" + (draft ? "true" : "false") + ",\"assets\":[" +
                       (exe ? "{\"id\":1,\"name\":\"" + names.SetupFile + "\",\"size\":3}" : "") + (exe && info ? "," : "") +
                       (info ? "{\"id\":2,\"name\":\"" + names.InfoFile + "\",\"size\":200}" : "") + "]}";
                var list = "[" + string.Join(",", Rel(Tag("0.1.9"), true), Rel(Tag("0.1.12"), true, draft: true), Rel(Tag("0.1.10"), true),
                                                  Rel(Tag("0.1.4"), false), Rel(Tag("0.1.11"), true, exe: false), Rel(Tag("0.1.5"), false, info: false), Rel("latest", false)) + "]";
#if !DEEPCARVE_NO_UPDATE_KEY
                Check(GitHubReleaseSource.PickNewest(list, "beta") == Tag("0.1.10"), "beta takes the highest test release (drafts and releases missing a file skipped): " + GitHubReleaseSource.PickNewest(list, "beta"));
                Check(GitHubReleaseSource.PickNewest(list, "stable") == Tag("0.1.4"), "stable skips test releases: " + GitHubReleaseSource.PickNewest(list, "stable"));
                Check(GitHubReleaseSource.PickNewest("[" + Rel(Tag("0.1.2"), true, draft: true) + "]", "beta") == null, "a draft is never picked");
                Check(GitHubReleaseSource.PickNewest("[]", "beta") == null, "an empty list has no release");

                // choosing the source; no key: updates are off
                Check(UpdateService.PickSource(null, "github") == null && UpdateService.PickSource("", "deepcarve") == null, "no key: no source");
#endif
                Check(UpdateService.NotSetUpWords == "Updates are not set up on this copy.", "the words for a copy without a key");
#if !DEEPCARVE_NO_UPDATE_KEY
                Check(UpdateService.PickSource("test-only-key", "github") is GitHubReleaseSource, "github with a key");
                Check(UpdateService.PickSource("test-only-key", "deepcarve") is DeepCarveSource, "deepcarve with a key");
                Check(UpdateKey.Read() != null || !UpdateService.SetUp, "a copy without a key is not set up");

                // the built-in key (a made-up one)
                var made = "selftest-not-a-real-key-0123456789abcdefABCDEF";
                var data = UpdateKey.Encode(made);
                Check(UpdateKey.Decode(data) == made, "the key comes back as it went in");
                Check(Encoding.ASCII.GetString(data, 4, data.Length - 4).IndexOf("selftest", StringComparison.Ordinal) < 0, "the key is not readable as plain text in the file");
                var bad = (byte[])data.Clone(); bad[3] = (byte)'2';
                Check(UpdateKey.Decode(bad) == null, "a bad magic gives no key");
                Check(UpdateKey.Decode(new byte[] { (byte)'D', (byte)'C', (byte)'K', (byte)'1' }) == null && UpdateKey.Decode(null) == null, "an empty file gives no key");
#else
                // a copy built without a key (DEEPCARVE_NO_UPDATE_KEY): its updates come from Policy\UpdatePolicy.cs alone
                Check(UpdateService.SetUp == UpdatePolicy.SetUp, "a copy without a key asks the update policy");
#endif

                // setup's command line
                var a = UpdateArgs.Parse(new[] { "/waitpid", "123", "/quiet", "/log", "x" });
                Check(a.WaitPid == 123 && a.Quiet && a.Log == "x", "/waitpid 123 /quiet /log x");
                var b = UpdateArgs.Parse(new[] { "/quiet" });
                Check(b.WaitPid == 0 && b.Quiet && b.Log == null, "/quiet alone");
                Check(UpdateArgs.Build(55, @"C:\Docs\update.log") == "/waitpid 55 /quiet /log \"C:\\Docs\\update.log\"", "the arguments the add-on passes");
                Check(UpdateArgs.Parse(new[] { "Shop.dcsetup" }).WaitPid == 0, "a shop setup file is not an update");

                // update.log: which last lines mean the update failed
                Check(UpdateService.IsFailureLine("2026-12-09T10:00:00  restored backup after error: disk full"), "restored backup is a failure");
                Check(UpdateService.IsFailureLine("2026-12-09T10:00:00  gave up: CorelDRAW still open"), "gave up is a failure");
                Check(!UpdateService.IsFailureLine("2026-12-09T10:00:00  done 0.1.3") && !UpdateService.IsFailureLine("2026-12-09T10:00:00  cancelled"), "done and cancelled are not failures");
                Check(UpdateService.IsFailureLine("2026-12-09T10:00:00  postponed: Windows is shutting down"), "postponed is told");
                // a backup that could not be put back must never be called "the previous version is still in place"
                Check(UpdateService.FailureWords("2026-12-09T10:00:00  error: the backup could not be put back (denied) after: x. The old files are in y.") == UpdateService.NotFinishedWords, "restore failed: not finished words");
                Check(UpdateService.FailureWords("2026-12-09T10:00:00  restored backup after error: disk full") == UpdateService.LastFailedWords, "restored: previous version words");
                Check(UpdateService.FailureWords("2026-12-09T10:00:00  postponed: Windows is shutting down") == UpdateService.PostponedWords, "postponed words");

                // the update prompt (owner, 2026-12-09: "Ask, install on close" on every CorelDRAW start)
                var session = new UpdatePromptRules();
                Check(session.Want(UpdateState.Ready, "0.1.3", true), "prompt: a release found at start is asked");
                Check(!session.Want(UpdateState.Ready, "0.1.3", false), "prompt: Check now in Settings does not pop the prompt");
                Check(!session.Want(UpdateState.Downloading, "0.1.3", true) && !session.Want(UpdateState.Error, "0.1.3", true)
                      && !session.Want(UpdateState.Ready, "", true), "prompt: only for a ready version");
                session.Shown("0.1.3");
                Check(!session.Want(UpdateState.Ready, "0.1.3", true) && !session.Want(UpdateState.Ready, "v0.1.3", true), "prompt: once per session per version");
                Check(session.Want(UpdateState.Ready, "0.1.4", true), "prompt: a newer version in the same session is asked");
                var later = new UpdatePromptRules();
                Check(!later.Later("0.1.3") && !later.Want(UpdateState.Ready, "0.1.3", true), "prompt: Later is not asked again in this session");
                Check(new UpdatePromptRules().Want(UpdateState.Ready, "0.1.3", true), "prompt: after Later, the next CorelDRAW start asks again (nothing stored)");
                Check(UpdatePromptRules.CorelFree(true, true, false), "prompt: CorelDRAW free");
                Check(!UpdatePromptRules.CorelFree(true, false, false), "prompt: waits while a CorelDRAW dialog is open");
                Check(!UpdatePromptRules.CorelFree(true, true, true) && !UpdatePromptRules.CorelFree(false, true, false), "prompt: waits while minimized or not known");
                Check(UpdatePromptRules.StillReady(UpdateState.Ready, "0.1.3", "v0.1.3"), "prompt: still ready");
                Check(!UpdatePromptRules.StillReady(UpdateState.Downloading, "0.1.3", "0.1.3") && !UpdatePromptRules.StillReady(UpdateState.None, null, "0.1.3"),
                      "prompt: not shown once Update or Later was clicked in the DeepCarve window");
                Check(UpdatePromptRules.Passing(UpdateState.Checking) && !UpdatePromptRules.Passing(UpdateState.Ready) && !UpdatePromptRules.Passing(UpdateState.None),
                      "prompt: Check now (checking) neither closes nor cancels the prompt");
                Check(UpdatePromptRules.MayInstall(UpdateState.Ready) && UpdatePromptRules.MayInstall(UpdateState.Error), "Update starts from ready or after an error");
                Check(!UpdatePromptRules.MayInstall(UpdateState.Downloading) && !UpdatePromptRules.MayInstall(UpdateState.Waiting)
                      && !UpdatePromptRules.MayInstall(UpdateState.Checking) && !UpdatePromptRules.MayInstall(UpdateState.None),
                      "a second Update never starts a second download or installer");
                Check(UpdateService.ReadyWords("0.1.3").IndexOf("DeepCarve window", StringComparison.Ordinal) < 0, "Settings' ready words point to its own Update button");
            }
            catch (Exception ex) { fails.Add("stopped: " + ex.GetType().Name + ": " + ex.Message); }
            return fails;
        }
    }
}
