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
            }
            catch (Exception ex) { fails.Add("company sync self-test threw: " + ex.Message); }
            finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }

            return fails;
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
