using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeepCarve.Corel.Updates;
using DeepCarve.Shared;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DeepCarve.Setup
{
    /// <summary>
    /// What the small setup (the one from the website, with no add-on files inside) needs before it can install
    /// (owner, 2026-12-10: "the download starts after a valid login, not just if they have the setup file"): the
    /// DeepCarve sign-in, the download source and where the download is kept. The steps themselves and their order are
    /// src\Shared\SetupFlow.cs. The full setup (DeepCarveSetup-Full.exe) never comes here.
    /// </summary>
    internal static class WebSetup
    {
        /// <summary>Test releases and full releases, as every installed add-on takes them during the beta
        /// (AddonSettings.UpdatesChannel); "stable" once version 1 is out.</summary>
        public const string Channel = "beta";
        public const string Web = SessionCheck.ProductionWeb;

        private static HttpClient _http;

        /// <summary>For the sign-in check: no cookie store (the cookie is passed per request), no redirects followed.</summary>
        public static HttpClient Http
        {
            get
            {
                if (_http != null) return _http;
                try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { /* keep the defaults */ }
                var handler = new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false };
                return _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
            }
        }

        /// <summary>
        /// The browser data folder the sign-in is kept in: DeepCarve Files' own (src\DeepCarveFiles\MainWindow.cs), so no
        /// second store is made and DeepCarve Files is signed in already after setup. The CorelDRAW dockers keep theirs in
        /// another folder ("WebView2"): CorelDRAW asks for the sign-in once more.
        /// </summary>
        public static string SignInStore()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "WebView2Files");
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>Where the download is kept while setup runs (the user's temp folder). What an earlier run left is
        /// taken out first, so at most one download ever lies there.</summary>
        public static string DownloadFolder()
        {
            var dir = Path.Combine(Path.GetTempPath(), "DeepCarveSetup-download");
            try
            {
                if (Directory.Exists(dir))
                    foreach (var f in Directory.GetFiles(dir)) { try { File.Delete(f); } catch { /* in use by another setup */ } }
            }
            catch { /* the download says so if the folder can't be used */ }
            return dir;
        }

        /// <summary>The releases repo with the read-only key built into this setup (tools\make-setup.ps1); null without one.
        /// The registration setup has no key and none of this code (DEEPCARVE_REGISTER_SETUP): its only download is the
        /// link deepcarve.design gives with the trial key. No Trial build has a key (DEEPCARVE_NO_UPDATE_KEY, 2026-12-12).</summary>
        public static IUpdateSource Source()
        {
#if DEEPCARVE_REGISTER_SETUP || DEEPCARVE_NO_UPDATE_KEY
            return null;
#else
            var key = UpdateKey.Read();
            return key == null ? null : new GitHubReleaseSource(key, UpdateVersion.Current());
#endif
        }

        public const string NoBrowserWords =
            "The Microsoft WebView2 runtime was not found on this PC. The DeepCarve sign-in needs it, and so does DeepCarve itself. " +
            "Install the \"Evergreen\" WebView2 Runtime from Microsoft (search Microsoft's website for \"WebView2 Runtime\"), then start setup again. Nothing was downloaded.";

        private static Task<CoreWebView2Environment> _env;
        private static bool _loaderReady;

        /// <summary>
        /// The browser's options. The registration setup's first screen is the owner's exported film played WITH SOUND
        /// (owner, 2026-12-12); WebView2 blocks autoplay-with-audio by default, so --autoplay-policy=no-user-gesture-required
        /// is set here, where every WebView2 environment in setup is created. Nothing else is changed (no new host, no
        /// network): the film is a local embedded resource served from memory.
        /// </summary>
        private static CoreWebView2EnvironmentOptions Options()
            => new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required" };

        /// <summary>The browser on <see cref="SignInStore"/>, with the same options DeepCarve Files uses.</summary>
        public static Task<CoreWebView2Environment> EnvironmentAsync()
        {
            if (_env != null) return _env;
            PrepareLoader();
            return _env = CoreWebView2Environment.CreateAsync(null, SignInStore(), Options());
        }

        /// <summary>A browser on a data folder of its own (the registration setup's film: a fresh temp folder, so the
        /// sign-in store of DeepCarve Files is never touched and nothing is kept).</summary>
        public static Task<CoreWebView2Environment> EnvironmentAsync(string dataFolder)
        {
            PrepareLoader();
            return CoreWebView2Environment.CreateAsync(null, dataFolder, Options());
        }

        private static void PrepareLoader()
        {
            if (_loaderReady) return;
            _loaderReady = true;
            // setup is one file: WebView2's own small loader DLL is written into a folder of its own in the user's temp
            // folder (a new one each run, so nothing that lay there before is ever loaded)
            var loader = PayloadAssemblies.Library("WebView2Loader.dll");
            if (loader != null)
            {
                var dir = Path.Combine(Path.GetTempPath(), "DeepCarveSetup-loader-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, "WebView2Loader.dll"), loader);
                CoreWebView2Environment.SetLoaderDllFolderPath(dir);
                Application.ApplicationExit += (s, e) => { try { Directory.Delete(dir, true); } catch { /* still loaded: a small file in temp */ } };
            }
        }
    }

    /// <summary>
    /// The "Sign in to DeepCarve" window of the small setup: DeepCarve's own sign-in page, as in the add-on
    /// (Connection\DeepCarveSession.cs ShowSignInWindow). The password is typed into DeepCarve's page and never read
    /// here. Only DeepCarve's own pages open in it. It closes by itself when DeepCarve says the sign-in is good
    /// (src\Shared\SessionCheck.cs, the question the add-on asks), and then hands the web app's cookie text to the caller
    /// for the one check that decides the download; that text is not kept, written or logged. A sign-in kept on this PC
    /// (DeepCarve Files uses the same browser data) is found without typing it again.
    /// </summary>
    internal sealed class SignInForm : Form
    {
        private readonly WebView2 _web = new WebView2();
        private readonly Label _status = new Label();
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 1500 };
        private readonly TaskCompletionSource<string> _done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _closed, _checking, _picture;
        private string _lastAsked;
        private DateTime _lastAskedAt;

        /// <summary>Under the sign-in page. Any DeepCarve account may install (owner, 2026-12-10).</summary>
        internal const string SignInWords =
            "Sign in with your DeepCarve account (" + SessionCheck.ProductionDomain + "). Your password goes to DeepCarve only. " +
            "This window closes by itself when you are signed in; close it yourself to stop.";
        /// <summary>The sign-in could not be checked just now (no internet, DeepCarve slow): the window keeps trying.</summary>
        internal const string NoCheckWords =
            "DeepCarve could not be reached to check the sign-in. Check the internet connection; this window tries again by itself.";

        /// <summary>
        /// Shows the window over <paramref name="owner"/> and waits. The cookie text of a sign-in DeepCarve accepted, or
        /// null when the window was closed without one. Call on the window thread. Throws InvalidOperationException with
        /// plain words when this PC has no WebView2 runtime.
        /// </summary>
        public static Task<string> AskAsync(Form owner)
        {
            if (Installer.WebView2Version() == null) throw new InvalidOperationException(WebSetup.NoBrowserWords);
            var f = new SignInForm();
            f.Show(owner);
            f.Activate();
            return f._done.Task;
        }

        /// <summary>Only for the screenshots (Screenshots.cs): the window as it opens, without its browser (nothing is
        /// asked of DeepCarve).</summary>
        internal static Form ForPicture() => new SignInForm { _picture = true };

        private SignInForm()
        {
            SuspendLayout();   // so the sizes below scale with the display (100-200%), as the setup window does
            Text = "Sign in to DeepCarve";
            Icon = Brand.AppIcon() ?? Icon;
            Font = new Font("Segoe UI", 9f);
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            // at 96 dpi, then scaled: the room is the work area divided by the display scale (owner, 2026-12-11, after a
            // review: the height limit was in screen pixels and ran off the screen at 150%)
            ClientSize = new Size(520, Brand.FitHeight(720, 420, Screen.PrimaryScreen.WorkingArea.Height, Brand.Scale(this), 120));
            MinimumSize = new Size(360, 420);

            _status.Text = "Looking for a DeepCarve sign-in on this PC.";
            _status.Dock = DockStyle.Bottom;
            _status.AutoSize = false;
            _status.Height = 52;
            _status.Padding = new Padding(12, 8, 12, 8);
            _status.ForeColor = Color.FromArgb(0x6b, 0x72, 0x80);
            _web.Dock = DockStyle.Fill;
            _web.Visible = false;      // shown once it is known that the sign-in has to be typed
            Controls.Add(_web);
            Controls.Add(_status);
            Controls.Add(new BrandHeader("Sign in") { Height = 64 });   // the DeepCarve look (owner, 2026-12-11)
            _timer.Tick += (s, e) => Check();
            ResumeLayout(false);
            PerformLayout();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // after Windows Forms scaled the window: the status line, once (a docked label is scaled twice otherwise)
            _status.Height = (int)Math.Round(52 * Brand.Scale(this));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // centred on the setup window (Show(owner) does not do it by itself)
            if (Owner != null)
            {
                var o = Owner.Bounds;
                var area = Screen.FromControl(Owner).WorkingArea;
                Location = new Point(Math.Max(area.Left, o.Left + (o.Width - Width) / 2), Math.Max(area.Top, Math.Min(o.Top + (o.Height - Height) / 2, area.Bottom - Height)));
            }
            if (!_picture) Start();
        }

        private async void Start()
        {
            try
            {
                var env = await WebSetup.EnvironmentAsync();
                if (_closed) return;
                await _web.EnsureCoreWebView2Async(env);
                if (_closed) return;
                var core = _web.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                // Only DeepCarve's own pages open here, and never in another window.
                core.NewWindowRequested += (s, e) =>
                {
                    e.Handled = true;
                    if (SessionCheck.IsSitePage(e.Uri)) core.Navigate(e.Uri);
                };
                core.NavigationStarting += (s, e) =>
                {
                    if (SessionCheck.IsSitePage(e.Uri)) return;
                    e.Cancel = true;
                    _status.Text = "Only DeepCarve pages open in this window.";
                };
                core.NavigationCompleted += (s, e) => Check();
                // a sign-in kept on this PC: nothing to type
                if (await SignedInAsync()) return;
                if (_closed) return;
                _status.Text = SignInWords;
                _web.Visible = true;
                core.Navigate(WebSetup.Web + "/login");       // the sign-in form itself, not the home page
                _timer.Start();
            }
            catch (Exception ex)
            {
                // never an error nobody catches (async void): the window says it and stays for the person to close
                try { _status.Text = "The DeepCarve sign-in page could not be opened. " + ex.Message + " Close this window, check the internet connection, then press Sign in again."; } catch { /* closing */ }
            }
        }

        private async void Check()
        {
            try { await SignedInAsync(); }
            catch { /* the next look tries again */ }
        }

        /// <summary>Reads the web app's cookies from this browser and asks DeepCarve about them. True: signed in (the
        /// window is closing). The same cookies are asked about again only after a while.</summary>
        private async Task<bool> SignedInAsync()
        {
            if (_closed || _checking || _web.CoreWebView2 == null) return false;
            _checking = true;
            try
            {
                var cookies = await _web.CoreWebView2.CookieManager.GetCookiesAsync(WebSetup.Web);
                var header = string.Join("; ", cookies.Select(c => c.Name + "=" + c.Value));
                if (header.Length == 0) return false;
                if (header == _lastAsked && DateTime.UtcNow - _lastAskedAt < TimeSpan.FromSeconds(6)) return false;
                _lastAsked = header; _lastAskedAt = DateTime.UtcNow;
                SessionCheck.Answer answer;
                try { answer = await SessionCheck.AskAsync(WebSetup.Http, WebSetup.Web, header, TimeSpan.FromSeconds(15)); }
                catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException) { if (!_closed) _status.Text = NoCheckWords; return false; }
                if (_closed) return false;
                if (_status.Text == NoCheckWords) _status.Text = SignInWords;   // DeepCarve answers again
                if (SessionCheck.Judge(answer, DateTime.UtcNow) != SessionCheck.State.SignedIn) return false;
                _lastAsked = null;
                _done.TrySetResult(header);
                Close();
                return true;
            }
            finally { _checking = false; }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _closed = true;
            _timer.Stop();
            _lastAsked = null;
            try { _web.Dispose(); } catch { /* best effort */ }
            _done.TrySetResult(null);                  // stays the cookie text when the sign-in closed it
            base.OnFormClosed(e);
        }
    }
}
