using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Shared;

namespace DeepCarve.Licensing
{
    /// <summary>
    /// "Sign in" from the prompt (owner, 2026-12-11: "at any time the user can also get a deepcarve sign in and we will
    /// install a non 30 day version that will replace these files, and check only the subscription"): the deepcarve.online
    /// sign-in window, then the very steps of the small setup (src\Shared\SetupFlow.cs: the sign-in check), and then
    /// deepcarve.design's restore call with the sign-in's access token (2026-12-12, in place of the releases repo and its
    /// built-in key, which the Trial edition no longer carries: FullRestoreSource in TrialUpdates.cs). The download is
    /// checked by size and SHA-256 and must be the Full edition (no trial gate inside). Only deepcarve.online's active
    /// subscribers can sign in, so a confirmed sign-in is enough to open the tools; download.deepcarve.design answering 401
    /// not_signed_in, or 503 account_unreachable (it could not ask deepcarve.online about the account), keeps DeepCarve
    /// locked and removes nothing. Its other answers (no_release, slow_down, bad_request, server_error) download nothing
    /// and say so in their own words; the confirmed sign-in still opens the tools, as before. The files are put in place by DeepCarveLicenseHelper.exe once CorelDRAW is
    /// closed (they are in use until then). The access token is never logged, written or shown.
    /// </summary>
    internal static class RestoreFlow
    {
        public const string Channel = "beta";

        /// <summary>Everything the restore uses from outside, so the self-test runs it against a made-up site and temp folders.</summary>
        internal sealed class Parts
        {
            public Func<CancellationToken, Task<string>> SignIn;
            public Action<string> Say;
            public string Web = SessionCheck.ProductionWeb;
            public string Site = TrialSite.Base;
            public HttpClient Http;
            public HttpClient LinkHttp;
            public string Folder;
            public string Addon;
            public string Key;
            public string MachineId;
            /// <summary>Starts putting the checked download in place (addon folder, file, SHA-256).</summary>
            public Action<string, string, string> Start;
            /// <summary>deepcarve.online confirmed the sign-in (the tools open).</summary>
            public Action SignedIn;
            public Action<string> Log;
            public Func<string, SetupPayload> OpenDownload;
        }

        /// <summary>Plain words for the window: what happened. <paramref name="say"/> gets each step.</summary>
        public static Task<string> RunAsync(Func<CancellationToken, Task<string>> signIn, Action<string> say, CancellationToken cancel)
        {
            string key = null, machineId = null;
            try { key = LicenseGate.Engine.Trial.KeptKey(); machineId = LicenseGate.Engine.MachineId; }
            catch (Exception) { /* the restore still asks; the website goes by the sign-in */ }
            var addon = LicenseGate.OwnFolder;
            return RunAsync(new Parts
            {
                SignIn = signIn,
                Say = say,
                Http = TrialClient.MakeHttp(),
                LinkHttp = LinkReleaseSource.MakeHttp(),
                Folder = Path.Combine(LicenseGate.Folder, "download"),
                Addon = addon,
                Key = key,
                MachineId = machineId,
                Start = (a, file, sha) => LicenseGate.Helper.Start(a, "--restore", "\"" + a + "\" \"" + file + "\" " + sha),
                SignedIn = LicenseGate.SignedInByRestore,
                Log = LicenseGate.Log,
            }, cancel);
        }

        internal static async Task<string> RunAsync(Parts p, CancellationToken cancel)
        {
            try
            {
                Directory.CreateDirectory(p.Folder);
                foreach (var f in Directory.GetFiles(p.Folder)) { try { File.Delete(f); } catch { } }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return "The download folder could not be used: " + ex.Message; }

            var site = new FullRestoreSource(p.Http, p.Site, p.Key, p.MachineId, p.LinkHttp);
            var flow = new SetupFlow
            {
                Web = p.Web,
                SignIn = p.SignIn,
                Http = p.Http,
                // always the Full edition: a confirmed sign-in moves a Trial install to Full (deepcarve.design's restore link)
                SignedInSource = token => site.WithToken(token),
                Channel = Channel,
                Folder = p.Folder,
                RefusedFile = TrialUpdates.GateFile,
                RefusedFileWords = LicenseWords.RestoreNotFull,
                Tell = (step, line) => { try { p.Say?.Invoke(line); } catch { } },
            };
            if (p.OpenDownload != null) flow.OpenDownload = p.OpenDownload;
            var r = await flow.RunAsync(cancel).ConfigureAwait(false);
            if (site.NotSignedIn)
            {
                // deepcarve.design did not take the sign-in: nothing downloaded, nothing opened
                Note(p, "license: restore refused by download.deepcarve.design (not signed in); DeepCarve stays locked");
                return LicenseWords.RestoreNotSignedIn;
            }
            if (site.AccountUnreachable)
            {
                // the site could not ask deepcarve.online about the account: stays locked, nothing downloaded or removed
                Note(p, "license: restore: download.deepcarve.design could not reach deepcarve.online (account_unreachable" +
                        (site.RetryAfter.HasValue ? ", retry after " + site.RetryAfter.Value + " s" : "") + "); DeepCarve stays locked");
                return LicenseWords.RestoreAccountUnreachable;
            }
            if (r.Step != SetupStep.SignIn && r.Step != SetupStep.Checking) { try { p.SignedIn?.Invoke(); } catch { } }   // deepcarve.online confirmed the sign-in
            if (!r.Ok)
            {
                Note(p, "license: restore stopped at " + r.Step + (site.Last.HasValue ? " (download.deepcarve.design: " + site.Last.Value + ")" : ""));
                switch (site.Last)
                {
                    case RestoreKind.NoRelease: return LicenseWords.RestoreNoRelease;
                    case RestoreKind.SlowDown: return LicenseWords.RestoreSlowDown;
                    case RestoreKind.BadRequest: return LicenseWords.RestoreBadRequest;
                }
                return r.Message;
            }
            try
            {
                p.Start(p.Addon, r.File, r.Sha256);
                Note(p, "license: DeepCarve " + r.Version + " downloaded; it is put in place once CorelDRAW is closed");
            }
            catch (Exception ex) { return "DeepCarve was downloaded but could not be put in place: " + ex.Message + " " + LicenseWords.Support; }
            return LicenseWords.RestoreReady;
        }

        private static void Note(Parts p, string line) { try { p.Log?.Invoke(line); } catch { } }
    }
}
