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
            using (var f = new RegisterForm(picture: true))
            {
                await Open(f);
                Fits(f, Check);
                await Snap(f, "register-1-welcome.png");

                var signals = new List<HubSpotForm.Signal>();
                f.Signalled += s => signals.Add(s);
                var webOk = Installer.WebView2Version() != null;
                Check(webOk, "the WebView2 runtime is on this PC (" + (Installer.WebView2Version() ?? "none") + ")");
                if (webOk)
                {
                    var form = f.ShowForm(RegisterForm.StandInUrl);
                    Check(await Until(() => signals.Contains(HubSpotForm.Signal.Ready), 20000), "stand-in form: on-ready reaches setup through the page bridge");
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
                }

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
                }, true);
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
