using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DeepCarve.Shared;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Connection
{
    /// <summary>Who is signed in to DeepCarve.</summary>
    public sealed class AccountInfo
    {
        public string Name { get; set; }
        public string Email { get; set; }
        // DeepCarve's ids of the user and the shop (user.id, user.fk_organization_id): only for the subscription check,
        // which compares them with the signed answer. Internal, so they are never sent to the pages.
        internal string UserId { get; set; }
        internal string OrgId { get; set; }
        // the account's type (user.role, "admin" for an admin account; null when DeepCarve gives none), read 2026-12-07 for
        // the Shape Builder's Admin tools (docs\QuoteIntegration-2026-12-07.md section 9). Internal: never sent to a page.
        internal string Role { get; set; }
        // user.permissions.item_type_configuration.update (true/false; null when not given). Since owner Q11 (2026-12-07)
        // it no longer gives the Shape Builder's Admin tools (ShapeBuilderTools.AdminFrom): kept for reading only
        internal bool? CanChangeItemTypes { get; set; }
        // the pricing settings permission (owner Q11, 2026-12-07: such an account may edit and make Shape Builder shapes):
        // user.permissions.<area>.update of "pricing_settings" when that area has a true/false update, else of
        // "price_matrix" (the site's exact area name for its pricing settings was not recorded; price_matrix was seen;
        // a plain "pricing" area is not read, since it could mean something else). True/false; null when neither
        // gives one. Internal: never sent to a page.
        internal bool? CanEditPricing { get; set; }

        /// <summary>The pricing settings permission from user.permissions (see <see cref="CanEditPricing"/>).</summary>
        internal static bool? PricingFrom(JObject permissions)
        {
            if (permissions == null) return null;
            foreach (var area in new[] { "pricing_settings", "price_matrix" })
                if (permissions[area] is JObject p && p["update"]?.Type == JTokenType.Boolean) return (bool)p["update"];
            return null;
        }
    }

    /// <summary>A DeepCarve call was made without a valid sign-in.</summary>
    public sealed class NotSignedInException : Exception
    {
        public NotSignedInException() : base("Not signed in to DeepCarve.") { }
    }

    /// <summary>What DeepCarve answered: the HTTP status and the body text.</summary>
    public sealed class ApiResult
    {
        public int Status { get; set; }
        public string Body { get; set; }
        public bool Ok => Status >= 200 && Status < 300;
    }

    /// <summary>
    /// The DeepCarve sign-in of this program (the docker in CorelDRAW, or DeepCarve Files).
    ///
    /// The user signs in on DeepCarve's own page, shown in a small window that uses the same WebView2
    /// browser data as the host's page, so the web app's session cookie is kept there between runs.
    /// From that cookie the web app hands out an access token (GET /api/auth/session); every API call
    /// carries it as a bearer token. See docs\DeepCarve_API_Map.md.
    ///
    /// The password is typed into DeepCarve's page and is never read here. The access token is held in
    /// memory only: it is never written to disk or to the log, and never sent to the page. The sign-in
    /// cookie is kept by the WebView2 browser data until Sign out; the cookie values read here are
    /// passed on per request and not stored by this class.
    /// </summary>
    public sealed class DeepCarveSession
    {
        // ---- The DeepCarve site this build talks to: the ONE place to change. ----------------------
        // Production only (2026-12-05: the beta site is no longer used). Checked read-only that day: the sign-in page
        // https://deepcarve.online/login answers, /api/auth/session answers {} when signed out, and the API at
        // https://api.deepcarve.online/v1 answers 401 "No Token provided" to /order without a sign-in (as beta did).
        public const string SiteName = "deepcarve.online";
        public const string WebBase = "https://deepcarve.online";
        public const string ApiBase = "https://api.deepcarve.online/v1";
        private const string SiteDomain = "deepcarve.online";      // sign-in pages stay on this domain

        private static readonly HttpClient Http = CreateHttp();
        private static readonly TimeSpan SessionCheckTimeout = TimeSpan.FromSeconds(15);

        private readonly object _gate = new object();
        private readonly SemaphoreSlim _refreshLock = new SemaphoreSlim(1, 1);
        private CoreWebView2 _core;                    // the host page's browser: its cookie store is read
        private CoreWebView2Environment _env;
        private Dispatcher _ui;
        private Func<IntPtr> _ownerWindow;
        private string _token;                         // memory only
        private DateTime _expiresUtc;
        private AccountInfo _account;
        private Task _ready = Task.CompletedTask;
        private TaskCompletionSource<bool> _signIn;    // the sign-in window that is open (UI thread only)
        private Window _signInWindow;

        // ---- which site this session signs in to (owner, 2026-12-09: the stage tabs may read DeepCarve beta) ----------
        /// <summary>The site of this session: production for every part of the add-on; DeepCarve beta only for the stage
        /// tabs' own session (AddonRuntime.BetaSession). The consts above stay production's.</summary>
        public SiteProfile Profile { get; }
        /// <summary>This session's web app (https://deepcarve.online for production).</summary>
        public string Web => Profile.Web;
        /// <summary>This session's API host without a version path (https://api.deepcarve.online for production).</summary>
        public string ApiHost => Profile.ApiHost;
        /// <summary>This session's site name for messages (deepcarve.online).</summary>
        public string Site => Profile.Site;

        public DeepCarveSession() : this(SiteProfile.Production) { }

        public DeepCarveSession(SiteProfile profile) { Profile = profile ?? SiteProfile.Production; }

        /// <summary>Raised when someone signs in or out (on any thread).</summary>
        public event EventHandler Changed;

        public bool IsSignedIn { get { lock (_gate) return _token != null; } }
        /// <summary>True while the session holds a browser to read the sign-in through (see <see cref="Attach"/> / <see cref="Detach"/>).</summary>
        public bool HasBrowser { get { lock (_gate) return _core != null; } }

        /// <summary>The signed-in user; null when signed out.</summary>
        public AccountInfo Account { get { lock (_gate) return _account; } }

        /// <summary>Why the last check could not be completed (no internet, DeepCarve not answering); null when it could.</summary>
        public string LastProblem { get; private set; }

        /// <summary>Completes when the first check after <see cref="Attach"/> has finished.</summary>
        public Task WhenReadyAsync() { lock (_gate) return _ready; }

        private static HttpClient CreateHttp()
        {
            // CorelDRAW decides the defaults of its process: make sure TLS 1.2 is on.
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { /* keep the defaults */ }
            // No cookie container: the session cookie is passed per request, never kept between users.
            // compressed answers: the order list is large, and unpacked it took minutes to arrive
            var handler = new HttpClientHandler
            {
                UseCookies = false,
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            // the pages of a list are read side by side (.NET allows two connections to a host unless told)
            try { ServicePointManager.FindServicePoint(new Uri(ApiBase)).ConnectionLimit = 8; } catch { /* the default stays */ }
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(120) };
        }

        /// <summary>
        /// Gives the session the host's browser. Call on the UI thread once the host's WebView2 exists;
        /// the first check of the sign-in starts straight away.
        /// </summary>
        public void Attach(CoreWebView2 core, CoreWebView2Environment environment, Func<IntPtr> ownerWindow)
        {
            lock (_gate)
            {
                _core = core;
                _env = environment;
                _ownerWindow = ownerWindow;
                _ui = Dispatcher.CurrentDispatcher;
                _ready = FirstCheckAsync();
            }
        }

        /// <summary>
        /// Takes back the browser given by <see cref="Attach"/> when that browser is going away (e.g. the Shape Builder
        /// docker closes). Only clears it while the session still holds this very browser: a newer one is left alone.
        /// The sign-in state is kept; the next check needs a browser again (the main docker attaches its own).
        /// </summary>
        public void Detach(CoreWebView2 core)
        {
            if (core == null) return;
            lock (_gate)
            {
                if (!ReferenceEquals(_core, core)) return;
                _core = null;
                _env = null;
                _ownerWindow = null;
                _ui = null;
            }
        }

        /// <summary>
        /// Uses the browser another session holds (the stage tabs' beta session uses the production session's: one cookie
        /// store, cookies are per site). Called before each use, so a browser that was given back is followed; the first
        /// call starts this session's first sign-in check.
        /// </summary>
        internal void FollowBrowserOf(DeepCarveSession source)
        {
            if (source == null || ReferenceEquals(source, this)) return;
            CoreWebView2 core; CoreWebView2Environment env; Dispatcher ui; Func<IntPtr> owner;
            lock (source._gate) { core = source._core; env = source._env; ui = source._ui; owner = source._ownerWindow; }
            lock (_gate)
            {
                if (ReferenceEquals(_core, core) && ReferenceEquals(_env, env)) return;
                bool first = _core == null && _ui == null;
                _core = core; _env = env; _ui = ui; _ownerWindow = owner;
                if (first && core != null) _ready = FirstCheckAsync();
            }
        }

        private async Task FirstCheckAsync()
        {
            try { await RefreshAsync().ConfigureAwait(false); }
            catch (Exception ex) { Log.Write("session: first check failed: " + ex.GetType().Name); }
        }

        // ---- reading the sign-in -------------------------------------------------------------------

        /// <summary>
        /// Reads the web app's cookies and asks it for the session. True = signed in. One check at a time.
        /// </summary>
        public async Task<bool> RefreshAsync()
        {
            await _refreshLock.WaitAsync().ConfigureAwait(false);
            try { return await RefreshCoreAsync().ConfigureAwait(false); }
            finally { _refreshLock.Release(); }
        }

        private async Task<bool> RefreshCoreAsync()
        {
            string cookie;
            try { cookie = await ReadCookieHeaderAsync().ConfigureAwait(false); }
            catch (Exception ex)
            {
                // the browser is not there (not started yet, or its window was closed)
                if (_ui != null) Log.Write("session: the browser's cookies could not be read: " + ex.GetType().Name);
                return KeepWhileValid(null);
            }
            if (cookie.Length == 0) { Set(null, DateTime.MinValue, null, null); return false; }

            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, Web + "/api/auth/session"))
                {
                    req.Headers.TryAddWithoutValidation("Cookie", cookie);
                    req.Headers.Accept.ParseAdd("application/json");
                    // its own short limit: this check holds the refresh lock, and Sign in and every API call wait behind it
                    using (var limit = new CancellationTokenSource(SessionCheckTimeout))
                    using (var res = await Http.SendAsync(req, limit.Token).ConfigureAwait(false))
                    {
                        var body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!res.IsSuccessStatusCode)
                            return KeepWhileValid("DeepCarve did not answer the sign-in check (" + (int)res.StatusCode + ").");
                        // an answer that is not JSON (a proxy or maintenance page) says nothing about the sign-in
                        if (!ParseSession(body, out var token, out var expiresUtc, out var account))
                            return KeepWhileValid("DeepCarve did not answer the sign-in check.");
                        AccountInfo before; lock (_gate) before = _token == null ? null : _account;
                        bool firstCheck = !_checkedOnce;
                        _checkedOnce = true;
                        Set(token, expiresUtc, token == null ? null : account, null);
                        // the subscription check (switched off: Subscription.IsOn is false, so nothing new happens).
                        // A new sign-in is a real one: the user pressed Sign in, or signed in (or as someone else) while
                        // this program runs. A kept sign-in found when the program starts is not: then a fresh signed
                        // answer is asked for only when the kept one is missing or old (NeedsRefresh).
                        // (production only: the stage tabs' beta session never checks a subscription or applies a setup)
                        if (token != null && Subscription.IsOn && Profile.IsProduction)
                        {
                            bool pending = _signInPending;
                            _signInPending = false;
                            bool newSignIn = pending || (before == null && !firstCheck)
                                             || (before != null && !string.Equals(before.UserId, account?.UserId, StringComparison.Ordinal));
                            StartSubscriptionCheck(token, account, body, newSignIn);
                        }
                        return token != null;
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is JsonException)
            {
                Log.Write("session: sign-in check failed: " + ex.GetType().Name);
                return KeepWhileValid("DeepCarve could not be reached. Check the internet connection.");
            }
        }

        /// <summary>The check could not be made: a token that has not run out stays; otherwise signed out.</summary>
        private bool KeepWhileValid(string problem)
        {
            lock (_gate)
            {
                if (_token != null && DateTime.UtcNow < _expiresUtc) { LastProblem = problem; return true; }
            }
            Set(null, DateTime.MinValue, null, problem);
            return false;
        }

        /// <summary>
        /// Reads { user: { email, fname, lname … }, expires, accessToken }. "{}" or no token = signed out.
        /// Never throws on a shape it does not know. False when the body is not JSON at all: that is
        /// no answer about the sign-in (true with a null token = signed out).
        /// </summary>
        public static bool ParseSession(string body, out string token, out DateTime expiresUtc, out AccountInfo account)
        {
            // no "expires" sent: the token is kept for one hour at most while the sign-in cannot be checked
            token = null; expiresUtc = DateTime.UtcNow.AddHours(1); account = null;
            JObject o;
            try
            {
                using (var reader = new JsonTextReader(new System.IO.StringReader(body ?? "")) { DateParseHandling = DateParseHandling.None })
                    o = JToken.ReadFrom(reader) as JObject;
            }
            catch (JsonException) { return false; }
            if (o == null) return true;
            token = Text(o["accessToken"]);
            if (string.IsNullOrWhiteSpace(token)) { token = null; return true; }
            if (DateTime.TryParse(Text(o["expires"]), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var exp))
                expiresUtc = exp;
            var user = o["user"] as JObject;
            var email = user == null ? null : Text(user["email"]);
            var name = user == null ? null
                : string.Join(" ", new[] { Text(user["fname"]), Text(user["lname"]) }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()));
            if (string.IsNullOrWhiteSpace(name) && user != null) name = Text(user["name"]);
            if (string.IsNullOrWhiteSpace(name)) name = email;
            account = new AccountInfo
            {
                Name = string.IsNullOrWhiteSpace(name) ? "DeepCarve user" : name.Trim(), Email = email,
                UserId = user == null ? null : Text(user["id"]),
                OrgId = user == null ? null : Text(user["fk_organization_id"]),
                Role = user == null || string.IsNullOrWhiteSpace(Text(user["role"])) ? null : Text(user["role"]).Trim(),
                CanChangeItemTypes = (user?["permissions"] as JObject)?["item_type_configuration"] is JObject itp && itp["update"]?.Type == JTokenType.Boolean
                    ? (bool?)(bool)itp["update"] : null,
                CanEditPricing = AccountInfo.PricingFrom(user?["permissions"] as JObject)
            };
            return true;
        }

        private static string Text(JToken t)
            => t == null || t.Type == JTokenType.Null || t is JContainer ? null : t.ToString();

        private void Set(string token, DateTime expiresUtc, AccountInfo account, string problem)
        {
            bool changed;
            lock (_gate)
            {
                changed = (token == null) != (_token == null)
                          || !string.Equals(account?.Email, _account?.Email, StringComparison.OrdinalIgnoreCase)
                          || !string.Equals(account?.Name, _account?.Name, StringComparison.Ordinal)
                          // a new account type or pricing settings permission changes the Shape Builder's Admin tools
                          || !string.Equals(account?.Role, _account?.Role, StringComparison.Ordinal)
                          || account?.CanChangeItemTypes != _account?.CanChangeItemTypes
                          || account?.CanEditPricing != _account?.CanEditPricing;
                _token = token; _expiresUtc = expiresUtc; _account = account; LastProblem = problem;
            }
            if (!changed) return;
            Log.Write(token == null ? "session: signed out of DeepCarve (" + Site + ")" : "session: signed in to DeepCarve (" + Site + ")");
            try { Changed?.Invoke(this, EventArgs.Empty); }
            catch (Exception ex) { Log.Write("session: a listener failed: " + ex.Message); }
        }

        // ---- the browser's cookies (UI thread) -------------------------------------------------------

        private Task<T> OnUi<T>(Func<Task<T>> work)
        {
            Dispatcher ui; lock (_gate) ui = _ui;
            if (ui == null) throw new InvalidOperationException("DeepCarve is still starting.");
            return ui.CheckAccess() ? work() : ui.InvokeAsync(work).Task.Unwrap();
        }

        private async Task<string> ReadCookieHeaderAsync()
        {
            CoreWebView2 core; lock (_gate) core = _core;
            if (core == null) throw new InvalidOperationException("no browser");   // given back: the token is kept while valid
            var cookies = await OnUi(() => core.CookieManager.GetCookiesAsync(Web)).ConfigureAwait(false);
            // beta: only beta's own cookies, never the ones set for the whole of deepcarve.online (SiteProfile.OwnsCookie)
            return string.Join("; ", cookies.Where(c => Profile.OwnsCookie(c.Domain)).Select(c => c.Name + "=" + c.Value));
        }

        // ---- sign in / sign out ------------------------------------------------------------------------

        /// <summary>
        /// Opens the "Sign in to DeepCarve" window (unless the browser is signed in already) and waits
        /// until the user has signed in (true) or closed the window (false).
        /// </summary>
        public async Task<bool> SignInAsync()
        {
            lock (_gate)
                if (_ui == null || _env == null) throw new InvalidOperationException("DeepCarve is still starting. Try again in a moment.");
            _signInPending = true;                             // the next good sign-in check counts as a new sign-in
            if (await RefreshAsync().ConfigureAwait(false)) return true;
            return await OnUi(ShowSignInWindow).ConfigureAwait(false);
        }

        private Task<bool> ShowSignInWindow()
        {
            if (_signIn != null)
            {
                try { _signInWindow.Activate(); } catch { /* it is closing */ }
                return _signIn.Task;
            }
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var ui = Dispatcher.CurrentDispatcher;
            var web = new WebView2();
            var status = new TextBlock
            {
                Text = "Sign in with your DeepCarve account (" + Site + "). Your password goes to DeepCarve only. This window closes by itself when you are signed in.",
                Margin = new Thickness(12, 8, 12, 8),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80))
            };
            var panel = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(status, Dock.Bottom);
            panel.Children.Add(status);
            panel.Children.Add(web);
            var win = new Window
            {
                Title = Profile.IsProduction ? "Sign in to DeepCarve" : "Sign in to " + Profile.Label + " (" + Site + ")",
                Width = 520,
                // as high as CorelDRAW's window area allows (its own monitor and scale); without CorelDRAW (DeepCarve Files)
                // the main screen's usable height
                Height = Math.Max(420, Math.Min(720, (WindowFitNative.CorelAreaHeightDip() ?? SystemParameters.WorkArea.Height) - 40)),
                MinWidth = 360,
                MinHeight = 420,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ShowInTaskbar = false,
                Background = Brushes.White,
                Content = panel
            };
            // inside CorelDRAW's window: below its title bar, above the taskbar (WindowFit)
            FloatKeeper.KeepInside(win, "sign-in window");
            try
            {
                var owner = _ownerWindow == null ? IntPtr.Zero : _ownerWindow();
                if (owner != IntPtr.Zero)
                {
                    new WindowInteropHelper(win).Owner = owner;
                    win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                    // DeepCarve Files stays on top of other programs: its sign-in window must not open behind it.
                    if ((GetWindowLongPtr(owner, -20 /* GWL_EXSTYLE */).ToInt64() & 0x8 /* WS_EX_TOPMOST */) != 0) win.Topmost = true;
                }
            }
            catch (Exception ex) { Log.Write("session: sign-in window has no owner: " + ex.Message); }

            bool closed = false, checking = false;
            Action check = async () =>
            {
                if (closed || checking) return;
                checking = true;
                bool signedIn = false;
                try { signedIn = await RefreshAsync().ConfigureAwait(false); }
                catch (Exception ex) { Log.Write("session: sign-in check failed: " + ex.GetType().Name); }
                // crash review 2026-12-09: this lambda is async void and runs on in the background here, where an error
                // nobody catches ends CorelDRAW
                try
                {
                    var _ = ui.BeginInvoke(new Action(() =>
                    {
                        checking = false;
                        if (!signedIn || closed) return;
                        done.TrySetResult(true);
                        try { win.Close(); } catch { /* already closing */ }
                    }));
                }
                catch (Exception ex) { checking = false; Log.Write("session: sign-in check not finished: " + ex.GetType().Name); }
            };
            var timer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(1500) };
            timer.Tick += (s, e) => check();

            win.Loaded += async (s, e) =>
            {
                try
                {
                    await web.EnsureCoreWebView2Async(_env);
                    var core = web.CoreWebView2;
                    Tools.CrashGuard.WatchWeb(core, "sign-in window");
                    core.Settings.AreDevToolsEnabled = false;
                    // Only DeepCarve's own pages open here, and never in another window.
                    core.NewWindowRequested += (s2, e2) =>
                    {
                        e2.Handled = true;
                        if (IsSitePage(e2.Uri)) core.Navigate(e2.Uri);
                    };
                    core.NavigationStarting += (s2, e2) =>
                    {
                        if (IsSitePage(e2.Uri)) return;
                        e2.Cancel = true;
                        status.Text = "Only DeepCarve pages open in this window.";
                    };
                    core.NavigationCompleted += (s2, e2) => check();
                    core.Navigate(Web + "/login");       // the sign-in form itself, not the home page
                    timer.Start();
                }
                catch (Exception ex)
                {
                    Log.Write("session: sign-in window failed: " + ex.GetType().Name + ": " + ex.Message);
                    status.Text = "The DeepCarve sign-in page could not be opened. " + ex.Message;
                }
            };
            win.Closed += (s, e) =>
            {
                closed = true;
                timer.Stop();
                _signIn = null; _signInWindow = null;
                try { web.Dispose(); } catch { /* best effort */ }
                done.TrySetResult(false);                  // stays true when the sign-in closed it
            };
            _signIn = done; _signInWindow = win;
            win.Show();
            win.Activate();
            return done.Task;
        }

        private static bool IsSitePage(string uri)
        {
            if (!Uri.TryCreate(uri, UriKind.Absolute, out var u)) return false;
            if (u.Scheme == "about") return true;                              // about:blank
            if (u.Scheme != Uri.UriSchemeHttps) return false;
            return u.Host.Equals(SiteDomain, StringComparison.OrdinalIgnoreCase)
                   || u.Host.EndsWith("." + SiteDomain, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Signs out on this PC: the web app's cookies are deleted and the token is forgotten.</summary>
        public async Task SignOutAsync()
        {
            // after any sign-in check that is running: its answer must not sign the user back in afterwards
            await _refreshLock.WaitAsync().ConfigureAwait(false);
            try
            {
                try
                {
                    CoreWebView2 core; lock (_gate) core = _core;
                    if (core == null) throw new InvalidOperationException("no browser");
                    var cookies = await OnUi(() => core.CookieManager.GetCookiesAsync(Web)).ConfigureAwait(false);
                    await OnUi(() =>
                    {
                        // beta: only beta's own cookies; production's (also given for beta's address) are kept
                        foreach (var c in cookies) if (Profile.OwnsCookie(c.Domain)) core.CookieManager.DeleteCookie(c);
                        return Task.FromResult(true);
                    }).ConfigureAwait(false);
                }
                catch (Exception ex) { Log.Write("session: cookies could not be deleted: " + ex.GetType().Name); }
                finally
                {
                    Set(null, DateTime.MinValue, null, null);
                    if (Profile.IsProduction) Subscription.Forget();   // the kept signed answer goes too (does nothing while switched off)
                }
            }
            finally { _refreshLock.Release(); }
        }

        // ---- the subscription check and the shop setup at sign-in (src\Shared\Subscription.cs, SetupSync.cs) ------
        // SWITCHED OFF: only reached when Subscription.IsOn (Enforced and a built-in public key). While off no call
        // below is made and nothing is kept, locked or applied.

        /// <summary>A fresh signed answer is asked for at sign-in, and on a re-check when the kept one is older than this.</summary>
        private static readonly TimeSpan LicenseRefreshAge = TimeSpan.FromHours(6);
        private int _subscriptionBusy;
        private volatile bool _signInPending;          // Sign in was pressed: the next good check is a new sign-in
        private volatile bool _checkedOnce;            // the first sign-in check of this run is done

        /// <summary>
        /// Gets the signed answer (from the session answer's "addonLicense", else GET ApiBase + /addon/license), hands it to
        /// <see cref="Subscription.Accept"/> with the signed-in user's ids, and when it allows the tools runs the shop setup check.
        /// Runs on its own, outside the refresh lock (Sign in and the API calls never wait for it).
        /// </summary>
        private void StartSubscriptionCheck(string token, AccountInfo account, string sessionBody, bool newSignIn)
        {
            if (!Subscription.IsOn || token == null || account == null) return;
            if (Interlocked.Exchange(ref _subscriptionBusy, 1) == 1) return;
            Dispatcher ui; lock (_gate) ui = _ui;
            var fromSession = SessionLicense(sessionBody);
            Task.Run(async () =>
            {
                try
                {
                    // also at start: the answer kept on this PC may be for whoever signed in last time
                    Subscription.ForgetIfOtherUser(account.UserId, account.OrgId);
                    var notes = await SetupSync.AfterSignInAsync(new SetupSync.SignIn
                    {
                        On = Subscription.IsOn,
                        UserId = account.UserId,
                        OrgId = account.OrgId,
                        FromSession = fromSession,
                        NewSignIn = newSignIn,
                        FetchLicense = () => FetchLicenseAsync(token),
                        NeedsRefresh = () => Subscription.NeedsRefresh(LicenseRefreshAge),
                        Download = async url =>
                        {
                            using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60)))
                                return await SetupSync.DownloadAsync(Http, url, new Uri(ApiBase).Host, token, limit.Token).ConfigureAwait(false);
                        },
                        Apply = s => ApplySetup(s, ui),
                        ApiHost = new Uri(ApiBase).Host,
                        Folder = Subscription.Folder,
                        Accept = Subscription.Accept,
                    }).ConfigureAwait(false);
                    foreach (var note in notes)
                    {
                        Log.Write("subscription: " + note);
                        Subscription.Tell(note);
                    }
                    if (!Subscription.Allowed(out var why)) Log.Write("subscription: the DeepCarve tools are locked: " + why);
                }
                catch (Exception ex) { Log.Write("subscription: the check failed: " + ex.GetType().Name); }
                finally { Interlocked.Exchange(ref _subscriptionBusy, 0); }
            });
        }

        /// <summary>The signed answer the session answer carries ("addonLicense"), or null.</summary>
        private static string SessionLicense(string body)
        {
            try
            {
                using (var reader = new JsonTextReader(new System.IO.StringReader(body ?? "")) { DateParseHandling = DateParseHandling.None })
                    return ((JToken.ReadFrom(reader) as JObject)?[Subscription.SessionField] as JObject)?.ToString(Formatting.None);
            }
            catch (JsonException) { return null; }
        }

        /// <summary>GET ApiBase + /addon/license with the bearer token. Null when DeepCarve gives no answer (the kept one
        /// is used until its offline days run out). Not through SendApiAsync: a refusal here must not sign the user out.</summary>
        private static async Task<string> FetchLicenseAsync(string token)
        {
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, ApiBase + Subscription.LicenseApiPath))
                using (var limit = new CancellationTokenSource(SessionCheckTimeout))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    req.Headers.Accept.ParseAdd("application/json");
                    using (var res = await Http.SendAsync(req, limit.Token).ConfigureAwait(false))
                    {
                        if (!res.IsSuccessStatusCode) { Log.Write("subscription: DeepCarve did not hand out the subscription answer (" + (int)res.StatusCode + ")"); return null; }
                        return await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
            {
                Log.Write("subscription: the subscription answer could not be fetched: " + ex.GetType().Name);
                return null;
            }
        }

        /// <summary>Applies a downloaded, checked shop setup with the add-on's own stores (backup first), on the UI thread
        /// when there is one (the settings raise their change events there).</summary>
        private static ShopSetupFile.Applied ApplySetup(DeepCarve.Shared.ShopSetup s, Dispatcher ui)
        {
            Func<ShopSetupFile.Applied> work = () => DeepCarve.Corel.Tools.ShopSetup.Apply(s, out _);
            return ui == null || ui.CheckAccess() ? work() : ui.Invoke(work);
        }

        // ---- API calls ---------------------------------------------------------------------------------

        private async Task<string> TokenAsync(bool refresh)
        {
            if (!refresh)
                lock (_gate)
                    if (_token != null && DateTime.UtcNow < _expiresUtc) return _token;
            await RefreshAsync().ConfigureAwait(false);
            lock (_gate) return _token;
        }

        /// <summary>
        /// Sends one API request with the bearer token. <paramref name="build"/> makes a fresh request
        /// each time it is called. A run-out token or a 401 is answered by reading the sign-in once more;
        /// a second 401 means signed out (<see cref="NotSignedInException"/>).
        /// </summary>
        public async Task<ApiResult> SendApiAsync(Func<HttpRequestMessage> build, CancellationToken ct = default)
        {
            for (int attempt = 0; ; attempt++)
            {
                var token = await TokenAsync(attempt > 0).ConfigureAwait(false);
                if (token == null) throw new NotSignedInException();
                using (var req = build())
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    req.Headers.Accept.ParseAdd("application/json");
                    using (var res = await Http.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        if (res.StatusCode == HttpStatusCode.Unauthorized)
                        {
                            if (attempt == 0) continue;
                            // The cookie only yields this refused token: delete it, so that Sign in opens
                            // DeepCarve's page again. Not when someone has signed in anew meanwhile.
                            bool current;
                            lock (_gate) current = _token == token;
                            if (current) await SignOutAsync().ConfigureAwait(false);
                            throw new NotSignedInException();
                        }
                        return new ApiResult
                        {
                            Status = (int)res.StatusCode,
                            Body = await res.Content.ReadAsStringAsync().ConfigureAwait(false)
                        };
                    }
                }
            }
        }

        /// <summary>
        /// A file of this site with the bearer token (the stage tabs' files, when a plain download is refused): only to
        /// this site's own API or web host (never the token to another host). Redirects are not followed: the address
        /// is given back (Location) for a plain download. A run-out token is read again once. Returns the status, the
        /// bytes (2xx, up to <paramref name="maxBytes"/>) or the address of a redirect.
        /// </summary>
        internal async Task<Tuple<int, byte[], string>> GetFileWithTokenAsync(string url, long maxBytes, CancellationToken ct = default)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps
                || !(u.Host.Equals(new Uri(ApiHost).Host, StringComparison.OrdinalIgnoreCase) || u.Host.Equals(new Uri(Web).Host, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("The sign-in is only sent to " + Site + ".");
            for (int attempt = 0; ; attempt++)
            {
                var token = await TokenAsync(attempt > 0).ConfigureAwait(false);
                if (token == null) throw new NotSignedInException();
                using (var req = new HttpRequestMessage(HttpMethod.Get, u))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    using (var res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                    {
                        int status = (int)res.StatusCode;
                        if (status == 401 && attempt == 0) continue;
                        if (status >= 300 && status < 400)
                            return Tuple.Create(status, (byte[])null, res.Headers.Location == null ? null : new Uri(u, res.Headers.Location).ToString());
                        if (!res.IsSuccessStatusCode) return Tuple.Create(status, (byte[])null, (string)null);
                        if (res.Content.Headers.ContentLength > maxBytes) throw new InvalidOperationException("The file is too large to download here.");
                        var bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        if (bytes.LongLength > maxBytes) throw new InvalidOperationException("The file is too large to download here.");
                        return Tuple.Create(status, bytes, (string)null);
                    }
                }
            }
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
    }
}
