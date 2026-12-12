using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
#if DEEPCARVE_TRIAL
using DeepCarve.Licensing;
using DeepCarve.Shared;
#endif

namespace DeepCarve.Corel.Updates
{
    /// <summary>
    /// Where this build's updates come from (owner, 2026-12-12: "take the GitHub update key out of the Trial edition"; the
    /// Trial setup goes to anyone who registers, and the key reads the whole releases repo, the Full edition too). The
    /// update code itself (Updates\UpdateService.cs: the schedule, the note, the checked download, the quiet install) is
    /// the same in both editions and asks only this:
    ///   Full   the releases repo with the read-only key built in (UpdateKey, GitHubReleaseSource), exactly as before.
    ///   Trial  NO key in any file (DEEPCARVE_NO_UPDATE_KEY: UpdateKey.cs and GitHubReleaseSource.cs are not compiled):
    ///          deepcarve.design's update check with this PC's trial key (src\Licensing\TrialUpdates.cs), then the link it
    ///          gives (https, at most 5 redirects, size and SHA-256), and only a Trial build is installed (the trial gate,
    ///          DeepCarve/DeepCarveLicense.dll, inside its payload).
    /// In the policy folder because it is edition-dependent.
    /// </summary>
    internal static class UpdatePolicy
    {
#if DEEPCARVE_TRIAL
        /// <summary>A trial key is kept on this PC (deepcarve.design can be asked).</summary>
        public static bool SetUp => TrialUpdates.HasKey;

        /// <summary>deepcarve.design's update check; null without a trial key on this PC. The source setting is not used.</summary>
        public static IUpdateSource Make(string sourceSetting) => TrialUpdates.HasKey ? new SiteUpdateSource() : null;

        /// <summary>The checked download is a Trial build (the trial gate inside); a Full build is refused.</summary>
        public static bool Accepts(string file) => TrialUpdates.IsTrialSetup(file);
#else
        /// <summary>This copy has a key built in (updates can work).</summary>
        public static bool SetUp => UpdateKey.Read() != null;

        /// <summary>The releases repo with the built-in key ("github"), or "deepcarve" later; null without a key.</summary>
        public static IUpdateSource Make(string sourceSetting) => UpdateService.PickSource(UpdateKey.Read(), sourceSetting);

        /// <summary>The Full edition takes the release its source found, as before.</summary>
        public static bool Accepts(string file) => true;
#endif
    }

#if DEEPCARVE_TRIAL
    /// <summary>
    /// The Trial add-on's update source: asks deepcarve.design (POST /api/trial/update with the trial key, the PC id and
    /// this version; TrialUpdates.AskAsync) and, for a newer build, hands the link to <see cref="LinkReleaseSource"/>. Up
    /// to date (download null): no release. expired, revoked, too_many_computers, unknown_key, a wait asked for (429, kept
    /// until then), or an answer it can't use: the check fails quietly and nothing is downloaded. Settings then says
    /// which (the words below), not "Could not reach the update server.": that is kept for no answer and server errors.
    /// </summary>
    internal sealed class SiteUpdateSource : IUpdateSource
    {
        private readonly Func<CancellationToken, Task<TrialUpdateAnswer>> _ask;
        private readonly HttpClient _linkHttp;
        private LinkReleaseSource _link;

        public SiteUpdateSource() : this(c => TrialUpdates.AskAsync(UpdateVersion.Current(), c), null) { }

        internal SiteUpdateSource(Func<CancellationToken, Task<TrialUpdateAnswer>> ask, HttpClient linkHttp)
        {
            _ask = ask;
            _linkHttp = linkHttp;
        }

        public string Name => "download.deepcarve.design";

        internal const string EndedWords = "This trial has ended, so it gets no more updates.";
        internal const string RevokedWords = "This trial key is no longer active, so it gets no updates.";
        internal const string TooManyComputersWords = "This trial key is in use on too many computers, so no update was looked for.";
        internal const string UnknownKeyWords = "The update server does not know this trial key, so no update was looked for.";
        internal const string NoKeyWords = "No trial key is kept on this computer, so no update was looked for.";
        internal const string BadAnswerWords = "The update server gave an answer DeepCarve could not use. Nothing was downloaded.";
        /// <summary>403 not_available (owner, 2026-12-12): no download; nothing is removed and the lock does not change.</summary>
        internal const string NotAvailableWords = "No update is available for this install.";
        /// <summary>403 not_activated still after the one activation and the one second ask (TrialUpdates.AskAsync).</summary>
        internal const string NotActivatedWords = "This trial key is not active on this computer yet, so no update was looked for. Start CorelDRAW again with an internet connection.";
        /// <summary>400 bad_request: the check was not right (a bug on our side).</summary>
        internal const string BadRequestWords = "DeepCarve could not ask for updates, so no update was looked for. If this stays, call DeepCarve at 330 222 8060.";
        /// <summary>A 429 (or the wait it set, still running): when the next check may ask, in this PC's time.</summary>
        internal static string HeldWords(int? retryAfter, DateTime now)
        {
            var when = now.AddSeconds(Math.Max(0, retryAfter ?? 0));
            return "The update server asked DeepCarve to wait, so no update was looked for. It will look again after "
                   + when.ToString("MMM d, h:mm tt", System.Globalization.CultureInfo.InvariantCulture) + ".";
        }

        /// <summary>What download.deepcarve.design said last (for the log and the self-test).</summary>
        public TrialUpdateKind? Last { get; private set; }

        public async Task<FoundRelease> FindNewestAsync(string channel, CancellationToken cancel)
        {
            var a = await _ask(cancel).ConfigureAwait(false);
            Last = a?.Kind;
            switch (a?.Kind)
            {
                case TrialUpdateKind.Newer:
                    _link = new LinkReleaseSource(_linkHttp ?? LinkReleaseSource.MakeHttp(), a.Url, a.Sha256, a.Size, a.Version, DeepCarve.Licensing.TrialUpdates.IsDownloadHost);
                    return await _link.FindNewestAsync(channel, cancel).ConfigureAwait(false);
                case TrialUpdateKind.UpToDate:
                    return null;
                case TrialUpdateKind.NoAnswer:
                case TrialUpdateKind.ServerError:
                    throw new HttpRequestException("download.deepcarve.design: " + a.Kind);
                case TrialUpdateKind.SlowDown:
                case TrialUpdateKind.Waiting:
                    throw new UpdateCheckException("download.deepcarve.design asked to wait " + (a.RetryAfter ?? 0) + " s", HeldWords(a.RetryAfter, DateTime.Now));
                default:
                    // the kind only: never the key, the PC id or the link
                    throw new UpdateCheckException("download.deepcarve.design: " + (a == null ? "no answer" : a.Kind + (a.Status > 0 ? " (HTTP " + a.Status + ")" : "")), Words(a));
            }
        }

        /// <summary>Settings' words for a refused check (403, 404, an answer it can't use, no key).</summary>
        internal static string Words(TrialUpdateAnswer a)
        {
            switch (a?.Kind)
            {
                case TrialUpdateKind.Ended: return a.Error == "revoked" ? RevokedWords : EndedWords;
                case TrialUpdateKind.TooManyComputers: return TooManyComputersWords;
                case TrialUpdateKind.UnknownKey: return UnknownKeyWords;
                case TrialUpdateKind.NoKey: return NoKeyWords;
                case TrialUpdateKind.NotAvailable: return NotAvailableWords;
                case TrialUpdateKind.NotActivated: return NotActivatedWords;
                case TrialUpdateKind.BadRequest: return BadRequestWords;
                default: return BadAnswerWords;
            }
        }

        public Task DownloadAsync(FoundRelease release, string assetName, Stream target, IProgress<long> progress, CancellationToken cancel)
        {
            if (_link == null) throw new UpdateCheckException("nothing to download");
            return _link.DownloadAsync(release, assetName, target, progress, cancel);
        }
    }
#endif
}
