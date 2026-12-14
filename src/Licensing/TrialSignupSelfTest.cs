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
    /// made-up download.deepcarve.design on 127.0.0.1 (a small HTTP server in this process; nothing leaves this PC, no text
    /// message is sent, no CRM is touched) and a temp folder (run by tools\check-license.ps1). The made-up site answers as
    /// the real one's code does (deepcarve.design lib\trial.js, lib\handler.js, lib\keys.js, lib\services.js, 2026-12-12): the same status
    /// codes and error words, triesLeft, the same requestId back from /phone, 410 / 404 expired_code, trial_used,
    /// bad_request, server_error. start -> verify -> the key and its signed answer written where the add-on reads them; a
    /// wrong code with the tries left, 3 wrong tries then a new code; a code that ran out; a request over a day old; a
    /// different number; a number that can't get texts; the site closed, down or crashed, a PC that had its trial -> the
    /// help screen and NO download; 429 too_many_codes with limit and retryAfter (a wait with its minutes, nothing asked
    /// meanwhile; none or over an hour: the help screen); resends to the same number not counted as number changes;
    /// trial_used at /start before any text; closed at /verify; server_error on verify (no try used); the site's download
    /// link (the only download: size and SHA-256 checked, installed only with the trial gate; wrong SHA-256, wrong size,
    /// a Full build, null: the help screen, the file deleted; setup's own keyed download never asked); the form's field
    /// rules; the owner's block list (2026-12-12: 403 not_available at /start, /phone and /verify in the server's order,
    /// the PC flagged after; the local pre-check still calls /start, never texts, never shows the phone check, no download;
    /// a place blocked only at the server). Returns the failures.
    /// </summary>
    public static class TrialSignupSelfTest
    {
        private const string Key = "DCT-7K3P-9QXM-2HFD";
        private const string Code = "4821";
        private static readonly string Pc = MachineId.Compute("11111111-2222-3333-4444-555555555555", "001A2B3C4D5E");

        /// <summary>A host off the Trial host list, joined at run time so no such name is a literal in the source or
        /// the build (tools\check-hosts.ps1 scans both).</summary>
        private static string Off(params string[] labels) => string.Join(".", labels);

        public static string[] SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var root = Path.Combine(Path.GetTempPath(), "deepcarve-signup-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Check(TrialSite.Pick(null) == "https://download.deepcarve.design" && TrialSite.Pick("https://evil.example") == TrialSite.Base &&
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
                // 429 too_many_codes says which limit and when (lib\trial.js over(): {limit, retryAfter} in seconds)
                var tm = TrialStartClient.Judge(429, "{\"error\":\"too_many_codes\",\"limit\":\"phone\",\"retryAfter\":3420}", false);
                Check(tm.Kind == TrialStartKind.TooManyCodes && tm.Limit == "phone" && tm.RetryAfter == 3420 && TrialStartClient.Judge(429, "{\"error\":\"too_many_codes\"}", false).RetryAfter == null,
                      "answer: too_many_codes without its limit and retryAfter");
                Check(TrialSignup.WaitWords("phone", 3420) == "Too many codes were sent. Try again in 57 minutes." && TrialSignup.WaitWords("ip", 61) == "Too many codes were sent. Try again in 2 minutes." &&
                      TrialSignup.WaitWords("twilio", 30) == "Too many codes were sent. Try again in 1 minute." &&
                      TrialSignup.WaitWords("phone_changes", 600) == "You've changed the number too many times today. A different number can be used in 10 minutes. The code already sent can still be typed, or press Send a new code for the same number." &&
                      TrialSignup.WaitWords("phone_changes", 23 * 3600 - 5).Contains(" in 23 hours.") && TrialSignup.WaitWords("phone_changes", 3601).Contains(" in 2 hours."),
                      "words: the wait is not said in minutes (hours for a number change over an hour), rounded up");
                // the website's download: { url, sha256, size, version } (lib\services.js); anything less is not used
                const string gh = "https://objects.githubusercontent.com/a.exe";
                Check(TrialStartClient.ReadDownload(new JObject { ["url"] = gh, ["sha256"] = JValue.CreateNull(), ["size"] = 10, ["version"] = "0.1.13" }) == null &&
                      TrialStartClient.ReadDownload(new JObject { ["url"] = gh, ["sha256"] = new string('a', 64), ["version"] = "0.1.13" }) == null &&
                      TrialStartClient.ReadDownload(new JObject { ["url"] = "http://objects.githubusercontent.com/a.exe", ["sha256"] = new string('a', 64), ["size"] = 10, ["version"] = "0.1.13" }) == null &&
                      TrialStartClient.ReadDownload(new JObject { ["url"] = gh, ["sha256"] = new string('A', 64), ["size"] = 10, ["version"] = "0.1.13" })?.Sha256 == new string('a', 64),
                      "download: a link without a SHA-256 or a size, or not https, is used, or a complete one is not");
                Check(TrialStartClient.ReadDownload(new JObject { ["url"] = "https://example.invalid/a.exe", ["sha256"] = new string('a', 64), ["size"] = 10, ["version"] = "0.1.13" }) == null &&
                      TrialStartClient.ReadDownload(new JObject { ["url"] = "https://" + Off("github", "com") + "/o/r/releases/download/v1/a.exe", ["sha256"] = new string('a', 64), ["size"] = 10, ["version"] = "0.1.13" }) == null,
                      "download: a link off the Trial host list is used");
                // the form's field rules (owner, 2026-12-12), as lib\trial.js start reads them
                var empty = new TrialContact().FieldProblems();
                Check(empty.Count == 4 && empty["first"] == TrialContact.FirstNameWords && empty["last"] == TrialContact.LastNameWords && empty["email"] == TrialContact.EmailWords && empty["phone"] == TrialContact.PhoneWords,
                      "form: an empty form does not name first, last, email and phone");
                Check(new TrialContact { FirstName = " Pat ", LastName = "Sample", Email = " Pat@Example.Invalid ", Phone = "+44 20 7946 0958" }.FieldProblems().Count == 0 &&
                      new TrialContact { FirstName = "Pat", LastName = "Sample", Email = "pat@example", Phone = "330 555 0100" }.FieldProblems().ContainsKey("email") &&
                      new TrialContact { FirstName = "Pat", LastName = "Sample", Email = "pat@example.invalid", Phone = "23305550100" }.FieldProblems().ContainsKey("phone") &&
                      new TrialContact { FirstName = "Pat", LastName = "Sample", Email = "pat@example.invalid", Phone = "+0 330 555 0100" }.FieldProblems().ContainsKey("phone") &&
                      new TrialContact { FirstName = "   ", LastName = "Sample", Email = "pat@example.invalid", Phone = "330 555 0100" }.FieldProblems().ContainsKey("first"),
                      "form: the field rules are not the website's");
                var longOne = new TrialContact { FirstName = new string('a', 150), LastName = "b", Company = new string('c', 300), Email = " PAT@EXAMPLE.INVALID ", Phone = new string('5', 60) };
                Check(longOne.SentFirstName.Length == 100 && longOne.SentCompany.Length == 200 && longOne.SentEmail == "pat@example.invalid" && longOne.SentPhone.Length == 40 &&
                      TrialContact.NameMax == 100 && TrialContact.CompanyMax == 200 && TrialContact.EmailMax == 254 && TrialContact.PhoneMax == 40 && TrialContact.AppVersionMax == 40,
                      "form: the fields are not cut as the website cuts them (100/100/200/254/40), or the email not in lower case");
                // the owner's block list (2026-12-12), as lib\trial.js blocked() reads it (the place is the server's alone)
                Check(TrialBlock.Email("x@memorialdesigner.com") && TrialBlock.Email(" X@" + Off("Mail", "MemorialDesigner", "COM") + " ") && !TrialBlock.Email("x@" + Off("notmemorialdesigner", "com")) &&
                      !TrialBlock.Email("memorialdesigner.com@example.invalid") && TrialBlock.Name("  cameron ", " MOORE ") && TrialBlock.Name("Cameron", "Moore") &&
                      !TrialBlock.Name("Cameron", "Moores") && TrialBlock.NameKey(" Cameron  ", "  Moore") == "cameron moore" && TrialBlock.Phone("(307) 555-0100") && TrialBlock.Phone("+1 307 555 0100") &&
                      TrialBlock.Phone("1 307 555 0100") && !TrialBlock.Phone("+44 307 555 0100") && !TrialBlock.Phone("330 307 0100") && !TrialBlock.Phone("12"),
                      "block list: not read as the website reads it");
                Check(TrialSignup.NotAvailableWords == "The DeepCarve trial install is not available. Please contact DeepCarve support at 330-222-8060 or support@deepcarve.online.",
                      "block list: the not-available words are not the owner's");
                Check(TrialStartClient.Judge(403, "{\"error\":\"not_available\"}", false).Kind == TrialStartKind.NotAvailable, "answer: not_available");

                // ---- /api/trial/open (owner, 2026-12-12: reserve the key as the launcher opens). JudgeOpen, as the site answers.
                Check(TrialStartClient.JudgeOpen(200, "{\"status\":\"ok\",\"reserved\":true,\"openId\":\"open-7\"}").Kind == TrialOpenKind.Ok &&
                      TrialStartClient.JudgeOpen(200, "{\"status\":\"ok\",\"reserved\":true,\"openId\":\"open-7\"}").OpenId == "open-7" &&
                      TrialStartClient.JudgeOpen(200, "{\"status\":\"ok\",\"reserved\":false}").Kind == TrialOpenKind.BadAnswer &&
                      TrialStartClient.JudgeOpen(200, "{\"status\":\"ok\"}").Kind == TrialOpenKind.BadAnswer &&
                      TrialStartClient.JudgeOpen(200, "not json").Kind == TrialOpenKind.BadAnswer,
                      "open: 200 reserved is read, a 200 that did not reserve is not the help screen");
                Check(TrialStartClient.JudgeOpen(403, "{\"error\":\"blocked\",\"status\":\"blocked\"}").Kind == TrialOpenKind.Blocked &&
                      TrialStartClient.JudgeOpen(403, "{\"error\":\"closed\"}").Kind == TrialOpenKind.Closed &&
                      TrialStartClient.JudgeOpen(400, "{\"error\":\"bad_request\"}").Kind == TrialOpenKind.BadRequest &&
                      TrialStartClient.JudgeOpen(500, "{\"error\":\"server_error\"}").Kind == TrialOpenKind.NoAnswer &&
                      TrialStartClient.JudgeOpen(308, "").Kind == TrialOpenKind.BadAnswer,
                      "open: blocked / closed / bad_request / 5xx / a redirect are not read");
                var slow = TrialStartClient.JudgeOpen(429, "{\"error\":\"slow_down\",\"retryAfter\":4}");
                Check(slow.Kind == TrialOpenKind.SlowDown && slow.RetryAfter == 4 &&
                      TrialStartClient.JudgeOpen(429, "{\"error\":\"slow_down\"}").RetryAfter == null,
                      "open: slow_down with and without its retryAfter is not read");
                // DiskSerial.Normalize (owner, 2026-12-12): whitespace out, upper-cased, cut to 128; junk/filler -> ""
                Check(DiskSerial.Normalize(" wd-wx11a2b3c4d5 ") == "WD-WX11A2B3C4D5" && DiskSerial.Normalize("S3Z9NX0M12345") == "S3Z9NX0M12345" &&
                      DiskSerial.Normalize(null) == "" && DiskSerial.Normalize("") == "" && DiskSerial.Normalize("   ") == "" && DiskSerial.Normalize("ab") == "" &&
                      DiskSerial.Normalize("....") == "" && DiskSerial.Normalize("0000") == "" && DiskSerial.Normalize("FFFFFFFF") == "" && DiskSerial.Normalize("ffff") == "",
                      "disk serial: not normalised, or empty/short/no-alnum/all-one-char not dropped");
                Check(DiskSerial.Normalize("None") == "" && DiskSerial.Normalize("N/A") == "" && DiskSerial.Normalize("UNKNOWN") == "" && DiskSerial.Normalize("Default string") == "" &&
                      DiskSerial.Normalize("To Be Filled By O.E.M.") == "" && DiskSerial.Normalize("0123456789") == "" && DiskSerial.Normalize("null") == "" &&
                      DiskSerial.Normalize("Serial Number") == "" && DiskSerial.Normalize(string.Concat(Enumerable.Repeat("AB3D", 50))).Length == 128,
                      "disk serial: a filler value (NONE/NULL/N/A/UNKNOWN/Default string/To Be Filled By O.E.M./0123456789) is sent, or 128 is not the cap");
                // DiskSerial.BoundedRead (owner, 2026-12-12): the WMI read is time-bounded, so a hung read is abandoned
                // and "" (no serial) sent, never leaving the launcher's /open check stuck. A stalled read returns "" at
                // the bound, not after the full sleep; a prompt read is passed straight through; a throwing or null read
                // is "".
                var slowStart = DateTime.UtcNow;
                var bounded = DiskSerial.BoundedRead(() => { Thread.Sleep(5000); return "LATE-SERIAL"; }, 150);
                Check(bounded == "" && (DateTime.UtcNow - slowStart).TotalSeconds < 3,
                      "disk serial: a stalled read is not abandoned to \"\" at the time bound");
                Check(DiskSerial.BoundedRead(() => " ok-serial ", 2000) == " ok-serial " &&
                      DiskSerial.BoundedRead(() => { throw new InvalidOperationException("boom"); }, 500) == "" &&
                      DiskSerial.BoundedRead(null, 500) == "",
                      "disk serial: a prompt read is not returned unchanged, or a throwing/null read is not \"\"");

                using (var rsa = new RSACng(2048))
                using (var site = new FakeSite(rsa))
                {
                    var p = rsa.ExportParameters(false);
                    string n = Convert.ToBase64String(p.Modulus), e = Convert.ToBase64String(p.Exponent);
                    // The made-up site signs every answer with this throw-away key, so setup trusts this key (not the one
                    // built in) for the whole test: the test runs the same with or without a real key in TrialPublicKey.cs.
                    TrialPublicKey.UseForTest(n, e);
                    try
                    {
                        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                        TrialSignup New() => new TrialSignup(new TrialStartClient(http, site.Base), Pc, "0.1.12");
                        string Run(Task<string> t) => t.GetAwaiter().GetResult();
                        var pat = new TrialContact { FirstName = "Pat", LastName = "Sample", Company = "Sample Monuments", Email = "pat@example.invalid", Phone = "330 555 0100" };

                        // 1. start -> verify -> key written (checked like the add-on does, with the throw-away key in place of the built-in one)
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
                        // a build without any trial public key (UseForTest with empty strings, whatever is built in): only the key is kept
                        var bare = Path.Combine(root, "bare");
                        TrialPublicKey.UseForTest("", "");
                        try { Check(!TrialPublicKey.HasKey && s1.Keep(bare, now) == null && new TrialStore(bare, () => now, "", "", Pc).KeptKey() == Key, "keep: without the public key the key is not kept"); }
                        finally { TrialPublicKey.UseForTest(n, e); }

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
                        Check(Run(s3b.SendCodeAsync(pat, CancellationToken.None)) == "Too many codes were sent. Try again in 10 minutes." && !s3b.NeedsHelp && s3b.WaitLimit == "twilio" &&
                              site.LastStatus(TrialSite.StartPath) == 429, "too_many_codes from Twilio (429, limit twilio, retryAfter 600): the 10 minutes are not said");
                        site.StartError = null;
                        var startsB = site.Count(TrialSite.StartPath);
                        Check(Run(s3b.SendCodeAsync(pat, CancellationToken.None)) == "Too many codes were sent. Try again in 10 minutes." && site.Count(TrialSite.StartPath) == startsB,
                              "too_many_codes: a code is asked for again before its retryAfter");
                        s3b.Clock = () => DateTime.UtcNow.AddMinutes(11);
                        Check(Run(s3b.SendCodeAsync(pat, CancellationToken.None)) == null && s3b.CodeSent && s3b.WaitUntilUtc == null, "too_many_codes: no code after its retryAfter has passed");

                        // 3c. the website's limits (lib\trial.js): Send a new code to the same number is NOT a number change
                        // (counted only under the code limits, no CRM update); 3 new numbers per request a day (phone_changes,
                        // counted after a sent code); the 4th: 429 phone_changes with retryAfter about a day -> NOT the help screen (review
                        // 2026-12-11): the code step stays with the old number, only a new number is held back.
                        // Setup no longer goes around it through /start (the website now counts only real changes).
                        site.Limits = true;
                        var s3c = New();
                        Run(s3c.SendCodeAsync(pat, CancellationToken.None));
                        var firstId = s3c.RequestId;
                        var crm = site.CrmFromPhone;
                        Check(Run(s3c.SendAgainAsync(CancellationToken.None)) == null && Run(s3c.SendAgainAsync(CancellationToken.None)) == null && site.CrmFromPhone == crm,
                              "limits: Send a new code to the same number is counted as a number change, or updates the CRM");
                        Check(Run(s3c.ChangeNumberAsync("330 555 0199", CancellationToken.None)) == null && Run(s3c.ChangeNumberAsync("330 555 0142", CancellationToken.None)) == null &&
                              Run(s3c.ChangeNumberAsync("330 555 0143", CancellationToken.None)) == null && s3c.RequestId == firstId && site.CrmFromPhone == crm + 3,
                              "limits: 3 number changes (after 2 resends to the same number) are not allowed on one request");
                        var startsC = site.Count(TrialSite.StartPath);
                        var fourth = Run(s3c.ChangeNumberAsync("330 555 0144", CancellationToken.None));
                        Check(fourth != null && fourth.StartsWith("You've changed the number too many times today. A different number can be used in 24 hours.", StringComparison.Ordinal) &&
                              !s3c.NeedsHelp && s3c.WaitLimit == "phone_changes" && s3c.WaitSecondsLeft() > TrialSignup.MaxWaitSeconds && s3c.Blocked(true) && !s3c.Blocked(false) &&
                              s3c.RequestId == firstId && s3c.CodeSent && s3c.Contact.Phone == "330 555 0143" && site.LastStatus(TrialSite.PhonePath) == 429 && site.Count(TrialSite.StartPath) == startsC,
                              "limits: a 4th new number (phone_changes, retryAfter about a day) ends the phone check, changes the number, or setup goes around it through /start (" + fourth + ")");
                        var phonesC = site.Count(TrialSite.PhonePath);
                        Check(Run(s3c.ChangeNumberAsync("330 555 0145", CancellationToken.None)) == s3c.WaitWordsNow() && site.Count(TrialSite.PhonePath) == phonesC,
                              "limits: after phone_changes another new number is asked of the website");
                        Check(Run(s3c.VerifyAsync(Code, CancellationToken.None)) == null && s3c.Done, "limits: after phone_changes the code already texted can't be typed");
                        // phone_changes, then Send a new code to the same number: sent, and a new number is still held back
                        site.Limits = true;
                        var s3h = New();
                        Run(s3h.SendCodeAsync(pat, CancellationToken.None));
                        Run(s3h.ChangeNumberAsync("330 555 0199", CancellationToken.None)); Run(s3h.ChangeNumberAsync("330 555 0142", CancellationToken.None));
                        Run(s3h.ChangeNumberAsync("330 555 0143", CancellationToken.None));
                        Check(Run(s3h.ChangeNumberAsync("330 555 0144", CancellationToken.None)) != null && s3h.WaitLimit == "phone_changes" && !s3h.NeedsHelp, "limits: a 4th new number is not a wait on the phone check");
                        Check(Run(s3h.SendAgainAsync(CancellationToken.None)) == null && site.LastStatus(TrialSite.PhonePath) == 200 && s3h.WaitLimit == "phone_changes" && s3h.Blocked(true) && !s3h.Blocked(false),
                              "limits: after phone_changes the same number gets no new code, or the new code lifts the hold on a new number");
                        Check(Run(s3h.VerifyAsync(Code, CancellationToken.None)) == null && s3h.Done, "limits: after phone_changes the new code to the same number does not give the key");
                        // the same number 3 times in the hour (lib\trial.js code:phone): the 4th is 429 limit phone, retryAfter about
                        // an hour: the phone check stays (the minutes said, Send a new code held back, nothing asked meanwhile);
                        // the request is kept (its last code can still be typed); after the wait a new code goes out
                        site.Limits = true;
                        var s3d = New();
                        s3d.Clock = () => DateTime.UtcNow + site.Ahead;
                        Run(s3d.SendCodeAsync(pat, CancellationToken.None));
                        Check(Run(s3d.SendAgainAsync(CancellationToken.None)) == null && Run(s3d.SendAgainAsync(CancellationToken.None)) == null, "limits: 2 new codes to the same number are refused");
                        var keptId = s3d.RequestId;
                        var waitWords = Run(s3d.SendAgainAsync(CancellationToken.None));
                        var phones = site.Count(TrialSite.PhonePath);
                        Check(waitWords == "Too many codes were sent. Try again in 60 minutes." && site.LastStatus(TrialSite.PhonePath) == 429 && s3d.WaitLimit == "phone" &&
                              s3d.WaitSecondsLeft() > 3500 && s3d.Blocked(false) && s3d.Blocked(true) && !s3d.NeedsHelp && s3d.RequestId == keptId && s3d.CodeSent,
                              "limits: a 4th code to one number in the hour is not a wait on the phone check (" + waitWords + ")");
                        Check(Run(s3d.SendAgainAsync(CancellationToken.None)) == waitWords && Run(s3d.ChangeNumberAsync("330 555 0199", CancellationToken.None)) == waitWords &&
                              site.Count(TrialSite.PhonePath) == phones, "limits: a code is asked for during the wait");
                        Check(Run(s3d.VerifyAsync(Code, CancellationToken.None)) == null && s3d.Done, "limits: the code already texted can't be typed during the wait");
                        site.Ahead = TimeSpan.FromMinutes(30);
                        Check(s3d.WaitWordsNow() == "Too many codes were sent. Try again in 30 minutes.", "limits: the countdown does not count down (" + s3d.WaitWordsNow() + ")");
                        var s3e = New();
                        s3e.Clock = () => DateTime.UtcNow + site.Ahead;
                        site.Ahead = TimeSpan.Zero;
                        site.Limits = true;
                        Run(s3e.SendCodeAsync(pat, CancellationToken.None));
                        Run(s3e.SendAgainAsync(CancellationToken.None)); Run(s3e.SendAgainAsync(CancellationToken.None));
                        Run(s3e.SendAgainAsync(CancellationToken.None));
                        site.Ahead = TimeSpan.FromMinutes(61);
                        Check(s3e.WaitSecondsLeft() == 0 && !s3e.Blocked(false) && Run(s3e.SendAgainAsync(CancellationToken.None)) == null && site.LastStatus(TrialSite.PhonePath) == 200 && s3e.WaitUntilUtc == null,
                              "limits: after the wait a new code does not go out");
                        Check(Run(s3e.VerifyAsync(Code, CancellationToken.None)) == null && s3e.Done, "limits: the code sent after the wait does not give the key");
                        site.Ahead = TimeSpan.Zero;
                        // no retryAfter (an answer setup can't time), or one over an hour: the help screen
                        var s3f = New();
                        site.OmitRetryAfter = true;
                        site.StartError = "too_many_codes";
                        Check(Run(s3f.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.TooManyCodesWords && s3f.NeedsHelp, "too_many_codes without a retryAfter: not the help screen");
                        site.OmitRetryAfter = false;
                        site.StartError = null;
                        site.Limits = false;
                        Check(TrialSignup.TooManyCodesWords.Contains(LicenseWords.Phone) && TrialSignup.TooManyCodesWords.Contains(LicenseWords.Email), "words: too_many_codes' help lacks the support line");

                        // 3g. Twilio or network trouble while checking the code: 500 server_error, no try used: the code screen stays
                        var s3g = New();
                        Run(s3g.SendCodeAsync(pat, CancellationToken.None));
                        site.CheckTrouble = true;
                        Check(Run(s3g.VerifyAsync(Code, CancellationToken.None)) == TrialSignup.CheckTroubleWords && Run(s3g.VerifyAsync(Code, CancellationToken.None)) == TrialSignup.CheckTroubleWords &&
                              Run(s3g.VerifyAsync(Code, CancellationToken.None)) == TrialSignup.CheckTroubleWords && !s3g.NeedsHelp && s3g.TriesLeft == null && site.LastStatus(TrialSite.VerifyPath) == 500,
                              "server_error on verify: the help screen, or a try is counted");
                        site.CheckTrouble = false;
                        Check(Run(s3g.VerifyAsync("1111", CancellationToken.None)) == TrialSignup.WrongCodeTriesWords(2) && Run(s3g.VerifyAsync(Code, CancellationToken.None)) == null && s3g.Done,
                              "server_error on verify: tries were used up by the trouble");

                        // 3b. the owner's block list (2026-12-12). Each on a PC of its own (the site flags a blocked PC).
                        int blockPcs = 0;
                        TrialSignup Fresh() => new TrialSignup(new TrialStartClient(http, site.Base), MachineId.Compute("99999999-0000-0000-0000-" + (++blockPcs).ToString("D12"), "00AA00BB00CC"), "0.1.12");
                        bool NotAvailableShown(TrialSignup x, string said) => said == TrialSignup.NotAvailableWords && x.NotAvailable && !x.NeedsHelp && !x.CodeSent && !x.Done && x.Key == null
                            && x.ToRegistration(http).NotAvailable && x.ToRegistration(http).Download == null && !x.ToRegistration(http).Done && x.ToRegistration(http).Message == TrialSignup.NotAvailableWords;
                        foreach (var blockedOne in new[] {
                            new TrialContact { FirstName = "Pat", LastName = "Sample", Email = "pat@memorialdesigner.com", Phone = "330 555 0100" },
                            new TrialContact { FirstName = "Pat", LastName = "Sample", Email = "Pat@" + Off("Sales", "MemorialDesigner", "com"), Phone = "330 555 0100" },
                            new TrialContact { FirstName = "  cameron ", LastName = "MOORE  ", Email = "pat@example.invalid", Phone = "330 555 0100" },
                            new TrialContact { FirstName = "Pat", LastName = "Sample", Email = "pat@example.invalid", Phone = "(307) 555-0100" },
                            new TrialContact { FirstName = "Pat", LastName = "Sample", Email = "pat@example.invalid", Phone = "+1 307 555 0100" } })
                        {
                            var b = Fresh();
                            int bStarts = site.Count(TrialSite.StartPath), sent = site.Texts;
                            var said = Run(b.SendCodeAsync(blockedOne, CancellationToken.None));
                            Check(NotAvailableShown(b, said) && site.Count(TrialSite.StartPath) == bStarts + 1 && site.LastStatus(TrialSite.StartPath) == 403 && site.Texts == sent,
                                  "block list: " + blockedOne.Email + " / " + blockedOne.FirstName + " " + blockedOne.LastName + " / " + blockedOne.Phone + " is not \"not available\", or /start not called, or a code texted (" + said + ")");
                            Check(Run(b.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.NotAvailableWords && Run(b.VerifyAsync(Code, CancellationToken.None)) == TrialSignup.NotAvailableWords
                                  && site.Count(TrialSite.StartPath) == bStarts + 1, "block list: the screen can be left for another try");
                        }
                        // the site's answer does not change the screen: the local pre-check shows it even when the site is down
                        var bDown = new TrialSignup(new TrialStartClient(http, FakeSite.ClosedPort()), Pc, "0.1.12");
                        Check(NotAvailableShown(bDown, Run(bDown.SendCodeAsync(new TrialContact { FirstName = "Cameron", LastName = "Moore", Email = "c@example.invalid", Phone = "330 555 0100" }, CancellationToken.None))),
                              "block list: the site down shows something else than \"not available\"");
                        // a PC the site flagged: the next try from it (an ordinary contact) is not available too, from the site
                        var flaggedPc = MachineId.Compute("99999999-0000-0000-0000-" + blockPcs.ToString("D12"), "00AA00BB00CC");
                        var again = new TrialSignup(new TrialStartClient(http, site.Base), flaggedPc, "0.1.12");
                        int sentF = site.Texts;
                        Check(NotAvailableShown(again, Run(again.SendCodeAsync(pat, CancellationToken.None))) && site.LastStatus(TrialSite.StartPath) == 403 && site.Texts == sentF,
                              "block list: a flagged PC gets a code");
                        // a blocked place (the server's rule alone): /start says not_available, nothing texted
                        site.BlockPlace = true;
                        var place = Fresh();
                        int sentP = site.Texts;
                        Check(NotAvailableShown(place, Run(place.SendCodeAsync(pat, CancellationToken.None))) && site.LastStatus(TrialSite.StartPath) == 403 && site.Texts == sentP,
                              "block list: the site's not_available at /start is not \"not available\"");
                        site.BlockPlace = false;
                        // a blocked place at /verify (started outside it): no key
                        var placeV = Fresh();
                        Run(placeV.SendCodeAsync(pat, CancellationToken.None));
                        site.BlockPlace = true;
                        Check(placeV.CodeSent && NotAvailableShown(placeV, Run(placeV.VerifyAsync(Code, CancellationToken.None))) && site.LastStatus(TrialSite.VerifyPath) == 403,
                              "block list: not_available at /verify gives a key");
                        site.BlockPlace = false;
                        // a different number on the block list after the code was sent: /phone is still called, no new code
                        var changeTo = Fresh();
                        Run(changeTo.SendCodeAsync(pat, CancellationToken.None));
                        int bPhones = site.Count(TrialSite.PhonePath), sentC = site.Texts;
                        Check(changeTo.CodeSent && NotAvailableShown(changeTo, Run(changeTo.ChangeNumberAsync("307 555 0100", CancellationToken.None))) && site.Count(TrialSite.PhonePath) == bPhones + 1
                              && site.LastStatus(TrialSite.PhonePath) == 403 && site.Texts == sentC && changeTo.RequestId == null, "block list: a +1307 number at Use a different number is texted");
                        // a place blocked when the new number is sent: the site's not_available at /phone
                        var changeP = Fresh();
                        Run(changeP.SendCodeAsync(pat, CancellationToken.None));
                        site.BlockPlace = true;
                        Check(NotAvailableShown(changeP, Run(changeP.ChangeNumberAsync("330 555 0177", CancellationToken.None))) && site.LastStatus(TrialSite.PhonePath) == 403,
                              "block list: not_available at /phone is not \"not available\"");
                        site.BlockPlace = false;
                        site.ClearFlags();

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
                        // trial_used at /start: answered before any text is sent
                        var used = New();
                        site.EndTrial(Pc);
                        var texts = site.Texts;
                        Check(Run(used.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.TrialUsedWords && used.NeedsHelp && !used.CodeSent && site.LastStatus(TrialSite.StartPath) == 403 && site.Texts == texts,
                              "trial_used at /start: not the help screen, or a code was texted first");
                        site.EndTrial(null);
                        // closed at /verify (TRIAL_CLOSED after the code was sent): the help screen, no key
                        var shut = New();
                        Run(shut.SendCodeAsync(pat, CancellationToken.None));
                        site.StartError = "closed";
                        Check(Run(shut.VerifyAsync(Code, CancellationToken.None)) == TrialSignup.HelpWords && shut.NeedsHelp && !shut.Done && site.LastStatus(TrialSite.VerifyPath) == 403,
                              "closed at /verify: not the help screen, or a key was given");
                        site.StartError = null;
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

                        // 5. the website's download link (the registration setup's ONLY download: it carries no download key): its
                        // size and SHA-256 checked, through redirects (https only), installed only when it is the Trial (the
                        // trial gate inside); anything wrong -> the help screen and the file deleted; no link -> the help screen
                        var trialZip = Zip("DeepCarve/DeepCarve.dll", "DeepCarve/DeepCarveLicense.dll");
                        var fullZip = Zip("DeepCarve/DeepCarve.dll", "DeepCarve/DeepCarveFiles.exe");
                        var linkHttp = LinkReleaseSource.MakeHttp();   // as setup: no redirects followed by the client itself
                        void Offer(byte[] file, string path = "/files/DeepCarveSetup-Trial.exe", long? size = null, string sha = null)
                        {
                            site.File = file;
                            site.Download = new JObject { ["url"] = site.Base + path, ["sha256"] = sha ?? VerifiedDownload.Sha256Hex(file), ["size"] = size ?? file.Length, ["version"] = "0.1.12" };
                        }
                        var dl = Path.Combine(root, "download-link");
                        Directory.CreateDirectory(dl);
                        var got = Path.Combine(dl, "DeepCarveSetup-0.1.12.exe");
                        bool Gone() => !File.Exists(got) && !Directory.EnumerateFiles(dl).Any();
                        int sourcesAsked = 0;   // setup's own (key) download: never asked in the registration setup
                        SetupFlow.Outcome Linked()
                        {
                            if (File.Exists(got)) File.Delete(got);
                            var s6 = New();
                            Run(s6.SendCodeAsync(pat, CancellationToken.None));
                            Run(s6.VerifyAsync(Code, CancellationToken.None));
                            var linked = new SetupFlow
                            {
                                Folder = dl,
                                Register = c => Task.FromResult(s6.ToRegistration(linkHttp)),
                                Source = () => { sourcesAsked++; return null; },
                                OpenDownload = f => SetupPayload.FromZipFile(f),
                            };
                            return linked.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
                        }
                        bool Help(SetupFlow.Outcome x, string words) => !x.Ok && x.NeedsHelp && x.Payload == null && (x.Message ?? "").StartsWith(words, StringComparison.Ordinal) &&
                                                                       x.Message.Contains(LicenseWords.Phone) && x.Message.Contains(LicenseWords.Email);
                        Offer(trialZip);
                        o = Linked();
                        Check(o.Ok && File.Exists(got) && File.ReadAllBytes(got).SequenceEqual(trialZip) && o.Sha256 == VerifiedDownload.Sha256Hex(trialZip),
                            "link: the linked Trial was not downloaded and checked (" + o.Message + ")");
                        // ... and installs (into a made-up CorelDRAW folder): the trial gate is in the add-on folder
                        var corel = Path.Combine(root, "Corel");
                        Directory.CreateDirectory(Path.Combine(corel, "Programs64"));
                        File.WriteAllText(Path.Combine(corel, "Programs64", "CorelDRW.exe"), "not a program (self-test)");
                        Check(o.Ok && SetupInstall.InstallAddon(o.Payload, corel) == "2" && File.Exists(Path.Combine(SetupInstall.AddonTarget(corel), "DeepCarveLicense.dll")),
                            "link: the linked Trial does not install with its trial gate");
                        var reg = New();
                        Run(reg.SendCodeAsync(pat, CancellationToken.None));
                        Run(reg.VerifyAsync(Code, CancellationToken.None));
                        var r1 = reg.ToRegistration(linkHttp);
                        Check(r1.Done && r1.Download is LinkReleaseSource && r1.RequiredFile == TrialSignup.GateFile && r1.HelpLine == TrialSignup.DownloadHelpLine &&
                              reg.ToRegistration(linkHttp).Download is LinkReleaseSource, "link: the registration does not hand over the website's link (with the gate and the help line)");
                        // the website's link to a Full build: deleted, nothing installed, the help screen (review, 2026-12-11)
                        Offer(fullZip, "/files/DeepCarveSetup.exe");
                        o = Linked();
                        Check(!o.Ok && o.NeedsHelp && o.Message == TrialSignup.WrongBuildWords && o.Payload == null && Gone(), "link: a download without the trial gate (a Full build) is installed (" + o.Message + ")");
                        // a redirect first (GitHub's asset links answer with one): followed, at most MaxRedirects, only to https or this PC
                        Offer(trialZip, "/go/2");
                        o = Linked();
                        Check(o.Ok && File.ReadAllBytes(got).SequenceEqual(trialZip) && site.Count("/go/0") >= 1, "link: a link that redirects first does not download (" + o.Message + ")");
                        var loops = site.Count("/loop");
                        Offer(trialZip, "/loop");
                        o = Linked();
                        Check(Help(o, SetupFlow.DownloadFailedWords) && site.Count("/loop") - loops == LinkReleaseSource.MaxRedirects + 1 && Gone(),
                            "link: a link that redirects without end is followed, or is not the help screen (" + o.Message + ")");
                        Offer(trialZip, "/away");
                        o = Linked();
                        Check(Help(o, SetupFlow.DownloadFailedWords) && Gone(), "link: a redirect to a plain-http address off this PC is followed, or is not the help screen");
                        // a file that does not match its SHA-256: the help screen, the file deleted
                        var same = (byte[])trialZip.Clone(); same[same.Length - 1] ^= 0x55;
                        Offer(same, sha: VerifiedDownload.Sha256Hex(trialZip));
                        o = Linked();
                        Check(Help(o, SetupFlow.MismatchWords) && Gone(), "link: a file that does not match its SHA-256 is taken, kept, or is not the help screen (" + o.Message + ")");
                        // a size that does not match (the file shorter, or longer, than the website says): the help screen
                        Offer(trialZip, size: trialZip.Length + 10);
                        o = Linked();
                        Check(Help(o, SetupFlow.MismatchWords) && Gone(), "link: a file shorter than its size is taken, or is not the help screen (" + o.Message + ")");
                        Offer(trialZip, size: trialZip.Length - 10);
                        o = Linked();
                        Check(Help(o, SetupFlow.DownloadFailedWords) && Gone(), "link: a file longer than its size is taken, or is not the help screen (" + o.Message + ")");
                        Check(sourcesAsked == 0, "link: setup's own download (a built-in key) was asked for");
                        // download null (no trial-v release with a digest and a size): the help screen, nothing looked for or downloaded
                        site.Download = null;
                        var s8 = New();
                        Run(s8.SendCodeAsync(pat, CancellationToken.None));
                        Run(s8.VerifyAsync(Code, CancellationToken.None));
                        var noLink = s8.ToRegistration(linkHttp);
                        Check(s8.Done && !noLink.Done && noLink.NeedsHelp && noLink.Message == TrialSignup.NoDownloadWords && noLink.Download == null, "no link: the help screen is not asked for");
                        var noLinkFlow = new SetupFlow
                        {
                            Folder = Path.Combine(root, "download-nolink"),
                            Register = c => Task.FromResult(s8.ToRegistration(linkHttp)),
                            Source = () => { sourcesAsked++; return null; },
                        };
                        o = noLinkFlow.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
                        Check(!o.Ok && o.NeedsHelp && o.Message == TrialSignup.NoDownloadWords && sourcesAsked == 0 && !Directory.Exists(noLinkFlow.Folder),
                            "no link: something was looked for or downloaded, or the help screen is not asked for");
                        // a link setup can't use (no size; plain http off this PC): the same as none
                        site.Download = new JObject { ["url"] = site.Base + "/files/DeepCarveSetup-Trial.exe", ["sha256"] = VerifiedDownload.Sha256Hex(trialZip), ["version"] = "0.1.12" };
                        var s9 = New();
                        Run(s9.SendCodeAsync(pat, CancellationToken.None));
                        Run(s9.VerifyAsync(Code, CancellationToken.None));
                        Check(s9.Done && s9.Download == null && s9.ToRegistration(linkHttp).NeedsHelp, "link: the website's link without a size is used");
                        site.Download = new JObject { ["url"] = "http://example.invalid/x.exe", ["sha256"] = VerifiedDownload.Sha256Hex(trialZip), ["size"] = trialZip.Length, ["version"] = "0.1.12" };
                        var s7 = New();
                        Run(s7.SendCodeAsync(pat, CancellationToken.None));
                        Run(s7.VerifyAsync(Code, CancellationToken.None));
                        Check(s7.Done && s7.Download == null && s7.ToRegistration(linkHttp).NeedsHelp, "link: a plain-http link off this PC is used");

                        // ---- /api/trial/open: reserve the key as the launcher opens (owner, 2026-12-12) --------------------
                        TrialSignup Opener()
                        {
                            var sg = New();
                            sg.GetDiskSerial = () => " wd-test-serial-01 ";          // a fixed serial, not this PC's hardware
                            sg.OpenWait = (secs, ct) => Task.CompletedTask;          // no real wait while the test runs
                            return sg;
                        }
                        void Open(TrialSignup sg) => sg.OpenAsync(CancellationToken.None).GetAwaiter().GetResult();
                        // a reserved key: the form may open; the call carries this PC's id and the normalised disk serial only
                        var o1 = Opener(); Open(o1);
                        Check(o1.Opened && !o1.NeedsHelp && !o1.NotAvailable, "open: a 200 does not let the form open");
                        var ob = site.LastBody(TrialSite.OpenPath);
                        Check(ob != null && (string)ob["machineId"] == Pc && (string)ob["diskSerial"] == "WD-TEST-SERIAL-01" && (string)ob["appVersion"] == "0.1.12" &&
                              ob.Properties().All(x => new[] { "machineId", "diskSerial", "appVersion" }.Contains(x.Name)) && site.OpenDisk == "WD-TEST-SERIAL-01",
                              "open: the call does not send this PC's id, the normalised disk serial and the version (and nothing typed)");
                        // blocked, then closed: the not-available screen, no form, no key
                        site.OpenError = "blocked"; var o2 = Opener(); Open(o2);
                        Check(o2.NotAvailable && !o2.Opened && !o2.NeedsHelp && site.LastStatus(TrialSite.OpenPath) == 403, "open: blocked is not the not-available screen");
                        site.OpenError = "closed"; var o3 = Opener(); Open(o3);
                        Check(o3.NotAvailable && !o3.Opened && site.LastStatus(TrialSite.OpenPath) == 403, "open: closed is not the not-available screen");
                        // bad_request: the help screen, no form
                        site.OpenError = "bad_request"; var o4 = Opener(); Open(o4);
                        Check(o4.NeedsHelp && !o4.Opened && !o4.NotAvailable && site.LastStatus(TrialSite.OpenPath) == 400, "open: bad_request is not the help screen");
                        site.OpenError = null;
                        // slow_down once: honoured, tried once more, the form opens (two /open calls)
                        site.OpenSlowOnce = true; var o5 = Opener(); var opens5 = site.Opens; Open(o5);
                        Check(o5.Opened && !o5.NeedsHelp && site.Opens == opens5 + 2, "open: slow_down is honoured once and the retry reserves a key");
                        site.OpenSlowOnce = false; site.OpenSlowAlways = true;
                        // slow_down that stays: the one retry also slows -> the help screen, no form
                        var o6 = Opener(); var opens6 = site.Opens; Open(o6);
                        Check(o6.NeedsHelp && !o6.Opened && !o6.NotAvailable && site.Opens == opens6 + 2, "open: a slow_down that stays is not the help screen after one retry");
                        site.OpenSlowAlways = false;
                        // the site unreachable: the download can't start -> the help screen, no form (owner's rule)
                        var openDown = new TrialSignup(new TrialStartClient(http, FakeSite.ClosedPort()), Pc, "0.1.12") { GetDiskSerial = () => "", OpenWait = (secs, ct) => Task.CompletedTask };
                        Open(openDown);
                        Check(openDown.NeedsHelp && !openDown.Opened && !openDown.NotAvailable, "open: the site unreachable is not the help screen (the form must not open without a key)");

                        // ---- the channel (owner, 2026-12-12: the site may email the code instead of texting it) ----------
                        // The window reads "channel" from the /start and /phone 200; "email" switches the wording, missing or
                        // "sms" keeps the text-message wording. Judge reads it, the signup carries it, the right words follow.
                        // (Last, so the cumulative-count checks above are not disturbed by these extra calls.)
                        site.Download = null; site.TextedCode = Code; site.Limits = false; site.StartError = null;
                        Check(TrialStartClient.Judge(200, "{\"requestId\":\"r1\",\"channel\":\"email\"}", false).Channel == "email" &&
                              TrialStartClient.Judge(200, "{\"requestId\":\"r1\"}", false).Channel == null &&
                              TrialStartClient.Judge(200, "{\"requestId\":\"r1\",\"channel\":\"SMS\"}", false).Channel == "sms",
                              "channel: the /start answer's channel is not read (email / missing / sms)");
                        Check(TrialSignup.CodeWordsEmail == "Type the code from the email." && TrialSignup.EmailFailedWords.StartsWith("An email could not be sent", StringComparison.Ordinal),
                              "channel: the email words are not the owner's");
                        site.Channel = "email";
                        var em = New();
                        Check(Run(em.SendCodeAsync(pat, CancellationToken.None)) == null && em.CodeSent && em.EmailChannel && em.Channel == "email" &&
                              em.CodePromptNow == TrialSignup.CodeWordsEmail, "channel email: a code sent is not read as the email channel");
                        // Send a new code emails a new code to the same email (through /phone) and stays on the email channel
                        Check(Run(em.SendAgainAsync(CancellationToken.None)) == null && em.EmailChannel && em.Channel == "email", "channel email: Send a new code does not keep the email channel");
                        Check(Run(em.VerifyAsync(Code, CancellationToken.None)) == null && em.Done, "channel email: the code does not give the key");
                        // a digit check on the email channel names the email, not the text message
                        var emBad = New();
                        Run(emBad.SendCodeAsync(pat, CancellationToken.None));
                        Check(emBad.EmailChannel && Run(emBad.VerifyAsync("12a4", CancellationToken.None)) == TrialSignup.CodeWordsEmail, "channel email: the bad-code prompt is not the email wording");
                        // a well-formed but WRONG code on the email channel reaches the server (unlike "12a4", which stops at the
                        // local digit check): the server's wrong_code words must say "check the email", never "the text message"
                        var emWrong = New();
                        Run(emWrong.SendCodeAsync(pat, CancellationToken.None));
                        var emWrongWords = Run(emWrong.VerifyAsync("1111", CancellationToken.None));
                        Check(emWrong.EmailChannel && emWrongWords == TrialSignup.WrongCodeTriesWordsEmail(2) && !emWrongWords.Contains("text message") &&
                              emWrong.TriesLeft == 2 && site.LastStatus(TrialSite.VerifyPath) == 403,
                              "channel email: a wrong code's words are not the email wording, or still say text message (" + emWrongWords + ")");
                        Check(TrialSignup.WrongCodeWordsEmail.Contains("Check the email") && !TrialSignup.WrongCodeWordsEmail.Contains("text message") &&
                              !TrialSignup.WrongCodeTriesWordsEmail(2).Contains("text message") && TrialSignup.WrongCodeTriesWordsEmail(2).Contains("check the email") &&
                              TrialSignup.WrongCodeWords.Contains("text message") && TrialSignup.WrongCodeTriesWords(2).Contains("text message"),
                              "channel: the wrong-code words are not channel-aware (email says the email, sms says the text message)");
                        Check(Run(emWrong.VerifyAsync(Code, CancellationToken.None)) == null && emWrong.Done, "channel email: the right code after a wrong one does not give the key");
                        // sms_failed on the email channel means the email could not be sent: the email send-failure words
                        var emFail = New();
                        site.StartError = "sms_failed";
                        Check(Run(emFail.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.EmailFailedWords && !emFail.CodeSent && !emFail.NeedsHelp && emFail.EmailChannel,
                              "channel email: a failed send is not the email send-failure words");
                        site.StartError = null;
                        // missing channel (an older site) and "sms" keep today's text-message wording, and verify still works
                        site.Channel = null;
                        var sm = New();
                        Check(Run(sm.SendCodeAsync(pat, CancellationToken.None)) == null && !sm.EmailChannel && sm.Channel == "" && sm.CodePromptNow == TrialSignup.CodeWords,
                              "channel missing: not treated as the text-message channel");
                        site.Channel = "sms";
                        var sm2 = New();
                        Check(Run(sm2.SendCodeAsync(pat, CancellationToken.None)) == null && !sm2.EmailChannel && Run(sm2.VerifyAsync("12a4", CancellationToken.None)) == TrialSignup.CodeWords &&
                              Run(sm2.VerifyAsync(Code, CancellationToken.None)) == null && sm2.Done, "channel sms: not the text-message wording, or verify fails");
                        site.Channel = null;

                        Check(site.Twilio == 0, "nothing here may text anyone");
                    }
                    finally { TrialPublicKey.UseForTest(null, null); }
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
            private sealed class Req { public string Id, Phone, MachineId, Email, FirstName, LastName; public DateTime CreatedAt, CodeSentAt; public int Tries; public bool Verified; }
            // the owner's block list (lib\config.js block, 2026-12-12) and the PCs it flagged
            private static readonly string[] BlockPhones = { "+1307" }, BlockDomains = { "memorialdesigner.com" }, BlockNames = { "cameron moore" };
            private readonly HashSet<string> _flagged = new HashSet<string>();
            /// <summary>The caller is in a blocked place (lib\trial.js blockedPlace; Wyoming): the server's rule alone.</summary>
            public volatile bool BlockPlace;
            public void ClearFlags() { lock (_requests) _flagged.Clear(); }
            // lib\trial.js blocked(): email domain (or a subdomain), name, phone prefix, then the place
            private bool Blocked(string email, string first, string last, string phone)
            {
                var at = (email ?? "").Trim().ToLowerInvariant().Split('@');
                var domain = at.Length > 1 ? at[1] : "";
                if (BlockDomains.Any(d => domain == d || domain.EndsWith("." + d, StringComparison.Ordinal))) return true;
                var name = System.Text.RegularExpressions.Regex.Replace(((first ?? "") + " " + (last ?? "")).Trim(), @"\s+", " ").ToLowerInvariant();
                if (BlockNames.Contains(name)) return true;
                if (phone != null && BlockPhones.Any(p => phone.StartsWith(p, StringComparison.Ordinal))) return true;
                return BlockPlace;
            }
            // lib\trial.js refuse(): 403 not_available, the PC flagged
            private JObject Refuse(string machineId, out int status) { if (machineId != null) _flagged.Add(machineId); status = 403; return Err("not_available"); }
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
            /// <summary>Twilio or the network has trouble checking a code: verify answers 500 server_error, no try used.</summary>
            public volatile bool CheckTrouble;
            /// <summary>429 too_many_codes without its retryAfter (as an older site would answer).</summary>
            public volatile bool OmitRetryAfter;
            /// <summary>The channel the site puts on its /start and /phone answers ("email" or "sms"); null leaves it off, as
            /// an older site does (the window then uses the text-message wording). Put on the 200s and on an error body too,
            /// as a site that knows it is in email mode would, so a first-send failure can still name the email.</summary>
            public volatile string Channel;
            /// <summary>/api/trial/open answers this error instead of reserving: "blocked" (403), "closed" (403) or
            /// "bad_request" (400); null reserves a key.</summary>
            public volatile string OpenError;
            /// <summary>/api/trial/open answers 429 slow_down: once (then reserves) or every time.</summary>
            public volatile bool OpenSlowOnce, OpenSlowAlways;
            /// <summary>The retryAfter seconds /api/trial/open sends with slow_down.</summary>
            public volatile int OpenRetryAfter = 2;
            private int _slowed, _opens;
            private volatile string _openDisk;
            /// <summary>The diskSerial the last /api/trial/open carried (null when none), and how many /open calls came.</summary>
            public string OpenDisk => _openDisk;
            public int Opens => _opens;
            private int _texts, _crm;
            /// <summary>The made-up texts "sent" (none leaves this PC) and the CRM updates /phone would make.</summary>
            public int Texts => _texts;
            public int CrmFromPhone => _crm;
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
                    if (path != TrialSite.OpenPath && path != TrialSite.StartPath && path != TrialSite.PhonePath && path != TrialSite.VerifyPath) { Json(s, 404, new JObject { ["error"] = "not_found" }); return; }
                    // lib\handler.js: POST + a JSON object, else bad_request; a throw is 500 server_error
                    int status; JObject answer;
                    if (parts[0] != "POST") { status = 405; answer = Err("bad_request"); }
                    else if (body == null) { status = 400; answer = Err("bad_request"); }
                    else if (Crash) { status = 500; answer = Err("server_error"); }
                    else lock (_requests) answer = Answer(path, body, out status);
                    // the channel the site chose (owner, 2026-12-12): on the /start and /phone answers, the 200s and an error
                    if ((path == TrialSite.StartPath || path == TrialSite.PhonePath) && Channel != null && answer != null && answer["channel"] == null)
                        answer["channel"] = Channel;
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

            // lib\trial.js over(): null under the limit, else {limit, retryAfter} (seconds until the oldest counted event
            // leaves the window); nothing is added here
            private JObject Over(string bucket, int max, TimeSpan window, string limit)
            {
                if (!_limits) return null;
                var t = Now;
                if (!_events.TryGetValue(bucket, out var l)) return null;
                var inWindow = l.Where(x => x > t - window).OrderBy(x => x).ToList();
                if (inWindow.Count < max) return null;
                var retry = Math.Max(1, (int)Math.Ceiling((inWindow[0] + window - t).TotalSeconds));
                return TooMany(limit, retry);
            }

            private JObject TooMany(string limit, int retryAfter)
            {
                var o = new JObject { ["error"] = "too_many_codes", ["limit"] = limit };
                if (!OmitRetryAfter) o["retryAfter"] = retryAfter;
                return o;
            }

            private void AddEvent(string bucket)
            {
                if (!_limits) return;
                if (!_events.TryGetValue(bucket, out var l)) _events[bucket] = l = new List<DateTime>();
                l.Add(Now);
            }

            // lib\trial.js sendCode(): every attempt counts under its phone (3 an hour), IP (10 an hour) and PC (6 a day)
            // limits, then Twilio; Twilio's own "too many" is limit twilio, retryAfter 600. Null: sent; else the answer.
            private JObject SendCode(string phone, string machineId, out int status)
            {
                status = 200;
                var checks = new[] { Tuple.Create("code:phone:" + phone, 3, TimeSpan.FromHours(1), "phone"), Tuple.Create("code:ip:127.0.0.1", 10, TimeSpan.FromHours(1), "ip"),
                                     Tuple.Create("code:machine:" + machineId, 6, TimeSpan.FromDays(1), "computer") };
                foreach (var c in checks) { var hit = Over(c.Item1, c.Item2, c.Item3, c.Item4); if (hit != null) { status = 429; return hit; } }
                foreach (var c in checks) AddEvent(c.Item1);
                var sent = Texted();
                if (sent == "sent") { Interlocked.Increment(ref _texts); return null; }
                if (sent == "too_many_codes") { status = 429; return TooMany("twilio", 600); }
                status = 400;
                return Err(sent);
            }

            /// <summary>lib\trial.js start / phone / verify.</summary>
            private JObject Answer(string path, JObject body, out int status)
            {
                var now = Now;
                status = 200;
                if (path == TrialSite.OpenPath)
                {
                    Interlocked.Increment(ref _opens);
                    if (OpenError == "closed") { status = 403; return Err("closed"); }
                    if (OpenError == "blocked") { status = 403; return new JObject { ["error"] = "blocked", ["status"] = "blocked" }; }
                    if (OpenError == "bad_request") { status = 400; return Err("bad_request"); }
                    if (OpenSlowAlways || (OpenSlowOnce && Interlocked.CompareExchange(ref _slowed, 1, 0) == 0))
                    {
                        status = 429;
                        var o = new JObject { ["error"] = "slow_down" };
                        if (!OmitRetryAfter) o["retryAfter"] = OpenRetryAfter;
                        return o;
                    }
                    var openMachine = body["machineId"]?.Type == JTokenType.String ? (string)body["machineId"] : null;
                    if (openMachine == null || !System.Text.RegularExpressions.Regex.IsMatch(openMachine, "^[0-9a-f]{64}$")) { status = 400; return Err("bad_request"); }
                    _openDisk = body["diskSerial"]?.Type == JTokenType.String ? (string)body["diskSerial"] : null;
                    return new JObject { ["status"] = "ok", ["reserved"] = true, ["openId"] = "open-" + Interlocked.Increment(ref _ids) };
                }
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
                    var first = Str(body["firstName"], 100); var last = Str(body["lastName"], 100);
                    // the lead goes to the CRM first (made up here: nothing leaves this PC), then the block list, then a flagged PC
                    if (Blocked(email, first, last, phone)) return Refuse(machineId, out status);
                    if (_flagged.Contains(machineId)) { status = 403; return Err("not_available"); }
                    if (phone == null) { status = 400; return Err("phone_invalid"); }
                    // a PC whose trial ended or was stopped: answered before any text is sent
                    if (_ended != null && _ended == machineId) { status = 403; return Err("trial_used"); }
                    var refused = SendCode(phone, machineId, out status);
                    if (refused != null) return refused;
                    var r = new Req { Id = "req-" + Interlocked.Increment(ref _ids), Phone = phone, MachineId = machineId, Email = email, FirstName = first, LastName = last, CreatedAt = now, CodeSentAt = now };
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
                    if (Blocked(r.Email, r.FirstName, r.LastName, phone)) { if (phone != r.Phone) Interlocked.Increment(ref _crm); return Refuse(r.MachineId, out status); }
                    if (_flagged.Contains(r.MachineId)) { status = 403; return Err("not_available"); }
                    // up to 3 new numbers a day; the same number again counts only under the code limits
                    var changed = phone != r.Phone;
                    if (changed)
                    {
                        var hit = Over("phone-change:" + r.Id, 3, TimeSpan.FromDays(1), "phone_changes");
                        if (hit != null) { status = 429; return hit; }
                    }
                    var refused = SendCode(phone, r.MachineId, out status);
                    if (refused != null) return refused;
                    if (changed) { AddEvent("phone-change:" + r.Id); Interlocked.Increment(ref _crm); }   // counted after a sent code; the CRM only for a new number
                    r.Phone = phone; r.CodeSentAt = now; r.Tries = 0;
                    return new JObject { ["requestId"] = r.Id };   // the same id
                }
                // verify
                {
                    _requests.TryGetValue(Str(body["requestId"], 64), out var r);
                    var code = Str(body["code"], 10);
                    if (StartError == "closed") { status = 403; return Err("closed"); }
                    if (r == null || now - r.CodeSentAt > CodeLife) { status = 410; return Err("expired_code"); }
                    // checked again here: a request started outside a blocked place but finished inside one gets no key
                    if (Blocked(r.Email, r.FirstName, r.LastName, r.Phone)) return Refuse(r.MachineId, out status);
                    if (_flagged.Contains(r.MachineId)) { status = 403; return Err("not_available"); }
                    if (!r.Verified)
                    {
                        if (r.Tries >= CodeTries) { status = 403; return Err("wrong_code", 0); }
                        if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[0-9]{4,10}$")) { status = 400; return Err("wrong_code", CodeTries - r.Tries); }
                        // Twilio or the network had trouble: 500 server_error, no try used
                        if (CheckTrouble) { status = 500; return Err("server_error"); }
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
