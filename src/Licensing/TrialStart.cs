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
    /// Every network address of the Trial edition (owner, 2026-12-12: "the download and checks for the download should all
    /// go to download.deepcarve.design, this is the subdomain for checking licenses (except for checking a valid
    /// subscription)"): ONE place for the address and the paths. They are the website's routes (deepcarve.design
    /// api\trial\start.js, verify.js, phone.js, update.js, api\license\activate.js, api\full\restore.js; live, confirmed
    /// against its code 2026-12-12). tools\check-hosts.ps1 (run by tools\check-license.ps1, so by every release) pins the
    /// Trial builds to <see cref="AllowedHosts"/> and TrialUpdateSelfTest checks these constants.
    /// </summary>
    internal static class TrialSite
    {
        /// <summary>The ONE host of every trial, license, update, restore and download call.</summary>
        public const string Host = "download.deepcarve.design";
        public const string Base = "https://" + Host;
        /// <summary>Reserving this PC's trial key as the registration launcher opens (owner, 2026-12-12, saved memory
        /// trial-launch-key-binding): before the form, while the welcome film plays. No key reserved: the download can't
        /// start (RegisterTrial.cs). The same download.deepcarve.design base as the three calls below.</summary>
        public const string OpenPath = "/api/trial/open";
        public const string StartPath = "/api/trial/start";
        public const string VerifyPath = "/api/trial/verify";
        public const string PhonePath = "/api/trial/phone";
        /// <summary>The key's check-in (TrialClient): the same call activates a key on a PC and checks it in later.</summary>
        public const string ActivatePath = "/api/license/activate";
        /// <summary>The Trial add-on's update check (TrialUpdates.cs).</summary>
        public const string UpdatePath = "/api/trial/update";
        /// <summary>The Full download after a confirmed paid sign-in (RestoreFlow, FullRestoreSource).</summary>
        public const string RestorePath = "/api/full/restore";
        /// <summary>The company's shared shop setup file (CompanySetupClient): the add-on syncs the whole-shop .dcsetup to
        /// the trial key's organization. GET/PUT the file; the info path is the cheap metadata (sha256) check at sign-in.
        /// The company is found from the key on the server (key -> user -> organization); the add-on sends no company id.</summary>
        public const string CompanySetupPath = "/api/company/setup";
        public const string CompanySetupInfoPath = "/api/company/setup/info";

        /// <summary>The sign-in, the subscription check and the signed-in account's own data (deepcarve.online's web app
        /// and API; SessionCheck, DeepCarveSession, orders, pricing, stage files). Never a trial, license, update,
        /// restore or download call.</summary>
        public const string AccountWeb = "deepcarve.online";
        public const string AccountApi = "api.deepcarve.online";

        /// <summary>
        /// The hosts a download link the site gave may be on, or redirect to: the site itself, and GitHub's signed
        /// release-file hosts (lib\services.js gives the Location of a GitHub release asset, a short-lived signed link on
        /// one of these). Never github.com or api.github.com: the Trial edition holds no GitHub key and asks GitHub nothing
        /// itself.
        /// </summary>
        public static readonly string[] DownloadHosts = { Host, "objects.githubusercontent.com", "release-assets.githubusercontent.com" };

        /// <summary>The hosts of the trial, license, update, restore and sign-in calls. The Trial may also reach the Virtual
        /// Display (display.deepcarve.design, Vercel Blob uploads; owner, 2026-12-15: "make sure the full and trial have the
        /// same features apart from licensing"); tools\check-hosts.ps1 -Report lists every allowed host.</summary>
        public static readonly string[] AllowedHosts = { Host, AccountWeb, AccountApi, "objects.githubusercontent.com", "release-assets.githubusercontent.com" };

        /// <summary>A download address (or a redirect of one) the Trial edition may fetch: https on one of
        /// <see cref="DownloadHosts"/>, or an address on this PC (the self-tests' made-up site).</summary>
        public static bool IsDownloadHost(Uri u)
        {
            if (u == null || !u.IsAbsoluteUri) return false;
            if (u.IsLoopback) return u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps;
            if (u.Scheme != Uri.UriSchemeHttps || !u.IsDefaultPort) return false;
            var host = u.Host.ToLowerInvariant();
            return Array.IndexOf(DownloadHosts, host) >= 0;
        }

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

    /// <summary>What the person gives for the trial: the registration form's fields (setup's own form, RegisterTrial.cs;
    /// owner, 2026-12-12: no embedded form, the site sends the lead on). Kept in memory only and sent only to
    /// download.deepcarve.design.</summary>
    internal sealed class TrialContact
    {
        /// <summary>The site's limits (lib\trial.js start: str() trims, then cuts to these) and the form boxes' MaxLength.</summary>
        public const int NameMax = 100, CompanyMax = 200, EmailMax = 254, PhoneMax = 40, AppVersionMax = 40;
        public const string FirstNameWords = "Type your first name.";
        public const string LastNameWords = "Type your last name.";
        public const string EmailWords = "Type your whole email address, with the @ and the part after it.";
        public const string PhoneWords = "Type a phone number that can get text messages, with its area code.";

        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Company { get; set; }
        public string Email { get; set; }
        public string Phone { get; set; }

        /// <summary>A value as the site reads it (lib\trial.js str): trimmed, then cut to <paramref name="max"/>.</summary>
        public static string Cut(string v, int max)
        {
            v = (v ?? "").Trim();
            return v.Length > max ? v.Substring(0, max) : v;
        }

        /// <summary>The fields as they are sent: trimmed and cut as the site cuts them, the email in lower case.</summary>
        public string SentFirstName => Cut(FirstName, NameMax);
        public string SentLastName => Cut(LastName, NameMax);
        public string SentCompany => Cut(Company, CompanyMax);
        public string SentEmail => Cut(Email, EmailMax).ToLowerInvariant();
        public string SentPhone => Cut(Phone, PhoneMax);

        /// <summary>The site's email rule (lib\trial.js: /^[^\s@]+@[^\s@]+\.[^\s@]+$/ on the trimmed, cut, lower-case email).</summary>
        public static bool EmailOk(string email) => Regex.IsMatch(email ?? "", @"^[^\s@]+@[^\s@]+\.[^\s@]+$");

        /// <summary>
        /// The words for each field that is missing or not right (empty: it can be sent), the same rules the site applies
        /// (lib\trial.js start): first and last name required, company optional, the email by its rule, the phone by
        /// lib\keys.js normalizePhone. Keys: "first", "last", "email", "phone".
        /// </summary>
        public System.Collections.Generic.Dictionary<string, string> FieldProblems()
        {
            var p = new System.Collections.Generic.Dictionary<string, string>();
            if (SentFirstName.Length == 0) p["first"] = FirstNameWords;
            if (SentLastName.Length == 0) p["last"] = LastNameWords;
            if (!EmailOk(SentEmail)) p["email"] = EmailWords;
            if (NormalizePhone(Phone) == null) p["phone"] = PhoneWords;
            return p;
        }

        /// <summary>Plain words for the first field that is missing or not right, or null when it can be sent.</summary>
        public string Problem()
        {
            var p = FieldProblems();
            foreach (var k in new[] { "first", "last", "email", "phone" }) if (p.TryGetValue(k, out var w)) return w;
            return null;
        }

        public static string PhoneProblem(string phone)
            => NormalizePhone(phone) == null ? PhoneWords : null;

        /// <summary>
        /// The number as the website reads it (deepcarve.design lib\keys.js normalizePhone, the same rule): with a leading
        /// "+" every digit after it; else 10 digits are a US number (+1), 11 digits starting with 1 too; anything else is
        /// not a number. The result must be "+", a first digit 1-9 and 8 to 15 digits in all. Null when it is not one.
        /// </summary>
        public static string NormalizePhone(string phone)
        {
            if (phone == null) return null;
            var plus = phone.Trim().StartsWith("+", StringComparison.Ordinal);
            var digits = Regex.Replace(phone, @"[^0-9]", "");
            string e164;
            if (plus) e164 = "+" + digits;
            else if (digits.Length == 10) e164 = "+1" + digits;
            else if (digits.Length == 11 && digits[0] == '1') e164 = "+" + digits;
            else return null;
            return Regex.IsMatch(e164, @"^\+[1-9][0-9]{7,14}$") ? e164 : null;
        }

        public TrialContact Copy() => (TrialContact)MemberwiseClone();
    }

    /// <summary>
    /// The owner's block list (2026-12-12), checked here before anything is sent, with the same rules as the site
    /// (lib\config.js block, lib\trial.js blocked): a phone number starting +1307, an email at memorialdesigner.com or one
    /// of its subdomains, the name Cameron Moore (first and last name, trimmed, spaces made one, any case). The site also
    /// blocks by location (Wyoming, by the IP address; only the site can tell). A match is still sent to the site (it keeps
    /// the lead), and the window shows "not available" whatever the answer: no phone check, no download. Which rule matched
    /// is never shown or logged.
    /// </summary>
    internal static class TrialBlock
    {
        internal static readonly string[] PhonePrefixes = { "+1307" };
        internal static readonly string[] EmailDomains = { "memorialdesigner.com" };
        internal static readonly string[] Names = { "cameron moore" };

        /// <summary>lib\trial.js nameKey: first and last name, trimmed, one space between words, lower case.</summary>
        public static string NameKey(string first, string last)
            => Regex.Replace(((first ?? "") + " " + (last ?? "")).Trim(), @"\s+", " ").ToLowerInvariant();

        public static bool Phone(string phone)
        {
            var e164 = TrialContact.NormalizePhone(phone);
            if (e164 == null) return false;
            foreach (var p in PhonePrefixes) if (e164.StartsWith(p, StringComparison.Ordinal)) return true;
            return false;
        }

        public static bool Email(string email)
        {
            var parts = TrialContact.Cut(email, TrialContact.EmailMax).ToLowerInvariant().Split('@');
            var domain = parts.Length > 1 ? parts[1] : "";
            foreach (var d in EmailDomains) if (domain == d || domain.EndsWith("." + d, StringComparison.Ordinal)) return true;
            return false;
        }

        public static bool Name(string first, string last)
            => Array.IndexOf(Names, NameKey(TrialContact.Cut(first, TrialContact.NameMax), TrialContact.Cut(last, TrialContact.NameMax))) >= 0;

        /// <summary>The contact matches one of the rules (never says which).</summary>
        public static bool Matches(TrialContact c)
            => c != null && (Email(c.Email) || Name(c.FirstName, c.LastName) || Phone(c.Phone));
    }

    internal enum TrialStartKind
    {
        Ok, PhoneInvalid, TooManyCodes, SmsFailed, Closed, WrongCode, ExpiredCode, TrialUsed, TooManyComputers, BadRequest, ServerError, NoAnswer, BadAnswer,
        /// <summary>403 not_available: the owner's block list (the site still keeps the lead). No phone check, no download.</summary>
        NotAvailable
    }

    /// <summary>What /api/trial/open (reserving this PC's key as the launcher opens) answered.</summary>
    internal enum TrialOpenKind
    {
        /// <summary>200 {status:"ok", reserved:true, openId}: a key is reserved; the form may open, /verify returns it.</summary>
        Ok,
        /// <summary>403 {error:"blocked"}: the block list (this PC, recorded at open). The "not available" screen, no form.</summary>
        Blocked,
        /// <summary>403 {error:"closed"}: trials are closed. The same "not available" / closed screen, no form.</summary>
        Closed,
        /// <summary>400 {error:"bad_request"}: the help/contact screen (the download couldn't start).</summary>
        BadRequest,
        /// <summary>429 {error:"slow_down", retryAfter}: wait retryAfter, then try once more; still slow: the help screen.</summary>
        SlowDown,
        /// <summary>No answer, a timeout or 5xx: per the owner's rule the download can't start -> the help/contact screen.</summary>
        NoAnswer,
        /// <summary>An answer setup can't use (not the reserved shape, a redirect): the help/contact screen.</summary>
        BadAnswer
    }

    internal sealed class TrialOpenResult
    {
        public TrialOpenKind Kind { get; internal set; }
        public int Status { get; internal set; }
        /// <summary>The website's openId when a key was reserved (kept only for the log; /verify returns the key).</summary>
        public string OpenId { get; internal set; }
        /// <summary>With slow_down: seconds to wait before the one retry (the website's retryAfter), or null.</summary>
        public int? RetryAfter { get; internal set; }
    }

    /// <summary>The download link the website gives with the key: { url, sha256, size, version } (lib\services.js
    /// trialDownload: the newest trial-v release by version whose DeepCarveSetup-Trial.exe has a GitHub sha256 digest and
    /// a size; null when there is none). Setup checks every part (see <see cref="TrialStartClient.ReadDownload"/>).</summary>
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
        /// <summary>How the website is sending the code for this request: "email" or "sms" (owner, 2026-12-12: the site
        /// may email the code instead of texting it). Null when the answer carries no channel (an older site, or an error
        /// answer): the caller treats null/""/"sms" as the text-message wording, "email" as the email wording.</summary>
        public string Channel { get; internal set; }
        /// <summary>With wrong_code: the tries left for this code (the website's triesLeft); null when not given.</summary>
        public int? TriesLeft { get; internal set; }
        /// <summary>With too_many_codes: which limit was hit (phone, ip, computer, phone_changes, twilio), or null.</summary>
        public string Limit { get; internal set; }
        /// <summary>With too_many_codes: seconds until a code may be sent again (the website's retryAfter), or null.</summary>
        public int? RetryAfter { get; internal set; }
        public string Key { get; internal set; }
        /// <summary>{ payload, signature } exactly as the website signed it (the payload string is kept byte for byte).</summary>
        public string SignedJson { get; internal set; }
        public TrialDownload Download { get; internal set; }
    }

    /// <summary>
    /// The three calls, as deepcarve.design's code answers them (lib\trial.js, lib\handler.js; docs\trial-key.md):
    ///   POST {base}/api/trial/start  {firstName,lastName,company,email,phone,machineId,appVersion} -> 200 {requestId}
    ///        | 400 bad_request (name, email or machineId missing or wrong) | 400 phone_invalid | 400 sms_failed
    ///        | 429 too_many_codes {limit: phone|ip|computer|twilio, retryAfter: seconds} | 403 closed
    ///        | 403 trial_used (this PC already had its trial: answered before any text is sent)
    ///        | 403 not_available (the owner's block list: phone, email domain, name or location; the lead is kept)
    ///        (the site sends every start that passes bad_request on as a lead, server-side, before anything else: a
    ///        number changed after a failed first start has no requestId yet and comes this way, not through /phone)
    ///   POST {base}/api/trial/verify {requestId, code} -> 200 {key, payload, signature, download: {url,sha256,size,version} | null}
    ///        | 403 wrong_code {triesLeft} (only a real wrong code; 400 for a code that is not digits) | 410 expired_code
    ///        (10 minutes, no such request, or Twilio no longer knows the code) | 403 trial_used | 403 closed |
    ///        500 server_error (Twilio or network trouble: no try used)
    ///        After 3 wrong tries verify answers wrong_code triesLeft 0 even to the right code: the way on is /phone.
    ///   POST {base}/api/trial/phone  {requestId, phone} -> 200 {requestId} (the SAME id; a new code, tries back to 3;
    ///        a NEW number updates the lead, server-side) | 404 expired_code (the request is over a day old or already used)
    ///        | 429 too_many_codes (limit phone_changes: 3 new numbers per request a day, counted after a sent code; the
    ///        same number again counts only under the code limits) | 403 not_available | the other errors of /start
    ///   /verify also answers 403 not_available (the request checked again against the block list and the location).
    ///   Any route: 405 bad_request for a non-POST, 400 bad_request for a body that is not JSON, 500 server_error.
    /// The website texts the code through Twilio (4 to 10 digits; 4 is asked of the Twilio service); setup holds no Twilio credentials and talks to no one but the site. No redirect is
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

        /// <summary>
        /// POST {base}/api/trial/open: reserve this PC's trial key as the launcher opens (owner, 2026-12-12). Sends only
        /// the PC id (the EXISTING MachineId formula, unchanged), the physical disk serial of the system drive
        /// (DiskSerial; "" when it is junk or can't be read) and setup's version. Nothing the person typed (the form has
        /// not opened yet). The disk serial is sent ONLY here, ONLY by setup.
        /// </summary>
        public Task<TrialOpenResult> OpenAsync(string machineId, string diskSerial, string appVersion, CancellationToken cancel)
            => PostOpenAsync(new JObject
            {
                ["machineId"] = (machineId ?? "").ToLowerInvariant(),
                ["diskSerial"] = DiskSerial.Normalize(diskSerial),
                ["appVersion"] = TrialContact.Cut(appVersion, TrialContact.AppVersionMax),
            }, cancel);

        private async Task<TrialOpenResult> PostOpenAsync(JObject body, CancellationToken cancel)
        {
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Post, _base + TrialSite.OpenPath))
                {
                    req.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                    req.Headers.Accept.ParseAdd("application/json");
                    using (var res = await _http.SendAsync(req, cancel).ConfigureAwait(false))
                    {
                        var text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return JudgeOpen((int)res.StatusCode, text);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is System.IO.IOException || ex is WebException)
            {
                return new TrialOpenResult { Kind = TrialOpenKind.NoAnswer };
            }
        }

        /// <summary>What an /api/trial/open answer means (pure, for the self-test).</summary>
        internal static TrialOpenResult JudgeOpen(int status, string body)
        {
            var r = new TrialOpenResult { Status = status };
            JObject o = null;
            try { o = SignedAnswer.ReadJson(body ?? "") as JObject; } catch (JsonException) { }
            if (status == 200)
            {
                var reserved = o?["reserved"];
                var ok = o != null && SignedAnswer.Text(o["status"]) == "ok" && reserved != null && reserved.Type == JTokenType.Boolean && (bool)reserved;
                if (ok) { r.Kind = TrialOpenKind.Ok; r.OpenId = SignedAnswer.Text(o["openId"]); }
                else r.Kind = TrialOpenKind.BadAnswer;
                return r;
            }
            switch (o == null ? null : SignedAnswer.Text(o["error"]))
            {
                case "blocked": r.Kind = TrialOpenKind.Blocked; break;
                case "closed": r.Kind = TrialOpenKind.Closed; break;
                case "bad_request": r.Kind = TrialOpenKind.BadRequest; break;
                case "slow_down":
                    r.Kind = TrialOpenKind.SlowDown;
                    var ra = o?["retryAfter"];
                    if (ra != null && (ra.Type == JTokenType.Integer || ra.Type == JTokenType.Float))
                    {
                        var secs = (double)ra;
                        if (secs > 0 && secs <= 24 * 3600) r.RetryAfter = (int)Math.Ceiling(secs);
                    }
                    break;
                default: r.Kind = status >= 500 || status == 0 ? TrialOpenKind.NoAnswer : TrialOpenKind.BadAnswer; break;
            }
            return r;
        }

        public Task<TrialStartResult> StartAsync(TrialContact c, string machineId, string appVersion, CancellationToken cancel)
            => PostAsync(TrialSite.StartPath, new JObject
            {
                ["firstName"] = c.SentFirstName, ["lastName"] = c.SentLastName, ["company"] = c.SentCompany,
                ["email"] = c.SentEmail, ["phone"] = c.SentPhone, ["machineId"] = (machineId ?? "").ToLowerInvariant(),
                ["appVersion"] = TrialContact.Cut(appVersion, TrialContact.AppVersionMax),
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
            // the channel the website chose for this request ("email" or "sms"), read from any answer that carries it (the
            // start/phone 200, and an error answer when the site adds it); missing is left null (the SMS wording).
            r.Channel = ReadChannel(o);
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
                case "too_many_codes":
                    r.Kind = TrialStartKind.TooManyCodes;
                    r.Limit = SignedAnswer.Text(o["limit"]);
                    var ra = o["retryAfter"];
                    if (ra != null && (ra.Type == JTokenType.Integer || ra.Type == JTokenType.Float))
                    {
                        var secs = (double)ra;
                        if (secs > 0 && secs <= 7 * 24 * 3600) r.RetryAfter = (int)Math.Ceiling(secs);
                    }
                    break;
                case "sms_failed": r.Kind = TrialStartKind.SmsFailed; break;
                case "closed": r.Kind = TrialStartKind.Closed; break;
                case "wrong_code":
                    r.Kind = TrialStartKind.WrongCode;
                    var t = o["triesLeft"];
                    if (t != null && t.Type == JTokenType.Integer) r.TriesLeft = (int)Math.Max(0, Math.Min(99, (long)t));
                    break;
                case "expired_code": r.Kind = TrialStartKind.ExpiredCode; break;
                case "trial_used": r.Kind = TrialStartKind.TrialUsed; break;
                case "too_many_computers": r.Kind = TrialStartKind.TooManyComputers; break;   // not sent by verify today; kept
                case "bad_request": r.Kind = TrialStartKind.BadRequest; break;
                case "server_error": r.Kind = TrialStartKind.ServerError; break;
                case "not_available": r.Kind = TrialStartKind.NotAvailable; break;
                default: r.Kind = status >= 500 || status == 0 ? TrialStartKind.NoAnswer : TrialStartKind.BadAnswer; break;
            }
            return r;
        }

        /// <summary>The "channel" field of an answer, lower-cased ("email" or "sms"), or null when it is missing or not a
        /// string. Anything other than "email" means the text-message wording (the default); only "email" switches it.</summary>
        internal static string ReadChannel(JObject o)
        {
            var c = o == null ? null : SignedAnswer.Text(o["channel"]);
            return string.IsNullOrWhiteSpace(c) ? null : c.Trim().ToLowerInvariant();
        }

        /// <summary>The download link, only when every part is there and right (an https address on one of
        /// TrialSite.DownloadHosts, or one on this PC for the tests; a 64-character SHA-256; a size; a version). Anything
        /// else: null, and the registration setup, which has no download of its own, shows the help screen (nothing is
        /// downloaded).</summary>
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
            if (!TrialSite.IsDownloadHost(u)) return null;
            if (sha.Length != 64 || !Regex.IsMatch(sha, "^[0-9a-f]{64}$") || size <= 0 || string.IsNullOrWhiteSpace(version)) return null;
            return new TrialDownload { Url = u.AbsoluteUri, Sha256 = sha, Size = size, Version = version.Trim() };
        }
    }

    /// <summary>
    /// The phone check of the registration setup, without a window (src\DeepCarveSetup\RegisterForm.cs shows it; the
    /// self-test drives it against a local fake website): send the code, type the digits, send again, use a different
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
        /// <summary>/api/trial/open could not reserve a key (400 bad_request, 429 slow_down that stayed, no answer, an
        /// answer setup can't use): per the owner's rule the download can't start. The help/contact screen with Try again
        /// (which re-runs /open); nothing is downloaded and the form never opens.</summary>
        public static readonly string OpenHelpWords =
            "DeepCarve could not start the trial download, so nothing was downloaded. Contact DeepCarve: " +
            LicenseWords.Phone + ", " + LicenseWords.Email + ".";
        /// <summary>The file every Trial download carries (the trial gate, inside payload.zip): the registration setup installs
        /// nothing without it (Registration.RequiredFile), the same test tools\publish-release.ps1 makes on payload.zip.</summary>
        public const string GateFile = "DeepCarve/DeepCarveLicense.dll";
        public static readonly string WrongBuildWords =
            "The download is not the DeepCarve trial, so it was deleted and nothing was installed. Contact DeepCarve: " +
            LicenseWords.Phone + ", " + LicenseWords.Email + ".";
        /// <summary>The digits a code may have: the website takes 4 to 10 (lib\trial.js verify, ^\d{4,10}$). The length
        /// itself is the Twilio Verify service's setting (4 asked for, deepcarve.design README; Twilio's default is 6), so
        /// setup takes whatever the website takes and never refuses a code the text message really gave.</summary>
        public const int CodeMinDigits = 4, CodeMaxDigits = 10;
        public const string CodeWords = "Type the code from the text message.";
        /// <summary>The same prompt when the website emailed the code instead of texting it (owner, 2026-12-12).</summary>
        public const string CodeWordsEmail = "Type the code from the email.";
        public const string WrongCodeWords = "That code is not right. Check the text message and type the code again.";
        /// <summary>The same when the website emailed the code instead of texting it (owner, 2026-12-12): "the email", not
        /// "the text message". Routed by <see cref="WrongCodeWordsNow"/> on the channel in use.</summary>
        public const string WrongCodeWordsEmail = "That code is not right. Check the email and type the code again.";
        /// <summary>The words for a wrong code with the tries left for it (the website allows 3 per code).</summary>
        public static string WrongCodeTriesWords(int left)
            => left <= 0 ? NoTriesWords
                         : "That code is not right. " + (left == 1 ? "1 try left" : left + " tries left") + ": check the text message and type the code again.";
        /// <summary>The same tries-left words for the email channel (owner, 2026-12-12): "check the email".</summary>
        public static string WrongCodeTriesWordsEmail(int left)
            => left <= 0 ? NoTriesWords
                         : "That code is not right. " + (left == 1 ? "1 try left" : left + " tries left") + ": check the email and type the code again.";
        /// <summary>The name of the link that sends a new code to the same number (through /api/trial/phone).</summary>
        public const string NewCodeLink = "Send a new code";
        public const string NoTriesWords = "That code was typed wrong 3 times, so it can't be used any more. Press " + NewCodeLink + " to get a new one.";
        public const string ExpiredCodeWords = "That code has run out (a code lasts 10 minutes). Press " + NewCodeLink + " for a new one.";
        public static readonly string TrialUsedWords =
            "This computer already had its 30-day DeepCarve trial, so there is no second trial and nothing was downloaded. " +
            "To keep using DeepCarve, contact DeepCarve: " + LicenseWords.Phone + ", " + LicenseWords.Email + ".";
        public static readonly string NoDownloadWords =
            "The trial key was given, but DeepCarve has no download ready, so nothing was downloaded. " +
            "Contact DeepCarve: " + LicenseWords.Phone + ", " + LicenseWords.Email + ".";
        /// <summary>The line after the download's own words when the website's link can't be downloaded or checked (the
        /// help screen: the registration setup has no other download).</summary>
        public static readonly string DownloadHelpLine = "Contact DeepCarve: " + LicenseWords.Phone + ", " + LicenseWords.Email + ".";
        public const string PhoneInvalidWords = "That phone number was not accepted. Check it, or use a different number.";
        /// <summary>The longest wait (the website's retryAfter, in seconds) the phone check waits out on its own screen; a
        /// longer one, or none given, is the help screen (not for phone_changes: only a new number waits).</summary>
        public const int MaxWaitSeconds = 3600;
        /// <summary>429 too_many_codes with no retryAfter, or one over an hour: the help screen.</summary>
        public static readonly string TooManyCodesWords =
            "Too many codes were sent, so no new code can be sent for now and nothing was downloaded. Contact DeepCarve: " +
            LicenseWords.Phone + ", " + LicenseWords.Email + ".";
        /// <summary>429 too_many_codes with a retryAfter up to an hour: the words on the phone check, with the minutes left
        /// (rounded up). phone_changes (3 new numbers a day on one request; its retryAfter is usually most of a day) has its
        /// own words: only a new number waits (said in hours when over an hour), the code already sent and Send a new code
        /// for the same number still work (review 2026-12-11).</summary>
        public static string WaitWords(string limit, int secondsLeft)
        {
            var minutes = Math.Max(1, (secondsLeft + 59) / 60);
            var inMinutes = minutes == 1 ? "1 minute." : minutes + " minutes.";
            if (limit != "phone_changes") return "Too many codes were sent. Try again in " + inMinutes;
            var hours = (minutes + 59) / 60;
            return "You've changed the number too many times today. A different number can be used in " +
                   (minutes <= 60 ? inMinutes : hours + " hours.") +
                   " The code already sent can still be typed, or press Send a new code for the same number.";
        }
        /// <summary>500 server_error from verify: Twilio or the network had trouble; the website used no try.</summary>
        public static readonly string CheckTroubleWords =
            "DeepCarve could not check the code just now (no try was used). Press Confirm to try again. If this stays, contact DeepCarve: " +
            LicenseWords.Phone + ", " + LicenseWords.Email + ".";
        public const string SmsFailedWords = "A text message could not be sent to that number. Use a different number that can get text messages.";
        /// <summary>The same failure when the website is emailing the code (sms_failed now also means the email could not be
        /// sent, owner 2026-12-12): point at the email address, not the phone number.</summary>
        public const string EmailFailedWords = "An email could not be sent to that address. Check it, or use a different email address.";
        /// <summary>403 not_available, or a match of the owner's block list here (TrialBlock): the owner's words
        /// (2026-12-12). No download, no Try again, Close only; which rule matched is never said.</summary>
        public const string NotAvailableWords =
            "The DeepCarve trial install is not available. Please contact DeepCarve support at 330-222-8060 or support@deepcarve.online.";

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
        /// <summary>The code was sent: its digits can be typed.</summary>
        public bool CodeSent => RequestId != null;

        /// <summary>How the website is sending the code (owner, 2026-12-12), from the last /start or /phone answer that said
        /// so: "email" or "sms". Empty until a channel is seen; an older site or a missing field leaves it empty, which the
        /// window reads as the text-message wording. Once "email" is seen it stays until a later answer says otherwise.</summary>
        public string Channel { get; private set; } = "";
        /// <summary>The website emailed the code (so the window uses the email wording), not texted it.</summary>
        public bool EmailChannel => string.Equals(Channel, "email", StringComparison.OrdinalIgnoreCase);
        /// <summary>The "type the code" prompt for the channel in use (email or text message).</summary>
        public string CodePromptNow => EmailChannel ? CodeWordsEmail : CodeWords;
        /// <summary>The send-failure words for the channel in use (sms_failed: an email, or a text message, could not be sent).</summary>
        public string SendFailedWordsNow => EmailChannel ? EmailFailedWords : SmsFailedWords;
        /// <summary>The wrong-code words for the channel in use (owner, 2026-12-12: "check the email", not "the text message",
        /// when the code was emailed), routed like <see cref="CodePromptNow"/> and <see cref="SendFailedWordsNow"/>.</summary>
        public string WrongCodeWordsNow => EmailChannel ? WrongCodeWordsEmail : WrongCodeWords;
        /// <summary>The wrong-code-with-tries words for the channel in use.</summary>
        public string WrongCodeTriesWordsNow(int left) => EmailChannel ? WrongCodeTriesWordsEmail(left) : WrongCodeTriesWords(left);
        private void NoteChannel(TrialStartResult r) { if (r != null && !string.IsNullOrEmpty(r.Channel)) Channel = r.Channel; }

        // ---- /api/trial/open: reserve this PC's key as the launcher opens (owner, 2026-12-12) --------------------------
        /// <summary>The longest a slow_down retryAfter is waited out before the one retry (a short wait while the welcome
        /// film plays; a longer one is capped to this).</summary>
        public const int MaxOpenWaitSeconds = 10;
        /// <summary>A key is reserved (200 from /open): the form may open. /verify returns the reserved key.</summary>
        public bool Opened { get; private set; }
        /// <summary>The website's openId from /open (kept for the log only), or null.</summary>
        public string OpenId { get; private set; }
        /// <summary>The system drive's physical disk serial to send at /open (DiskSerial.Current by default; the self-test
        /// gives a fixed value so it does not depend on this PC's hardware).</summary>
        public Func<string> GetDiskSerial { get; set; } = DiskSerial.Current;
        /// <summary>How a slow_down's retryAfter is waited out (Task.Delay, capped; the self-test makes it return at once).</summary>
        public Func<int, CancellationToken, Task> OpenWait { get; set; } =
            (secs, ct) => Task.Delay(TimeSpan.FromSeconds(Math.Max(0, Math.Min(MaxOpenWaitSeconds, secs))), ct);

        /// <summary>
        /// Reserves this PC's trial key (POST /api/trial/open) as the registration launcher opens, before the form. A
        /// slow_down is honoured once (wait its retryAfter, then one more try). The result sets the screen the setup flow
        /// reads: <see cref="Opened"/> (the form may open), <see cref="NotAvailable"/> (blocked or closed: the "not
        /// available" screen, Close only) or <see cref="NeedsHelp"/> (bad_request, a slow_down that stayed, no answer, an
        /// answer setup can't use: the help/contact screen with Try again). Never texts, never shows the form on failure.
        /// </summary>
        public async Task OpenAsync(CancellationToken cancel)
        {
            if (NotAvailable || Opened) return;
            var r = await _client.OpenAsync(_machineId, DiskSerialNow(), _appVersion, cancel).ConfigureAwait(false);
            if (r.Kind == TrialOpenKind.SlowDown)
            {
                await OpenWait(r.RetryAfter ?? 1, cancel).ConfigureAwait(false);
                r = await _client.OpenAsync(_machineId, DiskSerialNow(), _appVersion, cancel).ConfigureAwait(false);
            }
            ApplyOpen(r);
        }

        private string DiskSerialNow()
        {
            try { return GetDiskSerial?.Invoke(); }
            catch (Exception) { return null; }
        }

        private void ApplyOpen(TrialOpenResult r)
        {
            switch (r.Kind)
            {
                case TrialOpenKind.Ok: Opened = true; OpenId = r.OpenId; break;
                // blocked or closed: the owner's "not available" screen, Close only, never why (the same screen as /start's
                // not_available). The PC is recorded at open, so a later try from it is refused too.
                case TrialOpenKind.Blocked:
                case TrialOpenKind.Closed: MarkNotAvailable(); break;
                // bad_request, a slow_down that stayed, no answer, an answer setup can't use: the help screen, no form
                default: NeedsHelp = true; break;
            }
        }
        /// <summary>The key can't be had: show the help screen, download nothing.</summary>
        public bool NeedsHelp { get; private set; }
        /// <summary>The trial is not available to this person (403 not_available, or the block list matched here): the
        /// "not available" screen, Close only. Never the phone check, never a download.</summary>
        public bool NotAvailable { get; private set; }
        public string Key { get; private set; }
        public string SignedJson { get; private set; }
        public TrialDownload Download { get; private set; }
        public bool Done => Key != null;
        /// <summary>The tries left for the code sent last (the website's triesLeft after a wrong code); null until a wrong
        /// code. 0: the code can't be used any more, only <see cref="NewCodeLink"/> (or a different number) goes on.</summary>
        public int? TriesLeft { get; private set; }
        /// <summary>The clock the website's retryAfter is counted on (the self-test moves it on).</summary>
        public Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;
        /// <summary>After 429 too_many_codes with a retryAfter of up to an hour: when a code may be sent again (UTC); null:
        /// no wait. Until then no code is asked for (<see cref="Blocked"/>), the phone check stays on screen.</summary>
        public DateTime? WaitUntilUtc { get; private set; }
        /// <summary>The limit that was hit (the website's "limit"): phone, ip, computer, phone_changes, twilio, or null.</summary>
        public string WaitLimit { get; private set; }

        /// <summary>Seconds left of the wait (0: none).</summary>
        public int WaitSecondsLeft()
        {
            if (WaitUntilUtc == null) return 0;
            var left = (WaitUntilUtc.Value - Clock()).TotalSeconds;
            return left <= 0 ? 0 : (int)Math.Ceiling(left);
        }

        /// <summary>Whether a send is held back by the wait. phone_changes (3 new numbers a day on one request) holds back
        /// only a new number: the same number again counts only under the code limits. Every other limit holds back every
        /// send (the website does not say whether another number would pass).</summary>
        public bool Blocked(bool newNumber) => WaitSecondsLeft() > 0 && (WaitLimit != "phone_changes" || newNumber);

        /// <summary>The words for the wait now (the minutes left, rounded up), or null when there is none.</summary>
        public string WaitWordsNow() { var s = WaitSecondsLeft(); return s > 0 ? WaitWords(WaitLimit, s) : null; }

        /// <summary>Sends the code to the contact's phone (the first time). Null when sent, else the words to show.</summary>
        public async Task<string> SendCodeAsync(TrialContact contact, CancellationToken cancel)
        {
            if (NotAvailable) return NotAvailableWords;
            var problem = contact?.Problem();
            if (problem != null) return problem;
            // the owner's block list (2026-12-12): still sent (the site keeps the lead), then "not available" whatever
            // the answer: no phone check, no download
            if (TrialBlock.Matches(contact))
            {
                Contact = contact.Copy();
                try { await _client.StartAsync(Contact, _machineId, _appVersion, cancel).ConfigureAwait(false); }
                catch (Exception ex) when (!(ex is OperationCanceledException)) { /* the answer does not change the screen */ }
                return MarkNotAvailable();
            }
            if (Blocked(false)) return WaitWordsNow();
            Contact = contact.Copy();
            var r = await _client.StartAsync(Contact, _machineId, _appVersion, cancel).ConfigureAwait(false);
            NoteChannel(r);
            if (r.Kind == TrialStartKind.Ok) { RequestId = r.RequestId; TriesLeft = null; WaitUntilUtc = null; WaitLimit = null; return null; }
            return Words(r);
        }

        /// <summary>"Send a new code": a new code to the same number (/api/trial/phone with the same number; the tries start
        /// again at 3; the website counts it only under the code limits, not as a number change).</summary>
        public Task<string> SendAgainAsync(CancellationToken cancel)
            => RequestId == null ? SendCodeAsync(Contact, cancel) : ChangeNumberAsync(Contact.Phone, cancel);

        /// <summary>"Use a different number": the new number gets a new code (the website updates the lead itself).</summary>
        public async Task<string> ChangeNumberAsync(string phone, CancellationToken cancel)
        {
            if (NotAvailable) return NotAvailableWords;
            var problem = TrialContact.PhoneProblem(phone);
            if (problem != null) return problem;
            if (RequestId == null) { var c = (Contact ?? new TrialContact()).Copy(); c.Phone = phone; return await SendCodeAsync(c, cancel).ConfigureAwait(false); }
            // a new number on the block list: still sent (the site updates the lead), then "not available" whatever the answer
            if (TrialBlock.Phone(phone))
            {
                try { await _client.PhoneAsync(RequestId, phone, cancel).ConfigureAwait(false); }
                catch (Exception ex) when (!(ex is OperationCanceledException)) { /* the answer does not change the screen */ }
                return MarkNotAvailable();
            }
            var newNumber = TrialContact.NormalizePhone(phone) != TrialContact.NormalizePhone(Contact?.Phone);
            if (Blocked(newNumber)) return WaitWordsNow();
            var r = await _client.PhoneAsync(RequestId, phone, cancel).ConfigureAwait(false);
            NoteChannel(r);
            if (r.Kind == TrialStartKind.Ok)
            {
                RequestId = r.RequestId; Contact.Phone = phone.Trim(); TriesLeft = null;
                // a new code to the same number does not lift phone_changes' hold on a new number
                if (newNumber || WaitLimit != "phone_changes") { WaitUntilUtc = null; WaitLimit = null; }
                return null;
            }
            // 404 expired_code: the request is over a day old (or was used): the website takes no new code for it, so a new
            // request through /start with the same details and this number
            if (r.Kind == TrialStartKind.ExpiredCode)
            {
                var c = Contact.Copy();
                c.Phone = phone;
                return await StartAgainAsync(c, cancel).ConfigureAwait(false);
            }
            return Words(r);
        }

        /// <summary>A new request (/start) in place of the current one. When it fails, the current request is kept as it
        /// was: a code already texted for it can still be typed.</summary>
        private async Task<string> StartAgainAsync(TrialContact c, CancellationToken cancel)
        {
            var oldId = RequestId;
            var oldTries = TriesLeft;
            var oldContact = Contact;
            RequestId = null;
            TriesLeft = null;
            var words = await SendCodeAsync(c, cancel).ConfigureAwait(false);
            if (words != null && RequestId == null) { RequestId = oldId; TriesLeft = oldTries; Contact = oldContact; }
            return words;
        }

        /// <summary>The code typed (4 to 10 digits, as the website takes). Null when the key is had, else the words to show.</summary>
        public async Task<string> VerifyAsync(string code, CancellationToken cancel)
        {
            if (NotAvailable) return NotAvailableWords;
            code = Regex.Replace(code ?? "", @"\s", "");
            if (!Regex.IsMatch(code, "^[0-9]{" + CodeMinDigits + "," + CodeMaxDigits + "}$")) return CodePromptNow;
            if (RequestId == null) return CodePromptNow;
            // 3 wrong tries: the website answers wrong_code to every code now, so it is not asked again
            if (TriesLeft == 0) return NoTriesWords;
            var r = await _client.VerifyAsync(RequestId, code, cancel).ConfigureAwait(false);
            if (r.Kind == TrialStartKind.WrongCode)
            {
                TriesLeft = r.TriesLeft;
                return r.TriesLeft.HasValue ? WrongCodeTriesWordsNow(r.TriesLeft.Value) : WrongCodeWordsNow;
            }
            // Twilio or the network had trouble checking the code: the website used no try, so the same code can be sent again
            if (r.Kind == TrialStartKind.ServerError) return CheckTroubleWords;
            if (r.Kind != TrialStartKind.Ok) return Words(r);
            // the signed answer checked BEFORE the key counts (review, 2026-12-11): an answer that is not signed by
            // deepcarve.design, not a trial answer, or for another key or another computer never starts the download.
            // The same check the add-on makes (TrialStore.Verify), with the trial public key built in (since 2026-12-11).
            // Only a build with that key emptied would have nothing to check it with (the add-on would check the key in at its first start).
            var refused = CheckAnswer(r.Key, r.SignedJson);
            if (refused != null) { Refused = refused; return Words(TrialStartKind.BadAnswer); }
            Key = r.Key;
            SignedJson = r.SignedJson;
            Download = r.Download;
            return null;
        }

        /// <summary>
        /// What the setup flow gets once the key is had: the website's download link (the registration setup's ONLY
        /// download: it carries no download key, 2026-12-11), checked by its size and SHA-256 (LinkReleaseSource,
        /// VerifiedDownload), and it must carry the trial gate (<see cref="GateFile"/>): the link is outside what the website
        /// signs, and a Full build would run with no trial and no sign-in (review, 2026-12-11). No link (download null, or
        /// one setup can't use): the help screen, nothing downloaded. A download that fails or does not match: the help
        /// screen too (<see cref="DeepCarve.Shared.Registration.HelpLine"/>); its Try again starts the phone check again,
        /// which gets a fresh link (GitHub's signed address runs out within minutes). <paramref name="linkHttp"/>:
        /// LinkReleaseSource.MakeHttp().
        /// </summary>
        public DeepCarve.Shared.Registration ToRegistration(HttpClient linkHttp)
        {
            if (NotAvailable) return new DeepCarve.Shared.Registration { Done = false, NotAvailable = true, Message = NotAvailableWords };
            if (!Done) return new DeepCarve.Shared.Registration { Done = false, NeedsHelp = NeedsHelp, Message = HelpWords };
            var d = Download;
            if (d == null) return new DeepCarve.Shared.Registration { Done = false, NeedsHelp = true, Message = NoDownloadWords };
            return new DeepCarve.Shared.Registration
            {
                Done = true,
                Download = new DeepCarve.Shared.LinkReleaseSource(linkHttp, d.Url, d.Sha256, d.Size, d.Version, TrialSite.IsDownloadHost),
                RequiredFile = GateFile,
                WrongBuildWords = WrongBuildWords,
                HelpLine = DownloadHelpLine,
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

        /// <summary>429 too_many_codes: with a retryAfter of up to an hour, a wait on the phone check (the minutes said, no
        /// code asked for until it passes); without one, or a longer one, the help screen. phone_changes (only /phone with a
        /// new number; a code was sent) is never the help screen, whatever its retryAfter (usually most of a day): the same
        /// number can still get a new code and the code already sent can still be typed, so only a new number waits
        /// (none given: a day, the website's window).</summary>
        private string Words(TrialStartResult r)
        {
            if (r.Kind != TrialStartKind.TooManyCodes) return Words(r.Kind);
            if (r.Limit == "phone_changes" && CodeSent)
            {
                WaitLimit = r.Limit;
                WaitUntilUtc = Clock().AddSeconds(r.RetryAfter ?? 24 * 3600);
                return WaitWordsNow();
            }
            if (r.RetryAfter == null || r.RetryAfter.Value > MaxWaitSeconds) { NeedsHelp = true; return TooManyCodesWords; }
            WaitLimit = r.Limit;
            WaitUntilUtc = Clock().AddSeconds(r.RetryAfter.Value);
            return WaitWordsNow();
        }

        private string MarkNotAvailable()
        {
            NotAvailable = true;
            RequestId = null;
            Key = null; SignedJson = null; Download = null;
            return NotAvailableWords;
        }

        /// <summary>Why the last answer was refused (for setup's log), or null.</summary>
        public string Refused { get; private set; }

        private string Words(TrialStartKind k)
        {
            switch (k)
            {
                case TrialStartKind.PhoneInvalid: return PhoneInvalidWords;
                case TrialStartKind.TooManyCodes: NeedsHelp = true; return TooManyCodesWords;
                case TrialStartKind.SmsFailed: return SendFailedWordsNow;
                case TrialStartKind.WrongCode: return WrongCodeWordsNow;
                case TrialStartKind.ExpiredCode: return ExpiredCodeWords;
                case TrialStartKind.TrialUsed: NeedsHelp = true; return TrialUsedWords;   // no second 30 days on this PC
                case TrialStartKind.NotAvailable: return MarkNotAvailable();
                // closed, one PC per key, bad_request (a bug on our side), server_error, no answer, an answer setup can't use
                default: NeedsHelp = true; return HelpWords;
            }
        }

        /// <summary>
        /// Writes the key and its signed answer where the add-on's trial gate reads them (<paramref name="licenseFolder"/>,
        /// normally TrialStore.DefaultFolder), checked the same way the add-on checks them (TrialStore.Accept: signature,
        /// kind, key, this PC; the trial public key is built in since 2026-12-11). Only a build with that key emptied would
        /// keep just the key (the add-on would check it in at its first start). Also restore.json { mode: trial, key }. Null when kept, else why not.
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
