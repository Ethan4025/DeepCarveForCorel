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
    /// PNG into the folder, and closes. Nothing is downloaded, installed, signed in or sent: the windows are made in their
    /// picture mode (no flow behind the buttons), the form screen uses the stand-in page, and the real HubSpot form is
    /// only loaded to be looked at (never filled or sent). Also checks the form page's bridge with the stand-in: a "sent"
    /// for another form or from setup's own page as a legacy message is ignored, a "sent" for the owner's form ends the
    /// form. What it saw goes to check.txt in the folder.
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
                int reg = Brand.FitHeight(860, 520, area, scale, 80), sign = Brand.FitHeight(720, 420, area, scale, 120);
                Check(reg * scale + 32 * scale <= area && sign * scale + 32 * scale <= area,
                      "work area " + area + " px at " + (int)(scale * 100) + "%: registration window " + (int)(reg * scale) + " px, sign-in window " + (int)(sign * scale) + " px tall, both fit");
            }
            Check(RegisterPage.For(RegisterForm.StandInUrl, false) == null && RegisterPage.For(RegisterForm.StandInUrl, true) != null
                  && RegisterPage.For(RegisterForm.PageUrl, false) == RegisterPage.Real() && RegisterPage.For("https://" + RegisterForm.Host + "/other.html", true) == null,
                  "setup serves only the real form page; the stand-in only to the screenshots");

            // ---- the registration setup
            Check(RegisterPage.Intro() != null && RegisterPage.For(RegisterForm.IntroUrl, false) == RegisterPage.Intro() && !RegisterPage.Intro().Contains("%LOGO_SVG%")
                  && !RegisterPage.Intro().Contains("http://") && !RegisterPage.Intro().Contains("https://") && !RegisterPage.Intro().Contains("<audio"),
                  "the intro animation's page is inside setup, with the logo; it asks nothing of the network and plays no sound");
            Seen.Add((RegisterPage.HasGeist ? "ok    the animation's words are in Geist (built in from ui\\fonts\\Geist-Variable.woff2, its OFL text beside it: "
                      + (RegisterPage.GeistLicence() ?? "").Split('\n')[0].Trim() + ")" : "note  Geist is not inside this setup: the animation's words are in Segoe UI Variable Display"));

            using (var f = new RegisterForm(picture: true))
            {
                await Open(f);
                Fits(f, Check);
                var webOk = Installer.WebView2Version() != null;
                Check(webOk, "the WebView2 runtime is on this PC (" + (Installer.WebView2Version() ?? "none") + ")");
                // owner, 2026-12-11: the animation is first (no header, no step bar), Get started only at its end
                Check(f.Showing == RegisterScreen.Intro && f.PrimaryText == "Get started" && !f.PrimaryEnabled, "the window opens on the animation; Get started waits for its end");
                if (webOk)
                {
                    var loaded = await Until(() => f.Browser != null && f.Browser.Source == RegisterForm.IntroUrl, 15000);
                    for (int i = 0; loaded && i < 50 && await f.Browser.ExecuteScriptAsync("typeof window.intro") != "\"object\""; i++) await Task.Delay(100);
                    Check(loaded, "the animation's page opens in the setup window (" + (f.Browser?.Source ?? "no browser") + ")");
                    foreach (var t in new[] { 0.5, 1.5, 3.0 })
                    {
                        await f.Browser.ExecuteScriptAsync("intro.seek(" + t.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
                        await Task.Delay(250);
                        await Snap(f, "register-1-intro-" + t.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s.png");
                    }
                    Check(!f.PrimaryEnabled, "Get started is not yet pressable during the animation (3.0 s)");
                    await f.Browser.ExecuteScriptAsync("intro.seek(6)");
                    Check(await Until(() => f.PrimaryEnabled, 3000), "at the end (6.0 s) the animation holds its last frame and Get started can be pressed");
                    await Task.Delay(250);
                    await Snap(f, "register-1-intro-6.0s-end.png");
                    var font = await f.Browser.ExecuteScriptAsync("document.fonts.check('600 136px Geist') && getComputedStyle(document.querySelector('.wordmark')).fontFamily");
                    Seen.Add("note  the animation's word mark is set in: " + font);
                    // review, 2026-12-11: the film fills the window (no flat bands above and below), its art whole inside it,
                    // and the still welcome is laid out by the same rule
                    var layout = (await f.Browser.ExecuteScriptAsync("intro.layout()")).Trim('"').Split(' ');
                    float.TryParse(layout.Length == 5 ? layout[2] : "0", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lw);
                    float.TryParse(layout.Length == 5 ? layout[3] : "0", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lh);
                    float.TryParse(layout.Length == 5 ? layout[4] : "0", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lk);
                    Check(layout.Length == 5 && layout[0] == "covers" && layout[1] == "inside",
                          "the animation fills the setup window (" + string.Join(" ", layout) + "): no empty bands, the logo, the word, the line and the rule whole");
                    Check(lw > 0 && Math.Abs(IntroStill.Fit(lw, lh) - lk) < 0.001f, "the still welcome is scaled by the same rule as the animation (" + IntroStill.Fit(lw, lh).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + ")");
                    Check(IntroStill.Fit(1920, 1080) == 1f && IntroStill.Fit(762, 791) > 0.73f && IntroStill.Fit(3000, 500) * 840 <= 500.01f && IntroStill.Fit(500, 3000) * 800 <= 500.01f,
                          "the fit: a 16:9 window shows the whole stage; setup's tall window is filled from top to bottom; odd shapes keep the art whole");
                }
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

                var signals = new List<HubSpotForm.Signal>();
                f.Signalled += s => signals.Add(s);
                if (webOk)
                {
                    var form = f.ShowForm(RegisterForm.StandInUrl);
                    Check(await Until(() => signals.Contains(HubSpotForm.Signal.Ready), 20000), "stand-in form: on-ready reaches setup through the page bridge");
                    Check(!f.FormStatusShown, "no heads up under the form once it is ready (all the room is the form)");
                    await Task.Delay(500);
                    await Snap(f, "register-2-form-stand-in.png");
                    // the bridge: a "sent" for another form, and a legacy "sent" from setup's own page (not HubSpot), are ignored
                    await f.Browser.ExecuteScriptAsync("standIn.raise('hs-form-event:on-submission:success', '00000000-0000-0000-0000-000000000000')");
                    await f.Browser.ExecuteScriptAsync("window.postMessage({ type: 'hsFormCallback', eventName: 'onFormSubmitted', id: standIn.formId, data: {} }, '*')");
                    await Task.Delay(1200);
                    Check(!form.IsCompleted && !signals.Contains(HubSpotForm.Signal.Submitted), "a 'sent' for another form, or a legacy 'sent' from a page that is not HubSpot, does not open the download");
                    // the person fills in the stand-in and sends it (made-up words; the stand-in sends nothing anywhere)
                    await f.Browser.ExecuteScriptAsync(
                        "(function(){var v={firstname:'Pat',lastname:'Sample',company:'Sample Monuments',phone:'555 0100',email:'pat@example.invalid'};" +
                        "for (var k in v) document.querySelector('[name='+k+']').value=v[k];})()");
                    await Task.Delay(300);
                    await Snap(f, "register-2a-form-filled.png");
                    // owner, 2026-12-11 (review): after on-ready, a script of the page that does not load (as HubSpot's reCAPTCHA
                    // from google.com where that is blocked; it falls back to recaptcha.net itself) does not end the form
                    await f.Browser.ExecuteScriptAsync("(function(){window.addEventListener('error',function(e){if(e.target&&e.target.tagName==='SCRIPT')window.scriptErrors=(window.scriptErrors||0)+1;},true);" +
                        "var s=document.createElement('script');s.src='https://recaptcha.invalid/recaptcha/enterprise.js';s.onerror=function(){};document.head.appendChild(s);})()");
                    await Task.Delay(2500);
                    var errors = await f.Browser.ExecuteScriptAsync("window.scriptErrors || 0");
                    Check(errors != "0" && !form.IsCompleted && !signals.Contains(HubSpotForm.Signal.LoadFailed),
                          "after on-ready, another script that does not load (" + errors + " seen by the page) leaves the form open");
                    Check(f.DataFolder != null && !Directory.EnumerateFiles(f.DataFolder, "*.html", SearchOption.AllDirectories).Any(), "no page file is written to the temp folder (the pages come from memory)");
                    await f.Browser.ExecuteScriptAsync("document.querySelector('button[type=submit]').click()");
                    Check(await Until(() => form.IsCompleted, 5000) && form.Result != null && form.Result.Done, "the stand-in's 'sent' for the owner's form ends the form as registered");
                    await Task.Delay(300);
                    await Snap(f, "register-2b-form-sent.png");
#if DEEPCARVE_TRIAL
                    Check(await Until(() => f.FormFields.Count == 5, 3000) && f.FormFields["firstname"] == "Pat" && f.FormFields["phone"] == "555 0100" && f.FormFields["email"] == "pat@example.invalid",
                          "the sent form's five fields reach the phone check (in memory only): " + string.Join(", ", f.FormFields.Keys));
#endif
                }
#if DEEPCARVE_TRIAL
                // the phone check (made-up words; nothing is sent: picture mode has no flow behind the buttons)
                f.FillPhoneCheck("Pat", "Sample", "Sample Monuments", "pat@example.invalid", "330 555 0100", "");
                f.ShowPhoneCheck(PhoneStage.Details, null);
                Check(f.Showing == RegisterScreen.PhoneCheck && f.PrimaryText == "Send code", "phone check: the form's fields and the phone number, Send code");
                await Snap(f, "register-2c-phone-check.png");
                f.FillPhoneCheck("Pat", "Sample", "Sample Monuments", "pat@example.invalid", "330 555 0100", "1111");
                f.ShowPhoneCheck(PhoneStage.Code, TrialSignup.WrongCodeTriesWords(2));
                Check(f.Showing == RegisterScreen.PhoneCheck && f.PrimaryText == "Confirm", "phone check: a wrong code is said, the code can be typed again (Send a new code, Use a different number)");
                await Snap(f, "register-2d-wrong-code.png");
                f.FillPhoneCheck("Pat", "Sample", "Sample Monuments", "pat@example.invalid", "330 555 0142", "");
                f.ShowPhoneCheck(PhoneStage.NewNumber, "Type the number that can get text messages, then press Send code.");
                Check(f.Showing == RegisterScreen.PhoneCheck && f.PrimaryText == "Send code", "phone check: Use a different number lets a new number be typed and sent");
                await Snap(f, "register-2e-change-number.png");
                // 429 too_many_codes with retryAfter (25 minutes): the phone check stays, the minutes counted down, Send a
                // new code held back until then; a code already texted can still be typed (Confirm)
                f.FillPhoneCheck("Pat", "Sample", "Sample Monuments", "pat@example.invalid", "330 555 0100", "");
                f.ShowTooManyCodes("phone", 25 * 60);
                Check(f.Stage == PhoneStage.Code && f.CodeBoxShown && !f.OtherNumberEnabled, "too many codes: the code box is not shown during the wait");
                Check(f.Showing == RegisterScreen.PhoneCheck && f.PrimaryText == "Confirm" && !f.NewCodeEnabled && f.PhoneMessage == "Too many codes were sent. Try again in 25 minutes.",
                      "too many codes: the phone check stays with the minutes left and Send a new code held back (" + f.PhoneMessage + ")");
                await Snap(f, "register-2f-too-many-codes.png");
                // a wait answered to Use a different number (here phone_changes, about a day): back to the code step with the
                // number the code went to, the code box, Confirm and Send a new code (review 2026-12-11)
                f.FillPhoneCheck("Pat", "Sample", "Sample Monuments", "pat@example.invalid", "330 555 0142", "");
                f.ShowPhoneCheck(PhoneStage.NewNumber, "Type the number that can get text messages, then press Send code.");
                f.ShowTooManyCodes("phone_changes", 23 * 3600 - 30, PhoneStage.NewNumber, "330 555 0100");
                Check(f.Stage == PhoneStage.Code && f.CodeBoxShown && f.PrimaryText == "Confirm" && f.PhoneText == "330 555 0100" && f.NewCodeEnabled && !f.OtherNumberEnabled &&
                      f.PhoneMessage == "You've changed the number too many times today. A different number can be used in 23 hours. The code already sent can still be typed, or press Send a new code for the same number.",
                      "too many number changes: not back on the code step with the old number, Confirm and Send a new code, or not its own words (" + f.PhoneMessage + ")");
                await Snap(f, "register-2g-number-changes.png");
                // no retryAfter, or one over an hour: the help screen
                f.ShowHelp(TrialSignup.TooManyCodesWords);
                Check(f.Showing == RegisterScreen.Help && f.PrimaryText == "Try again", "too many codes for over an hour: the help screen");
                await Snap(f, "register-6-help-too-many-codes.png");
                f.ShowHelp(TrialSignup.HelpWords);
                Check(f.Showing == RegisterScreen.Help && f.PrimaryText == "Try again" && TrialSignup.HelpWords.Contains("330 222 8060") && TrialSignup.HelpWords.Contains("support@deepcarve.online"),
                      "no trial key: the help screen with DeepCarve's phone and email, Try again and Close; nothing downloaded");
                await Snap(f, "register-6-help-no-key.png");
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
                f.ShowProblem(RegisterForm.FormFailedWords, 0, "Try again", null);
                await Snap(f, "register-6-problem-no-form.png");
                f.ShowProblem(SetupFlow.DownloadFailedWords, 1, "Try again", null);
                await Snap(f, "register-6-problem-download.png");
                f.Close();
            }

            // ---- a setup window (not picture mode) never shows the stand-in: the address is refused and nothing says ready
            if (Installer.WebView2Version() != null)
                using (var f = new RegisterForm())
                {
                    var signals = new List<HubSpotForm.Signal>();
                    f.Signalled += s => signals.Add(s);
                    await Open(f);
                    var form = f.ShowForm(RegisterForm.StandInUrl);
                    await Task.Delay(4000);
                    var page = f.Browser == null ? "" : await f.Browser.ExecuteScriptAsync("location.href");
                    Check(!form.IsCompleted && signals.Count == 0 && !page.Contains("stand-in"), "setup itself never opens the stand-in page (only the screenshots do)");
                    f.Close();
                }

            // ---- a setup window (not picture mode): Get started leads to the form, and nothing is looked for or downloaded
            // while the form is not sent (the real HubSpot form is only loaded, never filled or sent)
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
                    var next = corel ? RegisterScreen.Form : RegisterScreen.CorelFolder;
                    Check(await Until(() => f.Showing == next, 3000), "Get started leads to " + (corel ? "the form (CorelDRAW 2026 found at " + f.CorelFolder + ")" : "\"Where is CorelDRAW?\" (CorelDRAW 2026 not found on this PC)"));
                    if (corel)
                    {
                        Check(await Until(() => f.Browser?.Source == RegisterForm.PageUrl, 10000), "the form page is setup's real HubSpot page (" + f.Browser?.Source + ")");
                        await Task.Delay(2000);
                        Check(f.StepsSeen.SequenceEqual(new[] { SetupStep.Register }), "while the form is not sent nothing is looked for or downloaded (steps so far: " + string.Join(" ", f.StepsSeen) + ")");
                    }
                    f.Close();
                }

            // ---- the real HubSpot form, only looked at (never filled or sent)
            if (Installer.WebView2Version() != null)
                using (var f = new RegisterForm(picture: true))
                {
                    var signals = new List<HubSpotForm.Signal>();
                    f.Signalled += s => signals.Add(s);
                    await Open(f);
                    Fits(f, Check);
                    var form = f.ShowForm(RegisterForm.PageUrl);
                    var ready = await Until(() => signals.Contains(HubSpotForm.Signal.Ready) || form.IsCompleted, 30000);
                    await Task.Delay(2500);   // HubSpot's frame sizes itself after it is ready
                    await Snap(f, "register-2-form-hubspot.png");
                    Seen.Add((signals.Contains(HubSpotForm.Signal.Ready) ? "ok    " : "note  ") + "the real HubSpot form " +
                             (signals.Contains(HubSpotForm.Signal.Ready) ? "said on-ready for form " + HubSpotForm.FormId + " (the event name and form id setup listens for)"
                              : form.IsCompleted ? "did not load: " + form.Result?.Message
                              : ready ? "answered, but not on-ready" : "did not say on-ready within 30 s (no internet?)") + "; it was not filled or sent");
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
