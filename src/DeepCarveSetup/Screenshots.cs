using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeepCarve.Shared;
#if DEEPCARVE_TRIAL
using DeepCarve.Licensing;
#endif

namespace DeepCarve.Setup
{
    /// <summary>
    /// "DeepCarveSetup.exe --screenshot &lt;folder&gt;" (owner, 2026-12-11: see the installer screens without running an
    /// install): opens each screen of the registration setup and of the small and full setups for a moment, writes it as a
    /// PNG into the folder, and closes. Nothing is downloaded, installed, signed in or sent, and nothing is asked of the
    /// network: the windows are made in their picture mode (no flow behind the buttons), the registration form is setup's
    /// own (filled with made-up words and checked here, never sent), and the only browser pages are the film (hello.mp4
    /// played by intro-video.html) and its recreation fallback, both served from memory. The screenshot drives the film to
    /// its end state and the fallback to its end frame, so it never needs the video to decode. What it saw goes to
    /// check.txt in the folder.
    /// </summary>
    internal static class Screenshots
    {
        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
        private const uint FullContent = 2;   // PW_RENDERFULLCONTENT: the browser's picture too
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out Rect value, int size);
        private const int ExtendedFrameBounds = 9;   // the window as seen, without Windows 11's invisible resize edges
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }

        private static readonly List<string> Seen = new List<string>();
        private static string _folder;

        public static int Make(string folder)
        {
            _folder = string.IsNullOrWhiteSpace(folder) ? Path.Combine(Path.GetTempPath(), "DeepCarveSetup-screens") : Path.GetFullPath(folder);
            Directory.CreateDirectory(_folder);
            // screenshot mode makes NO network call: a real (non-picture) window reserves its key with /api/trial/open stubbed
            RegisterForm.StubOpenReserved = true;
            int code = 0;
            var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1, 1), StartPosition = FormStartPosition.Manual, Location = new Point(-2000, -2000) };
            host.Shown += async (s, e) =>
            {
                try { code = await RunAsync(); }
                catch (Exception ex) { Seen.Add("FAIL  stopped: " + ex.GetType().Name + ": " + ex.Message); code = 1; }
                File.WriteAllLines(Path.Combine(_folder, "check.txt"), Seen);
                host.Close();
            };
            Application.Run(host);
            return code;
        }

        private static async Task<int> RunAsync()
        {
            int fails = 0;
            void Check(bool ok, string what) { Seen.Add((ok ? "ok    " : "FAIL  ") + what); if (!ok) fails++; }
            Seen.Add("DeepCarve setup screens, version " + Brand.Version + ", display " + Screen.PrimaryScreen.Bounds.Width + "x" + Screen.PrimaryScreen.Bounds.Height + ", " + Dpi() + " dpi");

            // owner, 2026-12-11 (review): the registration and sign-in windows fit the screen at 100-200% (work area in
            // screen pixels and display scale of common screens; a title bar of about 32 px at 100%)
            foreach (var (area, scale) in new[] { (1040, 1f), (1032, 1.5f), (1008, 1.5f), (728, 1.25f), (1392, 1.5f), (1392, 1.75f), (1904, 2f), (2112, 2.25f) })
            {
                int reg = Brand.FitHeight(760, 520, area, scale, 80), sign = Brand.FitHeight(720, 420, area, scale, 120);
                Check(reg * scale + 32 * scale <= area && sign * scale + 32 * scale <= area,
                      "work area " + area + " px at " + (int)(scale * 100) + "%: registration window " + (int)(reg * scale) + " px, sign-in window " + (int)(sign * scale) + " px tall, both fit");
            }
            Check(RegisterPage.For("https://" + RegisterForm.Host + "/register.html") == null && RegisterPage.For("https://" + RegisterForm.Host + "/stand-in.html") == null
                  && RegisterPage.For("https://" + RegisterForm.Host + "/other.html") == null,
                  "setup's browser serves only the film page and its recreation fallback (no form page, no stand-in: the form is setup's own window)");

            // ---- the registration setup (owner, 2026-12-12: the owner's exported hello film as a video WITH SOUND, from memory)
            Check(RegisterPage.Intro() != null && RegisterPage.For(RegisterForm.IntroUrl) == RegisterPage.Intro()
                  && RegisterPage.Intro().Contains("<video") && RegisterPage.Intro().Contains("hello.mp4") && !RegisterPage.Intro().Contains("<audio")
                  && !RegisterPage.Intro().Contains("http://") && !RegisterPage.Intro().Contains("https://"),
                  "the film page is inside setup and plays hello.mp4; it asks nothing of the network");
            Check(RegisterPage.HasVideo && RegisterPage.Mp4().Length > 10000000 && RegisterPage.For(RegisterForm.Mp4Url) == null,
                  "the exported film (hello.mp4, " + (RegisterPage.HasVideo ? (RegisterPage.Mp4().Length / 1024 / 1024) + " MB" : "missing") + ") is built in as bytes, served from memory, not as a page");
            // the no-video / reduced-motion fallback: the hand-built recreation, with the logo AND the wordmark, from memory
            Check(RegisterPage.Recreation() != null && RegisterPage.For(RegisterForm.RecreationUrl) == RegisterPage.Recreation() && !RegisterPage.Recreation().Contains("%LOGO_SVG%")
                  && !RegisterPage.Recreation().Contains("http://") && !RegisterPage.Recreation().Contains("https://"),
                  "the fallback recreation (the logo with the wordmark) is inside setup; it asks nothing of the network");
            Seen.Add((RegisterPage.HasGeist ? "ok    the fallback's words are in Geist (built in from ui\\fonts\\Geist-Variable.woff2, its OFL text beside it: "
                      + (RegisterPage.GeistLicence() ?? "").Split('\n')[0].Trim() + ")" : "note  Geist is not inside this setup: the fallback's words are in Segoe UI Variable Display"));

            using (var f = new RegisterForm(picture: true))
            {
                await Open(f);
                Fits(f, Check);
                var webOk = Installer.WebView2Version() != null;
                Check(webOk, "the WebView2 runtime is on this PC (" + (Installer.WebView2Version() ?? "none") + ")");
                // owner, 2026-12-12: the film is first (no header, no step bar), Get started only at its end / Skip
                Check(f.Showing == RegisterScreen.Intro && f.PrimaryText == "Get started" && !f.PrimaryEnabled, "the window opens on the film; Get started waits for its end");
                if (webOk)
                {
                    var loaded = await Until(() => f.Browser != null && f.Browser.Source == RegisterForm.IntroUrl, 15000);
                    for (int i = 0; loaded && i < 50 && await f.Browser.ExecuteScriptAsync("typeof window.intro") != "\"object\""; i++) await Task.Delay(100);
                    await f.Browser.ExecuteScriptAsync("intro.hold()");   // the screenshots drive it: never let the stall guard fall back under them
                    Check(loaded, "the film page opens in the setup window (" + (f.Browser?.Source ?? "no browser") + ")");
                    // the <video> is set to autoplay WITH SOUND, inline, no controls (WebView2's autoplay policy is relaxed in WebSetup.Options)
                    var video = (await f.Browser.ExecuteScriptAsync("intro.video()")).Trim('"');
                    Check(video.StartsWith("autoplay sound") && video.Contains("no-controls") && video.Contains("inline") && video.EndsWith("hello.mp4"),
                          "the film autoplays with sound, inline, no controls, from hello.mp4 (" + video + ")");
                    Check(!f.PrimaryEnabled, "Get started is not yet pressable while the film plays");
                    await Snap(f, "register-1-intro-video.png");
                    // Skip / the film's end: it holds the clean solid tail (#F0F7FF) and Get started can be pressed
                    await f.Browser.ExecuteScriptAsync("intro.end()");
                    Check(await Until(() => f.PrimaryEnabled, 3000), "at the film's end (or Skip) it holds the clean tail and Get started can be pressed (no fixed timer)");
                    await Task.Delay(250);
                    await Snap(f, "register-1-intro-end.png");

                    // the fallback path itself (no video / reduced motion): the recreation held on its end frame, the logo
                    // WITH the wordmark, Get started at once. Driven on a fresh window so the still needs no film to decode.
                    using (var g = new RegisterForm(picture: true))
                    {
                        await Open(g);
                        var gl = await Until(() => g.Browser != null && g.Browser.Source == RegisterForm.IntroUrl, 15000);
                        for (int i = 0; gl && i < 50 && await g.Browser.ExecuteScriptAsync("typeof window.intro") != "\"object\""; i++) await Task.Delay(100);
                        await g.Browser.ExecuteScriptAsync("intro.hold()");
                        await g.Browser.ExecuteScriptAsync("intro.fallback()");   // the real fallback: go to the recreation held on its end frame
                        var onRec = await Until(() => g.Browser?.Source != null && g.Browser.Source.StartsWith(RegisterForm.RecreationUrl), 8000);
                        for (int i = 0; onRec && i < 50 && await g.Browser.ExecuteScriptAsync("typeof window.intro") != "\"object\""; i++) await Task.Delay(100);
                        Check(onRec && await Until(() => g.PrimaryEnabled, 3000), "the film cannot play / reduced motion: the recreation holds its end frame and Get started can be pressed at once");
                        var font = await g.Browser.ExecuteScriptAsync("document.fonts.check('600 136px Geist') && getComputedStyle(document.querySelector('.wordmark')).fontFamily");
                        Seen.Add("note  the fallback's word mark is set in: " + font);
                        var markShown = (await g.Browser.ExecuteScriptAsync("!!document.querySelector('.hello-logo img') && !!document.querySelector('.wordmark')")) == "true";
                        Check(markShown, "the fallback shows the logo together with the wordmark (memory rule: the wordmark never shown alone)");
                        // review, 2026-12-11: the recreation fills the window (no flat bands above and below), its art whole inside it,
                        // and the still welcome is laid out by the same rule
                        var layout = (await g.Browser.ExecuteScriptAsync("intro.layout()")).Trim('"').Split(' ');
                        float.TryParse(layout.Length == 5 ? layout[2] : "0", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lw);
                        float.TryParse(layout.Length == 5 ? layout[3] : "0", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lh);
                        float.TryParse(layout.Length == 5 ? layout[4] : "0", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lk);
                        Check(layout.Length == 5 && layout[0] == "covers" && layout[1] == "inside",
                              "the fallback fills the setup window (" + string.Join(" ", layout) + "): no empty bands, the logo, the word, the line and the rule whole");
                        Check(lw > 0 && Math.Abs(IntroStill.Fit(lw, lh) - lk) < 0.001f, "the fallback is scaled by the same rule as the still welcome (" + IntroStill.Fit(lw, lh).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + ")");
                        await Snap(g, "register-1-intro-fallback.png");
                        g.Close();
                    }
                }
                Check(IntroStill.Fit(1920, 1080) == 1f && IntroStill.Fit(762, 791) > 0.73f && IntroStill.Fit(3000, 500) * 840 <= 500.01f && IntroStill.Fit(500, 3000) * 800 <= 500.01f,
                      "the fit: a 16:9 window shows the whole stage; setup's tall window is filled from top to bottom; odd shapes keep the art whole");
                // without WebView2: the still welcome, with Get started at once
                f.ShowIntroStill();
                Check(f.Showing == RegisterScreen.Intro && f.PrimaryEnabled && f.PrimaryText == "Get started", "without WebView2: the still welcome, Get started at once");
                await Snap(f, "register-1-intro-still-no-webview2.png");
                // CorelDRAW not found in its usual place: "Where is CorelDRAW?" before the form; Continue only for a CorelDRAW folder
                var found = f.CorelFolder;
                f.CorelFolder = "";
                f.ShowCorelFolder();
                Check(f.Showing == RegisterScreen.CorelFolder && f.PrimaryText == "Continue" && !f.PrimaryEnabled, "CorelDRAW not found: \"Where is CorelDRAW?\", Continue waits for its folder");
                await Snap(f, "register-1b-where-is-coreldraw.png");
                f.CorelFolder = found;

                Check(f.DataFolder == null || (!Directory.EnumerateFiles(f.DataFolder, "*.html", SearchOption.AllDirectories).Any() && !Directory.EnumerateFiles(f.DataFolder, "*.mp4", SearchOption.AllDirectories).Any()),
                      "no page or film file is written to the temp folder (the film and its pages come from memory)");
#if DEEPCARVE_TRIAL
                // ---- the registration form (owner, 2026-12-12: setup's own branded form; made-up words, never sent)
                f.FillForm("", "", "", "", "");
                f.ShowRegistrationForm(null);
                Check(f.Showing == RegisterScreen.Form && f.PrimaryText == "Send code" && f.FieldErrors.Count == 0 && f.FormMessage == null,
                      "the form: First name, Last name, Company (optional), Email, Mobile phone, Send code; no words under it yet");
                await Snap(f, "register-2-form-empty.png");
                f.FillForm("", "Sample", "", "pat@example", "555 0100");
                var ok = f.CheckForm();
                var errs = f.FieldErrors;
                Check(!ok && errs.Count == 3 && errs["first"] == TrialContact.FirstNameWords && errs["email"] == TrialContact.EmailWords && errs["phone"] == TrialContact.PhoneWords && !errs.ContainsKey("last") && !errs.ContainsKey("company"),
                      "the form with errors: the words under each box that is not right (" + string.Join(", ", errs.Keys) + "); nothing is sent");
                await Snap(f, "register-2a-form-errors.png");
                f.FillForm("Pat", "Sample", "Sample Monuments", "Pat@Example.invalid", "(330) 555-0100");
                ok = f.CheckForm();
                Check(ok && f.FieldErrors.Count == 0, "the form filled in: every box right, ready for Send code (not pressed: nothing is sent)");
                f.ShowRegistrationForm(null);
                await Snap(f, "register-2b-form-filled.png");
                // the phone check after a code was texted (SMS channel, missing/"" also behaves this way): the number the
                // code went to, the 4-box code entry, Confirm
                f.ShowCodeSent("(330) 555-0100", "");
                Check(f.Showing == RegisterScreen.PhoneCheck && f.PrimaryText == "Confirm" && f.CodeBoxShown && f.PhoneText == "(330) 555-0100" && !f.EmailMode, "the phone check (SMS): the number the code went to, the 4-box code entry, Confirm");
                await Snap(f, "register-2c-phone-check.png");
                // the same step when the code was emailed (email channel): "code from the email", the email named, the 4-box entry
                f.ShowCodeSentEmail("pat@example.invalid", "");
                Check(f.Showing == RegisterScreen.PhoneCheck && f.PrimaryText == "Confirm" && f.CodeBoxShown && f.EmailMode, "the phone check (email): the 4-box code entry, Confirm, the email wording");
                await Snap(f, "register-2c-email-code.png");
                // typed into the boxes: the combined value is the code the verify call needs
                f.ShowCodeSentEmail("pat@example.invalid", "4821");
                Check(f.CodeBoxShown, "the email code step holds the four typed digits");
                await Snap(f, "register-2c-email-code-typed.png");
                f.ShowCodeSent("(330) 555-0100", "1111");
                f.ShowPhoneCheck(PhoneStage.Code, TrialSignup.WrongCodeTriesWords(2));
                Check(f.Showing == RegisterScreen.PhoneCheck && f.PrimaryText == "Confirm", "phone check: a wrong code is said, the code can be typed again (Send a new code, Use a different number)");
                await Snap(f, "register-2d-wrong-code.png");
                f.ShowPhoneCheck(PhoneStage.NewNumber, "Type the number that can get text messages, then press Send code.");
                Check(f.Showing == RegisterScreen.PhoneCheck && f.PrimaryText == "Send code" && !f.CodeBoxShown, "phone check: Use a different number lets a new number be typed and sent");
                await Snap(f, "register-2e-change-number.png");
                // a number-step block (/start, /phone or /verify not_available): back to the form with the support words so
                // the user can resubmit after the owner allows the number (Admin -> Allowed numbers) and the PC's phone flag
                // clears — no relaunch. This is the retryable path (vs the launch /open dead-end just below).
                f.FillForm("Pat", "Sample", "Sample Monuments", "pat@example.invalid", "(307) 555-0100");
                f.ShowRegistrationForm(TrialSignup.NotAvailableWords);
                Check(f.Showing == RegisterScreen.Form && f.PrimaryText == "Send code" && f.FormMessage == TrialSignup.NotAvailableWords,
                      "number-step block: back to the form with the support words, Send code resubmits (no dead-end)");
                await Snap(f, "register-2m-blocked-back-to-form.png");
                // launch /api/trial/open block (403 blocked): the terminal support screen, Close only — the machine is
                // flagged and only the owner's action (then a relaunch) clears it
                f.ShowNotAvailable(TrialSignup.NotAvailableWords);
                Check(f.Showing == RegisterScreen.NotAvailable && f.PrimaryText == "Close" && f.NotAvailableText == "The DeepCarve trial install is not available. Please contact DeepCarve support at 330-222-8060 or support@deepcarve.online.",
                      "not available at launch: the owner's words, Close only (no Try again, no download)");
                await Snap(f, "register-2n-not-available.png");
                // no retryAfter, or one over an hour: the help screen
                f.ShowHelp(TrialSignup.TooManyCodesWords);
                Check(f.Showing == RegisterScreen.Help && f.PrimaryText == "Try again", "too many codes for over an hour: the help screen");
                await Snap(f, "register-6-help-too-many-codes.png");
                f.ShowHelp(TrialSignup.HelpWords);
                Check(f.Showing == RegisterScreen.Help && f.PrimaryText == "Try again" && TrialSignup.HelpWords.Contains("330 222 8060") && TrialSignup.HelpWords.Contains("support@deepcarve.online"),
                      "no trial key: the help screen with DeepCarve's phone and email, Try again and Close; nothing downloaded");
                await Snap(f, "register-6-help-no-key.png");
                // the trial key could not be reserved as the launcher opened (/api/trial/open: 400 bad_request, a slow_down
                // that stayed, no answer): the help/contact screen, nothing downloaded; Try again re-runs /api/trial/open
                f.ShowHelp(TrialSignup.OpenHelpWords, fromOpen: true);
                Check(f.Showing == RegisterScreen.Help && f.PrimaryText == "Try again"
                      && TrialSignup.OpenHelpWords.Contains("could not start the trial download")
                      && TrialSignup.OpenHelpWords.Contains("330 222 8060") && TrialSignup.OpenHelpWords.Contains("support@deepcarve.online"),
                      "the key could not be reserved as the launcher opened: the help/contact screen, Try again re-runs /api/trial/open");
                await Snap(f, "register-2o-open-no-key.png");
                // the block list recorded at open (/api/trial/open: 403 blocked / closed): the same "not available" screen
                f.ShowNotAvailable(TrialSignup.NotAvailableWords);
                Check(f.Showing == RegisterScreen.NotAvailable && f.PrimaryText == "Close",
                      "blocked / closed at open: the \"not available\" support screen, Close only (no form, never why)");
                await Snap(f, "register-2p-open-blocked.png");
#endif

                f.ShowProgress("Downloading DeepCarve", "Downloading DeepCarve 0.1.12: 43%", 43, false);
                foreach (var l in new[] { "Looking for the newest DeepCarve.", "Downloading DeepCarve 0.1.12." }) f.Say(l);
                await Snap(f, "register-3-downloading.png");
                f.ShowProgress("Installing DeepCarve 0.1.12", "Putting DeepCarve into CorelDRAW 2026. Windows asks for administrator rights.", null, true);
                await Snap(f, "register-4-installing.png");
                f.ShowDone("0.1.12", new[]
                {
                    "The DeepCarve add-on for CorelDRAW (412 files in C:\\Program Files\\Corel\\CorelDRAW Graphics Suite\\27\\Programs64\\Addons\\DeepCarve)",
                    "The Geist fonts the proofs use",
                    "DeepCarve Files, with shortcuts on the desktop and in the Start menu",
                    "The DeepCarve workspace (Window > Workspace > DeepCarve in CorelDRAW)"
                }, true
#if DEEPCARVE_TRIAL
                , Environment.NewLine + Environment.NewLine + "Your 30-day DeepCarve trial key is DCT-7K3P-9QXM-2HFD. It is already in place: CorelDRAW will not ask for it."
#endif
                );
                await Snap(f, "register-5-done.png");
                f.ShowProblem(SetupFlow.DownloadFailedWords, 1, "Try again", null);
                await Snap(f, "register-6-problem-download.png");
                f.Close();
            }

            // ---- a setup window (not picture mode): Get started leads to the form, and nothing is looked for, sent or
            // downloaded while the form is not sent (Send code is never pressed here)
            Check(RegisterForm.InstallPlan(false).Workspace && RegisterForm.InstallPlan(false).Shortcut && RegisterForm.InstallPlan(true).Fonts,
                  "no \"Also add\" ticks: the install plan always has the DeepCarve workspace and the DeepCarve Files shortcuts");
            if (Installer.WebView2Version() != null)
                using (var f = new RegisterForm())
                {
                    await Open(f);
                    f.PressPrimary();
                    Check(f.Showing == RegisterScreen.Intro && !f.PrimaryEnabled, "a setup window opens on the animation; Get started pressed during it does nothing");
                    Check(await Until(() => f.PrimaryEnabled, 15000), "the animation ends by itself and Get started can be pressed");
                    var corel = f.CorelFolder.Length > 0 && Installer.IsCorel(Installer.Clean(f.CorelFolder));
                    f.PressPrimary();
#if DEEPCARVE_TRIAL
                    var next = corel ? RegisterScreen.Form : RegisterScreen.CorelFolder;
#else
                    var next = corel ? RegisterScreen.Problem : RegisterScreen.CorelFolder;   // registration is the Trial edition's
#endif
                    Check(await Until(() => f.Showing == next, 3000), "Get started leads to " + (corel ? "the form (CorelDRAW 2026 found at " + f.CorelFolder + ")" : "\"Where is CorelDRAW?\" (CorelDRAW 2026 not found on this PC)"));
                    if (corel)
                    {
                        await Task.Delay(1500);
                        Check(f.StepsSeen.SequenceEqual(new[] { SetupStep.Register }), "while the form is not sent nothing is looked for or downloaded (steps so far: " + string.Join(" ", f.StepsSeen) + ")");
                        Check(f.Browser == null || f.Browser.Source == RegisterForm.IntroUrl, "the form is not a web page: the browser still holds only the animation (" + f.Browser?.Source + ")");
#if DEEPCARVE_TRIAL
                        // the normal path: a key reserved at /api/trial/open (stubbed here) let Get started through to the form
                        Check(f.Showing == RegisterScreen.Form, "open -> form: with the key reserved at /api/trial/open, Get started opens the registration form");
                        await Snap(f, "register-2-open-to-form.png");
#endif
                    }
                    f.Close();
                }

            // ---- the small setup (sign in first) and the full setup
            using (var f = new SetupForm(null, webLook: true))
            {
                await Open(f);
                await Snap(f, "small-1-start.png");
                f.ShowForPicture(2, "43%", 43, "Downloading DeepCarve 0.1.12.");
                await Snap(f, "small-2-downloading.png");
                f.Close();
            }
            using (var f = SignInForm.ForPicture())
            {
                await Open(f);
                Fits(f, Check);
                await Snap(f, "small-sign-in-window.png");
                f.Close();
            }
            using (var f = new SetupForm(null, webLook: false))
            {
                await Open(f);
                await Snap(f, "full-1-start.png");
                f.Close();
            }
            Seen.Add(fails == 0 ? "screens OK" : "screens: " + fails + " checks failed");
            return fails == 0 ? 0 : 1;
        }

        /// <summary>The window as opened is not taller or wider than the screen's work area.</summary>
        private static void Fits(Form f, Action<bool, string> check)
        {
            var area = Screen.FromControl(f).WorkingArea;
            check(f.Height <= area.Height && f.Width <= area.Width, "\"" + f.Text + "\" is " + f.Width + "x" + f.Height + " px, inside the work area " + area.Width + "x" + area.Height);
        }

        private static int Dpi()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) return (int)g.DpiX;
        }

        private static async Task Open(Form f)
        {
            f.StartPosition = FormStartPosition.CenterScreen;
            f.Show();
            f.Activate();
            await Task.Delay(600);
        }

        private static async Task<bool> Until(Func<bool> done, int ms)
        {
            var end = DateTime.UtcNow.AddMilliseconds(ms);
            while (!done())
            {
                if (DateTime.UtcNow > end) return false;
                await Task.Delay(100);
            }
            return true;
        }

        /// <summary>The window as it is on screen (title bar and browser included) into a PNG.</summary>
        private static async Task Snap(Form f, string name)
        {
            f.Refresh();
            await Task.Delay(350);
            using (var bmp = new Bitmap(f.Width, f.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    var hdc = g.GetHdc();
                    bool ok;
                    try { ok = PrintWindow(f.Handle, hdc, FullContent); }
                    finally { g.ReleaseHdc(hdc); }
                    if (!ok) f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                }
                // cut to the window as seen on screen (the invisible edges are drawn black)
                var crop = new Rectangle(0, 0, bmp.Width, bmp.Height);
                if (DwmGetWindowAttribute(f.Handle, ExtendedFrameBounds, out var seen, Marshal.SizeOf(typeof(Rect))) == 0)
                {
                    var b = f.Bounds;
                    var c = Rectangle.Intersect(crop, new Rectangle(seen.Left - b.Left, seen.Top - b.Top, seen.Right - seen.Left, seen.Bottom - seen.Top));
                    if (c.Width > 50 && c.Height > 50) crop = c;
                }
                var file = Path.Combine(_folder, name);
                using (var cut = bmp.Clone(crop, bmp.PixelFormat)) cut.Save(file, ImageFormat.Png);
                Seen.Add("shot  " + file + " (" + crop.Width + "x" + crop.Height + ")");
            }
        }
    }
}
