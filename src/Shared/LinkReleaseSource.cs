using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Updates;

namespace DeepCarve.Shared
{
    /// <summary>
    /// One download given as a link with its check code, size and version (a registration may hand one over,
    /// docs\Updates.md): the same IUpdateSource the setup flow downloads from, so the download is checked exactly like a
    /// release (size and SHA-256 first, then the add-on files inside, SetupFlow / VerifiedDownload). Only an https link,
    /// or one on this PC for the tests. No key or cookie is sent with it. Redirects (GitHub release files, CDNs and
    /// signed storage links answer with one first) are followed here, at most <see cref="MaxRedirects"/>, and only to
    /// https addresses (review, 2026-12-11): the client given in should not follow them itself (<see cref="MakeHttp"/>).
    /// A caller pinned to its hosts (2026-12-12) gives <c>hostAllowed</c>: then the link and every address it redirects
    /// to must pass it too, or nothing is downloaded.
    /// </summary>
    internal sealed class LinkReleaseSource : IUpdateSource
    {
        private static readonly TimeSpan FileTimeout = TimeSpan.FromMinutes(15);
        /// <summary>The most redirects followed for one download.</summary>
        public const int MaxRedirects = 5;
        private readonly HttpClient _http;
        private readonly Uri _url;
        private readonly ReleaseInfo _info;
        private readonly Func<Uri, bool> _hostAllowed;

        public LinkReleaseSource(HttpClient http, string url, string sha256, long size, string version, Func<Uri, bool> hostAllowed = null)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            if (!Usable(url, sha256, size, version)) throw new ArgumentException("not a usable download link");
            _url = new Uri(url);
            _hostAllowed = hostAllowed;
            if (_hostAllowed != null && !_hostAllowed(_url)) throw new ArgumentException("the download link is not on an allowed host");
            _info = new ReleaseInfo { Version = UpdateVersion.Clean(version), Channel = "link", File = FileName, Sha256 = sha256.ToLowerInvariant(), Size = size, Notes = "", Date = "" };
        }

        /// <summary>The name the download is checked and kept under.</summary>
        public const string FileName = "DeepCarveSetup-download.exe";

        public string Name => "link";

        /// <summary>A client for the link: no cookies, redirects left to <see cref="DownloadAsync"/> (https only), no
        /// time limit of its own (the download has <see cref="FileTimeout"/>).</summary>
        public static HttpClient MakeHttp()
        {
            try { System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12; } catch { /* keep the defaults */ }
            return new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        }

        /// <summary>An address a download may come from: https, or http on this PC (the tests).</summary>
        public static bool SafeAddress(Uri u) => u != null && u.IsAbsoluteUri && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp && u.IsLoopback);

        /// <summary>An https address (or http on this PC), a 64-character SHA-256, a size and a version.</summary>
        public static bool Usable(string url, string sha256, long size, string version)
        {
            if (!Uri.TryCreate(url ?? "", UriKind.Absolute, out var u) || !SafeAddress(u)) return false;
            return ReleaseInfo.IsSha256(sha256) && size > 0 && UpdateVersion.IsVersion(version);
        }

        public Task<FoundRelease> FindNewestAsync(string channel, CancellationToken cancel)
            => Task.FromResult(new FoundRelease { Tag = "link", Version = _info.Version, Info = _info, AssetSize = _info.Size });

        public async Task DownloadAsync(FoundRelease release, string assetName, Stream target, IProgress<long> progress, CancellationToken cancel)
        {
            if (!string.Equals(assetName, FileName, StringComparison.OrdinalIgnoreCase)) throw new UpdateCheckException("only the linked file is downloaded");
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                cts.CancelAfter(FileTimeout);
                var url = _url;
                var res = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
                for (int hops = 0; (int)res.StatusCode >= 300 && (int)res.StatusCode < 400 && res.Headers.Location != null; hops++)
                {
                    var location = res.Headers.Location;
                    res.Dispose();
                    if (hops >= MaxRedirects) throw new UpdateCheckException("the download link redirects too often");
                    url = location.IsAbsoluteUri ? location : new Uri(url, location);
                    // http on this PC only when the link itself was on this PC (the tests)
                    if (!SafeAddress(url) || url.Scheme != Uri.UriSchemeHttps && !_url.IsLoopback) throw new UpdateCheckException("the download link redirects to an address that is not https");
                    if (_hostAllowed != null && !_hostAllowed(url)) throw new UpdateCheckException("the download link redirects to a host that is not allowed");
                    res = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
                }
                using (res)
                {
                    if (!res.IsSuccessStatusCode) throw new UpdateCheckException("HTTP " + (int)res.StatusCode);
                    using (var s = await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        var buffer = new byte[81920];
                        long total = 0;
                        int n;
                        while ((n = await s.ReadAsync(buffer, 0, buffer.Length, cts.Token).ConfigureAwait(false)) > 0)
                        {
                            // never more than release says: a longer file can't match anyway
                            if (total + n > _info.Size) throw new UpdateCheckException("the download is larger than it should be");
                            await target.WriteAsync(buffer, 0, n, cts.Token).ConfigureAwait(false);
                            total += n;
                            progress?.Report(total);
                        }
                    }
                }
            }
        }
    }
}
