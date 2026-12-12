using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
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
    /// The registration setup's trial start (TrialSignup, TrialStartClient, SetupFlow with a registration), against a
    /// made-up deepcarve.design on 127.0.0.1 (a small HTTP server in this process; nothing leaves this PC, no text message
    /// is sent, no HubSpot form is touched) and a temp folder (run by tools\check-license.ps1). The made-up site answers as
    /// the real one's code does (deepcarve.design lib\trial.js, lib\handler.js, lib\keys.js, 2026-12-11): the same status
    /// codes and error words, triesLeft, the same requestId back from /phone, 410 / 404 expired_code, trial_used,
    /// bad_request, server_error. start -> verify -> the key and its signed answer written where the add-on reads them; a
    /// wrong code with the tries left, 3 wrong tries then a new code; a code that ran out; a request over a day old; a
    /// different number; a number that can't get texts; the site closed, down or crashed, a PC that had its trial -> the
    /// help screen and NO download; a download link from the site, checked by its SHA-256. Returns the failures.
    /// </summary>
    public static class TrialSignupSelfTest
    {
        private const string Key = "DCT-7K3P-9QXM-2HFD";
        private const string Code = "4821";
        private static readonly string Pc = MachineId.Compute("11111111-2222-3333-4444-555555555555", "001A2B3C4D5E");

        public static string[] SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var root = Path.Combine(Path.GetTempPath(), "deepcarve-signup-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Check(TrialSite.Pick(null) == "https://deepcarve.design" && TrialSite.Pick("https://evil.example") == TrialSite.Base &&
                      TrialSite.Pick("http://127.0.0.1:5050/x") == "http://127.0.0.1:5050" && TrialSite.Pick("http://localhost:7/") == "http://localhost:7",
                      "site: the address can be changed to something not on this PC, or a test server on this PC is not taken");
                Check(TrialSite.FromArgs(new[] { "--trial-site", "http://127.0.0.1:9" }) == "http://127.0.0.1:9" && TrialSite.FromArgs(new string[0]) == null, "site: --trial-site is not read");
                // the website's own rules, ported (deepcarve.design test\trial.test.js "keys and phones normalize")
                Check(TrialContact.NormalizePhone("(330) 222-8060") == "+13302228060" && TrialContact.NormalizePhone("+44 20 7946 0958") == "+442079460958" &&
                      TrialContact.NormalizePhone("12345") == null && TrialContact.NormalizePhone("1 330 555 0100") == "+13305550100" &&
                      TrialContact.NormalizePhone("23305550100") == null && TrialContact.NormalizePhone("+0 330 555 0100") == null,
                      "phone: not read as the website reads it (lib\\keys.js normalizePhone)");
                Check(TrialKey.Normalize("dct 7k3p9qxm-2hfd") == Key && TrialKey.Normalize("DCT-7K3P-9QXM-2HF0") == null && TrialKey.Normalize("DCT\n7K3P\t9QXM 2HFD") == Key &&
                      TrialKey.Normalize("DCT_7K3P_9QXM_2HFD") == null, "key: not read as the website reads it (lib\\keys.js normalizeKey)");
                // the answers as the website gives them (lib\trial.js, lib\handler.js)
                var wrong = TrialStartClient.Judge(403, "{\"error\":\"wrong_code\",\"triesLeft\":2}", true);
                Check(wrong.Kind == TrialStartKind.WrongCode && wrong.TriesLeft == 2, "answer: wrong_code without its triesLeft");
                Check(TrialStartClient.Judge(400, "{\"error\":\"wrong_code\",\"triesLeft\":3}", true).TriesLeft == 3, "answer: wrong_code 400 (a code not digits) without its triesLeft");
                Check(TrialStartClient.Judge(410, "{\"error\":\"expired_code\"}", true).Kind == TrialStartKind.ExpiredCode && TrialStartClient.Judge(404, "{\"error\":\"expired_code\"}", false).Kind == TrialStartKind.ExpiredCode,
                      "answer: expired_code (410 verify, 404 phone)");
                Check(TrialStartClient.Judge(403, "{\"error\":\"trial_used\"}", true).Kind == TrialStartKind.TrialUsed, "answer: trial_used");
                Check(TrialStartClient.Judge(500, "{\"error\":\"server_error\"}", true).Kind == TrialStartKind.ServerError && TrialStartClient.Judge(405, "{\"error\":\"bad_request\"}", false).Kind == TrialStartKind.BadRequest &&
                      TrialStartClient.Judge(429, "{\"error\":\"too_many_codes\"}", false).Kind == TrialStartKind.TooManyCodes && TrialStartClient.Judge(403, "{\"error\":\"closed\"}", false).Kind == TrialStartKind.Closed &&
                      TrialStartClient.Judge(308, "", false).Kind == TrialStartKind.BadAnswer, "answer: server_error / bad_request / too_many_codes / closed / a redirect");
                // the website's download today: { url, sha256 (or null), version }, no size: not used as a link (setup's own download instead)
                Check(TrialStartClient.ReadDownload(new JObject { ["url"] = "https://example.invalid/a.exe", ["sha256"] = JValue.CreateNull(), ["version"] = "0.1.13" }) == null &&
                      TrialStartClient.ReadDownload(new JObject { ["url"] = "https://example.invalid/a.exe", ["sha256"] = new string('a', 64), ["version"] = "0.1.13" }) == null &&
                      TrialStartClient.ReadDownload(new JObject { ["url"] = "https://example.invalid/a.exe", ["sha256"] = new string('a', 64), ["size"] = 10, ["version"] = "0.1.13" }) != null,
                      "download: a link without a SHA-256 or a size is used, or a complete one is not");
                using (var rsa = new RSACng(2048))
                using (var site = new FakeSite(rsa))
                {
                    var p = rsa.ExportParameters(false);
                    string n = Convert.ToBase64String(p.Modulus), e = Convert.ToBase64String(p.Exponent);
                    var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                    TrialSignup New() => new TrialSignup(new TrialStartClient(http, site.Base), Pc, "0.1.12");
                    string Run(Task<string> t) => t.GetAwaiter().GetResult();
                    var pat = new TrialContact { FirstName = "Pat", LastName = "Sample", Company = "Sample Monuments", Email = "pat@example.invalid", Phone = "330 555 0100" };

                    // 1. start -> verify -> key written (with the trial public key built in: checked like the add-on does)
                    var s1 = New();
                    Check(Run(s1.SendCodeAsync(new TrialContact { FirstName = "Pat", LastName = "Sample", Email = "pat@example.invalid", Phone = "12" }, CancellationToken.None)) != null && site.Count("/api/trial/start") == 0,
                        "start: a phone number too short to text is sent");
                    Check(Run(s1.SendCodeAsync(pat, CancellationToken.None)) == null && s1.CodeSent, "start: the code was not sent");
                    var body = site.LastBody("/api/trial/start");
                    Check(body != null && (string)body["firstName"] == "Pat" && (string)body["lastName"] == "Sample" && (string)body["company"] == "Sample Monuments" &&
                          (string)body["email"] == "pat@example.invalid" && (string)body["phone"] == "330 555 0100" && (string)body["machineId"] == Pc && (string)body["appVersion"] == "0.1.12",
                        "start: the call does not send the form's fields, this PC's id and the version as the website reads them");
                    Check(body != null && body.Properties().All(x => new[] { "firstName", "lastName", "company", "email", "phone", "machineId", "appVersion" }.Contains(x.Name)), "start: the call sends more than the website reads");
                    Check(Run(s1.VerifyAsync("12a4", CancellationToken.None)) == TrialSignup.CodeWords && Run(s1.VerifyAsync("123", CancellationToken.None)) == TrialSignup.CodeWords &&
                          Run(s1.VerifyAsync("12345678901", CancellationToken.None)) == TrialSignup.CodeWords && site.Count("/api/trial/verify") == 0,
                          "verify: a code that is not 4 to 10 digits is sent");
                    var keyed = Path.Combine(root, "keyed");
                    var now = DateTime.UtcNow;
                    TrialPublicKey.UseForTest(n, e);
                    try
                    {
                        // the signed answer is checked when it comes, before the key counts (and so before any download)
                        Check(Run(s1.VerifyAsync(Code, CancellationToken.None)) == null && s1.Done && s1.Key == Key && !s1.NeedsHelp && s1.Refused == null,
                              "verify: the right code with a good signed answer does not give the key (" + s1.Refused + ")");
                        Check(s1.Keep(keyed, now) == null, "keep: the signed answer was not kept");
                        var st = new TrialStore(keyed, () => now, n, e, Pc).Evaluate();
                        Check(st.Kind == TrialKind.Active && st.Key == Key, "keep: the add-on's trial store does not read the kept answer as an active trial (" + st.Kind + ", " + st.Why + ")");
                        Check(RestoreConfig.Load(keyed).Key == Key && RestoreConfig.Load(keyed).Mode == RestoreConfig.ModeTrial, "keep: restore.json does not say trial with the key");
                        // an answer for another PC, for another key, or not signed by the site: refused when it comes (the
                        // same check the add-on makes), so no key, the help screen and NO download (review, 2026-12-11)
                        var other = new TrialSignup(new TrialStartClient(http, site.Base), MachineId.Compute("another", "PC"), "0.1.12");
                        Run(other.SendCodeAsync(pat, CancellationToken.None));
                        site.SignFor = Pc;
                        var otherWords = Run(other.VerifyAsync(Code, CancellationToken.None));
                        site.SignFor = null;
                        Check(otherWords == TrialSignup.HelpWords && other.NeedsHelp && !other.Done && other.Key == null && (other.Refused ?? "").Contains("another computer"),
                              "verify: an answer signed for another PC gives the key (the download would start): " + other.Refused);
                        Check(other.Keep(Path.Combine(root, "other"), now) != null && !File.Exists(Path.Combine(root, "other", TrialStore.FileName)), "keep: an answer signed for another PC is kept");
                        var otherKey = New();
                        Run(otherKey.SendCodeAsync(pat, CancellationToken.None));
                        site.SignKey = "DCT-AAAA-BBBB-CCCC";
                        Run(otherKey.VerifyAsync(Code, CancellationToken.None));
                        site.SignKey = null;
                        Check(otherKey.NeedsHelp && !otherKey.Done && (otherKey.Refused ?? "").Contains("another key"), "verify: an answer signed for another key gives the key: " + otherKey.Refused);
                        var forged = New();
                        Run(forged.SendCodeAsync(pat, CancellationToken.None));
                        site.Forge = true;
                        Run(forged.VerifyAsync(Code, CancellationToken.None));
                        site.Forge = false;
                        Check(forged.NeedsHelp && !forged.Done && (forged.Refused ?? "").Contains("signature"), "verify: an answer not signed by the site gives the key: " + forged.Refused);
                        // the whole window flow with such an answer: the help screen, nothing looked for or downloaded
                        int asked = 0;
                        var refusedFlow = new SetupFlow
                        {
                            Folder = Path.Combine(root, "download-refused"),
                            Register = c => Task.FromResult(other.Done ? new Registration { Done = true } : new Registration { Done = false, NeedsHelp = other.NeedsHelp, Message = otherWords }),
                            Source = () => { asked++; return null; },
                        };
                        var ro = refusedFlow.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
                        Check(!ro.Ok && ro.NeedsHelp && asked == 0 && !Directory.Exists(refusedFlow.Folder), "verify: a refused answer still looks for or downloads something");
                    }
                    finally { TrialPublicKey.UseForTest(null, null); }
                    // without the trial public key (the gate is off): only the key is kept
                    var bare = Path.Combine(root, "bare");
                    Check(s1.Keep(bare, now) == null && new TrialStore(bare, () => now, "", "", Pc).KeptKey() == Key, "keep: without the public key the key is not kept");

                    // 2. a wrong code (the tries left said), a code that ran out (410), a new code, then the right one
                    var s2 = New();
                    Run(s2.SendCodeAsync(pat, CancellationToken.None));
                    Check(Run(s2.VerifyAsync("1111", CancellationToken.None)) == TrialSignup.WrongCodeTriesWords(2) && s2.TriesLeft == 2 && !s2.Done && !s2.NeedsHelp,
                          "wrong code: the tries left are not said, or it ends the registration");
                    site.Ahead = TimeSpan.FromMinutes(11);
                    Check(Run(s2.VerifyAsync(Code, CancellationToken.None)) == TrialSignup.ExpiredCodeWords && !s2.NeedsHelp && site.LastStatus(TrialSite.VerifyPath) == 410, "expired code (410): not said");
                    var s2Id = s2.RequestId;
                    Check(Run(s2.SendAgainAsync(CancellationToken.None)) == null && site.Count("/api/trial/phone") == 1 && s2.RequestId == s2Id &&
                          (string)site.LastBody(TrialSite.PhonePath)["phone"] == "330 555 0100", "send a new code: not asked through /phone with the same number and request");
                    Check(Run(s2.VerifyAsync(Code, CancellationToken.None)) == null && s2.Done, "wrong code: the right code after a new code does not give the key");
                    site.Ahead = TimeSpan.Zero;

                    // 2b. three wrong tries: triesLeft 2, 1, 0; then the website refuses every code (even the right one), so
                    // setup does not ask again and offers Send a new code (/phone, same number): the tries start again
                    var s2b = New();
                    Run(s2b.SendCodeAsync(pat, CancellationToken.None));
                    Check(Run(s2b.VerifyAsync("1111", CancellationToken.None)) == TrialSignup.WrongCodeTriesWords(2) &&
                          Run(s2b.VerifyAsync("2222", CancellationToken.None)) == TrialSignup.WrongCodeTriesWords(1) &&
                          Run(s2b.VerifyAsync("3333", CancellationToken.None)) == TrialSignup.NoTriesWords && s2b.TriesLeft == 0 && !s2b.NeedsHelp,
                          "3 wrong tries: the tries left are not counted down to none");
                    var verifies = site.Count(TrialSite.VerifyPath);
                    Check(Run(s2b.VerifyAsync(Code, CancellationToken.None)) == TrialSignup.NoTriesWords && site.Count(TrialSite.VerifyPath) == verifies, "no tries left: the code is still sent");
                    var spent = new TrialStartClient(http, site.Base).VerifyAsync(s2b.RequestId, Code, CancellationToken.None).GetAwaiter().GetResult();
                    Check(spent.Kind == TrialStartKind.WrongCode && spent.TriesLeft == 0 && spent.Status == 403, "made-up site: no tries left does not refuse the right code as the website does");
                    Check(Run(s2b.SendAgainAsync(CancellationToken.None)) == null && s2b.TriesLeft == null && Run(s2b.VerifyAsync(Code, CancellationToken.None)) == null && s2b.Done,
                          "no tries left: Send a new code does not start the tries again");
                    Check(TrialSignup.NoTriesWords.Contains(TrialSignup.NewCodeLink) && TrialSignup.ExpiredCodeWords.Contains(TrialSignup.NewCodeLink), "words: Send a new code is not named");

                    // 2c. a request over a day old: /phone answers 404 expired_code; setup starts a new request (/start)
                    var s2c = New();
                    Run(s2c.SendCodeAsync(pat, CancellationToken.None));
                    var oldId = s2c.RequestId;
                    var starts = site.Count(TrialSite.StartPath);
                    site.Ahead = TimeSpan.FromHours(25);
                    Check(Run(s2c.SendAgainAsync(CancellationToken.None)) == null && site.LastStatus(TrialSite.PhonePath) == 404 && site.Count(TrialSite.StartPath) == starts + 1 &&
                          s2c.RequestId != oldId && s2c.CodeSent && !s2c.NeedsHelp, "a day-old request: /phone's 404 does not lead to a new /start");
                    Check(Run(s2c.VerifyAsync(Code, CancellationToken.None)) == null && s2c.Done, "a day-old request: the new request's code does not give the key");
                    site.Ahead = TimeSpan.Zero;

                    // 2d. the code's length is the Twilio Verify service's setting (the website's README asks for 4; Twilio's
                    // default is 6) and the website takes 4 to 10 digits: setup takes what the website takes
                    site.TextedCode = "482193";
                    var s2d = New();
                    Run(s2d.SendCodeAsync(pat, CancellationToken.None));
                    Check(Run(s2d.VerifyAsync("482 193", CancellationToken.None)) == null && s2d.Done && (string)site.LastBody(TrialSite.VerifyPath)["code"] == "482193",
                          "a 6-digit code (Twilio's default length) can't be typed into setup");
                    site.TextedCode = Code;
                    Check(!TrialSignup.CodeWords.Contains("4") && !TrialSignup.WrongCodeTriesWords(2).Contains("4 digits"), "words: a code length is promised that the Twilio setting decides");

                    // 3. a number that can't get texts, then a different number
                    var s3 = New();
                    site.StartError = "sms_failed";
                    Check(Run(s3.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.SmsFailedWords && !s3.NeedsHelp && !s3.CodeSent, "no texts: not said, or it ends the registration");
                    site.StartError = null;
                    Check(Run(s3.ChangeNumberAsync("330 555 0199", CancellationToken.None)) == null && s3.CodeSent && (string)site.LastBody("/api/trial/start")["phone"] == "330 555 0199",
                        "different number: the new number is not sent");
                    var before = s3.RequestId;
                    Check(Run(s3.ChangeNumberAsync("330 555 0142", CancellationToken.None)) == null && s3.RequestId == before &&
                          (string)site.LastBody("/api/trial/phone")["phone"] == "330 555 0142" && (string)site.LastBody("/api/trial/phone")["requestId"] == before,
                        "different number: the change is not sent with the request, or the same request id is not kept");
                    Check(Run(s3.VerifyAsync(Code, CancellationToken.None)) == null && s3.Done && s3.Contact.Phone == "330 555 0142", "different number: the code for the new number does not give the key");

                    // 3b. the website's other start errors: phone_invalid (Twilio refused the number) and too_many_codes (429)
                    var s3b = New();
                    site.StartError = "phone_invalid";
                    Check(Run(s3b.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.PhoneInvalidWords && !s3b.NeedsHelp && site.LastStatus(TrialSite.StartPath) == 400, "phone_invalid: not said");
                    site.StartError = "too_many_codes";
                    Check(Run(s3b.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.TooManyCodesWords && !s3b.NeedsHelp && site.LastStatus(TrialSite.StartPath) == 429, "too_many_codes (429): not said");
                    site.StartError = null;

                    // 3c. the website's limits (lib\trial.js): /phone allows 3 calls per request a day ("phone-change"), and
                    // every Send a new code to the same number counts. After 3, /phone is 429 to every number; setup then
                    // starts a new request through /start, which has no such count.
                    site.Limits = true;
                    var s3c = New();
                    Run(s3c.SendCodeAsync(pat, CancellationToken.None));
                    var firstId = s3c.RequestId;
                    Check(Run(s3c.ChangeNumberAsync("330 555 0199", CancellationToken.None)) == null && Run(s3c.ChangeNumberAsync("330 555 0142", CancellationToken.None)) == null &&
                          Run(s3c.ChangeNumberAsync("330 555 0100", CancellationToken.None)) == null && s3c.RequestId == firstId, "limits: 3 number changes are not allowed on one request");
                    var startsC = site.Count(TrialSite.StartPath);
                    Check(Run(s3c.SendAgainAsync(CancellationToken.None)) == null && site.LastStatus(TrialSite.PhonePath) == 429 && site.Count(TrialSite.StartPath) == startsC + 1 &&
                          s3c.RequestId != firstId && s3c.CodeSent && !s3c.NeedsHelp, "limits: Send a new code after 3 changes is stuck on /phone's 429 (no new request through /start)");
                    Check(Run(s3c.VerifyAsync(Code, CancellationToken.None)) == null && s3c.Done, "limits: the new request's code does not give the key");
                    // the same number 3 times in the hour (the /start code counts): the 4th is refused by /phone and /start;
                    // the request is kept (its last code can still be typed); a different number then goes on through /start
                    site.Limits = true;
                    var s3d = New();
                    Run(s3d.SendCodeAsync(pat, CancellationToken.None));
                    Check(Run(s3d.SendAgainAsync(CancellationToken.None)) == null && Run(s3d.SendAgainAsync(CancellationToken.None)) == null, "limits: 2 new codes to the same number are refused");
                    var keptId = s3d.RequestId;
                    var startsD = site.Count(TrialSite.StartPath);
                    Check(Run(s3d.SendAgainAsync(CancellationToken.None)) == TrialSignup.TooManyCodesWords && site.LastStatus(TrialSite.PhonePath) == 429 &&
                          site.Count(TrialSite.StartPath) == startsD + 1 && site.LastStatus(TrialSite.StartPath) == 429 && s3d.RequestId == keptId && s3d.CodeSent && !s3d.NeedsHelp &&
                          s3d.Contact.Phone == "330 555 0100", "limits: a 4th code to one number in the hour is not said, or the request with a code already texted is dropped");
                    Check(Run(s3d.ChangeNumberAsync("330 555 0199", CancellationToken.None)) == null && site.LastStatus(TrialSite.PhonePath) == 429 && site.LastStatus(TrialSite.StartPath) == 200 &&
                          s3d.RequestId != keptId && s3d.Contact.Phone == "330 555 0199" && (string)site.LastBody(TrialSite.StartPath)["phone"] == "330 555 0199",
                          "limits: a different number after the changes are used up is stuck on /phone's 429");
                    Check(Run(s3d.VerifyAsync(Code, CancellationToken.None)) == null && s3d.Done, "limits: the different number's code does not give the key");
                    site.Limits = false;
                    Check(!TrialSignup.TooManyCodesWords.Contains("Use a different number,") && TrialSignup.TooManyCodesWords.Contains(LicenseWords.Phone),
                          "words: too_many_codes promises a different number helps (the website's per-computer and per-address limits block it too)");

                    // 4. the site closed (403), down, crashed (500 server_error), a bug of ours (400 bad_request), this PC
                    // already had its trial (403 trial_used): help screen, no download
                    var s4 = New();
                    site.StartError = "closed";
                    Check(Run(s4.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.HelpWords && s4.NeedsHelp && site.LastStatus(TrialSite.StartPath) == 403, "closed: the help screen is not asked for");
                    site.StartError = null;
                    var crashed = New();
                    site.Crash = true;
                    Check(Run(crashed.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.HelpWords && crashed.NeedsHelp && site.LastStatus(TrialSite.StartPath) == 500, "server_error: the help screen is not asked for");
                    site.Crash = false;
                    var badId = new TrialSignup(new TrialStartClient(http, site.Base), "NOT-A-PC-ID", "0.1.12");
                    Check(Run(badId.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.HelpWords && badId.NeedsHelp && site.LastStatus(TrialSite.StartPath) == 400, "bad_request: the help screen is not asked for");
                    var s5 = New();
                    Run(s5.SendCodeAsync(pat, CancellationToken.None));
                    site.EndTrial(Pc);
                    Check(Run(s5.VerifyAsync(Code, CancellationToken.None)) == TrialSignup.TrialUsedWords && s5.NeedsHelp && !s5.Done && site.LastStatus(TrialSite.VerifyPath) == 403,
                          "trial_used: the help screen is not asked for");
                    Check(TrialSignup.TrialUsedWords.Contains(LicenseWords.Phone) && TrialSignup.TrialUsedWords.Contains(LicenseWords.Email), "trial_used: DeepCarve's phone and email are not in the words");
                    site.EndTrial(null);
                    var down = new TrialSignup(new TrialStartClient(http, FakeSite.ClosedPort()), Pc, "0.1.12");
                    Check(Run(down.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.HelpWords && down.NeedsHelp, "site down: the help screen is not asked for");
                    Check(TrialSignup.HelpWords.Contains(LicenseWords.Phone) && TrialSignup.HelpWords.Contains(LicenseWords.Email), "help: DeepCarve's phone and email are not in the words");
                    int sources = 0;
                    var flow = new SetupFlow
                    {
                        Folder = Path.Combine(root, "download-none"),
                        Register = c => Task.FromResult(new Registration { Done = false, NeedsHelp = down.NeedsHelp, Message = TrialSignup.HelpWords }),
                        Source = () => { sources++; return null; },
                    };
                    var o = flow.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Check(!o.Ok && o.Step == SetupStep.Register && o.NeedsHelp && o.Message == TrialSignup.HelpWords && sources == 0 && !Directory.Exists(flow.Folder),
                        "site down: something was looked for or downloaded, or the help screen is not asked for");

                    // 5. a download link with the key: used instead of the releases repo, checked by its SHA-256, through
                    // redirects (https only), and installed only when it is the Trial (it carries the trial gate)
                    var trialZip = Zip("DeepCarve/DeepCarve.dll", "DeepCarve/DeepCarveLicense.dll");
                    var fullZip = Zip("DeepCarve/DeepCarve.dll", "DeepCarve/DeepCarveFiles.exe");
                    var linkHttp = LinkReleaseSource.MakeHttp();   // as setup: no redirects followed by the client itself
                    void Offer(byte[] file, string path = "/files/DeepCarveSetup-Trial.exe")
                    {
                        site.File = file;
                        site.Download = new JObject { ["url"] = site.Base + path, ["sha256"] = VerifiedDownload.Sha256Hex(file), ["size"] = file.Length, ["version"] = "0.1.12" };
                    }
                    var dl = Path.Combine(root, "download-link");
                    Directory.CreateDirectory(dl);
                    var got = Path.Combine(dl, "DeepCarveSetup-0.1.12.exe");
                    SetupFlow.Outcome Linked(out int asked)
                    {
                        var s6 = New();
                        Run(s6.SendCodeAsync(pat, CancellationToken.None));
                        Run(s6.VerifyAsync(Code, CancellationToken.None));
                        int n6 = 0;
                        var linked = new SetupFlow
                        {
                            Folder = dl,
                            Register = c => Task.FromResult(s6.ToRegistration(linkHttp)),
                            Source = () => { n6++; return null; },
                            OpenDownload = f => SetupPayload.FromZipFile(f),
                        };
                        var outcome = linked.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
                        asked = n6;
                        return outcome;
                    }
                    Offer(trialZip);
                    o = Linked(out sources);
                    Check(o.Ok && sources == 0 && File.Exists(got) && File.ReadAllBytes(got).SequenceEqual(trialZip),
                        "link: the linked Trial was not downloaded and checked, or the releases repo was asked (" + o.Message + ")");
                    // Try again after a failed download (the key kept in this run): the website's link is GitHub's signed
                    // address, which runs out within minutes, so setup's own download is used then when it has one
                    var s10 = New();
                    Run(s10.SendCodeAsync(pat, CancellationToken.None));
                    Run(s10.VerifyAsync(Code, CancellationToken.None));
                    var firstReg = s10.ToRegistration(linkHttp);
                    var againReg = s10.ToRegistration(linkHttp);
                    Check(firstReg.Download != null && againReg.Done && againReg.Download == null && againReg.RequiredFile == TrialSignup.GateFile,
                          "link: Try again uses the website's link again (it runs out) though setup has its own download");
                    var s11 = New();
                    Run(s11.SendCodeAsync(pat, CancellationToken.None));
                    Run(s11.VerifyAsync(Code, CancellationToken.None));
                    Check(s11.ToRegistration(linkHttp, false).Download != null && s11.ToRegistration(linkHttp, false).Download != null,
                          "link: Try again without a download of setup's own drops the website's link (the only way left)");
                    // the website's link to a Full build: deleted, nothing installed, the help screen (review, 2026-12-11)
                    Offer(fullZip, "/files/DeepCarveSetup.exe");
                    o = Linked(out sources);
                    Check(!o.Ok && o.NeedsHelp && o.Message == TrialSignup.WrongBuildWords && o.Payload == null && !File.Exists(got) && sources == 0,
                        "link: a download without the trial gate (a Full build) is installed (" + o.Message + ")");
                    // a redirect first (GitHub release files, CDNs): followed, at most MaxRedirects, and only to https or this PC
                    Offer(trialZip, "/go/2");
                    o = Linked(out sources);
                    Check(o.Ok && File.ReadAllBytes(got).SequenceEqual(trialZip) && site.Count("/go/0") == 1, "link: a link that redirects first does not download (" + o.Message + ")");
                    Offer(trialZip, "/loop");
                    o = Linked(out sources);
                    Check(!o.Ok && o.Message == SetupFlow.DownloadFailedWords && site.Count("/loop") == LinkReleaseSource.MaxRedirects + 1, "link: a link that redirects without end is followed (" + site.Count("/loop") + " times)");
                    Offer(trialZip, "/away");
                    o = Linked(out sources);
                    Check(!o.Ok && o.Message == SetupFlow.DownloadFailedWords, "link: a redirect to a plain-http address off this PC is followed");
                    // a file that does not match its SHA-256
                    Offer(trialZip);
                    var same = (byte[])trialZip.Clone(); same[same.Length - 1] ^= 0x55;
                    site.Download = new JObject { ["url"] = site.Base + "/files/DeepCarveSetup-Trial.exe", ["sha256"] = VerifiedDownload.Sha256Hex(trialZip), ["size"] = trialZip.Length, ["version"] = "0.1.12" };
                    site.File = same;
                    o = Linked(out sources);
                    Check(!o.Ok && o.Message == SetupFlow.MismatchWords, "link: a file that does not match its SHA-256 is taken");
                    // no link: the trial releases (the setup's own source), and the gate is required there too
                    site.Download = null;
                    var s8 = New();
                    Run(s8.SendCodeAsync(pat, CancellationToken.None));
                    Run(s8.VerifyAsync(Code, CancellationToken.None));
                    var noLink = s8.ToRegistration(linkHttp);
                    Check(noLink.Done && noLink.Download == null && noLink.RequiredFile == TrialSignup.GateFile, "no link: the releases repo is not used, or the gate is not required");
                    var noSource = s8.ToRegistration(linkHttp, false);
                    Check(!noSource.Done && noSource.NeedsHelp && noSource.Message == TrialSignup.NoDownloadWords, "no link and no download of setup's own: the help screen is not asked for");
                    // the website's link as it gives it today (no size): setup's own download, not the link
                    site.Download = new JObject { ["url"] = site.Base + "/files/DeepCarveSetup-Trial.exe", ["sha256"] = VerifiedDownload.Sha256Hex(trialZip), ["version"] = "0.1.12" };
                    var s9 = New();
                    Run(s9.SendCodeAsync(pat, CancellationToken.None));
                    Run(s9.VerifyAsync(Code, CancellationToken.None));
                    Check(s9.Done && s9.Download == null, "link: the website's link without a size is used");
                    site.Download = new JObject { ["url"] = "http://example.invalid/x.exe", ["sha256"] = VerifiedDownload.Sha256Hex(trialZip), ["size"] = trialZip.Length, ["version"] = "0.1.12" };
                    var s7 = New();
                    Run(s7.SendCodeAsync(pat, CancellationToken.None));
                    Run(s7.VerifyAsync(Code, CancellationToken.None));
                    Check(s7.Done && s7.Download == null, "link: a plain-http link off this PC is used");
                    Check(site.Twilio == 0, "nothing here may text anyone");
                }
            }
            catch (Exception ex) { fails.Add("stopped: " + ex.GetType().Name + ": " + ex.Message); }
            finally { try { Directory.Delete(root, true); } catch { } }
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
        /// A made-up deepcarve.design on 127.0.0.1: the three trial calls answered as the real site's code answers them
        /// (deepcarve.design lib\trial.js, lib\handler.js, lib\keys.js), and one download. Its clock can be moved on
        /// (<see cref="Ahead"/>) for codes that run out (10 minutes) and requests over a day old.
        /// </summary>
        private sealed class FakeSite : IDisposable
        {
            private sealed class Req { public string Id, Phone, MachineId; public DateTime CreatedAt, CodeSentAt; public int Tries; public bool Verified; }
            private const int CodeTries = 3;
            private static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(10), RequestLife = TimeSpan.FromDays(1);
            private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly RSA _rsa;
            private readonly List<KeyValuePair<string, JObject>> _calls = new List<KeyValuePair<string, JObject>>();
            private readonly Dictionary<string, int> _lastStatus = new Dictionary<string, int>();
            private readonly Dictionary<string, Req> _requests = new Dictionary<string, Req>();
            private volatile bool _stop;
            private volatile string _ended;
            private int _ids;
            public string Base { get; }
            /// <summary>What Twilio would say on a send (phone_invalid, too_many_codes, sms_failed), or "closed" (TRIAL_CLOSED).</summary>
            public volatile string StartError;
            public volatile string SignFor, SignKey;
            /// <summary>Every trial call throws inside the site: 500 server_error (lib\handler.js).</summary>
            public volatile bool Crash, Forge;
            public volatile JObject Download;
            public volatile byte[] File;
            /// <summary>The code the made-up Twilio texts (4 digits by default; the Twilio service may be set to 4-10).</summary>
            public volatile string TextedCode = Code;
            private readonly Dictionary<string, List<DateTime>> _events = new Dictionary<string, List<DateTime>>();
            private bool _limits;
            /// <summary>The website's rate limits (lib\trial.js limited / sendCode / phone): off by default, since the other
            /// cases start many requests from this one PC; set it to start them from none counted.</summary>
            public bool Limits { get { lock (_requests) return _limits; } set { lock (_requests) { _limits = value; _events.Clear(); } } }
            /// <summary>How far the site's clock is ahead of this PC's.</summary>
            public TimeSpan Ahead { get; set; }
            /// <summary>Always 0: this made-up site never texts (the real one does, through Twilio).</summary>
            public int Twilio => 0;

            public FakeSite(RSA rsa)
            {
                _rsa = rsa;
                _listener.Start();
                Base = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
                Task.Run(Loop);
            }

            /// <summary>An address on this PC where nothing listens (the site "down").</summary>
            public static string ClosedPort()
            {
                var l = new TcpListener(IPAddress.Loopback, 0);
                l.Start();
                var port = ((IPEndPoint)l.LocalEndpoint).Port;
                l.Stop();
                return "http://127.0.0.1:" + port;
            }

            /// <summary>This PC's trial ran out or was revoked (verify then answers trial_used); null: none.</summary>
            public void EndTrial(string machineId) => _ended = machineId;

            public int Count(string path) { lock (_calls) return _calls.Count(c => c.Key == path); }
            public JObject LastBody(string path) { lock (_calls) return _calls.LastOrDefault(c => c.Key == path).Value; }
            public int LastStatus(string path) { lock (_calls) return _lastStatus.TryGetValue(path, out var v) ? v : 0; }

            private DateTime Now => DateTime.UtcNow + Ahead;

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

            // lib\keys.js normalizePhone, written again here from the website's code (not the client's copy)
            private static string Phone(JToken t)
            {
                if (t == null || t.Type != JTokenType.String) return null;
                var input = (string)t;
                bool plus = input.Trim().StartsWith("+", StringComparison.Ordinal);
                var digits = new string(input.Where(ch => ch >= '0' && ch <= '9').ToArray());
                string e;
                if (plus) e = "+" + digits;
                else if (digits.Length == 10) e = "+1" + digits;
                else if (digits.Length == 11 && digits[0] == '1') e = "+" + digits;
                else return null;
                return System.Text.RegularExpressions.Regex.IsMatch(e, @"^\+[1-9][0-9]{7,14}$") ? e : null;
            }

            // lib\trial.js str(): a string, trimmed, cut to max; anything else ""
            private static string Str(JToken t, int max = 200)
            {
                if (t == null || t.Type != JTokenType.String) return "";
                var v = ((string)t).Trim();
                return v.Length > max ? v.Substring(0, max) : v;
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
                    foreach (var l in lines) if (l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(l.Substring(15).Trim(), out length);
                    var bytes = new byte[length];
                    for (int read = 0; read < length;) { int k = s.Read(bytes, read, length - read); if (k <= 0) break; read += k; }
                    JObject body = null;
                    try { if (length > 0) body = JObject.Parse(Encoding.UTF8.GetString(bytes)); } catch (JsonException) { }
                    lock (_calls) _calls.Add(new KeyValuePair<string, JObject>(path, body));

                    if (path.StartsWith("/files/", StringComparison.Ordinal) && File != null) { Send(s, 200, "application/octet-stream", File); return; }
                    // redirects: /go/2 -> /go/1 -> /go/0 -> the file; /loop -> /loop; /away -> plain http off this PC
                    if (path.StartsWith("/go/", StringComparison.Ordinal))
                    {
                        int.TryParse(path.Substring(4), out var left);
                        Redirect(s, left > 0 ? "/go/" + (left - 1) : Base + "/files/DeepCarveSetup-Trial.exe");
                        return;
                    }
                    if (path == "/loop") { Redirect(s, "/loop"); return; }
                    if (path == "/away") { Redirect(s, "http://example.invalid/DeepCarveSetup-Trial.exe"); return; }
                    if (path != TrialSite.StartPath && path != TrialSite.PhonePath && path != TrialSite.VerifyPath) { Json(s, 404, new JObject { ["error"] = "not_found" }); return; }
                    // lib\handler.js: POST + a JSON object, else bad_request; a throw is 500 server_error
                    int status; JObject answer;
                    if (parts[0] != "POST") { status = 405; answer = Err("bad_request"); }
                    else if (body == null) { status = 400; answer = Err("bad_request"); }
                    else if (Crash) { status = 500; answer = Err("server_error"); }
                    else lock (_requests) answer = Answer(path, body, out status);
                    lock (_calls) _lastStatus[path] = status;
                    Json(s, status, answer);
                }
            }

            private static JObject Err(string error, int? triesLeft = null)
            {
                var o = new JObject { ["error"] = error };
                if (triesLeft.HasValue) o["triesLeft"] = triesLeft.Value;
                return o;
            }

            // what Twilio's send would say: "sent" or one of the start errors
            private string Texted() => StartError == null || StartError == "closed" ? "sent" : StartError;

            // lib\trial.js limited(): at max events in the window -> limited (nothing added), else one event added
            private bool Limited(string bucket, int max, TimeSpan window)
            {
                if (!_limits) return false;
                var t = Now;
                if (!_events.TryGetValue(bucket, out var l)) _events[bucket] = l = new List<DateTime>();
                if (l.Count(x => x >= t - window) >= max) return true;
                l.Add(t);
                return false;
            }

            // lib\trial.js sendCode(): 3 per number an hour, 10 per IP an hour, 6 per PC a day, then Twilio
            private string SendCode(string phone, string machineId)
            {
                if (Limited("code:phone:" + phone, 3, TimeSpan.FromHours(1))) return "too_many_codes";
                if (Limited("code:ip:127.0.0.1", 10, TimeSpan.FromHours(1))) return "too_many_codes";
                if (Limited("code:machine:" + machineId, 6, TimeSpan.FromDays(1))) return "too_many_codes";
                return Texted();
            }

            /// <summary>lib\trial.js start / phone / verify.</summary>
            private JObject Answer(string path, JObject body, out int status)
            {
                var now = Now;
                status = 200;
                if (path == TrialSite.StartPath)
                {
                    if (StartError == "closed") { status = 403; return Err("closed"); }
                    var email = Str(body["email"], 254).ToLowerInvariant();
                    var machineId = body["machineId"]?.Type == JTokenType.String ? (string)body["machineId"] : null;
                    if (Str(body["firstName"], 100).Length == 0 || Str(body["lastName"], 100).Length == 0 ||
                        !System.Text.RegularExpressions.Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$") ||
                        machineId == null || !System.Text.RegularExpressions.Regex.IsMatch(machineId, "^[0-9a-f]{64}$"))
                    { status = 400; return Err("bad_request"); }
                    var phone = Phone(body["phone"]);
                    if (phone == null) { status = 400; return Err("phone_invalid"); }
                    var sent = SendCode(phone, machineId);
                    if (sent != "sent") { status = sent == "too_many_codes" ? 429 : 400; return Err(sent); }
                    var r = new Req { Id = "req-" + Interlocked.Increment(ref _ids), Phone = phone, MachineId = machineId, CreatedAt = now, CodeSentAt = now };
                    _requests[r.Id] = r;
                    return new JObject { ["requestId"] = r.Id };
                }
                if (path == TrialSite.PhonePath)
                {
                    if (StartError == "closed") { status = 403; return Err("closed"); }
                    _requests.TryGetValue(Str(body["requestId"], 64), out var r);
                    if (r == null || r.Verified || now - r.CreatedAt > RequestLife) { status = 404; return Err("expired_code"); }
                    var phone = Phone(body["phone"]);
                    if (phone == null) { status = 400; return Err("phone_invalid"); }
                    // counted before the text is sent, as the website does (a send that fails still counts)
                    if (Limited("phone-change:" + r.Id, 3, TimeSpan.FromDays(1))) { status = 429; return Err("too_many_codes"); }
                    var sent = SendCode(phone, r.MachineId);
                    if (sent != "sent") { status = sent == "too_many_codes" ? 429 : 400; return Err(sent); }
                    r.Phone = phone; r.CodeSentAt = now; r.Tries = 0;
                    return new JObject { ["requestId"] = r.Id };   // the same id
                }
                // verify
                {
                    _requests.TryGetValue(Str(body["requestId"], 64), out var r);
                    var code = Str(body["code"], 10);
                    if (r == null || now - r.CodeSentAt > CodeLife) { status = 410; return Err("expired_code"); }
                    if (!r.Verified)
                    {
                        if (r.Tries >= CodeTries) { status = 403; return Err("wrong_code", 0); }
                        if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[0-9]{4,10}$")) { status = 400; return Err("wrong_code", CodeTries - r.Tries); }
                        if (code != TextedCode) { r.Tries++; status = 403; return Err("wrong_code", Math.Max(0, CodeTries - r.Tries)); }
                        r.Verified = true;
                    }
                    if (_ended != null && _ended == r.MachineId) { status = 403; return Err("trial_used"); }
                    var t = DateTime.UtcNow;   // the signed answer on this PC's clock (TrialStore checks it against it)
                    var payload = new JObject
                    {
                        ["format"] = 1, ["kind"] = "trial", ["licenseKey"] = SignKey ?? Key, ["machineId"] = SignFor ?? r.MachineId,
                        ["subscription"] = new JObject { ["active"] = true, ["ends"] = SignedAnswer.Stamp(t.AddDays(30)) },
                        ["offlineDays"] = 7, ["issued"] = SignedAnswer.Stamp(t), ["expires"] = SignedAnswer.Stamp(t.AddDays(7)),
                    }.ToString(Formatting.None);
                    var sig = Convert.ToBase64String(_rsa.SignData(Encoding.UTF8.GetBytes(Forge ? payload + " " : payload), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
                    return new JObject { ["key"] = Key, ["payload"] = payload, ["signature"] = sig, ["download"] = Download == null ? JValue.CreateNull() : (JToken)Download };
                }
            }

            private static void Redirect(Stream s, string location)
            {
                var head = Encoding.ASCII.GetBytes("HTTP/1.1 302 Found\r\nLocation: " + location + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                try { s.Write(head, 0, head.Length); s.Flush(); } catch { /* the client went away */ }
            }

            private static void Json(Stream s, int status, JObject o) => Send(s, status, "application/json", Encoding.UTF8.GetBytes(o.ToString(Formatting.None)));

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
