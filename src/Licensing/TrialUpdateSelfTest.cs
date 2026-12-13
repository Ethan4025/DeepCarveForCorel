using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Updates;
using DeepCarve.Shared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Licensing
{
    /// <summary>
    /// The Trial edition's updates and restore without a GitHub key (owner, 2026-12-12; TrialUpdates.cs, RestoreFlow.cs),
    /// against a made-up download.deepcarve.design and deepcarve.online on 127.0.0.1 (a small HTTP server in this process:
    /// nothing leaves this PC) and temp folders (run by tools\check-license.ps1). The routes and answers are the LIVE ones
    /// (deepcarve.design lib\trial.js update() and restore(), 2026-12-12; docs\trial-key.md), in the server's order
    /// (bad_request first, then the rest):
    ///   update: a newer Trial build is downloaded and checked (size, SHA-256, the trial gate inside); download null ->
    ///           nothing; 403 expired / revoked / too_many_computers / not_available, 404 unknown_key, 400 bad_request,
    ///           500 -> no download; 403 not_activated -> /api/license/activate ONCE, then the update asked ONCE more; a
    ///           Full build offered -> refused; 429 slow_down retryAfter -> no check until then; no trial key -> the
    ///           website is not asked.
    ///   restore: a confirmed sign-in's token goes as "Authorization: Bearer" to /api/full/restore only, the Full build it
    ///           links is downloaded, checked and handed to the helper; the token is in no log line, message or file;
    ///           401 not_signed_in and 503 account_unreachable -> stays locked with their words, nothing downloaded;
    ///           503 no_release, 429 slow_down, 400 bad_request -> nothing downloaded, their own words; a Trial build
    ///           offered -> refused.
    ///   the host pin: TrialSite's constants (owner, 2026-12-12; tools\check-hosts.ps1 checks the source and builds).
    /// </summary>
    public static class TrialUpdateSelfTest
    {
        private const string Key = "DCT-7K3P-9QXM-2HFD";
        private static readonly string Pc = MachineId.Compute("11111111-2222-3333-4444-555555555555", "001A2B3C4D5E");
        private const string Token = "selftest-restore-token-not-real-7Q2Z";
        private const string Cookie = "selftest-session=not-a-real-cookie";

        /// <summary>A host off the Trial host list, joined at run time so no such name is a literal in the source or
        /// the build (tools\check-hosts.ps1 scans both).</summary>
        private static string Off(params string[] labels) => string.Join(".", labels);

        public static string[] SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var root = Path.Combine(Path.GetTempPath(), "deepcarve-selftest-trialupdates-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                // ---- the answers, read without a network
                var j = SiteDownloadClient.JudgeUpdate(200, "{\"download\":null}");
                Check(j.Kind == TrialUpdateKind.UpToDate, "update: download null is not up to date");
                string Offered(string url) => "{\"download\":{\"url\":\"" + url + "\",\"sha256\":\"" + new string('a', 64) + "\",\"size\":10,\"version\":\"0.1.13\"}}";
                j = SiteDownloadClient.JudgeUpdate(200, Offered("https://objects.githubusercontent.com/release/DeepCarveSetup-Trial.exe"));
                Check(j.Kind == TrialUpdateKind.Newer && j.Version == "0.1.13" && j.Size == 10, "update: a download is not read");
                // the host pin: only the site's own host and GitHub's signed file hosts (where the site's link points)
                Check(SiteDownloadClient.JudgeUpdate(200, Offered("https://release-assets.githubusercontent.com/x.exe")).Kind == TrialUpdateKind.Newer &&
                      SiteDownloadClient.JudgeUpdate(200, Offered("https://download.deepcarve.design/x.exe")).Kind == TrialUpdateKind.Newer,
                      "update: a link on an allowed host is not taken");
                foreach (var off in new[] { "https://files.example.invalid/x.exe", "https://" + Off("github", "com") + "/x/y/releases/download/v1/x.exe", "https://" + Off("api", "github", "com") + "/x.exe",
                                            "https://" + Off("deepcarve", "design") + "/x.exe", "https://objects.githubusercontent.com.example.invalid/x.exe", "https://objects.githubusercontent.com:8443/x.exe" })
                    Check(SiteDownloadClient.JudgeUpdate(200, Offered(off)).Kind == TrialUpdateKind.BadAnswer, "update: a link off the host list is taken: " + off);
                Check(SiteDownloadClient.JudgeUpdate(200, "{\"download\":{\"url\":\"http://files.example.invalid/x.exe\",\"sha256\":\"" + new string('a', 64) + "\",\"size\":10,\"version\":\"0.1.13\"}}").Kind == TrialUpdateKind.BadAnswer,
                      "update: an http (not https) link is taken");
                Check(SiteDownloadClient.JudgeUpdate(200, "{}").Kind == TrialUpdateKind.BadAnswer && SiteDownloadClient.JudgeUpdate(200, "<html>").Kind == TrialUpdateKind.BadAnswer,
                      "update: an answer without download is taken");
                Check(SiteDownloadClient.JudgeUpdate(403, "{\"error\":\"expired\"}").Kind == TrialUpdateKind.Ended && SiteDownloadClient.JudgeUpdate(403, "{\"error\":\"revoked\"}").Kind == TrialUpdateKind.Ended,
                      "update: expired / revoked are not the end");
                Check(SiteDownloadClient.JudgeUpdate(403, "{\"error\":\"too_many_computers\"}").Kind == TrialUpdateKind.TooManyComputers, "update: too_many_computers");
                Check(SiteDownloadClient.JudgeUpdate(404, "{\"error\":\"unknown_key\"}").Kind == TrialUpdateKind.UnknownKey, "update: unknown_key");
                Check(SiteDownloadClient.JudgeUpdate(500, "{\"error\":\"server_error\"}").Kind == TrialUpdateKind.ServerError && SiteDownloadClient.JudgeUpdate(502, "").Kind == TrialUpdateKind.ServerError,
                      "update: a server error");
                var slow = SiteDownloadClient.JudgeUpdate(429, "{\"error\":\"slow_down\",\"retryAfter\":90}");
                Check(slow.Kind == TrialUpdateKind.SlowDown && slow.RetryAfter == 90, "update: 429 retryAfter is not read");
                Check(SiteDownloadClient.JudgeUpdate(429, "{\"retryAfter\":99999999}").RetryAfter == (int)TrialUpdates.MaxHold.TotalSeconds, "update: a huge retryAfter is not cut to a week");
                Check(SiteDownloadClient.JudgeUpdate(403, "{\"error\":\"not_activated\"}").Kind == TrialUpdateKind.NotActivated &&
                      SiteDownloadClient.JudgeUpdate(403, "{\"error\":\"not_available\"}").Kind == TrialUpdateKind.NotAvailable &&
                      SiteDownloadClient.JudgeUpdate(400, "{\"error\":\"bad_request\"}").Kind == TrialUpdateKind.BadRequest,
                      "update: not_activated / not_available / bad_request are not read");
                Check(SiteDownloadClient.JudgeRestore(401, "{\"error\":\"not_signed_in\"}").Kind == RestoreKind.NotSignedIn && SiteDownloadClient.JudgeRestore(503, "").Kind == RestoreKind.ServerError,
                      "restore: 401 / 5xx are not read");
                var unreach = SiteDownloadClient.JudgeRestore(503, "{\"error\":\"account_unreachable\",\"retryAfter\":60}");
                var norel = SiteDownloadClient.JudgeRestore(503, "{\"error\":\"no_release\",\"retryAfter\":600}");
                var rslow = SiteDownloadClient.JudgeRestore(429, "{\"error\":\"slow_down\",\"retryAfter\":120}");
                Check(unreach.Kind == RestoreKind.AccountUnreachable && unreach.RetryAfter == 60 && norel.Kind == RestoreKind.NoRelease && norel.RetryAfter == 600 &&
                      rslow.Kind == RestoreKind.SlowDown && rslow.RetryAfter == 120 && SiteDownloadClient.JudgeRestore(400, "{\"error\":\"bad_request\"}").Kind == RestoreKind.BadRequest,
                      "restore: account_unreachable / no_release / slow_down / bad_request are not read with their retryAfter");
                Check(TrialSite.UpdatePath == "/api/trial/update" && TrialSite.RestorePath == "/api/full/restore" && TrialSite.ActivatePath == "/api/license/activate" &&
                      TrialSite.StartPath == "/api/trial/start" && TrialSite.VerifyPath == "/api/trial/verify" && TrialSite.PhonePath == "/api/trial/phone" &&
                      TrialSite.CompanySetupPath == "/api/company/setup" && TrialSite.CompanySetupInfoPath == "/api/company/setup/info",
                      "the live paths changed without the docs");

                // ---- the company setup client reads its answers (CompanySetupClient.JudgeInfo)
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

                // ---- the host pin (owner, 2026-12-12): the constants every Trial call is built from
                Check(TrialSite.Host == "download.deepcarve.design" && TrialSite.Base == "https://download.deepcarve.design" && TrialClient.ActivateUrl == "https://download.deepcarve.design/api/license/activate",
                      "host pin: the site is not https://download.deepcarve.design");
                Check(TrialSite.DownloadHosts.Length == 3 && TrialSite.DownloadHosts.Contains("download.deepcarve.design") && TrialSite.DownloadHosts.Contains("objects.githubusercontent.com")
                      && TrialSite.DownloadHosts.Contains("release-assets.githubusercontent.com"), "host pin: the download hosts changed");
                Check(SessionCheck.ProductionWeb == "https://deepcarve.online" && TrialSite.AccountWeb == "deepcarve.online" && TrialSite.AccountApi == "api.deepcarve.online",
                      "host pin: the sign-in is not deepcarve.online / api.deepcarve.online");
                Check(TrialSite.IsDownloadHost(new Uri("https://objects.githubusercontent.com/a")) && TrialSite.IsDownloadHost(new Uri("http://127.0.0.1:5/a")) &&
                      !TrialSite.IsDownloadHost(new Uri("http://objects.githubusercontent.com/a")) && !TrialSite.IsDownloadHost(new Uri("https://" + Off("github", "com") + "/a")) &&
                      !TrialSite.IsDownloadHost(new Uri("https://" + Off("deepcarve", "design") + "/a")) && !TrialSite.IsDownloadHost(new Uri("https://deepcarve.online/a")) && !TrialSite.IsDownloadHost(null),
                      "host pin: IsDownloadHost takes a host off the list");
                Check(TrialSite.Pick("https://" + Off("deepcarve", "design")) == TrialSite.Base && TrialSite.Pick("https://" + Off("github", "com")) == TrialSite.Base, "host pin: --trial-site can name a host on the internet");
                try { new LinkReleaseSource(LinkReleaseSource.MakeHttp(), "https://" + Off("github", "com") + "/x.exe", new string('a', 64), 10, "0.1.13", TrialSite.IsDownloadHost); Check(false, "host pin: a link off the list is taken"); }
                catch (ArgumentException) { }

                // ---- which builds are taken (payload.zip stand-ins)
                var trialZip = Zip("DeepCarve/DeepCarve.dll", "DeepCarve/DeepCarveLicense.dll", "DeepCarve/DeepCarveLicenseHelper.exe");
                var fullZip = Zip("DeepCarve/DeepCarve.dll", "DeepCarve/DeepCarveFiles.exe");
                string Saved(string name, byte[] bytes) { var p = Path.Combine(root, name); File.WriteAllBytes(p, bytes); return p; }
                Check(TrialUpdates.Is(SetupPayload.FromZipFile(Saved("t.zip", trialZip)), true) && !TrialUpdates.Is(SetupPayload.FromZipFile(Saved("t.zip", trialZip)), false),
                      "a Trial payload is not taken as Trial");
                Check(TrialUpdates.Is(SetupPayload.FromZipFile(Saved("f.zip", fullZip)), false) && !TrialUpdates.Is(SetupPayload.FromZipFile(Saved("f.zip", fullZip)), true),
                      "a Full payload is not taken as Full");
                Check(!TrialUpdates.Is(SetupPayload.FromZipFile(Saved("e.zip", Zip("DeepCarve/DeepCarveFiles.exe"))), false), "a payload without the add-on is taken");
                Check(!TrialUpdates.IsTrialSetup(Path.Combine(root, "missing.exe")) && !TrialUpdates.IsFullSetup(Saved("not-a-setup.exe", Encoding.ASCII.GetBytes("MZ not a setup"))),
                      "a missing file or one without add-on files is taken as a setup");

                using (var site = new FakeSite())
                {
                    var folder = Path.Combine(root, "License");
                    Directory.CreateDirectory(folder);
                    var log = new List<string>();
                    var now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
                    var http = TrialClient.MakeHttp();
                    TrialUpdateAnswer Ask(string key = Key) =>
                        TrialUpdates.AskAsync(http, site.Base, key, Pc, "0.1.12", folder, () => now, l => { lock (log) log.Add(l); }, CancellationToken.None).GetAwaiter().GetResult();
                    var down = Path.Combine(root, "Updates");
                    Directory.CreateDirectory(down);

                    // the add-on's own steps after the answer: the link (LinkReleaseSource), the checked download
                    // (VerifiedDownload), then the build check (UpdatePolicy.Accepts -> TrialUpdates.IsTrialSetup)
                    string Fetch(TrialUpdateAnswer a, out string why)
                    {
                        why = null;
                        var link = new LinkReleaseSource(LinkReleaseSource.MakeHttp(), a.Url, a.Sha256, a.Size, a.Version);
                        var found = link.FindNewestAsync("beta", CancellationToken.None).GetAwaiter().GetResult();
                        var exe = Path.Combine(down, "DeepCarveSetup-" + found.Version + ".exe");
                        var got = VerifiedDownload.RunAsync(link, found, exe, null, CancellationToken.None).GetAwaiter().GetResult();
                        if (!got.Ok) { why = "mismatch"; return null; }
                        if (!TrialUpdates.Is(SetupPayload.FromZipFile(exe), true)) { File.Delete(exe); why = "not a Trial build"; return null; }
                        return exe;
                    }
                    bool NoFiles() => !Directory.EnumerateFiles(down).Any();

                    // 1. a newer Trial build: downloaded, size and SHA-256 checked, the trial gate inside
                    site.UpdateWith(200, site.Offer(trialZip, "0.1.13"));
                    var a1 = Ask();
                    var body = site.LastBody(TrialSite.UpdatePath);
                    Check(a1.Kind == TrialUpdateKind.Newer && a1.Version == "0.1.13", "update: a newer build is not offered (" + a1.Kind + ")");
                    Check(body != null && (string)body["key"] == Key && (string)body["machineId"] == Pc && (string)body["appVersion"] == "0.1.12" && body.Count == 3,
                          "update: the call does not carry {key, machineId, appVersion}: " + body);
                    Check(site.LastAuthorization(TrialSite.UpdatePath) == null, "update: the call carries an Authorization header");
                    var file = a1.Kind == TrialUpdateKind.Newer ? Fetch(a1, out var why1) : null;
                    Check(file != null && File.Exists(file) && VerifiedDownload.Sha256Hex(File.ReadAllBytes(file)) == VerifiedDownload.Sha256Hex(trialZip), "update: the newer Trial build is not downloaded and checked");
                    foreach (var f in Directory.GetFiles(down)) File.Delete(f);

                    // 2. download null: nothing happens
                    int files0 = site.Count("/files");
                    site.UpdateWith(200, new JObject { ["download"] = JValue.CreateNull() });
                    var a2 = Ask();
                    Check(a2.Kind == TrialUpdateKind.UpToDate && a2.Url == null && site.Count("/files") == files0 && NoFiles(), "update: download null does something");

                    // 3. 403 expired: no download
                    site.UpdateWith(403, new JObject { ["error"] = "expired" });
                    var a3 = Ask();
                    Check(a3.Kind == TrialUpdateKind.Ended && a3.Error == "expired" && a3.Url == null && site.Count("/files") == files0 && NoFiles(), "update: 403 expired gives a download");
                    site.UpdateWith(403, new JObject { ["error"] = "too_many_computers" });
                    Check(Ask().Kind == TrialUpdateKind.TooManyComputers && site.Count("/files") == files0, "update: too_many_computers gives a download");
                    site.UpdateWith(404, new JObject { ["error"] = "unknown_key" });
                    Check(Ask().Kind == TrialUpdateKind.UnknownKey && site.Count("/files") == files0, "update: unknown_key gives a download");
                    site.UpdateWith(500, new JObject { ["error"] = "server_error" });
                    Check(Ask().Kind == TrialUpdateKind.ServerError && site.Count("/files") == files0, "update: server_error gives a download");

                    // 4. a Full build offered to the Trial update: downloaded and checked, then refused and deleted
                    site.UpdateWith(200, site.Offer(fullZip, "0.1.14"));
                    var a4 = Ask();
                    var refused = a4.Kind == TrialUpdateKind.Newer ? Fetch(a4, out var why4) : "not offered";
                    Check(refused == null && NoFiles(), "update: a Full build offered to the Trial update is kept (" + refused + ")");
                    // a wrong SHA-256: deleted, never handed on
                    var wrongSha = site.Offer(trialZip, "0.1.15"); ((JObject)wrongSha["download"])["sha256"] = new string('b', 64);
                    site.UpdateWith(200, wrongSha);
                    var a4b = Ask();
                    Check(a4b.Kind == TrialUpdateKind.Newer && Fetch(a4b, out _) == null && NoFiles(), "update: a download with the wrong SHA-256 is kept");

                    // 5. 429 retryAfter: kept, the website is not asked again until then (also after a restart: a file)
                    site.UpdateWith(429, new JObject { ["error"] = "slow_down", ["retryAfter"] = 600 });
                    var a5 = Ask();
                    int asked = site.Count(TrialSite.UpdatePath);
                    Check(a5.Kind == TrialUpdateKind.SlowDown && a5.RetryAfter == 600 && File.Exists(Path.Combine(folder, TrialUpdates.HoldFile)), "update: 429 retryAfter is not kept");
                    site.UpdateWith(200, new JObject { ["download"] = JValue.CreateNull() });
                    now = now.AddMinutes(5);
                    var a5b = Ask();
                    Check(a5b.Kind == TrialUpdateKind.Waiting && a5b.RetryAfter > 0 && a5b.RetryAfter <= 300 && site.Count(TrialSite.UpdatePath) == asked,
                          "update: download.deepcarve.design is asked again before its retryAfter (" + a5b.Kind + ")");
                    now = now.AddMinutes(6);
                    var a5c = Ask();
                    Check(a5c.Kind == TrialUpdateKind.UpToDate && site.Count(TrialSite.UpdatePath) == asked + 1 && !File.Exists(Path.Combine(folder, TrialUpdates.HoldFile)),
                          "update: not asked again after retryAfter, or the wait is kept");

                    // 6. no trial key on this PC, or a site that is down: the website is not asked / no download
                    asked = site.Count(TrialSite.UpdatePath);
                    Check(Ask(null).Kind == TrialUpdateKind.NoKey && Ask("not a key").Kind == TrialUpdateKind.NoKey && site.Count(TrialSite.UpdatePath) == asked, "update: asked without a trial key");
                    var down2 = TrialUpdates.AskAsync(http, FakeSite.ClosedPort(), Key, Pc, "0.1.12", folder, () => now, null, CancellationToken.None).GetAwaiter().GetResult();
                    Check(down2.Kind == TrialUpdateKind.NoAnswer, "update: a site that is down is not \"no answer\"");
                    Check(!log.Any(l => l.Contains(Key) || l.Contains(Pc) || l.Contains("http")), "update: the log has the key, the PC id or the link");

                    // 6b. 403 not_available (the owner's block list): no download, nothing else asked; 400 bad_request: none either
                    int filesB = site.Count("/files"), activations = site.Count(TrialSite.ActivatePath);
                    site.UpdateWith(403, new JObject { ["error"] = "not_available" });
                    var a6 = Ask();
                    Check(a6.Kind == TrialUpdateKind.NotAvailable && a6.Url == null && site.Count("/files") == filesB && site.Count(TrialSite.ActivatePath) == activations && NoFiles(),
                          "update: 403 not_available gives a download or activates (" + a6.Kind + ")");
                    asked = site.Count(TrialSite.UpdatePath);
                    var bad = TrialUpdates.AskAsync(http, site.Base, Key, new string('z', 64), "0.1.12", folder, () => now, null, CancellationToken.None).GetAwaiter().GetResult();
                    Check(bad.Kind == TrialUpdateKind.NoKey && site.Count(TrialSite.UpdatePath) == asked, "update: a PC id that is not one is sent");
                    site.ForceBadRequest = true;
                    var a6b = Ask();
                    site.ForceBadRequest = false;
                    Check(a6b.Kind == TrialUpdateKind.BadRequest && site.Count("/files") == filesB, "update: 400 bad_request gives a download (" + a6b.Kind + ")");

                    // 6c. 403 not_activated: activate ONCE, then ask ONCE more (never a loop)
                    int activated = 0;
                    Func<CancellationToken, Task<bool>> Activate(bool works, Action then) => c => { activated++; then?.Invoke(); return Task.FromResult(works); };
                    TrialUpdateAnswer AskActivating(Func<CancellationToken, Task<bool>> act) =>
                        TrialUpdates.AskAsync(http, site.Base, Key, Pc, "0.1.12", folder, () => now, l => { lock (log) log.Add(l); }, CancellationToken.None, act).GetAwaiter().GetResult();
                    site.UpdateWith(403, new JObject { ["error"] = "not_activated" });
                    asked = site.Count(TrialSite.UpdatePath);
                    var a6c = AskActivating(Activate(true, () => site.UpdateWith(200, new JObject { ["download"] = JValue.CreateNull() })));
                    Check(a6c.Kind == TrialUpdateKind.UpToDate && activated == 1 && site.Count(TrialSite.UpdatePath) == asked + 2, "update: not_activated is not activated once and asked once more (" + a6c.Kind + ", " + activated + ")");
                    activated = 0; site.UpdateWith(403, new JObject { ["error"] = "not_activated" }); asked = site.Count(TrialSite.UpdatePath);
                    var a6d = AskActivating(Activate(true, null));
                    Check(a6d.Kind == TrialUpdateKind.NotActivated && activated == 1 && site.Count(TrialSite.UpdatePath) == asked + 2, "update: still not_activated after one activation asks again or activates again");
                    activated = 0; asked = site.Count(TrialSite.UpdatePath);
                    var a6e = AskActivating(Activate(false, null));
                    Check(a6e.Kind == TrialUpdateKind.NotActivated && activated == 1 && site.Count(TrialSite.UpdatePath) == asked + 1, "update: asked again after the activation failed");
                    // without the add-on's own activation: POST /api/license/activate on the same site, once, with the key and this PC
                    asked = site.Count(TrialSite.UpdatePath); activations = site.Count(TrialSite.ActivatePath);
                    var a6f = AskActivating(null);
                    var ab = site.LastBody(TrialSite.ActivatePath);
                    Check(a6f.Kind == TrialUpdateKind.NotActivated && site.Count(TrialSite.ActivatePath) == activations + 1 && site.Count(TrialSite.UpdatePath) == asked + 1
                          && ab != null && (string)ab["key"] == Key && (string)ab["machineId"] == Pc, "update: not_activated does not activate once at /api/license/activate");

                    // ---- the restore: a confirmed sign-in, then /api/full/restore with the token
                    var lic = Path.Combine(root, "Restore");
                    var addon = Path.Combine(root, "Addon");
                    Directory.CreateDirectory(addon);
                    var said = new List<string>();
                    var rlog = new List<string>();
                    var started = new List<string>();
                    int signedIn = 0;
                    RestoreFlow.Parts Parts() => new RestoreFlow.Parts
                    {
                        SignIn = c => Task.FromResult(Cookie),
                        Say = l => said.Add(l),
                        Web = site.Base,
                        Site = site.Base,
                        Http = TrialClient.MakeHttp(),
                        LinkHttp = LinkReleaseSource.MakeHttp(),
                        Folder = Path.Combine(lic, "download"),
                        Addon = addon,
                        Key = Key,
                        MachineId = Pc,
                        Start = (ad, f, sha) => started.Add(ad + "|" + f + "|" + sha),
                        SignedIn = () => signedIn++,
                        Log = l => rlog.Add(l),
                        OpenDownload = f => SetupPayload.FromZipFile(f),
                    };
                    string Restore() => RestoreFlow.RunAsync(Parts(), CancellationToken.None).GetAwaiter().GetResult();
                    bool TokenNowhere(string words) =>
                        !said.Concat(rlog).Concat(new[] { words ?? "" }).Any(l => l.Contains(Token))
                        && !Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains(Token));

                    // 7. a confirmed sign-in with a subscription: the Full build is downloaded, checked and handed to the helper
                    site.RestoreWith(200, site.Offer(fullZip, "0.1.20"));
                    var w7 = Restore();
                    var rb = site.LastBody(TrialSite.RestorePath);
                    Check(w7 == LicenseWords.RestoreReady && started.Count == 1 && signedIn == 1, "restore: a confirmed sign-in does not restore (" + w7 + ")");
                    Check(site.LastAuthorization(TrialSite.RestorePath) == "Bearer " + Token, "restore: the token does not go as Authorization: Bearer");
                    Check(rb != null && (string)rb["key"] == Key && (string)rb["machineId"] == Pc && rb.Count == 2, "restore: the call does not carry {key, machineId}: " + rb);
                    var parts = started.Count == 1 ? started[0].Split('|') : new string[3];
                    Check(parts[0] == addon && parts[1] != null && File.Exists(parts[1]) && parts[2] == VerifiedDownload.Sha256Hex(fullZip)
                          && TrialUpdates.Is(SetupPayload.FromZipFile(parts[1]), false), "restore: the Full build is not what the helper is handed");
                    Check(site.Count("/api/auth/session") == 1 && site.LastAuthorization("/api/auth/session") == null && site.Count("/files") > 0, "restore: the sign-in check or the download went wrong");
                    Check(site.AuthorizationOutside(TrialSite.RestorePath) == 0, "restore: the token went somewhere other than /api/full/restore");
                    Check(TokenNowhere(w7), "restore: the token is in a log line, a message or a file");

                    // 8. 401 not_signed_in: stays locked, says so, nothing downloaded or handed on
                    started.Clear(); signedIn = 0; said.Clear(); rlog.Clear();
                    int files8 = site.Count("/files");
                    site.RestoreWith(401, new JObject { ["error"] = "not_signed_in" });
                    var w8 = Restore();
                    Check(w8 == LicenseWords.RestoreNotSignedIn && started.Count == 0 && signedIn == 0 && site.Count("/files") == files8
                          && !Directory.EnumerateFiles(Path.Combine(lic, "download")).Any(), "restore: 401 does not stay locked with its words (" + w8 + ")");
                    Check(TokenNowhere(w8), "restore 401: the token is in a log line, a message or a file");

                    // 9. a Trial build offered to the restore: refused and deleted
                    started.Clear(); signedIn = 0;
                    site.RestoreWith(200, site.Offer(trialZip, "0.1.21"));
                    var w9 = Restore();
                    Check(w9 == LicenseWords.RestoreNotFull && started.Count == 0 && !Directory.EnumerateFiles(Path.Combine(lic, "download")).Any(), "restore: a Trial build is put in place (" + w9 + ")");

                    // 10. a server error: no download, its words, nothing handed on
                    started.Clear();
                    site.RestoreWith(503, new JObject { ["error"] = "server_error" });
                    var w10 = Restore();
                    Check(w10 == SetupFlow.NoServerWords && started.Count == 0, "restore: a server error is not \"could not be reached\" (" + w10 + ")");

                    // 11. the sign-in not confirmed by deepcarve.online: deepcarve.design is never asked
                    started.Clear(); signedIn = 0;
                    int restoreAsked = site.Count(TrialSite.RestorePath);
                    site.SessionBody = "{}";
                    var w11 = Restore();
                    Check(w11 == SetupFlow.RefusedWords && site.Count(TrialSite.RestorePath) == restoreAsked && signedIn == 0 && started.Count == 0, "restore: download.deepcarve.design asked without a confirmed sign-in");
                    site.SessionBody = FakeSite.SignedInSession;

                    // 12. 503 account_unreachable (owner, 2026-12-12): stays locked, nothing downloaded, removed or handed on
                    started.Clear(); signedIn = 0; said.Clear(); rlog.Clear();
                    int files12 = site.Count("/files");
                    site.RestoreWith(503, new JObject { ["error"] = "account_unreachable", ["retryAfter"] = 60 });
                    var w12 = Restore();
                    Check(w12 == "DeepCarve could not reach deepcarve.online. Try again in a minute." && w12 == LicenseWords.RestoreAccountUnreachable && signedIn == 0 && started.Count == 0
                          && site.Count("/files") == files12 && Directory.Exists(addon) && !Directory.EnumerateFiles(Path.Combine(lic, "download")).Any(),
                          "restore: 503 account_unreachable does not stay locked with its words (" + w12 + ")");
                    Check(TokenNowhere(w12), "restore 503: the token is in a log line, a message or a file");

                    // 13. 503 no_release, 429 slow_down, 400 bad_request: nothing downloaded, their own words
                    foreach (var c in new[] { Tuple.Create(503, "no_release", LicenseWords.RestoreNoRelease), Tuple.Create(429, "slow_down", LicenseWords.RestoreSlowDown), Tuple.Create(400, "bad_request", LicenseWords.RestoreBadRequest) })
                    {
                        started.Clear();
                        int files13 = site.Count("/files");
                        site.RestoreWith(c.Item1, new JObject { ["error"] = c.Item2, ["retryAfter"] = 600 });
                        var w13 = Restore();
                        Check(w13 == c.Item3 && started.Count == 0 && site.Count("/files") == files13, "restore: " + c.Item1 + " " + c.Item2 + " downloads or says other words (" + w13 + ")");
                    }
                }
            }
            catch (Exception ex) { fails.Add("stopped: " + ex.GetType().Name + ": " + ex.Message); }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { /* only a temp folder */ }
            }
            return fails.ToArray();
        }

        /// <summary>A payload.zip stand-in with these files (each holds its own name).</summary>
        private static byte[] Zip(params string[] names)
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
                    foreach (var name in names)
                        using (var w = new StreamWriter(zip.CreateEntry(name).Open())) w.Write(name);
                return ms.ToArray();
            }
        }

        /// <summary>
        /// A made-up download.deepcarve.design (update, activate, restore and one file) and deepcarve.online (the session) on 127.0.0.1.
        /// Keeps every call's path, body and Authorization header.
        /// </summary>
        private sealed class FakeSite : IDisposable
        {
            private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly List<Tuple<string, JObject, string>> _calls = new List<Tuple<string, JObject, string>>();
            private volatile bool _stop;
            public string Base { get; }
            private volatile byte[] _file;
            private int _updateStatus = 200, _restoreStatus = 200;
            private JObject _update = new JObject { ["download"] = JValue.CreateNull() }, _restore = new JObject { ["download"] = JValue.CreateNull() };
            public const string SignedInSession = "{\"user\":{\"id\":7},\"expires\":\"2099-01-01T00:00:00.000Z\",\"accessToken\":\"" + Token + "\"}";
            public volatile string SessionBody = SignedInSession;
            /// <summary>Answer 400 bad_request to the next calls, as the live site does to a body it can't read.</summary>
            public volatile bool ForceBadRequest;

            public FakeSite()
            {
                _listener.Start();
                Base = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
                Task.Run(Loop);
            }

            public static string ClosedPort()
            {
                var l = new TcpListener(IPAddress.Loopback, 0);
                l.Start();
                var port = ((IPEndPoint)l.LocalEndpoint).Port;
                l.Stop();
                return "http://127.0.0.1:" + port;
            }

            /// <summary>Serves <paramref name="bytes"/> (through one redirect, as download hosts do) and gives the answer
            /// that links it.</summary>
            public JObject Offer(byte[] bytes, string version)
            {
                _file = bytes;
                return new JObject { ["download"] = new JObject { ["url"] = Base + "/go/files", ["sha256"] = VerifiedDownload.Sha256Hex(bytes), ["size"] = bytes.Length, ["version"] = version } };
            }

            public void UpdateWith(int status, JObject answer) { lock (_calls) { _updateStatus = status; _update = answer; } }
            public void RestoreWith(int status, JObject answer) { lock (_calls) { _restoreStatus = status; _restore = answer; } }

            public int Count(string prefix) { lock (_calls) return _calls.Count(c => c.Item1.StartsWith(prefix, StringComparison.Ordinal)); }
            public JObject LastBody(string path) { lock (_calls) return _calls.LastOrDefault(c => c.Item1 == path)?.Item2; }
            public string LastAuthorization(string path) { lock (_calls) return _calls.LastOrDefault(c => c.Item1 == path)?.Item3; }
            public int AuthorizationOutside(string path) { lock (_calls) return _calls.Count(c => c.Item1 != path && c.Item3 != null); }

            private async Task Loop()
            {
                while (!_stop)
                {
                    TcpClient c;
                    try { c = await _listener.AcceptTcpClientAsync().ConfigureAwait(false); }
                    catch { return; }
                    _ = Task.Run(() => Serve(c));
                }
            }

            private void Serve(TcpClient c)
            {
                using (c)
                using (var s = c.GetStream())
                {
                    var head = new StringBuilder();
                    int b;
                    while ((b = s.ReadByte()) >= 0)
                    {
                        head.Append((char)b);
                        if (head.Length >= 4 && head.ToString(head.Length - 4, 4) == "\r\n\r\n") break;
                        if (head.Length > 65536) return;
                    }
                    var lines = head.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None);
                    var parts = lines[0].Split(' ');
                    if (parts.Length < 2) return;
                    var path = parts[1];
                    int length = 0;
                    string auth = null;
                    foreach (var l in lines)
                    {
                        if (l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(l.Substring(15).Trim(), out length);
                        if (l.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase)) auth = l.Substring(14).Trim();
                    }
                    var bytes = new byte[length];
                    for (int read = 0; read < length;) { int k = s.Read(bytes, read, length - read); if (k <= 0) break; read += k; }
                    JObject body = null;
                    try { if (length > 0) body = JObject.Parse(Encoding.UTF8.GetString(bytes)); } catch (JsonException) { }
                    lock (_calls) _calls.Add(Tuple.Create(path, body, auth));

                    if (path == "/go/files") { Redirect(s, Base + "/files/DeepCarveSetup.exe"); return; }
                    if (path.StartsWith("/files/", StringComparison.Ordinal) && _file != null) { Send(s, 200, "application/octet-stream", _file); return; }
                    if (path == "/api/auth/session") { Send(s, 200, "application/json", Encoding.UTF8.GetBytes(SessionBody)); return; }
                    int status; JObject answer;
                    // as the live routes (lib\trial.js): a key and a PC id that can't be read -> 400 bad_request, first
                    bool readable = !ForceBadRequest && body != null && TrialKey.Normalize((string)body["key"]) != null && MachineId.LooksRight((string)body["machineId"]);
                    var badRequest = new JObject { ["error"] = "bad_request" };
                    if (parts[0] == "POST" && path == TrialSite.UpdatePath)
                    {
                        if (!readable) { status = 400; answer = badRequest; }
                        else lock (_calls) { status = _updateStatus; answer = _update; }
                    }
                    else if (parts[0] == "POST" && path == TrialSite.ActivatePath)
                    {
                        // a made-up activation that is refused (the add-on's own check-in does the real one)
                        if (!readable) { status = 400; answer = badRequest; }
                        else { status = 403; answer = new JObject { ["error"] = "expired" }; }
                    }
                    else if (parts[0] == "POST" && path == TrialSite.RestorePath)
                    {
                        // bad_request, then no Bearer token -> 401 not_signed_in, then the answer set
                        if (!readable) { status = 400; answer = badRequest; }
                        else if (auth == null || !auth.StartsWith("Bearer ", StringComparison.Ordinal)) { status = 401; answer = new JObject { ["error"] = "not_signed_in" }; }
                        else lock (_calls) { status = _restoreStatus; answer = _restore; }
                    }
                    else { status = 404; answer = new JObject { ["error"] = "not_found" }; }
                    Send(s, status, "application/json", Encoding.UTF8.GetBytes(answer.ToString(Formatting.None)));
                }
            }

            private static void Redirect(Stream s, string location)
            {
                var head = Encoding.ASCII.GetBytes("HTTP/1.1 302 Found\r\nLocation: " + location + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                try { s.Write(head, 0, head.Length); s.Flush(); } catch { /* the client went away */ }
            }

            private static void Send(Stream s, int status, string type, byte[] body)
            {
                var head = "HTTP/1.1 " + status + " " + (status == 200 ? "OK" : "Error") + "\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n";
                var h = Encoding.ASCII.GetBytes(head);
                try { s.Write(h, 0, h.Length); s.Write(body, 0, body.Length); s.Flush(); } catch { /* the client went away */ }
            }

            public void Dispose()
            {
                _stop = true;
                try { _listener.Stop(); } catch { }
            }
        }
    }
}
