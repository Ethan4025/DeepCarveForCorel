using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Updates;
using DeepCarve.Shared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Licensing
{
    /// <summary>What download.deepcarve.design said to a Trial add-on's update check (POST {base}/api/trial/update).</summary>
    public enum TrialUpdateKind
    {
        /// <summary>A newer Trial build: <see cref="TrialUpdateAnswer.Url"/>, size, SHA-256 and version are there.</summary>
        Newer,
        /// <summary>200 with "download": null: nothing newer.</summary>
        UpToDate,
        /// <summary>403 expired or revoked: no download.</summary>
        Ended,
        TooManyComputers,
        UnknownKey,
        /// <summary>429: no check before <see cref="TrialUpdateAnswer.RetryAfter"/> seconds.</summary>
        SlowDown,
        /// <summary>A wait from an earlier 429 has not passed: the website was not asked.</summary>
        Waiting,
        ServerError,
        NoAnswer,
        BadAnswer,
        /// <summary>No trial key is kept on this PC: the website was not asked.</summary>
        NoKey,
        /// <summary>403 not_activated: the key is not activated on this PC yet. The check activates it once
        /// (/api/license/activate) and asks again once; this kind is what is left when that did not help.</summary>
        NotActivated,
        /// <summary>403 not_available (the owner's block list, by location): no download; Settings says "No update is
        /// available for this install." Nothing is removed and the lock does not change.</summary>
        NotAvailable,
        /// <summary>400 bad_request: the call was not right (a bug on our side): no download.</summary>
        BadRequest
    }

    public sealed class TrialUpdateAnswer
    {
        public TrialUpdateKind Kind { get; set; }
        public int Status { get; set; }
        /// <summary>The website's "error" word (expired, revoked, ...), or null.</summary>
        public string Error { get; set; }
        public string Url { get; set; }
        public string Sha256 { get; set; }
        public long Size { get; set; }
        public string Version { get; set; }
        /// <summary>With SlowDown / Waiting: seconds before the next check.</summary>
        public int? RetryAfter { get; set; }
    }

    internal enum RestoreKind
    {
        Ready, NotSignedIn, NoDownload, ServerError, NoAnswer, BadAnswer,
        /// <summary>503 account_unreachable {retryAfter: 60}: deepcarve.online could not be asked about the account. DeepCarve
        /// stays locked, nothing is removed.</summary>
        AccountUnreachable,
        /// <summary>503 no_release {retryAfter: 600}: no Full build to download right now.</summary>
        NoRelease,
        /// <summary>429 slow_down {retryAfter}.</summary>
        SlowDown,
        /// <summary>400 bad_request.</summary>
        BadRequest
    }

    internal sealed class RestoreAnswer
    {
        public RestoreKind Kind { get; set; }
        public int Status { get; set; }
        public TrialDownload Download { get; set; }
        /// <summary>The website's retryAfter in seconds (account_unreachable, no_release, slow_down), or null.</summary>
        public int? RetryAfter { get; set; }
    }

    /// <summary>
    /// The two calls that replace the GitHub download key in the Trial edition (owner, 2026-12-12: "take the GitHub update
    /// key out of the Trial edition"; docs\trial-key.md, "Updates and restore"). LIVE on download.deepcarve.design
    /// (lib\trial.js update, restore; confirmed against its code 2026-12-12): the paths are in <see cref="TrialSite"/>.
    ///   POST {base}/api/trial/update  {key, machineId, appVersion}
    ///        -> 200 {download: {url, sha256, size, version} | null}
    ///        | 403 {error: not_activated|expired|revoked|too_many_computers|not_available} | 404 unknown_key
    ///        | 429 slow_down {retryAfter} | 400 bad_request | 500 server_error
    ///        (not_activated: the check activates the key once with /api/license/activate and asks once more)
    ///   POST {base}/api/full/restore  {key, machineId}   Authorization: Bearer &lt;deepcarve.online access token&gt;
    ///        -> 200 {download: {url, sha256, size, version}} (the Full DeepCarveSetup.exe) | 401 not_signed_in
    ///        | 503 account_unreachable {retryAfter: 60} | 503 no_release {retryAfter: 600} | 429 slow_down {retryAfter}
    ///        | 400 bad_request | 500 server_error
    /// No redirect is followed on these calls (the client has none); the download link itself goes through
    /// LinkReleaseSource (https only, at most 5 redirects, size and SHA-256 checked). The token goes only into the
    /// Authorization header of the restore call: it is never logged, written or put in a message.
    /// </summary>
    internal sealed class SiteDownloadClient
    {
        private readonly HttpClient _http;
        private readonly string _base;

        public SiteDownloadClient(HttpClient http, string baseUrl)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _base = (baseUrl ?? TrialSite.Base).TrimEnd('/');
        }

        public async Task<TrialUpdateAnswer> UpdateAsync(string key, string machineId, string appVersion, CancellationToken cancel)
        {
            var body = new JObject { ["key"] = key, ["machineId"] = machineId, ["appVersion"] = appVersion ?? "" };
            try
            {
                var r = await PostAsync(TrialSite.UpdatePath, body, null, cancel).ConfigureAwait(false);
                return JudgeUpdate(r.Item1, r.Item2);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is IOException || ex is WebException)
            {
                return new TrialUpdateAnswer { Kind = TrialUpdateKind.NoAnswer };
            }
        }

        public async Task<RestoreAnswer> RestoreAsync(string key, string machineId, string token, CancellationToken cancel)
        {
            var body = new JObject { ["key"] = key ?? "", ["machineId"] = machineId ?? "" };
            try
            {
                var r = await PostAsync(TrialSite.RestorePath, body, token, cancel).ConfigureAwait(false);
                return JudgeRestore(r.Item1, r.Item2);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is IOException || ex is WebException)
            {
                return new RestoreAnswer { Kind = RestoreKind.NoAnswer };
            }
        }

        private async Task<Tuple<int, string>> PostAsync(string path, JObject body, string token, CancellationToken cancel)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Post, _base + path))
            {
                req.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                req.Headers.Accept.ParseAdd("application/json");
                if (!string.IsNullOrEmpty(token)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using (var res = await _http.SendAsync(req, cancel).ConfigureAwait(false))
                    return Tuple.Create((int)res.StatusCode, await res.Content.ReadAsStringAsync().ConfigureAwait(false));
            }
        }

        private static JObject Read(string body)
        {
            try { return SignedAnswer.ReadJson(body ?? "") as JObject; } catch (JsonException) { return null; }
        }

        /// <summary>What an update answer means (pure, for the self-test).</summary>
        internal static TrialUpdateAnswer JudgeUpdate(int status, string body)
        {
            var a = new TrialUpdateAnswer { Status = status };
            var o = Read(body);
            if (status == 200)
            {
                if (o == null || o["download"] == null) { a.Kind = TrialUpdateKind.BadAnswer; return a; }
                if (o["download"].Type == JTokenType.Null) { a.Kind = TrialUpdateKind.UpToDate; return a; }
                var d = TrialStartClient.ReadDownload(o["download"] as JObject);
                if (d == null) { a.Kind = TrialUpdateKind.BadAnswer; return a; }
                a.Kind = TrialUpdateKind.Newer; a.Url = d.Url; a.Sha256 = d.Sha256; a.Size = d.Size; a.Version = d.Version;
                return a;
            }
            a.Error = o == null ? null : SignedAnswer.Text(o["error"]);
            switch (a.Error)
            {
                case "expired":
                case "revoked": a.Kind = TrialUpdateKind.Ended; break;
                case "too_many_computers": a.Kind = TrialUpdateKind.TooManyComputers; break;
                case "unknown_key": a.Kind = TrialUpdateKind.UnknownKey; break;
                case "not_activated": a.Kind = TrialUpdateKind.NotActivated; break;
                case "not_available": a.Kind = TrialUpdateKind.NotAvailable; break;
                case "bad_request": a.Kind = TrialUpdateKind.BadRequest; break;
                case "slow_down": a.Kind = TrialUpdateKind.SlowDown; break;
                case "server_error": a.Kind = TrialUpdateKind.ServerError; break;
                default:
                    a.Kind = status == 429 ? TrialUpdateKind.SlowDown : status >= 500 ? TrialUpdateKind.ServerError : TrialUpdateKind.BadAnswer;
                    break;
            }
            if (status == 429) a.Kind = TrialUpdateKind.SlowDown;
            if (a.Kind == TrialUpdateKind.SlowDown) a.RetryAfter = RetryAfter(o);
            return a;
        }

        /// <summary>The answer's retryAfter in seconds (cut to <see cref="TrialUpdates.MaxHold"/>), or null.</summary>
        private static int? RetryAfter(JObject o)
        {
            var ra = o?["retryAfter"];
            if (ra == null || (ra.Type != JTokenType.Integer && ra.Type != JTokenType.Float)) return null;
            var secs = (double)ra;
            return secs > 0 ? (int)Math.Ceiling(Math.Min(secs, TrialUpdates.MaxHold.TotalSeconds)) : (int?)null;
        }

        /// <summary>What a restore answer means (pure, for the self-test).</summary>
        internal static RestoreAnswer JudgeRestore(int status, string body)
        {
            var a = new RestoreAnswer { Status = status };
            var o = Read(body);
            if (status == 200)
            {
                if (o == null || o["download"] == null) { a.Kind = RestoreKind.BadAnswer; return a; }
                if (o["download"].Type == JTokenType.Null) { a.Kind = RestoreKind.NoDownload; return a; }
                a.Download = TrialStartClient.ReadDownload(o["download"] as JObject);
                a.Kind = a.Download == null ? RestoreKind.BadAnswer : RestoreKind.Ready;
                return a;
            }
            var error = o == null ? null : SignedAnswer.Text(o["error"]);
            switch (error)
            {
                case "not_signed_in": a.Kind = RestoreKind.NotSignedIn; break;
                case "account_unreachable": a.Kind = RestoreKind.AccountUnreachable; break;
                case "no_release": a.Kind = RestoreKind.NoRelease; break;
                case "slow_down": a.Kind = RestoreKind.SlowDown; break;
                case "bad_request": a.Kind = RestoreKind.BadRequest; break;
                case "server_error": a.Kind = RestoreKind.ServerError; break;
                default:
                    a.Kind = status == 401 ? RestoreKind.NotSignedIn : status == 429 ? RestoreKind.SlowDown : status == 400 ? RestoreKind.BadRequest
                           : status >= 500 ? RestoreKind.ServerError : RestoreKind.BadAnswer;
                    break;
            }
            if (a.Kind == RestoreKind.AccountUnreachable || a.Kind == RestoreKind.NoRelease || a.Kind == RestoreKind.SlowDown) a.RetryAfter = RetryAfter(o);
            return a;
        }
    }

    /// <summary>
    /// The Trial add-on's update check (the policy in DeepCarve.dll, src\DeepCarveForCorel\Policy\SiteUpdateSource.cs, asks
    /// it; the schedule is the add-on's own: once 25 s after CorelDRAW opens, and Check now in Settings). The kept trial key
    /// and this PC's id go to deepcarve.design, which answers with a link to a newer DeepCarveSetup-Trial.exe or null. A
    /// 429's retryAfter is kept in update-hold.txt in the license folder: no update check before then (also across
    /// CorelDRAW starts). Nothing here holds a GitHub key: the Trial edition carries none.
    /// </summary>
    public static class TrialUpdates
    {
        public const string HoldFile = "update-hold.txt";
        /// <summary>The longest wait taken from a retryAfter (a bigger one, or a hold further ahead after a clock change,
        /// is cut to this).</summary>
        public static readonly TimeSpan MaxHold = TimeSpan.FromDays(7);
        /// <summary>A 429 without retryAfter waits this long.</summary>
        public static readonly TimeSpan DefaultHold = TimeSpan.FromHours(1);
        /// <summary>The file a Trial download must carry (the trial gate, inside payload.zip).</summary>
        public const string GateFile = TrialSignup.GateFile;
        public const string AddonFile = "DeepCarve/DeepCarve.dll";

        /// <summary>A trial key is kept on this PC (the update check can ask deepcarve.design).</summary>
        public static bool HasKey
        {
            get
            {
                try { return LicenseGate.IsOn && TrialKey.Normalize(LicenseGate.Engine.Trial.KeptKey()) != null; }
                catch (Exception) { return false; }
            }
        }

        /// <summary>This PC's kept trial key and id (the design library asks download.deepcarve.design for its shop's
        /// granites, paints and leaf with them, as the update check does). False when no key is kept. Never throws.</summary>
        public static bool Identity(out string key, out string machineId)
        {
            key = null; machineId = null;
            try
            {
                if (!LicenseGate.IsOn) return false;
                key = TrialKey.Normalize(LicenseGate.Engine.Trial.KeptKey());
                machineId = LicenseGate.Engine.MachineId;
                return key != null && MachineId.LooksRight(machineId);
            }
            catch (Exception) { key = null; machineId = null; return false; }
        }

        /// <summary>Asks download.deepcarve.design for a newer Trial build. Never throws.</summary>
        public static Task<TrialUpdateAnswer> AskAsync(string appVersion, CancellationToken cancel)
        {
            string key = null, machineId = null;
            try
            {
                if (LicenseGate.IsOn) { key = LicenseGate.Engine.Trial.KeptKey(); machineId = LicenseGate.Engine.MachineId; }
            }
            catch (Exception) { key = null; }
            // not_activated: the add-on's own check-in activates the key (and keeps the signed answer, as at CorelDRAW's start)
            Func<CancellationToken, Task<bool>> activate = async c =>
            {
                try { return await LicenseGate.Engine.CheckInAsync(true, c).ConfigureAwait(false) == ActivateKind.Ok; }
                catch (Exception) { return false; }
            };
            return AskAsync(TrialClient.MakeHttp(), TrialSite.Base, key, machineId, appVersion, LicenseGate.Folder, () => DateTime.UtcNow, LicenseGate.Log, cancel, activate);
        }

        /// <summary>The same with every outside thing given in (the self-test's made-up site, temp folder and clock).
        /// <paramref name="activate"/>: activates the key once when the update answers 403 not_activated (true when it
        /// worked); null: POST {baseUrl}/api/license/activate with the key, this PC's id and the version.</summary>
        internal static async Task<TrialUpdateAnswer> AskAsync(HttpClient http, string baseUrl, string key, string machineId, string appVersion,
            string folder, Func<DateTime> clock, Action<string> log, CancellationToken cancel, Func<CancellationToken, Task<bool>> activate = null)
        {
            key = TrialKey.Normalize(key);
            if (key == null || !MachineId.LooksRight(machineId)) return new TrialUpdateAnswer { Kind = TrialUpdateKind.NoKey };
            var now = clock();
            var held = HeldUntil(folder, now);
            if (held.HasValue)
            {
                Say(log, "license: update check held back until " + SignedAnswer.Stamp(held.Value) + " (download.deepcarve.design asked to wait)");
                return new TrialUpdateAnswer { Kind = TrialUpdateKind.Waiting, RetryAfter = (int)Math.Ceiling((held.Value - now).TotalSeconds) };
            }
            var client = new SiteDownloadClient(http, baseUrl);
            var a = await client.UpdateAsync(key, machineId, appVersion, cancel).ConfigureAwait(false);
            if (a.Kind == TrialUpdateKind.NotActivated)
            {
                // the key is not activated on this PC yet: activate it ONCE, then ask ONCE more (never a loop)
                Say(log, "license: update check: not activated on this PC; activating the key once");
                var k = key; var m = machineId; var v = appVersion;
                if (activate == null)
                    activate = async c => (await new TrialClient(http, (baseUrl ?? TrialSite.Base).TrimEnd('/') + TrialSite.ActivatePath)
                        .ActivateAsync(k, m, null, v, null, c).ConfigureAwait(false)).Kind == ActivateKind.Ok;
                bool activated;
                try { activated = await activate(cancel).ConfigureAwait(false); }
                catch (Exception ex) when (!(ex is OutOfMemoryException)) { activated = false; }
                if (activated) a = await client.UpdateAsync(key, machineId, appVersion, cancel).ConfigureAwait(false);
            }
            if (a.Kind == TrialUpdateKind.SlowDown) Hold(folder, now + (a.RetryAfter.HasValue ? TimeSpan.FromSeconds(a.RetryAfter.Value) : DefaultHold));
            else if (a.Kind != TrialUpdateKind.NoAnswer) ClearHold(folder);
            // the kind and the version only: never the key, the PC id or the link
            Say(log, "license: update check: " + a.Kind + (a.Kind == TrialUpdateKind.Newer ? " " + a.Version : "") + (a.Status > 0 ? " (HTTP " + a.Status + ")" : ""));
            return a;
        }

        /// <summary>A download link or redirect the Trial edition may use (TrialSite.IsDownloadHost: download.deepcarve.design
        /// or GitHub's signed file hosts, https; http only on this PC for the tests). Public for DeepCarve.dll's update policy,
        /// which is a separate assembly from DeepCarveLicense.dll in a release build.</summary>
        public static bool IsDownloadHost(Uri u) => TrialSite.IsDownloadHost(u);

        /// <summary>The downloaded setup is a Trial build (its payload carries the trial gate and the add-on). Never throws.</summary>
        public static bool IsTrialSetup(string file) => Inside(file, true);

        /// <summary>The downloaded setup is a Full build (the add-on, no trial gate). Never throws.</summary>
        public static bool IsFullSetup(string file) => Inside(file, false);

        private static bool Inside(string file, bool trial)
        {
            try { return Is(SetupPayload.FromSetupFile(file), trial); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException) { return false; }
        }

        /// <summary>The payload's own check code holds, the add-on is inside, and the trial gate is (Trial) or is not (Full).</summary>
        internal static bool Is(SetupPayload p, bool trial)
        {
            try
            {
                if (p == null) return false;
                p.Check(false);
                return p.Has(AddonFile) && p.Has(GateFile) == trial;
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException) { return false; }
        }

        internal static DateTime? HeldUntil(string folder, DateTime now)
        {
            try
            {
                var f = Path.Combine(folder ?? "", HoldFile);
                if (!File.Exists(f)) return null;
                if (!SignedAnswer.Time(new JValue(File.ReadAllText(f).Trim()), out var until)) return null;
                if (until <= now) return null;
                return until - now > MaxHold ? now + MaxHold : until;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; }
        }

        private static void Hold(string folder, DateTime until)
        {
            try { Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, HoldFile), SignedAnswer.Stamp(until)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { /* only held in this run then */ }
        }

        private static void ClearHold(string folder)
        {
            try { var f = Path.Combine(folder ?? "", HoldFile); if (File.Exists(f)) File.Delete(f); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        private static void Say(Action<string> log, string line) { try { log?.Invoke(line); } catch { } }
    }

    /// <summary>
    /// The restore's download source (RestoreFlow, after a confirmed deepcarve.online sign-in): deepcarve.design's
    /// /api/full/restore with the sign-in's access token, then the link it gives (LinkReleaseSource: https, redirects,
    /// size and SHA-256). Replaces the releases repo and its built-in key (2026-12-12). The token is held in memory for
    /// the one call and dropped; it is never logged, written or put in a message.
    /// </summary>
    internal sealed class FullRestoreSource : IUpdateSource
    {
        private readonly HttpClient _http, _linkHttp;
        private readonly string _base, _key, _machineId;
        private string _token;
        private LinkReleaseSource _link;

        public FullRestoreSource(HttpClient http, string baseUrl, string key, string machineId, HttpClient linkHttp)
        {
            _http = http; _base = baseUrl; _key = key; _machineId = machineId; _linkHttp = linkHttp;
        }

        public string Name => "download.deepcarve.design restore";

        /// <summary>deepcarve.design answered 401 not_signed_in: DeepCarve stays locked.</summary>
        public bool NotSignedIn { get; private set; }
        /// <summary>deepcarve.design answered 503 account_unreachable: DeepCarve stays locked, nothing is removed.</summary>
        public bool AccountUnreachable { get; private set; }
        /// <summary>The retryAfter of the last answer (seconds), or null.</summary>
        public int? RetryAfter { get; private set; }

        /// <summary>The kind of the last answer, for the log.</summary>
        public RestoreKind? Last { get; private set; }

        /// <summary>Takes the confirmed sign-in's access token (SetupFlow.SignedInSource); null: no source.</summary>
        public IUpdateSource WithToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;
            _token = token;
            return this;
        }

        public async Task<FoundRelease> FindNewestAsync(string channel, CancellationToken cancel)
        {
            var token = _token;
            _token = null;
            if (token == null) throw new UpdateCheckException("no sign-in token");
            var a = await new SiteDownloadClient(_http, _base).RestoreAsync(_key, _machineId, token, cancel).ConfigureAwait(false);
            token = null;
            Last = a.Kind;
            RetryAfter = a.RetryAfter;
            switch (a.Kind)
            {
                case RestoreKind.Ready:
                    _link = new LinkReleaseSource(_linkHttp ?? LinkReleaseSource.MakeHttp(), a.Download.Url, a.Download.Sha256, a.Download.Size, a.Download.Version, TrialSite.IsDownloadHost);
                    return await _link.FindNewestAsync(channel, cancel).ConfigureAwait(false);
                case RestoreKind.NoDownload: return null;
                case RestoreKind.NotSignedIn: NotSignedIn = true; throw new UpdateCheckException("download.deepcarve.design: not_signed_in");
                // deepcarve.online could not be asked about the account: stays locked, nothing removed (RestoreFlow says so)
                case RestoreKind.AccountUnreachable: AccountUnreachable = true; throw new UpdateCheckException("download.deepcarve.design: account_unreachable");
                case RestoreKind.NoRelease:
                case RestoreKind.SlowDown:
                case RestoreKind.BadRequest: throw new UpdateCheckException("download.deepcarve.design: " + a.Kind);
                case RestoreKind.ServerError:
                case RestoreKind.NoAnswer: throw new HttpRequestException("download.deepcarve.design: " + a.Kind);
                default: throw new UpdateCheckException("download.deepcarve.design: an answer the restore can't use (HTTP " + a.Status + ")");
            }
        }

        public Task DownloadAsync(FoundRelease release, string assetName, Stream target, IProgress<long> progress, CancellationToken cancel)
        {
            if (_link == null) throw new UpdateCheckException("nothing to download");
            return _link.DownloadAsync(release, assetName, target, progress, cancel);
        }
    }
}
