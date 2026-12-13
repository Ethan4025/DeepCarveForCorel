using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Shared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Licensing
{
    /// <summary>
    /// The trial gate's self-test (run by tools\check-license.ps1, which tools\check-build.ps1 calls): the key check (good,
    /// wrong kind, wrong key, wrong computer, expired, stopped, tampered signature, offline grace, clock set back, the
    /// 6-hour check-in, the subscription) against a made-up website, a throw-away key pair and its own clock; and the
    /// removal and restore in a temp folder. Never calls deepcarve.design or deepcarve.online, never touches the real
    /// add-on, license or settings folders. Returns the failures (empty = all good).
    /// </summary>
    public static class LicenseSelfTest
    {
        private const string Key = "DCT-7K3P-9QXM-2HFD";
        private static readonly string Pc = MachineId.Compute("11111111-2222-3333-4444-555555555555", "001A2B3C4D5E");

        public static string[] SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var root = Path.Combine(Path.GetTempPath(), "deepcarve-license-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Keys(Check);
                using (var rsa = new RSACng(2048))
                {
                    var p = rsa.ExportParameters(false);
                    string n = Convert.ToBase64String(p.Modulus), e = Convert.ToBase64String(p.Exponent);
                    Gate(Check, rsa, n, e, Path.Combine(root, "gate"));
                }
                Files(Check, Path.Combine(root, "files"));
                Judge(Check);
            }
            catch (Exception ex) { fails.Add("stopped: " + ex.GetType().Name + ": " + ex.Message); }
            finally { try { Directory.Delete(root, true); } catch { } }
            return fails.ToArray();
        }

        // ---- the key and the PC id ---------------------------------------------------------------------------------

        private static void Keys(Action<bool, string> check)
        {
            check(TrialKey.Normalize("dct-7k3p-9qxm-2hfd") == Key, "key: lower case is not taken");
            check(TrialKey.Normalize(" DCT 7K3P 9QXM 2HFD ") == Key, "key: spaces are not taken");
            check(TrialKey.Normalize("7K3P9QXM2HFD") == Key, "key: without DCT and dashes is not taken");
            check(TrialKey.Normalize("DCT-7K3P-9QXM-2HF0") == null, "key: a 0 is taken");
            check(TrialKey.Normalize("DCT-7K3P-9QXM-2HFDX") == null, "key: a long key is taken");
            check(TrialKey.Normalize("") == null, "key: nothing is taken");
            var a = MachineId.Compute("guid-a", "001A2B3C4D5E");
            check(MachineId.LooksRight(a), "machine id: not 64 lowercase hex");
            check(a == MachineId.Compute("GUID-A", "001a2b3c4d5e"), "machine id: changes with letter case");
            check(a != MachineId.Compute("guid-b", "001A2B3C4D5E") && a != MachineId.Compute("guid-a", "001A2B3C4D5F"), "machine id: does not change with the PC");
            check(MachineId.PickMac(new byte[] { 0x02, 1, 2, 3, 4, 5 }) == null, "machine id: a made-up MAC is used");
            check(MachineId.PickMac(new byte[] { 0x00, 0x1A, 0x2B, 0x3C, 0x4D, 0x5E }) == "001A2B3C4D5E", "machine id: a card's MAC is not used");
            check(MachineId.LooksRight(MachineId.Current()), "machine id: this PC's id is not 64 hex");
        }

        // ---- the gate against a made-up website ------------------------------------------------------------------

        private sealed class FakeSite : HttpMessageHandler
        {
            public Func<JObject, HttpResponseMessage> Answer;
            public int Calls;
            public JObject Last;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
            {
                Calls++;
                Last = JObject.Parse(await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                if (Answer == null) throw new HttpRequestException("no internet (self-test)");
                return Answer(Last);
            }
        }

        private static HttpResponseMessage Reply(HttpStatusCode code, JObject body)
            => new HttpResponseMessage(code) { Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json") };

        private static JObject Signed(RSA rsa, JObject payload, bool tamper = false)
        {
            var text = payload.ToString(Formatting.None);
            var sig = Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            if (tamper) text = text.Replace("\"active\":true", "\"active\":true ");
            return new JObject { ["payload"] = text, ["signature"] = sig };
        }

        private static JObject Payload(string key, string machine, DateTime issued, DateTime ends, string kind = "trial", int offlineDays = 7)
        {
            var expires = issued.AddDays(offlineDays);
            if (expires > ends) expires = ends;
            return new JObject
            {
                ["format"] = 1, ["kind"] = kind, ["licenseKey"] = key, ["machineId"] = machine,
                ["subscription"] = new JObject { ["active"] = true, ["ends"] = SignedAnswer.Stamp(ends) },
                ["offlineDays"] = offlineDays, ["issued"] = SignedAnswer.Stamp(issued), ["expires"] = SignedAnswer.Stamp(expires),
            };
        }

        private static void Gate(Action<bool, string> check, RSA rsa, string n, string e, string folder)
        {
            var now = new DateTime(2026, 12, 11, 15, 0, 0, DateTimeKind.Utc);
            var start = now;
            var ends = start.AddDays(30);
            var site = new FakeSite();
            LicenseEngine Engine(string f) => new LicenseEngine(f, () => now, n, e, Pc, new TrialClient(new HttpClient(site), "https://site.invalid/api/license/activate"))
            { AppVersion = "0.1.12", CorelVersion = "27.0", MachineName = "SHOP-PC-2" };
            string Run(Task<string> t) => t.GetAwaiter().GetResult();
            ActivateKind? CheckIn(LicenseEngine g, bool force) => g.CheckInAsync(force, CancellationToken.None).GetAwaiter().GetResult();
            Func<JObject, HttpResponseMessage> good = body => Reply(HttpStatusCode.OK, Signed(rsa, Payload((string)body["key"], (string)body["machineId"], now, ends)));

            // nothing kept: ask for the key, nothing removed
            var g1 = Engine(Path.Combine(folder, "good"));
            check(g1.Decide().State == GateState.NeedsKey && !g1.Decide().RemoveFiles, "gate: a new PC is not asked for the key");

            // good
            site.Answer = good;
            check(Run(g1.ActivateAsync("dct 7k3p 9qxm 2hfd", CancellationToken.None)) == null, "good: the key was not accepted");
            check(site.Last?["key"]?.ToString() == Key && site.Last?["machineId"]?.ToString() == Pc && site.Last?["appVersion"]?.ToString() == "0.1.12",
                "good: the call did not send the key, the PC id and the version as the website expects");
            check(site.Last?.Properties().All(pr => new[] { "key", "machineId", "machineName", "appVersion", "corelVersion" }.Contains(pr.Name)) == true,
                "good: the call sends more than the key, the PC id, its name and the versions");
            var d = g1.Decide();
            check(d.State == GateState.Trial && d.TrialEnds == ends, "good: the trial is not on after the key");
            check(RestoreConfig.Load(g1.Folder).Key == Key, "good: the key is not in the config file");
            check(Run(g1.ActivateAsync("DCT-0000-0000-0000", CancellationToken.None)) == LicenseWords.NotAKey, "good: a key with 0s is sent to the website");

            // the 6-hour check-in
            int calls = site.Calls;
            check(CheckIn(g1, false) == null && site.Calls == calls, "check-in: asked again within 6 hours");
            now = start.AddHours(7);
            check(CheckIn(g1, false) == ActivateKind.Ok && site.Calls == calls + 1, "check-in: not asked after 7 hours");
            check(CheckIn(g1, true) == ActivateKind.Ok, "check-in: the start-up check-in (forced) did not ask");

            // 429 slow_down with retryAfter (deepcarve.design lib\trial.js activate): no check-in before then, not even the
            // forced one at CorelDRAW's start; the kept answer keeps working meanwhile
            check(TrialClient.Judge(429, "{\"error\":\"slow_down\",\"retryAfter\":1200}").RetryAfter == 1200 && TrialClient.Judge(429, "{\"error\":\"slow_down\"}").RetryAfter == null,
                "slow down: the website's retryAfter is not read");
            site.Answer = body => Reply((HttpStatusCode)429, new JObject { ["error"] = "slow_down", ["retryAfter"] = 1200 });
            calls = site.Calls;
            check(CheckIn(g1, true) == ActivateKind.SlowDown && site.Calls == calls + 1 && g1.Decide().State == GateState.Trial, "slow down: the kept answer is not kept");
            now = now.AddMinutes(10);
            check(CheckIn(g1, true) == null && CheckIn(g1, false) == null && site.Calls == calls + 1, "slow down: checked in again before its retryAfter");
            now = now.AddMinutes(11);
            site.Answer = good;
            check(CheckIn(g1, true) == ActivateKind.Ok && site.Calls == calls + 2, "slow down: no check-in at the start after its retryAfter");
            check(CheckIn(g1, false) == null && site.Calls == calls + 2, "slow down: after it, the 6-hour schedule is not kept");

            // offline grace: no internet for 5 days still works, past the answer's expires it locks (no removal), back online it works
            var lastIssued = now;
            site.Answer = null;
            now = lastIssued.AddDays(5);
            check(CheckIn(g1, true) == ActivateKind.NoAnswer, "offline: no internet is not reported as no answer");
            check(g1.Decide().State == GateState.Trial, "offline: the kept answer does not work offline within its days");
            now = lastIssued.AddDays(7).AddMinutes(1);
            d = g1.Decide();
            check(d.State == GateState.Offline && !d.Open && !d.RemoveFiles, "offline: past its expires the answer still works, or the files are removed");
            site.Answer = good;
            check(CheckIn(g1, true) == ActivateKind.Ok && g1.Decide().State == GateState.Trial, "offline: back online the trial does not work again");

            // clock set back
            now = now.AddDays(-2);
            check(g1.Decide().State == GateState.ClockBack, "clock: a clock set back is not noticed");
            now = now.AddDays(2);

            // past the 30 days with no internet (owner 2026-12-11: "No, remove on day 30"): once this PC's clock reaches the
            // signed end date the trial is over, offline too, whether or not the kept answer ran out: Ended, files removed
            // (its own folder for the sign-in below: the "good" one is copied to another PC further down)
            site.Answer = null;
            now = ends.AddMinutes(-1);
            check(g1.Decide().State == GateState.Offline && !g1.Decide().RemoveFiles, "before day 30 offline: a run-out answer removes the files before the 30 days are over");
            now = ends.AddMinutes(1);
            d = g1.Decide();
            check(d.State == GateState.Ended && d.RemoveFiles && d.Words == LicenseWords.Ended, "day 30 offline: a run-out answer past the 30 days keeps the files (" + d.State + ")");
            now = start.AddDays(25);
            var gOff = Engine(Path.Combine(folder, "expired-offline"));
            site.Answer = good;
            Run(gOff.ActivateAsync(Key, CancellationToken.None));   // its expires is the end of the 30 days
            site.Answer = null;
            now = ends.AddMinutes(-1);
            check(gOff.Decide().State == GateState.Trial, "day 30 offline: the answer kept on day 25 does not work up to the end");
            now = ends.AddMinutes(1);
            check(CheckIn(gOff, true) == ActivateKind.NoAnswer, "day 30 offline: no internet is not reported as no answer");
            d = gOff.Decide();
            check(d.State == GateState.Ended && d.RemoveFiles, "day 30 offline: past the 30 days without internet the files are kept (" + d.State + ")");
            now = ends.AddDays(40);
            check(gOff.Decide().State == GateState.Ended && gOff.Decide().RemoveFiles, "day 30 offline: weeks later the trial is not ended");
            site.Answer = body => Reply((HttpStatusCode)403, new JObject { ["error"] = "expired" });
            check(CheckIn(gOff, true) == ActivateKind.Expired, "expired offline: back online the check-in does not get \"expired\"");
            d = gOff.Decide();
            check(d.State == GateState.Ended && d.RemoveFiles && d.Words == LicenseWords.Ended, "expired: after the 30 days and the website's \"expired\" the trial still works");
            // the restore config stays, and a confirmed deepcarve.online sign-in still opens the tools (and keeps them open)
            check(RestoreConfig.Load(gOff.Folder).Key == Key, "day 30 offline: the restore config lost the key");
            gOff.SignedIn();
            d = gOff.Decide();
            check(d.State == GateState.Subscription && !d.RemoveFiles, "day 30 offline: a deepcarve.online sign-in does not open the tools after the trial ended");

            // a signed answer still inside its validity that says the trial is over (not active): Ended, files removed
            now = start.AddDays(2);
            var gEnd = Engine(Path.Combine(folder, "signed-ended"));
            site.Answer = body => { var p = Payload((string)body["key"], (string)body["machineId"], now, ends); p["subscription"]["active"] = false; return Reply(HttpStatusCode.OK, Signed(rsa, p)); };
            Run(gEnd.ActivateAsync(Key, CancellationToken.None));
            d = gEnd.Decide();
            check(d.State == GateState.Ended && d.RemoveFiles, "signed ended: a signed answer saying not active does not end the trial");

            // a PC clock more than 30 days ahead (dead CMOS battery, wrong year): online, the website answers Ok, but the
            // fresh answer has run out and the 30 days look over by this clock. Proven ahead (over a day ahead of the website's
            // issued time when the answer came in): locked (clock), never removed, on the first start or later
            now = start;
            var fast = start.AddDays(45);
            var gFast = new LicenseEngine(Path.Combine(folder, "clock-ahead"), () => fast, n, e, Pc, new TrialClient(new HttpClient(site), "https://site.invalid/api/license/activate"));
            site.Answer = good;
            check(Run(gFast.ActivateAsync(Key, CancellationToken.None)) == null, "clock ahead: the answer was not kept");
            d = gFast.Decide();
            check(d.State == GateState.ClockBack && !d.RemoveFiles && d.Words == LicenseWords.ClockAhead, "clock ahead: a fast PC clock removes the files or is not told to fix the clock (" + d.State + ")");
            check(CheckIn(gFast, true) == ActivateKind.Ok && !gFast.Decide().RemoveFiles && gFast.Decide().State == GateState.ClockBack, "clock ahead: online the fast clock removes the files");
            fast = start.AddDays(10);   // a week+ fast: also past the answer's expires
            check(CheckIn(gFast, true) == ActivateKind.Ok && gFast.Decide().State == GateState.ClockBack && !gFast.Decide().RemoveFiles, "clock ahead (10 days): not a clock lock");
            fast = start.AddHours(2);    // the clock put right (the next start checks in): works again
            check(CheckIn(gFast, true) == ActivateKind.Ok && gFast.Decide().State == GateState.Trial, "clock ahead: with the clock put right the trial does not work again");
            // not proven: a clock put ahead past the 30 days after a right answer came in (no check-in) is taken for day 30:
            // Ended, files removed (an honest limit, docs\Trial-Merge.md; a deepcarve.online sign-in brings them back)
            site.Answer = null;
            fast = ends.AddDays(1);
            check(gFast.Decide().State == GateState.Ended, "clock ahead after a right answer: past the 30 days by this PC's clock the trial is not ended");
            site.Answer = good;

            // a PC clock 10 to 60 minutes slow: the answer is kept (setup says "in place"), and it is not a clock set back
            foreach (var slowBy in new[] { 11, 30, 59 })
            {
                var slow = start.AddMinutes(-slowBy);
                var gSlow = new LicenseEngine(Path.Combine(folder, "clock-slow-" + slowBy), () => slow, n, e, Pc, new TrialClient(new HttpClient(site), "https://site.invalid/api/license/activate"));
                now = start;
                check(Run(gSlow.ActivateAsync(Key, CancellationToken.None)) == null, "clock slow " + slowBy + " min: the answer was not kept");
                check(gSlow.Decide().State == GateState.Trial, "clock slow " + slowBy + " min: locked as a clock set back (" + gSlow.Decide().State + ")");
                slow = slow.AddMinutes(3);
                check(gSlow.Decide().State == GateState.Trial, "clock slow " + slowBy + " min: locked a few minutes later");
                slow = slow.AddMinutes(-15);
                check(gSlow.Decide().State == GateState.ClockBack, "clock slow " + slowBy + " min: set back further is not noticed");
            }

            // expired / revoked said by the website
            now = start.AddDays(3);
            var g2 = Engine(Path.Combine(folder, "expired"));
            site.Answer = good;
            Run(g2.ActivateAsync(Key, CancellationToken.None));
            site.Answer = body => Reply((HttpStatusCode)403, new JObject { ["error"] = "expired" });
            check(CheckIn(g2, true) == ActivateKind.Expired && g2.Decide().State == GateState.Ended, "expired: the website's \"expired\" does not end the trial");
            var g3 = Engine(Path.Combine(folder, "revoked"));
            site.Answer = good;
            Run(g3.ActivateAsync(Key, CancellationToken.None));
            site.Answer = body => Reply((HttpStatusCode)403, new JObject { ["error"] = "revoked" });
            check(CheckIn(g3, true) == ActivateKind.Revoked && g3.Decide().RemoveFiles, "revoked: a key stopped on the dashboard does not end the trial");
            var g3b = Engine(Path.Combine(folder, "revoked-first"));
            check(Run(g3b.ActivateAsync(Key, CancellationToken.None)) == LicenseWords.Ended && g3b.Decide().State == GateState.Ended,
                "revoked: a stopped key typed in does not say the trial ended");

            // the website's other answers: nothing kept, the right words
            var g4 = Engine(Path.Combine(folder, "answers"));
            site.Answer = body => Reply((HttpStatusCode)403, new JObject { ["error"] = "too_many_computers" });
            check(Run(g4.ActivateAsync(Key, CancellationToken.None)) == LicenseWords.TooMany && g4.Decide().State == GateState.NeedsKey, "one PC: a key used on another PC is not refused in plain words");
            site.Answer = body => Reply(HttpStatusCode.NotFound, new JObject { ["error"] = "unknown_key" });
            check(Run(g4.ActivateAsync(Key, CancellationToken.None)) == LicenseWords.UnknownKey, "unknown key: wrong words");
            site.Answer = body => Reply((HttpStatusCode)429, new JObject { ["error"] = "slow_down" });
            check(Run(g4.ActivateAsync(Key, CancellationToken.None)) == LicenseWords.SlowDown, "slow down: wrong words");
            site.Answer = null;
            check(Run(g4.ActivateAsync(Key, CancellationToken.None)) == LicenseWords.NoInternet, "no internet: wrong words");

            // refused answers: wrong kind, wrong key, wrong computer, tampered signature, signed with another key
            var g5 = Engine(Path.Combine(folder, "refused"));
            void Refused(Func<JObject, HttpResponseMessage> answer, string what)
            {
                site.Answer = answer;
                var w = Run(g5.ActivateAsync(Key, CancellationToken.None));
                check(w != null && w.StartsWith(LicenseWords.BadAnswer) && g5.Decide().State == GateState.NeedsKey, what + ": the answer was taken");
            }
            Refused(b => Reply(HttpStatusCode.OK, Signed(rsa, Payload(Key, Pc, now, ends, kind: "subscription"))), "wrong kind");
            Refused(b => Reply(HttpStatusCode.OK, Signed(rsa, Payload("DCT-2222-3333-4444", Pc, now, ends))), "wrong key");
            Refused(b => Reply(HttpStatusCode.OK, Signed(rsa, Payload(Key, MachineId.Compute("other-pc", ""), now, ends))), "wrong machine");
            Refused(b => Reply(HttpStatusCode.OK, Signed(rsa, Payload(Key, Pc, now, ends), tamper: true)), "tampered signature");
            using (var other = new RSACng(2048))
                Refused(b => Reply(HttpStatusCode.OK, Signed(other, Payload(Key, Pc, now, ends))), "another key pair");

            // the kept file changed by hand (a later end date) or copied to another PC: not trusted, nothing removed
            var tamperDir = Path.Combine(folder, "tamper");
            var g6 = Engine(tamperDir);
            site.Answer = good;
            Run(g6.ActivateAsync(Key, CancellationToken.None));
            var file = Path.Combine(tamperDir, TrialStore.FileName);
            var kept = JObject.Parse(File.ReadAllText(file));
            kept["payload"] = ((string)kept["payload"]).Replace(SignedAnswer.Stamp(ends), SignedAnswer.Stamp(ends.AddYears(1)));
            File.WriteAllText(file, kept.ToString());
            d = g6.Decide();
            check(d.State == GateState.NeedsKey && !d.RemoveFiles, "tampered: a hand-changed kept answer is trusted (or removes the files)");
            var copied = new LicenseEngine(Path.Combine(folder, "good"), () => now, n, e, MachineId.Compute("another", "PC"), new TrialClient(new HttpClient(site)));
            check(copied.Decide().State == GateState.NeedsKey, "wrong machine: a kept answer copied to another PC works there");

            // the deepcarve.online sign-in: works without a key and after the 30 days; then only the sign-in counts
            var g7 = Engine(Path.Combine(folder, "subscription"));
            g7.SignedIn();
            check(g7.Decide().State == GateState.Subscription, "subscription: a sign-in does not open the tools");
            now = start.AddDays(13);
            check(g7.Decide().State == GateState.Subscription, "subscription: the sign-in does not keep working offline for 14 days");
            now = start.AddDays(55);
            d = g7.Decide();
            check(d.State == GateState.NeedsSignIn && !d.RemoveFiles, "subscription: not confirmed for 14 days and offline should ask to sign in, not remove");
            g7.SignedOut();
            check(g7.Decide().State == GateState.Ended, "subscription: signed out after the offline days should end it");
            g7.SignedIn();
            check(g7.Decide().State == GateState.Subscription, "subscription: signing in again does not open the tools");
            check(RestoreConfig.Load(g7.Folder).Mode == RestoreConfig.ModeSubscription, "subscription: the config does not say subscription");
            check(CheckIn(g7, true) == null, "subscription: the trial key is still checked in");
        }

        // ---- the add-on's policy against the static gate, on a throw-away key ------------------------------------

        /// <summary>
        /// For the add-on's Trial policy self-test (src\DeepCarveForCorel\Policy\LicensePolicySelfTest.cs):
        /// <paramref name="decides"/> asks the policy and gives back { decided, open }. The static gate runs on a throw-away
        /// key, a temp folder and a made-up website (nothing real is read, written or called): no key built in -> the
        /// policy decides nothing; active trial -> open; expired / revoked -> locked; a confirmed sign-in -> open.
        /// </summary>
        public static string[] ThroughPolicy(Func<bool[]> decides)
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var root = Path.Combine(Path.GetTempPath(), "deepcarve-policy-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                // a build without any trial public key (empty strings, whatever is built in; no engine, so the real
                // License folder is not read): the policy decides nothing
                LicenseGate.UseForTest(null, "", "");
                var built = decides();
                Check(!LicenseGate.HasKey && built.Length == 2 && !built[0] && built[1], "policy: without the trial public key the policy still decides, or the tools are not open");
                using (var rsa = new RSACng(2048))
                {
                    var p = rsa.ExportParameters(false);
                    string n = Convert.ToBase64String(p.Modulus), e = Convert.ToBase64String(p.Exponent);
                    var now = new DateTime(2026, 12, 11, 15, 0, 0, DateTimeKind.Utc);
                    var ends = now.AddDays(30);
                    var site = new FakeSite();
                    site.Answer = body => Reply(HttpStatusCode.OK, Signed(rsa, Payload((string)body["key"], (string)body["machineId"], now, ends)));
                    LicenseEngine Use(string name)
                    {
                        var g = new LicenseEngine(Path.Combine(root, name), () => now, n, e, Pc, new TrialClient(new HttpClient(site), "https://site.invalid/api/license/activate"));
                        LicenseGate.UseForTest(g, n, e);
                        return g;
                    }
                    bool[] Ask() { LicenseGate.RefreshForTest(); return decides(); }

                    var active = Use("active");
                    Check(Ask()[0] && !Ask()[1], "policy: a new PC without a key is open");
                    Check(active.ActivateAsync(Key, CancellationToken.None).GetAwaiter().GetResult() == null, "policy: the test key was not taken");
                    var a = Ask();
                    Check(a[0] && a[1], "policy: an active trial is not open");

                    active.Trial.NoteServer("expired");
                    a = Ask();
                    Check(a[0] && !a[1], "policy: an expired trial is open");

                    var revoked = Use("revoked");
                    revoked.ActivateAsync(Key, CancellationToken.None).GetAwaiter().GetResult();
                    revoked.Trial.NoteServer("revoked");
                    a = Ask();
                    Check(a[0] && !a[1], "policy: a revoked key is open");

                    revoked.SignedIn();
                    a = Ask();
                    Check(a[0] && a[1], "policy: a confirmed sign-in after the trial is not open");
                }
            }
            catch (Exception ex) { fails.Add("policy: stopped: " + ex.GetType().Name + ": " + ex.Message); }
            finally
            {
                LicenseGate.EndTest();
                try { Directory.Delete(root, true); } catch { }
            }
            return fails.ToArray();
        }

        // ---- removal and restore in a temp folder ----------------------------------------------------------------

        private static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        private static void Files(Action<bool, string> check, string root)
        {
            var addon = Path.Combine(root, "Corel", "Programs64", "Addons", "DeepCarve");
            var license = Path.Combine(root, "Documents", "DeepCarve", "License");
            var settings = Path.Combine(root, "LocalAppData", "DeepCarveForCorel");
            var drawing = Path.Combine(root, "Documents", "Orders", "Smith.cdr");
            var corelExe = Path.Combine(root, "Corel", "Programs64", "CorelDRW.exe");
            Write(drawing, "a drawing");
            Write(corelExe, "corel");
            Write(Path.Combine(settings, "settings.json"), "{\"shop\":\"Gemstone\"}");
            Write(Path.Combine(settings, "WebView2", "Default", "Cookies"), "sign-in");
            var installed = new Dictionary<string, string>
            {
                ["DeepCarve.dll"] = "the tools", ["DeepCarveFiles.exe"] = "files", ["ui\\index.html"] = "<html>", ["ui\\window\\app.js"] = "js",
                ["Fonts\\Geist\\Geist.ttf"] = "geist", ["AppUI.xslt"] = "<normal/>", ["UserUI.xslt"] = "<normalUser/>",
                ["DeepCarveLicense.dll"] = "license", ["DeepCarveLicenseHelper.exe"] = "helper", ["Newtonsoft.Json.dll"] = "json",
                ["CorelDrw.addon"] = "", ["runtimes\\win-x64\\native\\WebView2Loader.dll"] = "loader", ["Microsoft.Web.WebView2.Core.dll"] = "wv2",
                ["Locked\\AppUI.xslt"] = "<locked/>", ["Locked\\UserUI.xslt"] = "<lockedUser/>",
            };
            foreach (var kv in installed) Write(Path.Combine(addon, kv.Key), kv.Value);
            Write(Path.Combine(addon, "Fonts", "MLC", "Roman.ttf"), "licensed font");

            // not an add-on folder: refused, nothing touched
            var wrong = Path.Combine(root, "Corel", "Programs64", "NotAddons", "DeepCarve");
            Write(Path.Combine(wrong, "DeepCarve.dll"), "x");
            Write(Path.Combine(wrong, "DeepCarveLicense.dll"), "x");
            Write(Path.Combine(wrong, "Locked", "AppUI.xslt"), "x");
            var c0 = new RestoreConfig { SettingsFolder = settings };
            bool refused = false;
            try { AddonFiles.Remove(wrong, license, c0, DateTime.UtcNow); } catch (InvalidOperationException) { refused = true; }
            check(refused && File.Exists(Path.Combine(wrong, "DeepCarve.dll")), "remove: a folder that is not Addons\\DeepCarve was changed");
            refused = false;
            try { AddonFiles.Remove(root, license, c0, DateTime.UtcNow); } catch (InvalidOperationException) { refused = true; }
            check(refused, "remove: the folder above the add-on was taken");

            // remove
            var now = new DateTime(2027, 1, 11, 12, 0, 0, DateTimeKind.Utc);
            var config = new RestoreConfig { SettingsFolder = settings, Key = Key, Version = "0.1.12" };
            var r = AddonFiles.Remove(addon, license, config, now);
            check(r.StillThere.Count == 0, "remove: files were left: " + string.Join(", ", r.StillThere));
            foreach (var gone in new[] { "DeepCarve.dll", "DeepCarveFiles.exe", "ui\\index.html", "Fonts\\Geist\\Geist.ttf" })
                check(!File.Exists(Path.Combine(addon, gone)), "remove: " + gone + " is still there");
            check(!Directory.Exists(Path.Combine(addon, "ui")), "remove: the empty ui folder is still there");
            foreach (var kept in new[] { "DeepCarveLicense.dll", "DeepCarveLicenseHelper.exe", "Newtonsoft.Json.dll", "CorelDrw.addon", "runtimes\\win-x64\\native\\WebView2Loader.dll", "Fonts\\MLC\\Roman.ttf" })
                check(File.Exists(Path.Combine(addon, kept)), "remove: " + kept + " was taken out");
            check(File.ReadAllText(Path.Combine(addon, "AppUI.xslt")) == "<locked/>" && File.ReadAllText(Path.Combine(addon, "UserUI.xslt")) == "<lockedUser/>",
                "remove: the prompt's workspace files are not in place");
            check(AddonFiles.IsLocked(addon), "remove: the lock note is missing");
            check(File.ReadAllText(drawing) == "a drawing" && File.Exists(corelExe), "remove: a drawing or CorelDRAW was touched");
            check(File.Exists(Path.Combine(settings, "settings.json")) && File.Exists(Path.Combine(settings, "WebView2", "Default", "Cookies")), "remove: the shop settings or the sign-in were removed");
            var saved = RestoreConfig.Load(license);
            var dll = saved.Removed.FirstOrDefault(f => f.Path == "DeepCarve.dll");
            check(saved.Key == Key && saved.RemovedUtc == now && saved.Removed.Count == 5, "remove: the config file does not list the 5 removed files and the key (" + saved.Removed.Count + ")");
            check(dll != null && dll.Sha256 == VerifiedDownload.Sha256Hex(Encoding.UTF8.GetBytes("the tools")) && dll.Size == 9, "remove: a removed file's check code is wrong");
            check(File.Exists(Path.Combine(license, RestoreConfig.BackupFolder, "settings.json")), "remove: the shop settings were not copied");
            check(AddonFiles.Remove(addon, license, RestoreConfig.Load(license), now).Removed == 0 && RestoreConfig.Load(license).Removed.Count == 5,
                "remove: a second removal lost the list of removed files");

            // restore from a checked download: wrong check code first (nothing changes), then the right one
            File.Delete(Path.Combine(settings, "settings.json"));
            var zip = Path.Combine(root, "payload.zip");
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                foreach (var kv in installed)
                {
                    if (kv.Key.StartsWith("Locked\\") || kv.Key.StartsWith("runtimes\\")) continue;
                    using (var w = new StreamWriter(z.CreateEntry("DeepCarve/" + kv.Key.Replace('\\', '/')).Open())) w.Write(kv.Value);
                }
            }
            string sha;
            using (var s = File.OpenRead(zip)) sha = VerifiedDownload.Sha256Hex(s);
            bool damaged = false;
            try { AddonFiles.Restore(addon, SetupPayload.FromZipFile(zip, new string('0', 64)), license, RestoreConfig.Load(license), now); }
            catch (InvalidOperationException) { damaged = true; }
            check(damaged && AddonFiles.IsLocked(addon) && !File.Exists(Path.Combine(addon, "DeepCarve.dll")), "restore: a download with the wrong check code was put in");
            var restored = AddonFiles.Restore(addon, SetupPayload.FromZipFile(zip, sha), license, RestoreConfig.Load(license), now.AddMinutes(5));
            check(restored == installed.Count - 3, "restore: not every file was written (" + restored + ")");
            foreach (var kv in installed)
            {
                if (kv.Key.StartsWith("Locked\\")) continue;
                var f = Path.Combine(addon, kv.Key);
                check(File.Exists(f) && File.ReadAllText(f) == kv.Value, "restore: " + kv.Key + " is not as it was");
            }
            check(File.Exists(Path.Combine(addon, "Fonts", "MLC", "Roman.ttf")), "restore: the MLC fonts were lost");
            check(!AddonFiles.IsLocked(addon), "restore: the lock note is still there");
            check(File.ReadAllText(Path.Combine(settings, "settings.json")) == "{\"shop\":\"Gemstone\"}", "restore: the shop settings were not put back");
            var after = RestoreConfig.Load(license);
            check(after.Mode == RestoreConfig.ModeSubscription && after.Removed.Count == 0 && after.RemovedUtc == null && after.Key == Key,
                "restore: the config file does not say subscription with nothing removed (and the key kept)");
        }

        private static void Judge(Action<bool, string> check)
        {
            check(TrialClient.Judge(200, "{\"payload\":\"x\",\"signature\":\"y\"}").Kind == ActivateKind.Ok, "website: 200 is not OK");
            check(TrialClient.Judge(200, "{}").Kind == ActivateKind.BadAnswer, "website: an empty 200 is OK");
            check(TrialClient.Judge(403, "{\"error\":\"expired\"}").Kind == ActivateKind.Expired, "website: expired");
            check(TrialClient.Judge(400, "{\"error\":\"bad_request\"}").Kind == ActivateKind.BadRequest, "website: bad request");
            check(TrialClient.Judge(429, "").Kind == ActivateKind.SlowDown, "website: 429 without a body");
            check(TrialClient.Judge(502, "<html>").Kind == ActivateKind.NoAnswer, "website: a gateway error");
        }
    }
}
