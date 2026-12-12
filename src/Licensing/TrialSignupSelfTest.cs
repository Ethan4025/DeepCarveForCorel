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
    /// is sent, no HubSpot form is touched) and a temp folder (run by tools\check-license.ps1): start -> verify -> the key
    /// and its signed answer written where the add-on reads them; a wrong code; a different number; a number that can't get
    /// texts; the site closed or down -> the help screen and NO download; a download link from the site, checked by its
    /// SHA-256. Returns the failures (empty = all good).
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
                        "start: the call does not send the form's fields, this PC's id and the version as proposed");
                    Check(body != null && body.Properties().All(x => new[] { "firstName", "lastName", "company", "email", "phone", "machineId", "appVersion" }.Contains(x.Name)), "start: the call sends more than proposed");
                    Check(Run(s1.VerifyAsync("12a4", CancellationToken.None)) == TrialSignup.CodeWords && site.Count("/api/trial/verify") == 0, "verify: a code that is not 4 digits is sent");
                    Check(Run(s1.VerifyAsync(Code, CancellationToken.None)) == null && s1.Done && s1.Key == Key && !s1.NeedsHelp, "verify: the right code does not give the key");
                    var keyed = Path.Combine(root, "keyed");
                    var now = DateTime.UtcNow;
                    TrialPublicKey.UseForTest(n, e);
                    try
                    {
                        Check(s1.Keep(keyed, now) == null, "keep: the signed answer was not kept");
                        var st = new TrialStore(keyed, () => now, n, e, Pc).Evaluate();
                        Check(st.Kind == TrialKind.Active && st.Key == Key, "keep: the add-on's trial store does not read the kept answer as an active trial (" + st.Kind + ", " + st.Why + ")");
                        Check(RestoreConfig.Load(keyed).Key == Key && RestoreConfig.Load(keyed).Mode == RestoreConfig.ModeTrial, "keep: restore.json does not say trial with the key");
                        // an answer for another PC is refused by the same check the add-on makes
                        var other = new TrialSignup(new TrialStartClient(http, site.Base), MachineId.Compute("another", "PC"), "0.1.12");
                        Run(other.SendCodeAsync(pat, CancellationToken.None));
                        site.SignFor = Pc;
                        Run(other.VerifyAsync(Code, CancellationToken.None));
                        site.SignFor = null;
                        Check(other.Keep(Path.Combine(root, "other"), now) != null, "keep: an answer signed for another PC is kept");
                    }
                    finally { TrialPublicKey.UseForTest(null, null); }
                    // without the trial public key (the gate is off): only the key is kept
                    var bare = Path.Combine(root, "bare");
                    Check(s1.Keep(bare, now) == null && new TrialStore(bare, () => now, "", "", Pc).KeptKey() == Key, "keep: without the public key the key is not kept");

                    // 2. a wrong code, then the right one
                    var s2 = New();
                    Run(s2.SendCodeAsync(pat, CancellationToken.None));
                    Check(Run(s2.VerifyAsync("1111", CancellationToken.None)) == TrialSignup.WrongCodeWords && !s2.Done && !s2.NeedsHelp, "wrong code: not said, or it ends the registration");
                    site.Expired = true;
                    Check(Run(s2.VerifyAsync(Code, CancellationToken.None)) == TrialSignup.ExpiredCodeWords && !s2.NeedsHelp, "expired code: not said");
                    site.Expired = false;
                    Check(Run(s2.SendAgainAsync(CancellationToken.None)) == null && site.Count("/api/trial/phone") == 1, "send again: no new code was asked for");
                    Check(Run(s2.VerifyAsync(Code, CancellationToken.None)) == null && s2.Done, "wrong code: the right code after it does not give the key");

                    // 3. a number that can't get texts, then a different number
                    var s3 = New();
                    site.StartError = "sms_failed";
                    Check(Run(s3.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.SmsFailedWords && !s3.NeedsHelp && !s3.CodeSent, "no texts: not said, or it ends the registration");
                    site.StartError = null;
                    Check(Run(s3.ChangeNumberAsync("330 555 0199", CancellationToken.None)) == null && s3.CodeSent && (string)site.LastBody("/api/trial/start")["phone"] == "330 555 0199",
                        "different number: the new number is not sent");
                    var before = s3.RequestId;
                    Check(Run(s3.ChangeNumberAsync("330 555 0142", CancellationToken.None)) == null && s3.RequestId != before &&
                          (string)site.LastBody("/api/trial/phone")["phone"] == "330 555 0142" && (string)site.LastBody("/api/trial/phone")["requestId"] == before,
                        "different number: the change is not sent with the request, or the new request is not used");
                    Check(Run(s3.VerifyAsync(Code, CancellationToken.None)) == null && s3.Done && s3.Contact.Phone == "330 555 0142", "different number: the code for the new number does not give the key");

                    // 4. the site closed or down: help screen, no download
                    var s4 = New();
                    site.StartError = "closed";
                    Check(Run(s4.SendCodeAsync(pat, CancellationToken.None)) == TrialSignup.HelpWords && s4.NeedsHelp, "closed: the help screen is not asked for");
                    site.StartError = null;
                    var s5 = New();
                    Run(s5.SendCodeAsync(pat, CancellationToken.None));
                    site.VerifyError = "too_many_computers";
                    Check(Run(s5.VerifyAsync(Code, CancellationToken.None)) == TrialSignup.HelpWords && s5.NeedsHelp && !s5.Done, "one PC per key: the help screen is not asked for");
                    site.VerifyError = null;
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

                    // 5. a download link with the key: used instead of the releases repo, checked by its SHA-256
                    var exe = Encoding.ASCII.GetBytes("MZ made-up setup for the self-test " + Guid.NewGuid());
                    site.File = exe;
                    site.Download = new JObject { ["url"] = site.Base + "/files/DeepCarveSetup-Trial.exe", ["sha256"] = VerifiedDownload.Sha256Hex(exe), ["size"] = exe.Length, ["version"] = "0.1.12" };
                    var s6 = New();
                    Run(s6.SendCodeAsync(pat, CancellationToken.None));
                    Run(s6.VerifyAsync(Code, CancellationToken.None));
                    Check(s6.Download != null && s6.Download.Size == exe.Length, "link: the download link is not read");
                    var dl = Path.Combine(root, "download-link");
                    Directory.CreateDirectory(dl);
                    sources = 0;
                    var linked = new SetupFlow
                    {
                        Folder = dl,
                        Register = c => Task.FromResult(new Registration { Done = true, Download = new LinkReleaseSource(http, s6.Download.Url, s6.Download.Sha256, s6.Download.Size, s6.Download.Version) }),
                        Source = () => { sources++; return null; },
                        OpenDownload = f => throw new InvalidOperationException("self-test: downloaded and checked"),
                    };
                    o = linked.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
                    var got = Path.Combine(dl, "DeepCarveSetup-0.1.12.exe");
                    Check(o.Message == "self-test: downloaded and checked" && sources == 0 && File.Exists(got) && File.ReadAllBytes(got).SequenceEqual(exe),
                        "link: the linked file was not downloaded and checked, or the releases repo was asked (" + o.Message + ")");
                    site.File = Encoding.ASCII.GetBytes("MZ something else, same length".PadRight(exe.Length).Substring(0, exe.Length));
                    o = linked.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Check(!o.Ok && o.Message == SetupFlow.MismatchWords, "link: a file that does not match its SHA-256 is taken");
                    site.Download = new JObject { ["url"] = "http://example.invalid/x.exe", ["sha256"] = VerifiedDownload.Sha256Hex(exe), ["size"] = exe.Length, ["version"] = "0.1.12" };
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

        /// <summary>A made-up deepcarve.design: the three proposed trial calls and one download, on 127.0.0.1.</summary>
        private sealed class FakeSite : IDisposable
        {
            private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly RSA _rsa;
            private readonly List<KeyValuePair<string, JObject>> _calls = new List<KeyValuePair<string, JObject>>();
            private volatile bool _stop;
            private int _ids;
            public string Base { get; }
            public volatile string StartError, VerifyError, SignFor;
            public volatile bool Expired;
            public volatile JObject Download;
            public volatile byte[] File;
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

            public int Count(string path) { lock (_calls) return _calls.Count(c => c.Key == path); }
            public JObject LastBody(string path) { lock (_calls) return _calls.LastOrDefault(c => c.Key == path).Value; }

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
                    foreach (var l in lines) if (l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(l.Substring(15).Trim(), out length);
                    var bytes = new byte[length];
                    for (int read = 0; read < length;) { int k = s.Read(bytes, read, length - read); if (k <= 0) break; read += k; }
                    JObject body = null;
                    try { if (length > 0) body = JObject.Parse(Encoding.UTF8.GetString(bytes)); } catch (JsonException) { }
                    lock (_calls) _calls.Add(new KeyValuePair<string, JObject>(path, body));

                    if (path == "/files/DeepCarveSetup-Trial.exe" && File != null) { Send(s, 200, "application/octet-stream", File); return; }
                    if (parts[0] != "POST" || body == null) { Json(s, 404, new JObject { ["error"] = "not_found" }); return; }
                    switch (path)
                    {
                        case TrialSite.StartPath:
                            if (StartError != null) Json(s, 400, new JObject { ["error"] = StartError });
                            else Json(s, 200, new JObject { ["requestId"] = "req-" + Interlocked.Increment(ref _ids), });
                            return;
                        case TrialSite.PhonePath:
                            Json(s, 200, new JObject { ["requestId"] = "req-" + Interlocked.Increment(ref _ids) });
                            return;
                        case TrialSite.VerifyPath:
                            if (VerifyError != null) { Json(s, 403, new JObject { ["error"] = VerifyError }); return; }
                            if (Expired) { Json(s, 400, new JObject { ["error"] = "expired_code" }); return; }
                            if ((string)body["code"] != Code) { Json(s, 400, new JObject { ["error"] = "wrong_code" }); return; }
                            JObject start;
                            lock (_calls) start = _calls.LastOrDefault(x => x.Key == TrialSite.StartPath).Value;
                            var now = DateTime.UtcNow;
                            var payload = new JObject
                            {
                                ["format"] = 1, ["kind"] = "trial", ["licenseKey"] = Key, ["machineId"] = SignFor ?? (string)start?["machineId"],
                                ["subscription"] = new JObject { ["active"] = true, ["ends"] = SignedAnswer.Stamp(now.AddDays(30)) },
                                ["offlineDays"] = 7, ["issued"] = SignedAnswer.Stamp(now), ["expires"] = SignedAnswer.Stamp(now.AddDays(7)),
                            }.ToString(Formatting.None);
                            var sig = Convert.ToBase64String(_rsa.SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
                            Json(s, 200, new JObject { ["key"] = Key, ["payload"] = payload, ["signature"] = sig, ["download"] = Download == null ? JValue.CreateNull() : (JToken)Download });
                            return;
                        default:
                            Json(s, 404, new JObject { ["error"] = "not_found" });
                            return;
                    }
                }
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
