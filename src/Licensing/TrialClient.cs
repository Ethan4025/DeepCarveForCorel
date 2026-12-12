using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Licensing
{
    public enum ActivateKind { Ok, Expired, Revoked, TooManyComputers, UnknownKey, BadRequest, SlowDown, NoAnswer, BadAnswer }

    public sealed class ActivateResult
    {
        public ActivateKind Kind { get; internal set; }
        /// <summary>The signed answer ({ payload, signature }) when <see cref="Kind"/> is Ok.</summary>
        public string SignedJson { get; internal set; }
        public int Status { get; internal set; }
        /// <summary>With slow_down: the website's retryAfter in seconds (when a check-in may come again), or null.</summary>
        public int? RetryAfter { get; internal set; }
    }

    /// <summary>
    /// POST https://download.deepcarve.design/api/license/activate (docs\trial-key.md): the same call activates a key and checks it
    /// in later. Sends only the key, the hashed PC id, the PC name and the two version numbers. The website records the
    /// IP address it comes from (owner, 2026-12-11: "log the IP addresses ... when they open the tool").
    /// </summary>
    internal sealed class TrialClient
    {
        public const string ActivateUrl = "https://download.deepcarve.design/api/license/activate";

        private readonly HttpClient _http;
        private readonly string _url;

        public TrialClient(HttpClient http, string url = ActivateUrl)
        {
            _http = http;
            _url = url;
        }

        public static HttpClient MakeHttp()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { /* keep the defaults */ }
            return new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
        }

        public async Task<ActivateResult> ActivateAsync(string key, string machineId, string machineName, string appVersion, string corelVersion, CancellationToken cancel)
        {
            var body = new JObject { ["key"] = key, ["machineId"] = machineId };
            if (!string.IsNullOrWhiteSpace(machineName)) body["machineName"] = machineName;
            if (!string.IsNullOrWhiteSpace(appVersion)) body["appVersion"] = appVersion;
            if (!string.IsNullOrWhiteSpace(corelVersion)) body["corelVersion"] = corelVersion;
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Post, _url))
                {
                    req.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                    req.Headers.Accept.ParseAdd("application/json");
                    using (var res = await _http.SendAsync(req, cancel).ConfigureAwait(false))
                    {
                        var text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return Judge((int)res.StatusCode, text);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is System.IO.IOException)
            {
                return new ActivateResult { Kind = ActivateKind.NoAnswer };
            }
        }

        /// <summary>What an answer means (the table in docs\trial-key.md).</summary>
        internal static ActivateResult Judge(int status, string body)
        {
            var r = new ActivateResult { Status = status };
            string error = null;
            JObject o = null;
            try { o = SignedAnswer.ReadJson(body ?? "") as JObject; } catch (JsonException) { }
            if (o != null) error = SignedAnswer.Text(o["error"]);
            if (status == 200)
            {
                if (o != null && SignedAnswer.Split(o.ToString(Formatting.None), out _, out _)) { r.Kind = ActivateKind.Ok; r.SignedJson = o.ToString(Formatting.None); }
                else r.Kind = ActivateKind.BadAnswer;
                return r;
            }
            switch (error)
            {
                case "expired": r.Kind = ActivateKind.Expired; break;
                case "revoked": r.Kind = ActivateKind.Revoked; break;
                case "too_many_computers": r.Kind = ActivateKind.TooManyComputers; break;
                case "unknown_key": r.Kind = ActivateKind.UnknownKey; break;
                case "bad_request": r.Kind = ActivateKind.BadRequest; break;
                case "slow_down": r.Kind = ActivateKind.SlowDown; break;
                default: r.Kind = status == 429 ? ActivateKind.SlowDown : ActivateKind.NoAnswer; break;
            }
            if (r.Kind == ActivateKind.SlowDown && o != null)
            {
                var ra = o["retryAfter"];
                if (ra != null && (ra.Type == JTokenType.Integer || ra.Type == JTokenType.Float))
                {
                    var secs = (double)ra;
                    if (secs > 0 && secs <= 24 * 3600) r.RetryAfter = (int)Math.Ceiling(secs);
                }
            }
            return r;
        }

        public static string Words(ActivateKind k)
        {
            switch (k)
            {
                case ActivateKind.Expired:
                case ActivateKind.Revoked: return LicenseWords.Ended;
                case ActivateKind.TooManyComputers: return LicenseWords.TooMany;
                case ActivateKind.UnknownKey: return LicenseWords.UnknownKey;
                case ActivateKind.BadRequest: return LicenseWords.BadRequest;
                case ActivateKind.SlowDown: return LicenseWords.SlowDown;
                case ActivateKind.BadAnswer: return LicenseWords.BadAnswer;
                case ActivateKind.NoAnswer: return LicenseWords.NoInternet;
                default: return null;
            }
        }
    }
}
