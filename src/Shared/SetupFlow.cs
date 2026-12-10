using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Updates;

namespace DeepCarve.Shared
{
    /// <summary>How DeepCarveSetup.exe was started.</summary>
    internal enum SetupModeKind
    {
        /// <summary>"--copy ...": the part that runs with administrator rights, started by the window.</summary>
        Copy,
        /// <summary>"/waitpid N /quiet": the add-on's update, no window.</summary>
        QuietUpdate,
        /// <summary>The setup window.</summary>
        Window
    }

    /// <summary>Which mode a command line asks for, and whether that mode asks for the DeepCarve sign-in (pure).</summary>
    internal static class SetupMode
    {
        public static SetupModeKind Of(string[] args)
        {
            args = args ?? new string[0];
            if ((args.Length == 3 || args.Length == 5) && args[0] == "--copy") return SetupModeKind.Copy;
            var update = UpdateArgs.Parse(args);
            return update.WaitPid > 0 && update.Quiet ? SetupModeKind.QuietUpdate : SetupModeKind.Window;
        }

        /// <summary>
        /// Only the window of a setup that carries no files of its own (the small setup from the website) asks for the
        /// sign-in: it has to download them. The add-on's update (started by an add-on that is signed in already or not at
        /// all: a sign-in window there would break updates), the copy step and the full setup (which must work on a PC
        /// without internet) never do.
        /// </summary>
        public static bool NeedsSignIn(SetupModeKind mode, bool hasOwnFiles) => mode == SetupModeKind.Window && !hasOwnFiles;
    }

    /// <summary>The steps the small setup shows, in order.</summary>
    internal enum SetupStep { SignIn, Checking, Finding, Downloading, Verifying, Ready }

    /// <summary>
    /// The small setup's way to the add-on files (owner, 2026-12-10: "the download starts after a valid login, not just
    /// if they have the setup file"): sign in to DeepCarve, DeepCarve confirms the sign-in, and only then the newest
    /// release is looked for, downloaded and checked. Until <see cref="SessionCheck.Judge"/> says signed in, nothing is
    /// asked of the download source: <see cref="Source"/> is not touched before that line of <see cref="RunAsync"/>.
    ///
    /// Every outside thing comes in as a value (the sign-in window, the HTTP client, the site, the source, the folder),
    /// so the self-test runs the whole flow against a made-up server and temp folders. The cookie text the sign-in hands
    /// over is used for the one check and dropped: it is not kept, written or put in a message, and neither is the token.
    /// </summary>
    internal sealed class SetupFlow
    {
        public const string CancelledWords = "You are not signed in to DeepCarve, so nothing was downloaded. Press Sign in to try again.";
        public const string RefusedWords = "DeepCarve did not accept the sign-in, so nothing was downloaded. Press Sign in to try again.";
        public const string NoAnswerWords = "DeepCarve did not answer the sign-in check, so nothing was downloaded. Wait a moment, then press Sign in to try again.";
        public const string NoInternetWords = "DeepCarve could not be reached, so nothing was downloaded. Check the internet connection, then try again.";
        public const string NoKeyWords = "This setup can't download DeepCarve (it was built without its download key). Ask DeepCarve for a new setup.";
        public const string NoServerWords = "The download server could not be reached. Nothing was downloaded. Check the internet connection, then try again.";
        public const string SourceRefusedWords = "The download could not be started: the download server refused, or gave an answer setup can't use. Nothing was downloaded. If this stays, ask DeepCarve for a new setup.";
        public const string NoReleaseWords = "No DeepCarve version to download was found, so nothing was downloaded. Press Try again in a while; if this stays, ask DeepCarve.";
        public const string MismatchWords = "The download did not match its check code, so it was deleted and nothing was installed. Try again.";
        public const string DownloadFailedWords = "The download did not finish. Nothing was installed. Check the internet connection, then try again.";

        /// <summary>The web app the sign-in is checked with (production; the same as the add-on's).</summary>
        public string Web { get; set; } = SessionCheck.ProductionWeb;
        public TimeSpan CheckLimit { get; set; } = TimeSpan.FromSeconds(15);
        /// <summary>Shows the sign-in and gives the web app's cookies ("name=value; ..."); null or "" when the person
        /// closed the window without signing in.</summary>
        public Func<CancellationToken, Task<string>> SignIn { get; set; }
        /// <summary>The client the sign-in check is sent with (no cookie store of its own).</summary>
        public HttpClient Http { get; set; }
        /// <summary>Makes the download source; called only after the sign-in is confirmed. Null from it: this setup has no key.</summary>
        public Func<IUpdateSource> Source { get; set; }
        public string Channel { get; set; } = "beta";
        /// <summary>Where the download is kept while setup runs.</summary>
        public string Folder { get; set; }
        /// <summary>Reads the add-on files out of the checked download.</summary>
        public Func<string, SetupPayload> OpenDownload { get; set; } = file => SetupPayload.FromSetupFile(file);
        /// <summary>Each step as it starts, with its plain line for the window.</summary>
        public Action<SetupStep, string> Tell { get; set; }
        /// <summary>The download so far, 0 to 100.</summary>
        public Action<int> Percent { get; set; }
        public Func<DateTime> NowUtc { get; set; } = () => DateTime.UtcNow;

        /// <summary>How the way to the files ended.</summary>
        public sealed class Outcome
        {
            /// <summary>Signed in, downloaded and checked: <see cref="Payload"/> can be installed.</summary>
            public bool Ok { get; set; }
            /// <summary>The step it stopped at (or <see cref="SetupStep.Ready"/>).</summary>
            public SetupStep Step { get; set; }
            /// <summary>Plain words for the window.</summary>
            public string Message { get; set; }
            public string Version { get; set; }
            public string Notes { get; set; }
            /// <summary>The checked download, and its check code (for the part that copies with administrator rights).</summary>
            public string File { get; set; }
            public string Sha256 { get; set; }
            public SetupPayload Payload { get; set; }
        }

        public async Task<Outcome> RunAsync(CancellationToken cancel)
        {
            // 1. the sign-in
            Say(SetupStep.SignIn, "Sign in to DeepCarve");
            string cookie;
            try { cookie = SignIn == null ? null : await SignIn(cancel).ConfigureAwait(false); }
            // the sign-in window could not be shown at all (no WebView2 runtime): its own plain words
            catch (InvalidOperationException ex) { return Stop(SetupStep.SignIn, ex.Message); }
            if (string.IsNullOrWhiteSpace(cookie)) return Stop(SetupStep.SignIn, CancelledWords);

            // 2. DeepCarve says whether it is good (the same question the add-on asks)
            Say(SetupStep.Checking, "Checking your sign-in");
            SessionCheck.State state;
            try
            {
                var answer = await SessionCheck.AskAsync(Http, Web, cookie, CheckLimit, cancel).ConfigureAwait(false);
                state = SessionCheck.Judge(answer, NowUtc());
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException)
            {
                return Stop(SetupStep.Checking, NoInternetWords);
            }
            finally { cookie = null; }
            if (state == SessionCheck.State.NoAnswer) return Stop(SetupStep.Checking, NoAnswerWords);
            if (state != SessionCheck.State.SignedIn) return Stop(SetupStep.Checking, RefusedWords);

            // 3. only now the download source
            Say(SetupStep.Finding, "Looking for the newest DeepCarve");
            IUpdateSource source = Source?.Invoke();
            if (source == null) return Stop(SetupStep.Finding, NoKeyWords);
            FoundRelease found;
            try { found = await source.FindNewestAsync(Channel, cancel).ConfigureAwait(false); }
            // the server answered, but not usefully (a key that ran out, a release that does not fit its release.json)
            catch (UpdateCheckException) { return Stop(SetupStep.Finding, SourceRefusedWords); }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is IOException)
            {
                return Stop(SetupStep.Finding, NoServerWords);
            }
            if (found == null || found.Info == null) return Stop(SetupStep.Finding, NoReleaseWords);

            // 4. download, 5. size and check code against release.json
            var version = found.Version;
            Say(SetupStep.Downloading, "Downloading DeepCarve " + version);
            var file = Path.Combine(Folder, "DeepCarveSetup-" + version + ".exe");
            VerifiedDownload.Result got;
            try
            {
                got = await VerifiedDownload.RunAsync(source, found, file, Percent, cancel,
                    () => Say(SetupStep.Verifying, "Checking the download")).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is UpdateCheckException || ex is HttpRequestException || ex is OperationCanceledException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return Stop(SetupStep.Downloading, DownloadFailedWords, version);
            }
            if (!got.Ok) return Stop(SetupStep.Verifying, MismatchWords, version);

            // 6. the add-on files inside it, against their own check code
            SetupPayload payload;
            try
            {
                payload = OpenDownload(file);
                payload.Check(false);
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
            {
                return Stop(SetupStep.Verifying, ex is InvalidOperationException ? ex.Message : SetupPayload.DamagedWords, version);
            }
            Say(SetupStep.Ready, "DeepCarve " + version + " is downloaded and checked");
            return new Outcome
            {
                Ok = true, Step = SetupStep.Ready, Version = version, Notes = found.Info.Notes ?? "",
                File = file, Sha256 = found.Info.Sha256, Payload = payload
            };
        }

        private void Say(SetupStep step, string line)
        {
            try { Tell?.Invoke(step, line); } catch { /* only a note for the window */ }
        }

        private static Outcome Stop(SetupStep step, string message, string version = null)
            => new Outcome { Ok = false, Step = step, Message = message, Version = version };
    }
}
