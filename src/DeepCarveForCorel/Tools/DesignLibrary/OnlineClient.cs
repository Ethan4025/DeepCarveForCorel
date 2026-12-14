using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The add-in's calls to the online design library (library-contract.md, 2026-12-13): every call goes to
    /// download.deepcarve.design/api/library/... with this install's key and PC id (X-DC-Key, X-DC-Machine, from
    /// Policy.LicensePolicy.Current.LibraryIdentity). An install without them gets <see cref="NotLinked"/> and nothing is
    /// asked of the website. No redirects are followed and the key is never written to the log. Never throws: every
    /// failure is an <see cref="Answer"/> with Ok false and words for the user.
    /// </summary>
    internal sealed class OnlineClient
    {
        internal const string Base = "https://download.deepcarve.design/api/library/";
        internal const string NotLinked = "The online design library is available once your company is linked to DeepCarve.";
        /// <summary>The largest file the website takes (its body limit, library-contract.md).</summary>
        internal const int MaxFile = 4 * 1024 * 1024;

        /// <summary>A made-up website (the self-test): used by <see cref="NewHttp"/> instead of the network.</summary>
        internal static HttpMessageHandler HandlerForTest;
        /// <summary>A made-up key and PC id (the self-test); "" and "" = none.</summary>
        internal static Tuple<string, string> IdentityForTest;

        private readonly HttpClient _http;
        private readonly string _key, _machine;
        private readonly Uri _base;

        internal OnlineClient(HttpClient http, string key, string machine, string baseUrl = Base)
        {
            _http = http;
            _key = string.IsNullOrWhiteSpace(key) ? null : key;
            _machine = string.IsNullOrWhiteSpace(machine) ? null : machine;
            _base = new Uri(baseUrl.EndsWith("/") ? baseUrl : baseUrl + "/");
        }

        internal bool HasIdentity => _key != null && _machine != null;

        /// <summary>This install's key and PC id (null, null when it has none). Never throws.</summary>
        internal static void Identity(out string key, out string machine)
        {
            key = machine = null;
            try
            {
                if (IdentityForTest != null) { key = IdentityForTest.Item1; machine = IdentityForTest.Item2; }
                else Policy.LicensePolicy.Current.LibraryIdentity(out key, out machine);
            }
            catch { key = machine = null; }
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(machine)) key = machine = null;
        }

        /// <summary>An HttpClient for these calls: no redirects, no cookies (the made-up website in a self-test).</summary>
        internal static HttpClient NewHttp()
        {
            var h = HandlerForTest;
            return h != null
                ? new HttpClient(h, false) { Timeout = TimeSpan.FromSeconds(120) }
                : new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(120) };
        }

        /// <summary>The API path of the library ("catalog" ...) from the catalogue's address (the address a self-test gives).</summary>
        internal static string BaseOf(string catalogUrl)
        {
            try
            {
                var u = new Uri(catalogUrl);
                return new Uri(u, "/api/library/").ToString();
            }
            catch { return Base; }
        }

        /// <summary>An id fit for a path piece (letters, digits, - and _), else null.</summary>
        internal static string SafeId(string id) => id != null && Regex.IsMatch(id, "^[A-Za-z0-9_-]{1,100}$") ? id : null;

        /// <summary>One answer of the website.</summary>
        internal sealed class Answer
        {
            public bool Ok;
            /// <summary>The HTTP status (0: the website was not reached or not asked).</summary>
            public int Status;
            /// <summary>The JSON answer, when it was JSON.</summary>
            public JObject Json;
            /// <summary>The body as bytes (file downloads).</summary>
            public byte[] Bytes;
            /// <summary>The website's error code ("no_seats", "bad_file" ...), or null.</summary>
            public string Error;
            /// <summary>Words for the user when not Ok.</summary>
            public string Message;
            /// <summary>Not asked: this install has no key and PC id.</summary>
            public bool NoIdentity;
        }

        /// <summary>PUT addon/files: one raw file (cdr, png, font). The answer's file.id is in Json.</summary>
        internal Task<Answer> PutFileAsync(byte[] bytes, string contentType, CancellationToken cancel)
        {
            if (bytes == null || bytes.Length == 0) return Task.FromResult(new Answer { Message = "The file is empty." });
            if (bytes.Length > MaxFile) return Task.FromResult(new Answer { Status = 0, Error = "too_big", Message = TooBig(bytes.Length) });
            var body = new ByteArrayContent(bytes);
            body.Headers.ContentType = new MediaTypeHeaderValue(contentType ?? "application/octet-stream");
            return SendAsync(HttpMethod.Put, "addon/files", body, false, cancel);
        }

        /// <summary>POST of a JSON body to <paramref name="path"/> (under api/library/).</summary>
        internal Task<Answer> PostJsonAsync(string path, JObject json, CancellationToken cancel)
            => SendAsync(HttpMethod.Post, path, new StringContent((json ?? new JObject()).ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json"), false, cancel);

        /// <summary>GET of a file (its bytes in Bytes).</summary>
        internal Task<Answer> GetFileAsync(string path, CancellationToken cancel) => SendAsync(HttpMethod.Get, path, null, true, cancel);

        internal static string TooBig(long length)
            => "The file is " + (length / 1048576.0).ToString("0.0") + " MB; the online library takes files up to 4 MB. Save it smaller (fewer nodes, no embedded pictures) and try again.";

        private async Task<Answer> SendAsync(HttpMethod method, string path, HttpContent body, bool wantBytes, CancellationToken cancel)
        {
            if (!HasIdentity) { body?.Dispose(); return new Answer { NoIdentity = true, Message = NotLinked }; }
            try
            {
                using (var req = new HttpRequestMessage(method, new Uri(_base, path)))
                {
                    req.Headers.Add("X-DC-Key", _key);
                    req.Headers.Add("X-DC-Machine", _machine);
                    if (body != null) req.Content = body;
                    using (var res = await _http.SendAsync(req, cancel).ConfigureAwait(false))
                    {
                        var a = new Answer { Status = (int)res.StatusCode };
                        var bytes = res.Content == null ? new byte[0] : await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        if (bytes.Length > 16 * 1024 * 1024) return new Answer { Status = a.Status, Message = "The online library sent more than DeepCarve takes." };
                        var type = res.Content?.Headers.ContentType?.MediaType ?? "";
                        if (!wantBytes || !res.IsSuccessStatusCode || type.Contains("json"))
                        {
                            try { if (bytes.Length > 0) a.Json = JObject.Parse(Encoding.UTF8.GetString(bytes)); } catch { }
                        }
                        a.Error = a.Json?["error"]?.Type == JTokenType.String ? (string)a.Json["error"] : null;
                        a.Ok = res.IsSuccessStatusCode;
                        if (a.Ok) { if (wantBytes) a.Bytes = bytes; return a; }
                        a.Message = Words(a.Status, a.Error);
                        if (a.Status == 429)
                        {
                            var lim = a.Json?["limit"]?.Type == JTokenType.String ? (string)a.Json["limit"] : null;
                            var after = a.Json?["retryAfter"]?.Type == JTokenType.Integer ? (int)a.Json["retryAfter"] : 0;
                            a.Message = "Your company has reached the online library's download limit" + (lim == "day" ? " for today" : lim == "hour" ? " for this hour" : "")
                                + (after > 0 ? "; try again in about " + (after >= 3600 ? (after / 3600) + " hour(s)" : Math.Max(1, after / 60) + " minute(s)") : "; try again later") + ".";
                        }
                        return a;
                    }
                }
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return new Answer { Message = "Stopped." }; }
            catch (Exception ex) { return new Answer { Message = "Could not reach the online design library (" + Short(ex) + "). Check the internet connection and try again." }; }
        }

        /// <summary>Words for a refused call.</summary>
        internal static string Words(int status, string error)
        {
            switch (error)
            {
                case "no_seats": return "All of this font's installs are in use.";
                case "bad_file": return "The online library did not take the file (not a file of that kind).";
                case "library_full": return "Your company's online library is full.";
                case "not_installed": return "This PC has no install of that font.";
            }
            if (status == 401 || status == 403) return "The online design library did not accept this PC. " + NotLinked;
            if (status == 404) return "The online design library does not have that (any more).";
            if (status == 413) return "The file is too big for the online library (up to 4 MB).";
            if (status == 429) return "Too many requests for now; try again later.";
            if (status >= 500) return "The online design library had a problem (" + status + "). Try again later.";
            return "The online design library answered " + status + (error != null ? " (" + error + ")" : "") + ".";
        }

        private static string Short(Exception ex)
        {
            var e = ex is HttpRequestException && ex.InnerException != null ? ex.InnerException : ex;
            var m = e.Message ?? e.GetType().Name;
            return m.Length > 120 ? m.Substring(0, 120) : m;
        }
    }
}
