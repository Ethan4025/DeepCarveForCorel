using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace DeepCarve.Corel.Updates
{
    /// <summary>
    /// Where DeepCarve's updates come from (owner, 2026-12-09): now the private GitHub releases repo
    /// (<see cref="GitHubReleaseSource"/>), later deepcarve.online (<see cref="DeepCarveSource"/>). A source finds the
    /// newest release for a channel and downloads one of its files; checking the file is the caller's job.
    /// </summary>
    internal interface IUpdateSource
    {
        /// <summary>A short name for the log ("github", "deepcarve").</summary>
        string Name { get; }

        /// <summary>The newest release for <paramref name="channel"/> ("beta": test releases and full releases; "stable":
        /// full releases only) that has both DeepCarveSetup.exe and a matching release.json; null when there is none.
        /// Throws <see cref="UpdateCheckException"/> (or a network exception) when the source can't be read.</summary>
        Task<FoundRelease> FindNewestAsync(string channel, CancellationToken cancel);

        /// <summary>Writes one file of <paramref name="release"/> into <paramref name="target"/>, telling the bytes so far.</summary>
        Task DownloadAsync(FoundRelease release, string assetName, Stream target, IProgress<long> progress, CancellationToken cancel);
    }

    /// <summary>A release a source found.</summary>
    internal sealed class FoundRelease
    {
        public string Tag { get; set; }
        public string Version { get; set; }
        public bool Prerelease { get; set; }
        /// <summary>Its release.json.</summary>
        public ReleaseInfo Info { get; set; }
        /// <summary>The source's id of DeepCarveSetup.exe (GitHub's asset id).</summary>
        public long AssetId { get; set; }
        public long AssetSize { get; set; }
    }

    /// <summary>The update source answered, but not usefully. Its message is for the log only (never the key).
    /// <see cref="Words"/>, when set, is the plain-English line Settings shows instead of "Could not reach the update
    /// server." (the source was reached and said no: the copy's key is no longer valid, or the server asked to wait).</summary>
    internal sealed class UpdateCheckException : Exception
    {
        public UpdateCheckException(string message) : base(message) { }
        public UpdateCheckException(string message, string words) : base(message) { Words = words; }

        /// <summary>What Settings says about this failure; null: <c>UpdateService.NoServerWords</c>.</summary>
        public string Words { get; }
    }
}
