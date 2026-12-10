using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Updates
{
    /// <summary>
    /// The private GitHub repo Ethan4025/DeepCarveForCorel-Releases, which holds only GitHub Releases (owner, 2026-12-09:
    /// "I do not want to make it public"): tag v&lt;version&gt;, files DeepCarveSetup.exe and release.json. Read with
    /// GitHub's REST API and the read-only key built into this copy (<see cref="UpdateKey"/>). The key goes only into the
    /// Authorization header of requests to api.github.com; it is never logged, and never sent to the storage host a
    /// download is redirected to.
    /// </summary>
    internal sealed class GitHubReleaseSource : IUpdateSource
    {
        public const string Repo = "Ethan4025/DeepCarveForCorel-Releases";
        private const string GitHubApi = "https://api.github.com/repos/" + Repo;
        private static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan FileTimeout = TimeSpan.FromMinutes(15);

        private static HttpClient _http;
        private static readonly object HttpGate = new object();

        private readonly string _key;
        private readonly string _agent;
        private readonly HttpClient _own;      // a client given for this source alone (the self-test's made-up server)
        private readonly string _api;

        public GitHubReleaseSource(string key, string version) : this(key, version, null, null) { }

        /// <summary>For the self-test (and nothing else): the same source asking <paramref name="http"/> at
        /// <paramref name="api"/> instead of GitHub. The client must not follow redirects by itself.</summary>
        internal GitHubReleaseSource(string key, string version, HttpClient http, string api)
        {
            _key = key ?? throw new ArgumentNullException(nameof(key));
            _agent = "DeepCarveForCorel/" + (string.IsNullOrWhiteSpace(version) ? "0" : version);
            _own = http;
            _api = string.IsNullOrEmpty(api) ? GitHubApi : api;
        }

        private string Api => _api;
        private HttpClient Client => _own ?? Http;

        public string Name => "github";

        /// <summary>One client for the process: no redirects followed by itself (a redirect is followed by hand, without
        /// the key), no timeout of its own (each call has its own: 30 s for the API, 15 min for the setup file).</summary>
        private static HttpClient Http
        {
            get
            {
                lock (HttpGate)
                {
                    if (_http != null) return _http;
                    // CorelDRAW decides the defaults of its process: make sure TLS 1.2 is on (as Connection\DeepCarveSession.cs)
                    try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { /* keep the defaults */ }
                    var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
                    _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
                    return _http;
                }
            }
        }

        private HttpRequestMessage ApiRequest(string url, string accept)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _key);
            req.Headers.Accept.ParseAdd(accept);
            req.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
            req.Headers.TryAddWithoutValidation("User-Agent", _agent);
            return req;
        }

        public async Task<FoundRelease> FindNewestAsync(string channel, CancellationToken cancel)
        {
            string json;
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                cts.CancelAfter(ApiTimeout);
                using (var req = ApiRequest(Api + "/releases?per_page=30", "application/vnd.github+json"))
                using (var res = await Client.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode) throw new UpdateCheckException("HTTP " + (int)res.StatusCode);
                    json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
            }
            var rel = PickNewestRelease(json, channel);
            if (rel == null) return null;

            var tag = (string)rel["tag_name"];
            JObject exe = Asset(rel, ReleaseInfo.SetupFile), info = Asset(rel, ReleaseInfo.InfoFile);
            var found = new FoundRelease
            {
                Tag = tag,
                Version = UpdateVersion.Clean(tag),
                Prerelease = rel["prerelease"]?.Type == JTokenType.Boolean && (bool)rel["prerelease"],
                AssetId = (long)exe["id"],
                AssetSize = exe["size"]?.Type == JTokenType.Integer ? (long)exe["size"] : 0
            };

            // release.json, through the same download path as the setup (it is small)
            string infoText;
            using (var ms = new MemoryStream())
            {
                await DownloadAssetAsync((long)info["id"], ms, null, ApiTimeout, cancel).ConfigureAwait(false);
                infoText = System.Text.Encoding.UTF8.GetString(ms.ToArray()).TrimStart('﻿');
            }
            var parsed = ReleaseInfo.Parse(infoText, out var error);
            if (parsed == null) throw new UpdateCheckException(tag + ": " + error);
            if (UpdateVersion.Compare(parsed.Version, tag) != 0) throw new UpdateCheckException(tag + ": release.json is for version " + parsed.Version);
            if (parsed.Size != found.AssetSize) throw new UpdateCheckException(tag + ": release.json size does not match " + ReleaseInfo.SetupFile);
            found.Info = parsed;
            return found;
        }

        public Task DownloadAsync(FoundRelease release, string assetName, Stream target, IProgress<long> progress, CancellationToken cancel)
        {
            if (release == null) throw new ArgumentNullException(nameof(release));
            if (!string.Equals(assetName, ReleaseInfo.SetupFile, StringComparison.OrdinalIgnoreCase))
                throw new UpdateCheckException("only " + ReleaseInfo.SetupFile + " is downloaded");
            return DownloadAssetAsync(release.AssetId, target, progress, FileTimeout, cancel);
        }

        /// <summary>
        /// GET /repos/{repo}/releases/assets/{id} with Accept: application/octet-stream. GitHub answers with a redirect
        /// (302) to its file storage; that address is fetched WITHOUT the Authorization header (the storage host rejects
        /// a second authorization, and the key must not go there). A 200 straight away is read as it is.
        /// </summary>
        private async Task DownloadAssetAsync(long id, Stream target, IProgress<long> progress, TimeSpan timeout, CancellationToken cancel)
        {
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                cts.CancelAfter(timeout);
                HttpResponseMessage res = null;
                try
                {
                    using (var req = ApiRequest(Api + "/releases/assets/" + id, "application/octet-stream"))
                        res = await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
                    int code = (int)res.StatusCode;
                    if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                    {
                        var location = res.Headers.Location;
                        res.Dispose(); res = null;
                        if (location == null) throw new UpdateCheckException("HTTP " + code + " without an address");
                        if (!location.IsAbsoluteUri) location = new Uri(new Uri(Api), location);
                        if (location.Scheme != Uri.UriSchemeHttps) throw new UpdateCheckException("the download address is not https");
                        using (var plain = new HttpRequestMessage(HttpMethod.Get, location))
                        {
                            plain.Headers.TryAddWithoutValidation("User-Agent", _agent);
                            plain.Headers.Accept.ParseAdd("application/octet-stream");
                            res = await Client.SendAsync(plain, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
                        }
                    }
                    if (!res.IsSuccessStatusCode) throw new UpdateCheckException("HTTP " + (int)res.StatusCode);
                    using (var body = await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        var buffer = new byte[81920];
                        long total = 0;
                        int read;
                        while ((read = await body.ReadAsync(buffer, 0, buffer.Length, cts.Token).ConfigureAwait(false)) > 0)
                        {
                            await target.WriteAsync(buffer, 0, read, cts.Token).ConfigureAwait(false);
                            total += read;
                            progress?.Report(total);
                        }
                    }
                }
                finally { res?.Dispose(); }
            }
        }

        private static JObject Asset(JObject release, string name)
        {
            if (!(release["assets"] is JArray assets)) return null;
            foreach (var a in assets)
                if (a is JObject o && string.Equals((string)o["name"], name, StringComparison.OrdinalIgnoreCase) && o["id"] != null) return o;
            return null;
        }

        /// <summary>
        /// The tag of the newest usable release in GitHub's release list (JSON array), or null. Drafts are skipped;
        /// "stable" skips test releases (prerelease); a release needs a tag v&lt;version&gt; and both DeepCarveSetup.exe and
        /// release.json. Pure, for the self-test.
        /// </summary>
        public static string PickNewest(string releasesJson, string channel)
            => (string)PickNewestRelease(releasesJson, channel)?["tag_name"];

        internal static JObject PickNewestRelease(string releasesJson, string channel)
        {
            JArray list;
            try { list = JArray.Parse(releasesJson ?? "[]"); }
            catch (Exception) { throw new UpdateCheckException("the release list is not readable"); }
            bool stableOnly = string.Equals(channel, "stable", StringComparison.OrdinalIgnoreCase);
            JObject best = null;
            string bestTag = null;
            foreach (var t in list)
            {
                if (!(t is JObject r)) continue;
                if (Flag(r, "draft")) continue;
                if (stableOnly && Flag(r, "prerelease")) continue;
                var tag = (string)r["tag_name"];
                if (string.IsNullOrWhiteSpace(tag) || !tag.Trim().StartsWith("v", StringComparison.OrdinalIgnoreCase) || !UpdateVersion.IsVersion(tag)) continue;
                if (Asset(r, ReleaseInfo.SetupFile) == null || Asset(r, ReleaseInfo.InfoFile) == null) continue;
                if (best == null || UpdateVersion.Compare(tag, bestTag) > 0) { best = r; bestTag = tag; }
            }
            return best;
        }

        private static bool Flag(JObject o, string name) => o[name]?.Type == JTokenType.Boolean && (bool)o[name];
    }
}
