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

    /// <summary>The steps the small setup shows, in order. The registration setup (owner, 2026-12-11) has
    /// <see cref="Register"/> in place of <see cref="SignIn"/> and <see cref="Checking"/>.</summary>
    internal enum SetupStep { SignIn, Checking, Finding, Downloading, Verifying, Ready, Register }

    /// <summary>The screens of the registration setup (src\DeepCarveSetup\RegisterForm.cs).</summary>
    internal enum RegisterScreen { Intro, CorelFolder, Form, PhoneCheck, Download, Install, Done, Problem, Help, NotAvailable }

    /// <summary>
    /// The order of the registration setup's screens (owner, 2026-12-11: "Remove the also add, and the heads up about the
    /// form, and move the form to be the second thing that opens this animation is first"): the owner's intro animation,
    /// then the registration form (setup's own, 2026-12-12), then Download, Install, Done. "Where is CorelDRAW?" comes between the animation and the form
    /// only when CorelDRAW 2026 was not found in its usual place. The two ticks of "Also add" are gone: the DeepCarve
    /// workspace and the DeepCarve Files shortcuts are always added (as the ticks were by default). Pure, so the add-on's
    /// self-test checks it (SetupFlowSelfTest); the download itself still waits for the registration (SetupFlow.Register).
    /// </summary>
    internal static class RegisterSteps
    {
        /// <summary>The step bar's steps; the animation has no step bar (it fills the window).</summary>
        public static readonly string[] Bar = { "Register", "Download", "Install", "Done" };
        public const RegisterScreen First = RegisterScreen.Intro;
        /// <summary>What the registration setup installs besides the add-on: always the workspace and the shortcuts.</summary>
        public const bool AddWorkspace = true, AddShortcuts = true;

        /// <summary>After Get started (or "Where is CorelDRAW?"): the form when CorelDRAW 2026 is known, else the question.</summary>
        public static RegisterScreen Next(RegisterScreen now, bool corelFound)
        {
            switch (now)
            {
                case RegisterScreen.Intro:
                case RegisterScreen.CorelFolder: return corelFound ? RegisterScreen.Form : RegisterScreen.CorelFolder;
                case RegisterScreen.Form: return RegisterScreen.PhoneCheck;
                case RegisterScreen.PhoneCheck: return RegisterScreen.Download;
                case RegisterScreen.Download: return RegisterScreen.Install;
                default: return RegisterScreen.Done;
            }
        }

        /// <summary>The step lit in the bar for a screen (-1: no bar, the animation).</summary>
        public static int BarStep(RegisterScreen s)
        {
            switch (s)
            {
                case RegisterScreen.Intro: return -1;
                case RegisterScreen.CorelFolder:
                case RegisterScreen.Form:
                case RegisterScreen.PhoneCheck:
                case RegisterScreen.NotAvailable:
                case RegisterScreen.Help: return 0;
                case RegisterScreen.Download: return 1;
                case RegisterScreen.Install: return 2;
                default: return Bar.Length;
            }
        }
    }

    /// <summary>
    /// A start made once and then shared (the registration setup's browser, RegisterForm.BrowserAsync), unless it failed or
    /// was cancelled: then the next <see cref="Get"/> starts it again, so Try again on the form really tries again instead
    /// of handing back the first failure for good (review, 2026-12-11). Pure, so the add-on's self-test checks it.
    /// </summary>
    internal sealed class StartOnce<T>
    {
        private readonly Func<Task<T>> _start;
        private Task<T> _task;

        public StartOnce(Func<Task<T>> start) { _start = start; }

        /// <summary>The start under way or done; a new one when there is none yet or the last one failed.</summary>
        public Task<T> Get()
        {
            if (_task == null || _task.IsFaulted || _task.IsCanceled) _task = _start();
            return _task;
        }
    }

    /// <summary>How the registration ended (the registration setup, owner 2026-12-11): the form, then the phone check that
    /// gets the key from the website (src\DeepCarveSetup\RegisterForm.cs). Never holds a name, an email or anything else
    /// typed: those stay in the window and go only to the website that gives the key.</summary>
    internal sealed class Registration
    {
        /// <summary>The registration could not be finished for a reason the person can't fix here (the website could not
        /// give this PC its key): the window shows the help screen with DeepCarve's phone and email, and nothing downloads.</summary>
        public bool NeedsHelp { get; set; }
        /// <summary>The registration is not available to this person (owner, 2026-12-12): the "not available" screen with
        /// its own words and Close only: no Try again, nothing downloaded.</summary>
        public bool NotAvailable { get; set; }
        /// <summary>A download the registration's answer handed over (a link with its check code, LinkReleaseSource); null:
        /// the newest release from <see cref="SetupFlow.Source"/>, as before.</summary>
        public IUpdateSource Download { get; set; }
        /// <summary>The registration form was sent and the phone check gave the key.</summary>
        public bool Done { get; set; }
        /// <summary>Plain words for the window when it is not done (the window was closed, the key could not be had).</summary>
        public string Message { get; set; }
        /// <summary>A file the download must carry ("DeepCarve/x.dll", a path inside payload.zip), whichever way it came
        /// (the link or the releases repo); null: none. Without it the download is deleted, nothing is installed, and
        /// <see cref="WrongBuildWords"/> show with the help screen (review, 2026-12-11: a link the registration's answer
        /// hands over is outside what the website signs, so its files are what decides).</summary>
        public string RequiredFile { get; set; }
        /// <summary>The words when <see cref="RequiredFile"/> is missing (null: <see cref="SetupFlow.WrongBuildWords"/>).</summary>
        public string WrongBuildWords { get; set; }
        /// <summary>When set, a download that can't be found, finished or checked (the size or SHA-256 not matching) needs
        /// DeepCarve's help: the help screen, with this line after the usual words (the registration setup, whose only
        /// download is the website's link: there is nothing else to try, 2026-12-11). Null: Try again, as before.</summary>
        public string HelpLine { get; set; }
    }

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
        public const string WrongBuildWords = "The download is not the DeepCarve this setup installs, so it was deleted and nothing was installed.";
        public const string NotRegisteredWords = "DeepCarve is downloaded only after the registration form is sent, so nothing was downloaded. Press Try again to fill in the form.";

        /// <summary>The web app the sign-in is checked with (production; the same as the add-on's).</summary>
        public string Web { get; set; } = SessionCheck.ProductionWeb;
        public TimeSpan CheckLimit { get; set; } = TimeSpan.FromSeconds(15);
        /// <summary>Shows the sign-in and gives the web app's cookies ("name=value; ..."); null or "" when the person
        /// closed the window without signing in.</summary>
        public Func<CancellationToken, Task<string>> SignIn { get; set; }
        /// <summary>
        /// The registration setup (owner, 2026-12-11: "collects emails and does not require a log in"): shows setup's own
        /// registration form and ends when the registration is done. When this is set it takes the place of the
        /// sign-in and its check; the download source is still not touched before it says <see cref="Registration.Done"/>.
        /// </summary>
        public Func<CancellationToken, Task<Registration>> Register { get; set; }
        /// <summary>The client the sign-in check is sent with (no cookie store of its own).</summary>
        public HttpClient Http { get; set; }
        /// <summary>Makes the download source; called only after the sign-in is confirmed. Null from it: this setup has no key.</summary>
        public Func<IUpdateSource> Source { get; set; }
        /// <summary>
        /// A download source that needs the confirmed sign-in's access token (the add-on's restore, 2026-12-12: the site
        /// gives the download link to a signed-in subscriber). When set it takes the place of <see cref="Source"/>. The token
        /// is handed over once, right after the check, and is never kept, written or put in a message here. Null from it:
        /// no source (<see cref="NoKeyWords"/>).
        /// </summary>
        public Func<string, IUpdateSource> SignedInSource { get; set; }
        /// <summary>A file the download must NOT carry (the restore: the license file, so only the full DeepCarve is put in
        /// place). Carried: the file is deleted and <see cref="RefusedFileWords"/> show.</summary>
        public string RefusedFile { get; set; }
        public string RefusedFileWords { get; set; }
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
            /// <summary>The registration needs DeepCarve's help (Registration.NeedsHelp): the help screen, not Try again.</summary>
            public bool NeedsHelp { get; set; }
            /// <summary>The registration is not available (Registration.NotAvailable): the "not available" screen, Close only.</summary>
            public bool NotAvailable { get; set; }
            public string Version { get; set; }
            public string Notes { get; set; }
            /// <summary>The checked download, and its check code (for the part that copies with administrator rights).</summary>
            public string File { get; set; }
            public string Sha256 { get; set; }
            public SetupPayload Payload { get; set; }
        }

        public async Task<Outcome> RunAsync(CancellationToken cancel)
        {
            if (Register != null)
            {
                // 1-2. the registration setup: the form and the phone check, until the key is had (nothing else opens the way)
                Say(SetupStep.Register, "Register your copy of DeepCarve");
                Registration reg;
                try { reg = await Register(cancel).ConfigureAwait(false); }
                // the registration could not be shown at all: its own plain words
                catch (InvalidOperationException ex) { return Stop(SetupStep.Register, ex.Message); }
                if (reg == null || !reg.Done)
                {
                    var stop = Stop(SetupStep.Register, string.IsNullOrWhiteSpace(reg?.Message) ? NotRegisteredWords : reg.Message);
                    stop.NotAvailable = reg?.NotAvailable == true;
                    stop.NeedsHelp = !stop.NotAvailable && reg?.NeedsHelp == true;
                    return stop;
                }
                var got = await DownloadAsync(cancel, reg.Download, reg).ConfigureAwait(false);
                if (!got.Ok && !string.IsNullOrWhiteSpace(reg.HelpLine) && !got.NeedsHelp)
                {
                    got.Message = (got.Message ?? "").TrimEnd() + " " + reg.HelpLine.Trim();
                    got.NeedsHelp = true;
                }
                return got;
            }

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
            string token = null;
            try
            {
                var answer = await SessionCheck.AskAsync(Http, Web, cookie, CheckLimit, cancel).ConfigureAwait(false);
                state = SessionCheck.Judge(answer, NowUtc());
                if (state == SessionCheck.State.SignedIn && SignedInSource != null) SessionCheck.Read(answer.Body, out _, out token, out _);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException)
            {
                return Stop(SetupStep.Checking, NoInternetWords);
            }
            finally { cookie = null; }
            if (state == SessionCheck.State.NoAnswer) return Stop(SetupStep.Checking, NoAnswerWords);
            if (state != SessionCheck.State.SignedIn) return Stop(SetupStep.Checking, RefusedWords);
            if (SignedInSource == null) return await DownloadAsync(cancel).ConfigureAwait(false);
            // the token goes only to the source it is meant for, once; it is dropped here right after
            IUpdateSource signedIn;
            try { signedIn = SignedInSource(token); }
            finally { token = null; }
            if (signedIn == null) return Stop(SetupStep.Finding, NoKeyWords);
            return await DownloadAsync(cancel, signedIn).ConfigureAwait(false);
        }

        /// <summary>Steps 3 to 6, once the sign-in (or the registration) is confirmed.</summary>
        private async Task<Outcome> DownloadAsync(CancellationToken cancel, IUpdateSource handed = null, Registration reg = null)
        {
            // 3. only now the download source
            Say(SetupStep.Finding, "Looking for the newest DeepCarve");
            IUpdateSource source = handed ?? Source?.Invoke();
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
            // 7. a registration's own requirement (Registration.RequiredFile): the download must carry that file
            if (!string.IsNullOrEmpty(reg?.RequiredFile) && !HasFile(payload, reg.RequiredFile))
            {
                try { File.Delete(file); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { /* setup's temp folder is cleaned later */ }
                var wrong = Stop(SetupStep.Verifying, string.IsNullOrWhiteSpace(reg.WrongBuildWords) ? WrongBuildWords : reg.WrongBuildWords, version);
                wrong.NeedsHelp = true;
                return wrong;
            }
            // 8. a file the download must not carry (RefusedFile: the restore takes only the full DeepCarve)
            if (!string.IsNullOrEmpty(RefusedFile) && HasFile(payload, RefusedFile))
            {
                try { File.Delete(file); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { /* the folder is cleaned at the next try */ }
                return Stop(SetupStep.Verifying, string.IsNullOrWhiteSpace(RefusedFileWords) ? WrongBuildWords : RefusedFileWords, version);
            }
            Say(SetupStep.Ready, "DeepCarve " + version + " is downloaded and checked");
            return new Outcome
            {
                Ok = true, Step = SetupStep.Ready, Version = version, Notes = found.Info.Notes ?? "",
                File = file, Sha256 = found.Info.Sha256, Payload = payload
            };
        }

        private static bool HasFile(SetupPayload payload, string entry)
        {
            try { return payload != null && payload.Has(entry); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException) { return false; }
        }

        private void Say(SetupStep step, string line)
        {
            try { Tell?.Invoke(step, line); } catch { /* only a note for the window */ }
        }

        private static Outcome Stop(SetupStep step, string message, string version = null)
            => new Outcome { Ok = false, Step = step, Message = message, Version = version };
    }
}
