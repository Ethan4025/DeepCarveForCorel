using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Shared
{
    /// <summary>What a company-setup answer means.</summary>
    internal enum CompanyKind
    {
        Ok, NoSetup, NoCompany, NotActivated, Revoked, Expired, UnknownKey,
        BadRequest, TooBig, SlowDown, ServerError, NoAnswer, BadAnswer
    }

    /// <summary>The metadata answer of GET /api/company/setup/info (or the error of any company call, and the answer of PUT).</summary>
    internal sealed class CompanyInfo
    {
        public CompanyKind Kind;
        public int Status;
        public string CompanyName;
        public bool HasSetup;
        public string Sha256;
        public long Size;
        public int Settings;
        public string SavedAt;
        public string SavedBy;
        public int? RetryAfter;
    }

    /// <summary>The file answer of GET /api/company/setup (or an error, with Bytes null).</summary>
    internal sealed class CompanyBlob
    {
        public CompanyKind Kind;
        public int Status;
        public byte[] Bytes;
        public string Sha256;   // X-DC-Setup-Sha256
        public string Name;     // X-DC-Setup-Name (URI-decoded)
        public int? RetryAfter;
    }

    /// <summary>
    /// The add-on's calls to the company shop-setup file on download.deepcarve.design: GET /info (the cheap sha256 check
    /// at sign-in), GET the file, PUT the file. The key and the machine id go in headers (X-DC-Key / X-DC-Machine, never in
    /// the URL); the server finds the organization from the key, so no company id is sent. Which key is the license
    /// policy's (Policy\ILicensePolicy.cs, CompanyIdentity): a license key (key -> user -> organization), or the
    /// deepcarve.online sign-in, "online <organization id> <token>" (the server checks the token with deepcarve.online and
    /// takes the deepcarve.design company linked to that organization), exactly as the design library sends it.
    /// Moved here from src\Licensing so every build of the add-on compiles it (owner, 2026-12-15: "make sure the full and
    /// [the other] have the same features apart from licensing"); internal, so the license DLL (which does not link it)
    /// and DeepCarve.dll never both offer it. No cookies, no redirect, one host.
    /// </summary>
    internal sealed class CompanySetupClient
    {
        /// <summary>The server's PUT limit (contract, 2026-12-12).</summary>
        public const long MaxBytes = 2L * 1024 * 1024;

        /// <summary>The one host of the company calls: the same download.deepcarve.design every license call uses
        /// (src\Licensing, pinned by tools\check-hosts.ps1) and the design library (Tools\DesignLibrary\OnlineClient.cs).
        /// Paths: the website's lib/site-mount.js.</summary>
        public const string Base = "https://download.deepcarve.design";
        public const string SetupPath = "/api/company/setup";
        public const string InfoPath = "/api/company/setup/info";

        private readonly HttpClient _http;
        private readonly string _base;

        public CompanySetupClient(HttpClient http, string baseUrl = null)
        {
            _http = http;
            _base = (baseUrl ?? Base).TrimEnd('/');
        }

        /// <summary>An HttpClient set up the same way the gate's own calls are (TLS 1.2, no cookies, no redirect, 30s).</summary>
        public static HttpClient MakeHttp()
        {
            try { System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12; } catch { /* keep the defaults */ }
            return new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
        }

        private static void Auth(HttpRequestMessage req, string key, string machineId)
        {
            req.Headers.TryAddWithoutValidation("X-DC-Key", key ?? "");
            req.Headers.TryAddWithoutValidation("X-DC-Machine", machineId ?? "");
        }

        /// <summary>GET /api/company/setup/info: the cheap metadata (sha256, size, savedBy, savedAt), no file bytes.</summary>
        public async Task<CompanyInfo> InfoAsync(string key, string machineId, CancellationToken cancel)
        {
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, _base + InfoPath))
                {
                    Auth(req, key, machineId);
                    req.Headers.Accept.ParseAdd("application/json");
                    using (var res = await _http.SendAsync(req, cancel).ConfigureAwait(false))
                    {
                        var text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return JudgeInfo((int)res.StatusCode, text);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is System.IO.IOException)
            {
                return new CompanyInfo { Kind = CompanyKind.NoAnswer };
            }
        }

        /// <summary>GET /api/company/setup: the file bytes (with X-DC-Setup-Sha256), or an error.</summary>
        public async Task<CompanyBlob> GetAsync(string key, string machineId, CancellationToken cancel)
        {
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, _base + SetupPath))
                {
                    Auth(req, key, machineId);
                    using (var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false))
                    {
                        if ((int)res.StatusCode == 200)
                        {
                            var len = res.Content.Headers.ContentLength;
                            if (len.HasValue && len.Value > MaxBytes) return new CompanyBlob { Kind = CompanyKind.TooBig, Status = 200 };
                            var bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                            if (bytes.Length > MaxBytes) return new CompanyBlob { Kind = CompanyKind.TooBig, Status = 200 };
                            return new CompanyBlob
                            {
                                Kind = CompanyKind.Ok,
                                Status = 200,
                                Bytes = bytes,
                                Sha256 = Header(res, "X-DC-Setup-Sha256"),
                                Name = Decode(Header(res, "X-DC-Setup-Name")),
                            };
                        }
                        var text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var j = JudgeInfo((int)res.StatusCode, text);
                        return new CompanyBlob { Kind = j.Kind, Status = j.Status, RetryAfter = j.RetryAfter };
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is System.IO.IOException)
            {
                return new CompanyBlob { Kind = CompanyKind.NoAnswer };
            }
        }

        /// <summary>PUT /api/company/setup: overwrites the company file with these bytes (last save wins; no compare-and-set).</summary>
        public async Task<CompanyInfo> PutAsync(string key, string machineId, byte[] bytes, string name, int settings, CancellationToken cancel)
        {
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Put, _base + SetupPath))
                {
                    Auth(req, key, machineId);
                    if (!string.IsNullOrEmpty(name)) req.Headers.TryAddWithoutValidation("X-DC-Name", Uri.EscapeDataString(name));
                    if (settings > 0) req.Headers.TryAddWithoutValidation("X-DC-Settings", settings.ToString(CultureInfo.InvariantCulture));
                    req.Content = new ByteArrayContent(bytes ?? new byte[0]);
                    req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    using (var res = await _http.SendAsync(req, cancel).ConfigureAwait(false))
                    {
                        var text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return JudgeInfo((int)res.StatusCode, text);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is System.IO.IOException)
            {
                return new CompanyInfo { Kind = CompanyKind.NoAnswer };
            }
        }

        private static string Header(HttpResponseMessage res, string name)
        {
            if (res.Headers.TryGetValues(name, out var v1)) foreach (var v in v1) return v;
            if (res.Content != null && res.Content.Headers.TryGetValues(name, out var v2)) foreach (var v in v2) return v;
            return null;
        }

        private static string Decode(string s) { try { return string.IsNullOrEmpty(s) ? s : Uri.UnescapeDataString(s); } catch { return s; } }

        /// <summary>
        /// Reads a JSON answer — the 200 of /info and of PUT ({company, setup|null} / {setup}), or an error {error} of any
        /// call. The 200 file body of GET /setup is handled by <see cref="GetAsync"/>, not here.
        /// </summary>
        internal static CompanyInfo JudgeInfo(int status, string body)
        {
            var r = new CompanyInfo { Status = status };
            JObject o = null;
            try { o = JsonConvert.DeserializeObject(body ?? "") as JObject; }
            catch (JsonException) { }
            var error = (o?["error"] as JValue)?.Value as string;
            if (status == 200)
            {
                r.CompanyName = (o?["company"]?["name"] as JValue)?.Value as string;
                var setup = o?["setup"];
                if (setup == null || setup.Type == JTokenType.Null)
                {
                    r.HasSetup = false;
                    r.Kind = CompanyKind.NoSetup;
                }
                else
                {
                    r.HasSetup = true;
                    r.Kind = CompanyKind.Ok;
                    r.Sha256 = (setup["sha256"] as JValue)?.Value as string;
                    r.Size = SafeLong(setup["size"]);
                    r.Settings = (int)SafeLong(setup["settings"]);
                    r.SavedAt = (setup["savedAt"] as JValue)?.Value as string;
                    r.SavedBy = (setup["savedBy"] as JValue)?.Value as string;
                }
                return r;
            }
            switch (error)
            {
                case "no_setup": r.Kind = CompanyKind.NoSetup; break;
                case "no_company": r.Kind = CompanyKind.NoCompany; break;
                case "not_activated": r.Kind = CompanyKind.NotActivated; break;
                case "revoked": r.Kind = CompanyKind.Revoked; break;
                case "expired": r.Kind = CompanyKind.Expired; break;
                case "unknown_key": r.Kind = CompanyKind.UnknownKey; break;
                case "bad_request":
                case "empty_file": r.Kind = CompanyKind.BadRequest; break;
                case "too_big": r.Kind = CompanyKind.TooBig; break;
                case "slow_down": r.Kind = CompanyKind.SlowDown; break;
                case "server_error": r.Kind = CompanyKind.ServerError; break;
                default:
                    r.Kind = status == 429 ? CompanyKind.SlowDown
                           : status == 404 ? CompanyKind.NoSetup
                           : status >= 500 ? CompanyKind.ServerError
                           : CompanyKind.BadAnswer;
                    break;
            }
            if (r.Kind == CompanyKind.SlowDown)
            {
                var ra = o?["retryAfter"];
                if (ra != null && (ra.Type == JTokenType.Integer || ra.Type == JTokenType.Float))
                {
                    var s = (double)ra;
                    if (s > 0 && s <= 24 * 3600) r.RetryAfter = (int)Math.Ceiling(s);
                }
            }
            return r;
        }

        private static long SafeLong(JToken t)
            => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? (long)t : 0;
    }
}
