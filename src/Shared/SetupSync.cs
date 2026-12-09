using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// The shop setup check at sign-in (docs\DeepCarve_Subscription_And_Setup.md).
//
// At sign-in, when the signed answer (Subscription.Accept) allows the tools and its setup.sha256 differs from the fingerprint of the shop
// setup last applied on this PC (setup-applied.json next to license.json), the file at setup.url is downloaded (https
// and DeepCarve's API host only), its SHA-256 must equal the signed sha256 (that is what makes the download trusted), it
// is read with ShopSetupFile.Parse and applied through ShopSetupFile (which backs up first). Then the new fingerprint is
// kept and the user is told "Shop setup updated (version N, <date>)." Any failure says so plainly; the settings stay.
// Never on every start: only at sign-in or when a fresh signed answer arrives (a setup that failed is tried again then).
// Nothing here runs while Subscription.IsOn is false.
//
// The download, the apply and the folder are given in, so the self-tests run on %TEMP% copies with no network.

namespace DeepCarve.Shared
{
    public static class SetupSync
    {
        public const string AppliedFileName = "setup-applied.json";

        /// <summary>What the setup check did.</summary>
        public sealed class Outcome
        {
            /// <summary>True when a new shop setup was applied.</summary>
            public bool Applied;
            /// <summary>True when an update was needed but could not be made (the settings were not changed).</summary>
            public bool Failed;
            /// <summary>The note for the user (null when there was nothing to do).</summary>
            public string Message;
        }

        /// <summary>The fingerprint (SHA-256, lowercase hex) of the shop setup last applied on this PC, or null.</summary>
        public static string AppliedSha(string folder)
        {
            try
            {
                var path = Path.Combine(folder, AppliedFileName);
                if (!File.Exists(path) || new FileInfo(path).Length > 16 * 1024) return null;
                var o = LicenseStore.ReadJson(File.ReadAllText(path, Encoding.UTF8)) as JObject;
                var sha = ((o?["sha256"] as JValue)?.Value as string ?? "").Trim().ToLowerInvariant();
                return sha.Length == 64 ? sha : null;
            }
            catch (JsonException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>True when the signed answer names a shop setup other than the one last applied here.</summary>
        public static bool Needed(License lic, string folder)
            => lic?.Setup != null && !string.Equals(lic.Setup.Sha256, AppliedSha(folder), StringComparison.Ordinal);

        /// <summary>Only https, only the given host (DeepCarve's API host), no user name or password in the address.</summary>
        public static bool UrlAllowed(string url, string apiHost, out string why)
        {
            why = null;
            if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps ||
                string.IsNullOrEmpty(apiHost) || !string.Equals(u.Host, apiHost, StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrEmpty(u.UserInfo) || !u.IsDefaultPort)
            {
                why = "The shop setup address DeepCarve sent is not on DeepCarve's own secure address, so it was not used.";
                return false;
            }
            return true;
        }

        /// <summary>SHA-256 of the bytes as 64 lowercase hex letters.</summary>
        public static string Sha256Hex(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                var h = sha.ComputeHash(data ?? new byte[0]);
                var sb = new StringBuilder(h.Length * 2);
                foreach (var b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>
        /// The setup check: when <see cref="Needed"/>, downloads, checks the SHA-256, reads and applies the shop setup,
        /// then keeps the new fingerprint. <paramref name="download"/> gets the checked address and returns the bytes
        /// (it may throw); <paramref name="apply"/> applies through ShopSetupFile (backup first) and may throw with plain
        /// words. Never throws.
        /// CorelDRAW and DeepCarve Files each have their own sign-in and both may get here at once for the same
        /// tools.json, shop folder and backups: one machine-wide lock lets only one of them download and apply, and the
        /// other then finds the setup already applied (<see cref="Needed"/> is checked again inside the lock).
        /// </summary>
        public static async Task<Outcome> RunAsync(License lic, string folder, string apiHost, Func<string, Task<byte[]>> download,
                                                   Func<ShopSetup, ShopSetupFile.Applied> apply, Func<DateTime> utcNow = null)
        {
            if (!Needed(lic, folder)) return new Outcome();
            // a Mutex belongs to the thread that took it, so the whole step runs on one thread of its own (the download
            // and the apply are waited for there; neither needs that thread back)
            return await Task.Factory.StartNew(() =>
            {
                using (var gate = new Mutex(false, MutexName))
                {
                    bool got;
                    try { got = gate.WaitOne(TimeSpan.FromMinutes(3)); }
                    catch (AbandonedMutexException) { got = true; }   // the other program stopped while holding it
                    if (!got)
                        return Fail(new Outcome(), "The shop setup could not be updated because another DeepCarve program is still updating it. Your current settings were kept.");
                    try { return RunLockedAsync(lic, folder, apiHost, download, apply, utcNow).GetAwaiter().GetResult(); }
                    finally { gate.ReleaseMutex(); }
                }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(false);
        }

        /// <summary>The machine-wide lock around the setup step (this Windows sign-in only).</summary>
        internal const string MutexName = @"Local\DeepCarveShopSetupSync";

        private static async Task<Outcome> RunLockedAsync(License lic, string folder, string apiHost, Func<string, Task<byte[]>> download,
                                                          Func<ShopSetup, ShopSetupFile.Applied> apply, Func<DateTime> utcNow)
        {
            const string Kept = " Your current settings were kept.";
            var o = new Outcome();
            if (!Needed(lic, folder)) return o;                 // the other program applied it meanwhile
            var setup = lic.Setup;
            if (!UrlAllowed(setup.Url, apiHost, out var why)) return Fail(o, why + Kept);

            byte[] bytes;
            try { bytes = await download(setup.Url).ConfigureAwait(false); }
            catch (Exception ex) { return Fail(o, "The shop setup could not be downloaded from DeepCarve" + Reason(ex) + "." + Kept); }
            if (bytes == null || bytes.Length == 0) return Fail(o, "DeepCarve sent an empty shop setup." + Kept);
            if (bytes.Length > ShopSetupFile.MaxBytes) return Fail(o, "The shop setup from DeepCarve is bigger than 5 MB, so it was not used." + Kept);
            if (!string.Equals(Sha256Hex(bytes), setup.Sha256, StringComparison.Ordinal))
                return Fail(o, "The shop setup from DeepCarve did not pass its check, so it was not used." + Kept);

            var text = new UTF8Encoding(false).GetString(bytes);
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            var s = ShopSetupFile.Parse(text, out var err);
            if (s == null) return Fail(o, "The shop setup from DeepCarve could not be read: " + err + Kept);

            try { apply(s); }
            catch (Exception ex)
            { return Fail(o, "The shop setup from DeepCarve could not be applied: " + (ex.Message ?? "").Trim() + Kept); }

            var now = (utcNow ?? (() => DateTime.UtcNow))();
            try { RememberApplied(folder, setup, now); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { /* applied; it is checked again next sign-in */ }

            var when = s.Saved != default(DateTime) ? s.Saved : now;
            var version = string.IsNullOrEmpty(setup.Version) ? "" : "version " + setup.Version + ", ";
            o.Applied = true;
            o.Message = "Shop setup updated (" + version + ShopSetupFile.DateWords(DateTime.SpecifyKind(when, DateTimeKind.Utc).ToLocalTime()) + ").";
            return o;
        }

        private static Outcome Fail(Outcome o, string message) { o.Failed = true; o.Message = message; return o; }

        private static string Reason(Exception ex)
        {
            if (ex is TaskCanceledException || ex is OperationCanceledException) return " (it took too long)";
            if (ex is HttpRequestException) return " (check the internet connection)";
            if (ex is IOException && !string.IsNullOrWhiteSpace(ex.Message)) return " (" + ex.Message.TrimEnd('.') + ")";
            return "";
        }

        private static void RememberApplied(string folder, LicenseSetup setup, DateTime utc)
        {
            Directory.CreateDirectory(folder);
            var o = new JObject { ["sha256"] = setup.Sha256, ["version"] = setup.Version, ["appliedUtc"] = LicenseStore.Stamp(utc) };
            LicenseStore.ReplaceFile(Path.Combine(folder, AppliedFileName), o.ToString(Formatting.Indented));
        }

        /// <summary>
        /// Downloads a shop setup with a plain GET (no cookie; the bearer token only when given, and only after the
        /// address passed <see cref="UrlAllowed"/>), refusing a redirect and anything over 5 MB. Throws IOException with
        /// plain words, HttpRequestException or TaskCanceledException.
        /// </summary>
        public static async Task<byte[]> DownloadAsync(HttpClient http, string url, string apiHost, string bearer, CancellationToken ct)
        {
            if (!UrlAllowed(url, apiHost, out var why)) throw new IOException(why);
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                if (!string.IsNullOrEmpty(bearer)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
                using (var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode) throw new IOException("DeepCarve answered " + (int)res.StatusCode);
                    var len = res.Content.Headers.ContentLength;
                    if (len.HasValue && len.Value > ShopSetupFile.MaxBytes) throw new IOException("the file is bigger than 5 MB");
                    using (var stream = await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var mem = new MemoryStream())
                    {
                        var buf = new byte[81920];
                        int n;
                        while ((n = await stream.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                        {
                            mem.Write(buf, 0, n);
                            if (mem.Length > ShopSetupFile.MaxBytes) throw new IOException("the file is bigger than 5 MB");
                        }
                        return mem.ToArray();
                    }
                }
            }
        }

        // ---- the whole sign-in step (the session calls this; the self-tests too) ----------------------------------

        /// <summary>What the sign-in step needs. Everything that touches the network or the settings is given in.</summary>
        public sealed class SignIn
        {
            /// <summary>Whether the lock is on (Subscription.IsOn in the program; the self-tests set it).</summary>
            public bool On;
            public string UserId, OrgId;
            /// <summary>The signed answer when the session answer carried it ("addonLicense"), else null.</summary>
            public string FromSession;
            /// <summary>True right after someone signed in (not on a routine re-check).</summary>
            public bool NewSignIn;
            /// <summary>Asks DeepCarve for the signed answer (GET ApiBase + /addon/license). Called only when needed.</summary>
            public Func<Task<string>> FetchLicense;
            /// <summary>True when a fresh signed answer should be asked for even without a new sign-in.</summary>
            public Func<bool> NeedsRefresh;
            public Func<string, Task<byte[]>> Download;
            public Func<ShopSetup, ShopSetupFile.Applied> Apply;
            public string ApiHost;
            /// <summary>Where setup-applied.json is kept (Subscription.Folder).</summary>
            public string Folder;
            /// <summary>Accepts a signed answer (Subscription.Accept in the program; a %TEMP% store in the self-tests).</summary>
            public Func<string, string, string, LicenseResult> Accept;
            public Func<DateTime> UtcNow;
        }

        /// <summary>The sign-in step: get the signed answer, accept it, and when it allows the tools run the setup check. Returns
        /// the notes for the user (none while off). Makes no call and changes nothing while <see cref="SignIn.On"/> is false.</summary>
        public static async Task<List<string>> AfterSignInAsync(SignIn c)
        {
            var notes = new List<string>();
            if (c == null || !c.On) return notes;
            string signed = c.FromSession;
            bool fetched = false;
            if (string.IsNullOrEmpty(signed))
            {
                bool ask = c.NewSignIn || (c.NeedsRefresh != null && c.NeedsRefresh());
                if (!ask || c.FetchLicense == null) return notes;
                try { signed = await c.FetchLicense().ConfigureAwait(false); }
                catch (Exception) { return notes; }        // no answer now: the kept one is used until its offline days run out
                if (string.IsNullOrEmpty(signed)) return notes;
                fetched = true;
            }
            var r = c.Accept(signed, c.UserId, c.OrgId);
            // notes and the setup check: only at sign-in or when a fresh answer was asked for, never on a routine re-check
            if (!c.NewSignIn && !fetched) return notes;
            if (!r.Ok) { if (!string.IsNullOrEmpty(r.Why)) notes.Add(r.Why); return notes; }
            // not only for a new answer: a setup that failed last time (no internet) is tried again at the next sign-in;
            // RunAsync returns at once when the setup named is the one already applied
            if (r.License == null || !r.Allowed) return notes;
            var o = await RunAsync(r.License, c.Folder, c.ApiHost, c.Download, c.Apply, c.UtcNow).ConfigureAwait(false);
            if (o.Message != null) notes.Add(o.Message);
            return notes;
        }
    }
}
