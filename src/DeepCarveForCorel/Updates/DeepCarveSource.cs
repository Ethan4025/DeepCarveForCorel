using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace DeepCarve.Corel.Updates
{
    /// <summary>
    /// Later: updates from deepcarve.online (owner, 2026-12-09: "when we are finished building it we can host on
    /// DeepCarve"). Not built yet: it never finds a release, so choosing it (UpdatesSource "deepcarve") checks nothing.
    /// It will most likely use the DeepCarve sign-in instead of the GitHub key.
    /// </summary>
    internal sealed class DeepCarveSource : IUpdateSource
    {
        public string Name => "deepcarve";

        public Task<FoundRelease> FindNewestAsync(string channel, CancellationToken cancel)
            => Task.FromResult<FoundRelease>(null);

        public Task DownloadAsync(FoundRelease release, string assetName, Stream target, IProgress<long> progress, CancellationToken cancel)
            => throw new UpdateCheckException("updates from DeepCarve are not built yet");
    }
}
