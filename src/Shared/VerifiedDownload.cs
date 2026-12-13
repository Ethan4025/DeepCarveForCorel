using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Updates;

namespace DeepCarve.Shared
{
    /// <summary>
    /// Downloads a release's DeepCarveSetup.exe and keeps it only when its size and SHA-256 are the ones release.json
    /// gives (owner, 2026-12-09). The file is written as "&lt;name&gt;.part" with the check code worked out as it comes; a
    /// good one is renamed to its own name, any other is deleted. Shared by the add-on's updater
    /// (Updates\UpdateService.cs) and setup's download after the sign-in (2026-12-10).
    /// </summary>
    internal static class VerifiedDownload
    {
        public sealed class Result
        {
            /// <summary>The size and check code matched; <see cref="File"/> is there.</summary>
            public bool Ok { get; set; }
            public string File { get; set; }
            public long Bytes { get; set; }
        }

        /// <summary>
        /// Downloads into <paramref name="file"/> (its folder is made). <paramref name="percent"/> gets 0 to 100 as it
        /// comes, <paramref name="checking"/> is called once the bytes are in and the compare starts. A source or disk
        /// error is thrown on; the ".part" file never stays.
        /// </summary>
        public static async Task<Result> RunAsync(IUpdateSource source, FoundRelease found, string file, Action<int> percent, CancellationToken cancel, Action checking = null)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (found == null || found.Info == null) throw new ArgumentNullException(nameof(found));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
            var part = file + ".part";
            try
            {
                // 1. download, with the SHA-256 worked out as it comes
                var size = found.Info.Size;
                int shown = -1;
                string sha;
                using (var stream = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var hash = SHA256.Create())
                {
                    using (var crypto = new CryptoStream(stream, hash, CryptoStreamMode.Write))
                    {
                        var progress = new SyncProgress(n =>
                        {
                            int pc = size > 0 ? (int)Math.Min(100, n * 100 / size) : 0;
                            if (pc == shown) return;
                            shown = pc;
                            percent?.Invoke(pc);
                        });
                        await source.DownloadAsync(found, found.Info.File ?? ReleaseInfo.SetupFile, crypto, progress, cancel).ConfigureAwait(false);
                        crypto.FlushFinalBlock();
                    }
                    sha = Hex(hash.Hash);
                }
                long bytes = new FileInfo(part).Length;

                // 2. size and check code against release.json
                try { checking?.Invoke(); } catch { /* only a note for the window */ }
                if (!Matches(bytes, sha, found.Info))
                {
                    TryDelete(part);
                    return new Result { Ok = false, Bytes = bytes };
                }

                // 3. the file under its own name
                TryDelete(file);
                File.Move(part, file);
                part = null;
                return new Result { Ok = true, File = file, Bytes = bytes };
            }
            finally { if (part != null) TryDelete(part); }
        }

        /// <summary>The downloaded file's size and SHA-256 are the ones release.json gives (pure, for the self-test).</summary>
        public static bool Matches(long size, string sha256, ReleaseInfo info)
            => info != null && size > 0 && size == info.Size && ReleaseInfo.IsSha256(sha256)
               && string.Equals(sha256, info.Sha256, StringComparison.OrdinalIgnoreCase);

        public static string Sha256Hex(byte[] data)
        {
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(data ?? new byte[0]));
        }

        /// <summary>The SHA-256 of what is left of <paramref name="stream"/>, as 64 small hexadecimal characters.</summary>
        public static string Sha256Hex(Stream stream)
        {
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(stream));
        }

        public static string Hex(byte[] b)
        {
            var sb = new StringBuilder(b.Length * 2);
            foreach (var x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }

        private static void TryDelete(string path)
        {
            try { if (path != null && File.Exists(path)) File.Delete(path); } catch { /* left for next time */ }
        }

        /// <summary>IProgress that reports on the thread doing the work (Progress&lt;T&gt; would post to a context).</summary>
        private sealed class SyncProgress : IProgress<long>
        {
            private readonly Action<long> _report;
            public SyncProgress(Action<long> report) { _report = report; }
            public void Report(long value) { try { _report(value); } catch { } }
        }
    }
}
