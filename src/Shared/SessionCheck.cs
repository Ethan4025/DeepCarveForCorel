using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Shared
{
    /// <summary>
    /// The one question that says whether a DeepCarve sign-in is good: GET &lt;web app&gt;/api/auth/session with the web
    /// app's cookies, answered with { user, expires, accessToken } ("{}" when signed out). Shared by the add-on
    /// (Connection\DeepCarveSession.cs) and setup (the sign-in before the download, 2026-12-10), so both judge a sign-in
    /// the same way. The cookie text is passed per call and never kept, written or logged here; neither is the token.
    /// </summary>
    internal static class SessionCheck
    {
        /// <summary>DeepCarve's web app (production): the sign-in page and /api/auth/session. The add-on's
        /// DeepCarveSession.WebBase is this value, so the add-on and setup always sign in to the same site.</summary>
        public const string ProductionWeb = "https://deepcarve.online";
        /// <summary>Sign-in pages stay on this domain (and its sub-domains).</summary>
        public const string ProductionDomain = "deepcarve.online";

        /// <summary>A page of DeepCarve's own site (https, deepcarve.online or a sub-domain of it), or about:blank.</summary>
        public static bool IsSitePage(string uri)
        {
            if (!Uri.TryCreate(uri, UriKind.Absolute, out var u)) return false;
            if (u.Scheme == "about") return true;                              // about:blank
            if (u.Scheme != Uri.UriSchemeHttps) return false;
            return u.Host.Equals(ProductionDomain, StringComparison.OrdinalIgnoreCase)
                   || u.Host.EndsWith("." + ProductionDomain, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>What DeepCarve answered: the HTTP status and the body text.</summary>
        public sealed class Answer
        {
            public int Status { get; set; }
            public string Body { get; set; }
            public bool Ok => Status >= 200 && Status < 300;
        }

        /// <summary>What an answer says about the sign-in.</summary>
        public enum State { SignedIn, SignedOut, NoAnswer }

        /// <summary>
        /// Asks <paramref name="web"/> (https://deepcarve.online) for the session of <paramref name="cookieHeader"/>.
        /// Throws HttpRequestException or TaskCanceledException when DeepCarve can't be reached in <paramref name="limit"/>.
        /// </summary>
        public static async Task<Answer> AskAsync(HttpClient http, string web, string cookieHeader, TimeSpan limit, CancellationToken cancel = default(CancellationToken))
        {
            using (var req = new HttpRequestMessage(HttpMethod.Get, web + "/api/auth/session"))
            {
                req.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
                req.Headers.Accept.ParseAdd("application/json");
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                {
                    cts.CancelAfter(limit);
                    using (var res = await http.SendAsync(req, cts.Token).ConfigureAwait(false))
                    {
                        var body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return new Answer { Status = (int)res.StatusCode, Body = body };
                    }
                }
            }
        }

        /// <summary>
        /// Reads the token and when it runs out from the answer's body. "{}" or no token = signed out (true, with a null
        /// token). False when the body is not JSON at all: that is no answer about the sign-in (a proxy or maintenance
        /// page). Never throws on a shape it does not know. No "expires" sent: one hour from now.
        /// </summary>
        public static bool Read(string body, out JObject answer, out string token, out DateTime expiresUtc)
        {
            answer = null; token = null; expiresUtc = DateTime.UtcNow.AddHours(1);
            try
            {
                using (var reader = new JsonTextReader(new System.IO.StringReader(body ?? "")) { DateParseHandling = DateParseHandling.None })
                    answer = JToken.ReadFrom(reader) as JObject;
            }
            catch (JsonException) { return false; }
            if (answer == null) return true;
            token = Text(answer["accessToken"]);
            if (string.IsNullOrWhiteSpace(token)) { token = null; return true; }
            if (DateTime.TryParse(Text(answer["expires"]), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var exp))
                expiresUtc = exp;
            return true;
        }

        /// <summary>
        /// Setup's reading of an answer: signed in only when DeepCarve answered 2xx with a token that has not run out.
        /// A status that is not 2xx or a body that is not JSON is no answer; anything else is signed out.
        /// </summary>
        public static State Judge(Answer a, DateTime nowUtc)
        {
            if (a == null || !a.Ok) return State.NoAnswer;
            if (!Read(a.Body, out _, out var token, out var expiresUtc)) return State.NoAnswer;
            return token != null && nowUtc < expiresUtc ? State.SignedIn : State.SignedOut;
        }

        internal static string Text(JToken t)
            => t == null || t.Type == JTokenType.Null || t is JContainer ? null : t.ToString();
    }
}
