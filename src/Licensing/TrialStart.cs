using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Licensing
{
    /// <summary>
    /// Where the registration setup asks deepcarve.design for a trial key (docs\trial-key.md, "Installer trial start
    /// (proposed)"): ONE place for the address and the three paths, so they are easy to change once the website session
    /// confirms them. PROPOSED, not yet confirmed by the website.
    /// </summary>
    internal static class TrialSite
    {
        public const string Base = "https://deepcarve.design";
        public const string StartPath = "/api/trial/start";
        public const string VerifyPath = "/api/trial/verify";
        public const string PhonePath = "/api/trial/phone";

        /// <summary>
        /// The address to use: <see cref="Base"/>, or a test server given on setup's command line (--trial-site), which is
        /// taken only when it is on this PC (localhost, 127.0.0.1, ::1). Anything else is ignored, so no command line can
        /// send what was typed anywhere but deepcarve.design.
        /// </summary>
        public static string Pick(string testBase)
        {
            if (string.IsNullOrWhiteSpace(testBase) || !Uri.TryCreate(testBase.Trim(), UriKind.Absolute, out var u)) return Base;
            if ((u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) || !u.IsLoopback) return Base;
            return u.GetLeftPart(UriPartial.Authority);
        }

        /// <summary>The --trial-site value of a command line, or null.</summary>
        public static string FromArgs(string[] args)
        {
            if (args == null) return null;
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--trial-site") return args[i + 1];
            return null;
        }
    }

    /// <summary>What the person gives for the trial: the form's fields (HubSpot's, read from the form page when it gives
    /// them, else typed on the phone check screen). Kept in memory only and sent only to deepcarve.design.</summary>
    internal sealed class TrialContact
    {
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Company { get; set; }
        public string Email { get; set; }
        public string Phone { get; set; }

        /// <summary>Plain words for what is missing or not right, or null when it can be sent.</summary>
        public string Problem()
        {
            if (string.IsNullOrWhiteSpace(FirstName) || string.IsNullOrWhiteSpace(LastName)) return "Type your first and last name.";
            if (string.IsNullOrWhiteSpace(Email) || !Regex.IsMatch(Email.Trim(), @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) return "Type your email address.";
            return PhoneProblem(Phone);
        }

        public static string PhoneProblem(string phone)
        {
            var digits = Regex.Replace(phone ?? "", @"\D", "");
            return digits.Length < 10 || digits.Length > 15 ? "Type a phone number that can get text messages, with its area code." : null;
        }

        public TrialContact Copy() => (TrialContact)MemberwiseClone();
    }

    internal enum TrialStartKind
    {
        Ok, PhoneInvalid, TooManyCodes, SmsFailed, Closed, WrongCode, ExpiredCode, TooManyComputers, NoAnswer, BadAnswer
    }

    /// <summary>A download link the website may give with the key: { url, sha256, size, version }.</summary>
    internal sealed class TrialDownload
    {
        public string Url { get; set; }
        public string Sha256 { get; set; }
        public long Size { get; set; }
        public string Version { get; set; }
    }

    internal sealed class TrialStartResult
    {
        public TrialStartKind Kind { get; internal set; }
        public int Status { get; internal set; }
        public string RequestId { get; internal set; }
        public string Key { get; internal set; }
        /// <summary>{ payload, signature } exactly as the website signed it (the payload string is kept byte for byte).</summary>
        public string SignedJson { get; internal set; }
        public TrialDownload Download { get; internal set; }
    }

    /// <summary>
    /// The three calls (PROPOSED contract, docs\trial-key.md):
    ///   POST {base}/api/trial/start  {firstName,lastName,company,email,phone,machineId,appVersion} -> 200 {requestId}
    ///        | 4xx {error: phone_invalid | too_many_codes | sms_failed | closed}
    ///        (the site writes the phone to the HubSpot contact on every start: a number changed after a failed first
    ///        start has no requestId yet and comes this way, not through /phone; review, 2026-12-11)
    ///   POST {base}/api/trial/verify {requestId, code} -> 200 {key, payload, signature, download: {url,sha256,size,version} | null}
    ///        | 4xx {error: wrong_code | expired_code | too_many_computers}
    ///   POST {base}/api/trial/phone  {requestId, phone} -> 200 {requestId} (a new code is sent; the site adds the number to HubSpot)
    /// The website texts the 4-digit code through Twilio; setup holds no Twilio (or HubSpot) credentials. No redirect is
    /// followed on these calls (the client has none): a 3xx is an answer setup can't use, so the help screen; the site
    /// must answer at exactly {base}{path}.
    /// </summary>
    internal sealed class TrialStartClient
    {
        private readonly HttpClient _http;
        private readonly string _base;

        public TrialStartClient(HttpClient http, string baseUrl)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _base = (baseUrl ?? TrialSite.Base).TrimEnd('/');
        }

        public static HttpClient MakeHttp() => TrialClient.MakeHttp();

        public Task<TrialStartResult> StartAsync(TrialContact c, string machineId, string appVersion, CancellationToken cancel)
            => PostAsync(TrialSite.StartPath, new JObject
            {
                ["firstName"] = (c.FirstName ?? "").Trim(), ["lastName"] = (c.LastName ?? "").Trim(), ["company"] = (c.Company ?? "").Trim(),
                ["email"] = (c.Email ?? "").Trim(), ["phone"] = (c.Phone ?? "").Trim(), ["machineId"] = machineId, ["appVersion"] = appVersion ?? "",
            }, false, cancel);

        public Task<TrialStartResult> VerifyAsync(string requestId, string code, CancellationToken cancel)
            => PostAsync(TrialSite.VerifyPath, new JObject { ["requestId"] = requestId, ["code"] = code }, true, cancel);

        public Task<TrialStartResult> PhoneAsync(string requestId, string phone, CancellationToken cancel)
            => PostAsync(TrialSite.PhonePath, new JObject { ["requestId"] = requestId, ["phone"] = (phone ?? "").Trim() }, false, cancel);

        private async Task<TrialStartResult> PostAsync(string path, JObject body, bool verify, CancellationToken cancel)
        {
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Post, _base + path))
                {
                    req.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                    req.Headers.Accept.ParseAdd("application/json");
                    using (var res = await _http.SendAsync(req, cancel).ConfigureAwait(false))
                    {
                        var text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return Judge((int)res.StatusCode, text, verify);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is System.IO.IOException || ex is WebException)
            {
                return new TrialStartResult { Kind = TrialStartKind.NoAnswer };
            }
        }

        /// <summary>What an answer means (pure, for the self-test).</summary>
        internal static TrialStartResult Judge(int status, string body, bool verify)
        {
            var r = new TrialStartResult { Status = status };
            JObject o = null;
            try { o = SignedAnswer.ReadJson(body ?? "") as JObject; } catch (JsonException) { }
            if (status == 200)
            {
                if (o == null) { r.Kind = TrialStartKind.BadAnswer; return r; }
                if (!verify)
                {
                    r.RequestId = SignedAnswer.Text(o["requestId"]);
                    r.Kind = string.IsNullOrWhiteSpace(r.RequestId) ? TrialStartKind.BadAnswer : TrialStartKind.Ok;
                    return r;
                }
                var key = TrialKey.Normalize(SignedAnswer.Text(o["key"]));
                var signed = new JObject { ["payload"] = o["payload"], ["signature"] = o["signature"] }.ToString(Formatting.None);
                if (key == null || !SignedAnswer.Split(signed, out _, out _)) { r.Kind = TrialStartKind.BadAnswer; return r; }
                r.Key = key;
                r.SignedJson = signed;
                r.Download = ReadDownload(o["download"] as JObject);
                r.Kind = TrialStartKind.Ok;
                return r;
            }
            switch (o == null ? null : SignedAnswer.Text(o["error"]))
            {
                case "phone_invalid": r.Kind = TrialStartKind.PhoneInvalid; break;
                case "too_many_codes": r.Kind = TrialStartKind.TooManyCodes; break;
                case "sms_failed": r.Kind = TrialStartKind.SmsFailed; break;
                case "closed": r.Kind = TrialStartKind.Closed; break;
                case "wrong_code": r.Kind = TrialStartKind.WrongCode; break;
                case "expired_code": r.Kind = TrialStartKind.ExpiredCode; break;
                case "too_many_computers": r.Kind = TrialStartKind.TooManyComputers; break;
                default: r.Kind = status >= 500 || status == 0 ? TrialStartKind.NoAnswer : TrialStartKind.BadAnswer; break;
            }
            return r;
        }

        /// <summary>The download link, only when every part is there and right (an https address, or one on this PC for
        /// the tests; a 64-character SHA-256; a size; a version). Anything else: null (setup then uses its own download).</summary>
        internal static TrialDownload ReadDownload(JObject d)
        {
            if (d == null) return null;
            var url = SignedAnswer.Text(d["url"]);
            var sha = (SignedAnswer.Text(d["sha256"]) ?? "").ToLowerInvariant();
            var version = SignedAnswer.Text(d["version"]);
            long size = 0;
            var s = d["size"];
            if (s != null && (s.Type == JTokenType.Integer || s.Type == JTokenType.Float)) size = (long)s;
            if (!Uri.TryCreate(url ?? "", UriKind.Absolute, out var u)) return null;
            if (!(u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp && u.IsLoopback)) return null;
            if (sha.Length != 64 || !Regex.IsMatch(sha, "^[0-9a-f]{64}$") || size <= 0 || string.IsNullOrWhiteSpace(version)) return null;
            return new TrialDownload { Url = u.AbsoluteUri, Sha256 = sha, Size = size, Version = version.Trim() };
        }
    }

    /// <summary>
    /// The phone check of the registration setup, without a window (src\DeepCarveSetup\RegisterForm.cs shows it; the
    /// self-test drives it against a local fake website): send the code, type the 4 digits, send again, use a different
    /// number; then the key and its signed answer, kept in memory until the install is done, then written where the
    /// add-on's trial gate reads them (TrialStore, Documents\DeepCarve\License\trial.json), so the add-on never asks for a
    /// key. <see cref="NeedsHelp"/>: the key can't be had (no internet, the website closed or refused, one PC per key):
    /// nothing may be downloaded, the help screen with DeepCarve's phone and email shows instead.
    /// </summary>
    internal sealed class TrialSignup
    {
        public static readonly string HelpWords =
            "DeepCarve could not give this computer a trial key, so nothing was downloaded. Contact DeepCarve: " +
            LicenseWords.Phone + ", " + LicenseWords.Email + ".";
        /// <summary>The file every Trial download carries (the trial gate, inside payload.zip): the registration setup installs
        /// nothing without it (Registration.RequiredFile), the same test tools\publish-release.ps1 makes on payload.zip.</summary>
        public const string GateFile = "DeepCarve/DeepCarveLicense.dll";
        public static readonly string WrongBuildWords =
            "The download is not the DeepCarve trial, so it was deleted and nothing was installed. Contact DeepCarve: " +
            LicenseWords.Phone + ", " + LicenseWords.Email + ".";
        public const string CodeWords = "Type the 4-digit code from the text message.";
        public const string WrongCodeWords = "That code is not right. Check the text message and type the 4 digits again.";
        public const string ExpiredCodeWords = "That code has run out. Press Send again for a new one.";
        public const string PhoneInvalidWords = "That phone number was not accepted. Check it, or use a different number.";
        public const string TooManyCodesWords = "Too many codes went to that number. Use a different number, or contact DeepCarve.";
        public const string SmsFailedWords = "A text message could not be sent to that number. Use a different number that can get text messages.";

        private readonly TrialStartClient _client;
        private readonly string _machineId, _appVersion;

        public TrialSignup(TrialStartClient client, string machineId, string appVersion)
        {
            _client = client;
            _machineId = machineId;
            _appVersion = appVersion;
        }

        public TrialContact Contact { get; private set; }
        public string RequestId { get; private set; }
        /// <summary>The code was sent: the 4 digits can be typed.</summary>
        public bool CodeSent => RequestId != null;
        /// <summary>The key can't be had: show the help screen, download nothing.</summary>
        public bool NeedsHelp { get; private set; }
        public string Key { get; private set; }
        public string SignedJson { get; private set; }
        public TrialDownload Download { get; private set; }
        public bool Done => Key != null;

        /// <summary>Sends the code to the contact's phone (the first time). Null when sent, else the words to show.</summary>
        public async Task<string> SendCodeAsync(TrialContact contact, CancellationToken cancel)
        {
            var problem = contact?.Problem();
            if (problem != null) return problem;
            Contact = contact.Copy();
            var r = await _client.StartAsync(Contact, _machineId, _appVersion, cancel).ConfigureAwait(false);
            if (r.Kind == TrialStartKind.Ok) { RequestId = r.RequestId; return null; }
            return Words(r.Kind);
        }

        /// <summary>A new code to the same number.</summary>
        public Task<string> SendAgainAsync(CancellationToken cancel)
            => RequestId == null ? SendCodeAsync(Contact, cancel) : ChangeNumberAsync(Contact.Phone, cancel);

        /// <summary>"Use a different number": the new number gets a new code (the website adds it to HubSpot).</summary>
        public async Task<string> ChangeNumberAsync(string phone, CancellationToken cancel)
        {
            var problem = TrialContact.PhoneProblem(phone);
            if (problem != null) return problem;
            if (RequestId == null) { var c = (Contact ?? new TrialContact()).Copy(); c.Phone = phone; return await SendCodeAsync(c, cancel).ConfigureAwait(false); }
            var r = await _client.PhoneAsync(RequestId, phone, cancel).ConfigureAwait(false);
            if (r.Kind == TrialStartKind.Ok) { RequestId = r.RequestId; Contact.Phone = phone.Trim(); return null; }
            return Words(r.Kind);
        }

        /// <summary>The 4 digits typed. Null when the key is had, else the words to show.</summary>
        public async Task<string> VerifyAsync(string code, CancellationToken cancel)
        {
            code = Regex.Replace(code ?? "", @"\s", "");
            if (!Regex.IsMatch(code, "^[0-9]{4}$")) return CodeWords;
            if (RequestId == null) return CodeWords;
            var r = await _client.VerifyAsync(RequestId, code, cancel).ConfigureAwait(false);
            if (r.Kind != TrialStartKind.Ok) return Words(r.Kind);
            // the signed answer checked BEFORE the key counts (review, 2026-12-11): an answer that is not signed by
            // deepcarve.design, not a trial answer, or for another key or another computer never starts the download.
            // The same check the add-on makes (TrialStore.Verify). Without the trial public key built in (the gate is off)
            // there is nothing to check it with; the add-on then checks the key in at its first start.
            var refused = CheckAnswer(r.Key, r.SignedJson);
            if (refused != null) { Refused = refused; return Words(TrialStartKind.BadAnswer); }
            Key = r.Key;
            SignedJson = r.SignedJson;
            Download = r.Download;
            return null;
        }

        /// <summary>
        /// What the setup flow gets once the key is had: done; the website's download link when it gave one (else the
        /// trial releases, the setup's own source); and, whichever way it comes, the download must carry the trial gate
        /// (<see cref="GateFile"/>): the link is outside what the website signs, and a Full build would run with no trial
        /// and no sign-in (review, 2026-12-11). <paramref name="linkHttp"/>: LinkReleaseSource.MakeHttp().
        /// </summary>
        public DeepCarve.Shared.Registration ToRegistration(HttpClient linkHttp)
        {
            if (!Done) return new DeepCarve.Shared.Registration { Done = false, NeedsHelp = NeedsHelp, Message = HelpWords };
            var d = Download;
            return new DeepCarve.Shared.Registration
            {
                Done = true,
                Download = d == null ? null : new DeepCarve.Shared.LinkReleaseSource(linkHttp, d.Url, d.Sha256, d.Size, d.Version),
                RequiredFile = GateFile,
                WrongBuildWords = WrongBuildWords,
            };
        }

        /// <summary>Why the signed answer is not good for <paramref name="key"/> on this computer (signature, kind, key,
        /// computer: TrialStore.Verify), or null when it is, or when no trial public key is built in.</summary>
        internal string CheckAnswer(string key, string signedJson)
        {
            if (!TrialPublicKey.HasKey) return null;
            if (!SignedAnswer.Split(signedJson, out var payload, out var signature)) return "the trial answer is not complete";
            var store = new TrialStore(TrialStore.DefaultFolder, null, TrialPublicKey.Modulus, TrialPublicKey.Exponent, _machineId);
            return store.Verify(payload, signature, key, out var why) == null ? why ?? "the trial answer was refused" : null;
        }

        /// <summary>Why the last answer was refused (for setup's log), or null.</summary>
        public string Refused { get; private set; }

        private string Words(TrialStartKind k)
        {
            switch (k)
            {
                case TrialStartKind.PhoneInvalid: return PhoneInvalidWords;
                case TrialStartKind.TooManyCodes: return TooManyCodesWords;
                case TrialStartKind.SmsFailed: return SmsFailedWords;
                case TrialStartKind.WrongCode: return WrongCodeWords;
                case TrialStartKind.ExpiredCode: return ExpiredCodeWords;
                default: NeedsHelp = true; return HelpWords;   // closed, one PC per key, no answer, an answer setup can't use
            }
        }

        /// <summary>
        /// Writes the key and its signed answer where the add-on's trial gate reads them (<paramref name="licenseFolder"/>,
        /// normally TrialStore.DefaultFolder), checked the same way the add-on checks them (TrialStore.Accept: signature,
        /// kind, key, this PC). Without the trial public key built in (the gate is off) only the key is kept: the add-on
        /// then checks it in at its first start. Also restore.json { mode: trial, key }. Null when kept, else why not.
        /// </summary>
        public string Keep(string licenseFolder, DateTime nowUtc)
        {
            if (Key == null) return "no key";
            try
            {
                System.IO.Directory.CreateDirectory(licenseFolder);
                var store = new TrialStore(licenseFolder, () => nowUtc, TrialPublicKey.Modulus, TrialPublicKey.Exponent, _machineId);
                if (TrialPublicKey.HasKey)
                {
                    if (store.Accept(SignedJson, Key, out var why) == null) return why;
                }
                else store.KeepKey(Key);
                var c = RestoreConfig.Load(licenseFolder);
                if (c.Mode != RestoreConfig.ModeSubscription) c.Mode = RestoreConfig.ModeTrial;
                c.Key = Key;
                c.Save(licenseFolder, nowUtc);
                return null;
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                return ex.Message;
            }
        }
    }
}
