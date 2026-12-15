using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Shared
{
    /// <summary>The company-sync engine self-test: the sign-in decision, the applied/declined marks and the download-apply,
    /// all on %TEMP% copies with no network (tools\check-build.ps1 runs it through DeepCarve.Corel.Tools.CompanySyncSelfTest).</summary>
    public static class CompanySyncTests
    {
        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string msg) { if (!ok) fails.Add(msg); }

            var root = Path.Combine(Path.GetTempPath(), "dc-company-sync-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);

                // a valid minimal .dcsetup blob and three distinct shas
                var json = new JObject
                {
                    ["type"] = ShopSetupFile.TypeName,
                    ["format"] = ShopSetupFile.FormatVersion,
                    ["saved"] = "2026-01-01T00:00:00Z",
                    ["settings"] = new JObject { ["shop.demo"] = 1 },   // one value so the file is a real setup (ShopSetupFile.Parse)
                }.ToString();
                var blob = Encoding.UTF8.GetBytes(json);
                var sha = SetupSync.Sha256Hex(blob);
                var other = SetupSync.Sha256Hex(Encoding.UTF8.GetBytes(json + " "));
                var third = SetupSync.Sha256Hex(Encoding.UTF8.GetBytes(json + "  "));

                // the sign-in decision with no marks yet
                Check(CompanySync.Decide(null, root) == CompanySync.Decision.NoCompanyFile, "decide: a null server sha is NoCompanyFile");
                Check(CompanySync.Decide(sha, root) == CompanySync.Decision.AskToSync, "decide: a company file with no marks asks to sync");
                Check(CompanySync.Decide("not-a-sha", root) == CompanySync.Decision.NoCompanyFile, "decide: a non-sha is treated as no file");

                // apply a good blob: applies, remembers, then in sync
                ShopSetup seen = null;
                var ok = CompanySync.Apply(blob, sha, root, s => { seen = s; return null; });
                Check(ok.Applied && !ok.Failed, "apply: a good blob applies");
                Check(seen != null && seen.Format == 1, "apply: the parsed setup reaches the apply callback");
                Check(CompanySync.AppliedSha(root) == sha, "apply: the applied sha is remembered");
                Check(CompanySync.Decide(sha, root) == CompanySync.Decision.InSync, "decide: in sync after applying");
                Check(CompanySync.Decide(other, root) == CompanySync.Decision.AskToSync, "decide: a different company sha asks again");

                // a wrong expected sha is refused and moves nothing
                ShopSetup seen2 = null;
                var bad = CompanySync.Apply(blob, other, root, s => { seen2 = s; return null; });
                Check(bad.Failed && !bad.Applied && seen2 == null, "apply: a sha mismatch is refused before applying");
                Check(CompanySync.AppliedSha(root) == sha, "apply: a refused apply does not move the mark");

                // unreadable or empty bytes are refused
                Check(CompanySync.Apply(Encoding.UTF8.GetBytes("{not a setup}"), null, root, s => null).Failed, "apply: unreadable bytes are refused");
                Check(CompanySync.Apply(new byte[0], null, root, s => null).Failed, "apply: an empty blob is refused");

                // decline: the same version is not asked again, a newer one is, and the applied mark stays
                CompanySync.RememberDeclined(root, other);
                Check(CompanySync.Decide(other, root) == CompanySync.Decision.InSync, "decline: the declined version is not asked again");
                Check(CompanySync.AppliedSha(root) == sha, "decline: declining does not change the applied mark");
                Check(CompanySync.Decide(third, root) == CompanySync.Decision.AskToSync, "decline: a newer version still asks");

                // applying clears a stale declined mark
                CompanySync.Apply(blob, sha, root, s => null);
                Check(CompanySync.Read(root).Declined == null, "apply: a stale declined mark is cleared");

                // the marks carried over from the old license folder once (owner, 2026-12-15): not over existing marks,
                // not from an empty or the same folder, and the old file stays
                var oldDir = Path.Combine(root, "old");
                var newDir = Path.Combine(root, "new");
                CompanySync.RememberApplied(oldDir, other);
                CompanySync.RememberDeclined(oldDir, third);
                Check(CompanySync.AdoptMarks(newDir, oldDir), "adopt: the old folder's marks are not carried over");
                var adopted = CompanySync.Read(newDir);
                Check(adopted.Applied == other && adopted.Declined == third, "adopt: the carried marks differ from the old ones");
                Check(CompanySync.Decide(other, newDir) == CompanySync.Decision.InSync && CompanySync.Decide(third, newDir) == CompanySync.Decision.InSync,
                      "adopt: an existing user is asked again after the move");
                Check(File.Exists(Path.Combine(oldDir, CompanySync.AppliedFileName)), "adopt: the old marks file was removed");
                CompanySync.RememberApplied(newDir, sha);
                Check(!CompanySync.AdoptMarks(newDir, oldDir) && CompanySync.AppliedSha(newDir) == sha, "adopt: the old marks overwrite newer ones");
                Check(!CompanySync.AdoptMarks(Path.Combine(root, "none"), Path.Combine(root, "missing")) && !Directory.Exists(Path.Combine(root, "none")),
                      "adopt: an empty old folder writes marks");
                Check(!CompanySync.AdoptMarks(oldDir, oldDir) && !CompanySync.AdoptMarks(null, oldDir) && !CompanySync.AdoptMarks(newDir, null),
                      "adopt: the same or a missing folder is adopted");

                ClientAnswers(Check);
            }
            catch (Exception ex) { fails.Add("company sync self-test threw: " + ex.Message); }
            finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }

            return fails;
        }

        // The company setup client reads its answers (CompanySetupClient.JudgeInfo; moved here from src\Licensing's
        // license self-tests with the client, owner, 2026-12-15), and its one host and paths, the same in every build.
        private static void ClientAnswers(Action<bool, string> Check)
        {
            var ci = CompanySetupClient.JudgeInfo(200, "{\"company\":{\"name\":\"Acme\"},\"setup\":{\"sha256\":\"a1\",\"size\":12,\"settings\":3,\"savedAt\":\"2026-12-12T00:00:00Z\",\"savedBy\":\"Add-on\"}}");
            Check(ci.Kind == CompanyKind.Ok && ci.HasSetup && ci.CompanyName == "Acme" && ci.Sha256 == "a1" && ci.Size == 12 && ci.Settings == 3 && ci.SavedBy == "Add-on",
                  "company: a 200 with a setup is read");
            Check(CompanySetupClient.JudgeInfo(200, "{\"company\":{\"name\":\"Acme\"},\"setup\":null}").Kind == CompanyKind.NoSetup &&
                  !CompanySetupClient.JudgeInfo(200, "{\"setup\":null}").HasSetup, "company: a 200 with no setup is NoSetup");
            Check(CompanySetupClient.JudgeInfo(404, "{\"error\":\"no_company\"}").Kind == CompanyKind.NoCompany &&
                  CompanySetupClient.JudgeInfo(404, "{\"error\":\"no_setup\"}").Kind == CompanyKind.NoSetup &&
                  CompanySetupClient.JudgeInfo(404, "{\"error\":\"unknown_key\"}").Kind == CompanyKind.UnknownKey,
                  "company: 404 no_company / no_setup / unknown_key are read");
            Check(CompanySetupClient.JudgeInfo(403, "{\"error\":\"not_activated\"}").Kind == CompanyKind.NotActivated &&
                  CompanySetupClient.JudgeInfo(403, "{\"error\":\"revoked\"}").Kind == CompanyKind.Revoked &&
                  CompanySetupClient.JudgeInfo(403, "{\"error\":\"expired\"}").Kind == CompanyKind.Expired,
                  "company: 403 not_activated / revoked / expired are read");
            var cslow = CompanySetupClient.JudgeInfo(429, "{\"error\":\"slow_down\",\"retryAfter\":240}");
            Check(cslow.Kind == CompanyKind.SlowDown && cslow.RetryAfter == 240 &&
                  CompanySetupClient.JudgeInfo(413, "{\"error\":\"too_big\",\"max\":2097152}").Kind == CompanyKind.TooBig &&
                  CompanySetupClient.JudgeInfo(400, "{\"error\":\"bad_request\"}").Kind == CompanyKind.BadRequest &&
                  CompanySetupClient.JudgeInfo(500, "{\"error\":\"server_error\"}").Kind == CompanyKind.ServerError,
                  "company: slow_down (retryAfter) / too_big / bad_request / server_error are read");
            Check(CompanySetupClient.MaxBytes == 2L * 1024 * 1024, "company: the PUT limit is 2 MB");
            Check(CompanySetupClient.Base == "https://download.deepcarve.design" && CompanySetupClient.SetupPath == "/api/company/setup" &&
                  CompanySetupClient.InfoPath == "/api/company/setup/info", "company: the host or paths changed without the website");
        }
    }
}

namespace DeepCarve.Corel.Tools
{
    /// <summary>The tools\check-build.ps1 entry of the company-sync engine self-test (TEMP folders only, no network).</summary>
    internal static class CompanySyncSelfTest
    {
        internal static System.Collections.Generic.List<string> SelfTest() => DeepCarve.Shared.CompanySyncTests.SelfTest();
    }
}
